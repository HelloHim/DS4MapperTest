using DS4MapperTest.Jsm.Document;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Commands
{
    internal sealed class JsmCommandResolution
    {
        public JsmCommand Handler { get; }
        public IReadOnlyList<JsmDiagnostic> Diagnostics { get; }
        public JsmLineStatus Status { get; }
        public string StatusReason { get; }

        public JsmCommandResolution(JsmCommand handler, IReadOnlyList<JsmDiagnostic> diagnostics, JsmLineStatus status,
            string statusReason)
        {
            Handler = handler;
            Diagnostics = diagnostics;
            Status = status;
            StatusReason = statusReason ?? string.Empty;
        }
    }

    // Looks the command of a parsed line up in the command table (JSM_PLAN.md 5.3, first pass) and
    // adds the diagnostics JSM0101 to JSM0106, JSM0407 and JSM0501 to JSM0503. It never throws.
    internal static class JsmCommandResolver
    {
        public static JsmCommandResolution Resolve(JsmParsedLine parsed, string raw, JsmCommandTable table)
        {
            if (parsed.Kind != JsmLineKind.Command ||
                (parsed.Form != JsmLineForm.Query && parsed.Form != JsmLineForm.Help &&
                 parsed.Form != JsmLineForm.Assignment && parsed.Form != JsmLineForm.MacroCall) ||
                parsed.Name.Length == 0)
            {
                return new JsmCommandResolution(null, parsed.Diagnostics, parsed.Status, parsed.StatusReason);
            }

            List<JsmDiagnostic> found = new List<JsmDiagnostic>(parsed.Diagnostics);
            string nameText = raw.Substring(parsed.Name.Start, parsed.Name.Length);
            JsmCommand handler = Lookup(table, nameText, parsed.Name, found);

            if (handler == null)
            {
                found.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.UnknownCommand, parsed.Name,
                    "Commands are upper case names such as GYRO_SENS, a button such as E, or a macro such as RESET_MAPPINGS.",
                    new List<string>(table.NearestNames(nameText, 5)), nameText));
            }

            if (parsed.ComboOp != '\0')
            {
                CheckCombo(parsed, raw, table, handler, found);
            }

            if (handler != null && handler.Info.IsLegacy)
            {
                found.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.LegacyName, parsed.Name,
                    "Accepted so that old configs keep loading.", null, handler.Info.Name));
            }

            bool hasError = HasError(found);
            JsmLineStatus status;
            string reason;
            if (hasError)
            {
                status = JsmLineStatus.Error;
                reason = FirstErrorMessage(found);
            }
            else if (handler == null || parsed.Form == JsmLineForm.Help ||
                (parsed.Form == JsmLineForm.Query && handler.Info.Kind != JsmCommandKind.Macro))
            {
                // A query or HELP line changes nothing (a bare macro name is a call, not a query), so it is fine
                // whatever the command support is.
                status = JsmLineStatus.Ok;
                reason = string.Empty;
            }
            else
            {
                JsmCommandInfo info = handler.Info;
                switch (info.Support)
                {
                    case JsmSupport.Pending:
                        found.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.Pending, parsed.Name,
                            info.SupportSummary, null, info.Name, info.PendingStep));
                        status = JsmLineStatus.Pending;
                        break;
                    case JsmSupport.Preserved:
                        found.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.Preserved, parsed.Name,
                            info.SupportReason, null, info.Name));
                        status = JsmLineStatus.Preserved;
                        break;
                    case JsmSupport.Ignored:
                        found.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.Ignored, parsed.Name,
                            info.SupportReason, null, info.Name));
                        status = JsmLineStatus.Ignored;
                        break;
                    default:
                        status = JsmLineStatus.Ok;
                        break;
                }

                reason = info.SupportSummary;
            }

            found.Sort(CompareByColumn);
            return new JsmCommandResolution(handler, found.AsReadOnly(), status, reason);
        }

        // A name is looked up as written; a name that only differs by case resolves too, with JSM0102,
        // because JoyShockMapper would not recognise it but the author clearly meant it.
        private static JsmCommand Lookup(JsmCommandTable table, string text, JsmSpan span, List<JsmDiagnostic> found)
        {
            if (table.TryGet(text, out JsmCommand command))
            {
                return command;
            }

            if (table.TryGetIgnoringCase(text, out command))
            {
                string upper = command.Info.Name;
                found.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.NameNotUpperCase, span,
                    "JoyShockMapper names are case sensitive.", new List<string> { upper }, text, upper));
                return command;
            }

            return null;
        }

        private static void CheckCombo(JsmParsedLine parsed, string raw, JsmCommandTable table, JsmCommand handler,
            List<JsmDiagnostic> found)
        {
            char op = parsed.ComboOp;
            string comboText = raw.Substring(parsed.Combo.Start, parsed.Combo.Length);
            JsmButton comboButton = JsmButton.NONE;
            bool comboIsButton = false;
            JsmCommand comboCommand = Lookup(table, comboText, parsed.Combo, found);
            if (comboCommand != null)
            {
                // SL and SR count as buttons here: the shipped xbox_joycons.txt and README 1.7 use "SL+SR".
                // (JoyShockMapper's own source cannot read SL as a chord button; see the Step 3 report.)
                comboIsButton = comboCommand.Info.Kind == JsmCommandKind.Button;
                JsmButtons.TryParse(comboCommand.Info.Name, out comboButton);
            }

            if (!comboIsButton)
            {
                string detail = comboText == "NONE"
                    ? "NONE means no button; a chord needs a real button such as L or ZLF."
                    : (comboCommand != null && comboCommand.Info.Kind == JsmCommandKind.Setting
                        ? "A setting name cannot start a chord."
                        : null);
                found.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.ChordNotAButton, parsed.Combo, detail, null, comboText));
            }
            else if (JsmButtons.IsTouchStick(comboButton))
            {
                found.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.NoPartnerSupport, parsed.Combo,
                    "The touch stick directions are not buttons that can be held together with another.", null, comboText));
            }

            if (handler == null)
            {
                return;
            }

            JsmCommandInfo info = handler.Info;
            JsmSpan opSpan = FindOperator(raw, parsed, op);
            if (info.Kind == JsmCommandKind.Setting || info.Kind == JsmCommandKind.Macro)
            {
                if (op == ',')
                {
                    if (!info.Chordable)
                    {
                        found.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.CommandCannotBeChorded, parsed.Name,
                            "This command applies to the whole script and cannot change with a held button.", null, info.Name));
                    }
                    else if (info.Kind == JsmCommandKind.Macro)
                    {
                        found.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.CommandCannotBeChorded, parsed.Name,
                            "A macro runs once; it cannot be tied to a held button.", null, info.Name));
                    }
                }
                else
                {
                    found.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.OperatorOnSetting, opSpan,
                        "Use ',' to change a setting while a button is held.", null, op.ToString(), info.Name));
                }

                return;
            }

            // A button name: "A,B" chord or double press, "A+B" simultaneous, "A*B" diagonal.
            if ((op == '+' || op == '*') && JsmButtons.TryParse(info.Name, out JsmButton nameButton) &&
                JsmButtons.IsTouchStick(nameButton))
            {
                found.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.NoPartnerSupport, parsed.Name,
                    "The touch stick directions are not buttons that can be held together with another.", null, info.Name));
            }
        }

        // The operator sits between the chord part and the name (spaces allowed around it).
        private static JsmSpan FindOperator(string raw, JsmParsedLine parsed, char op)
        {
            for (int i = parsed.Combo.End; i < parsed.Name.Start && i < raw.Length; i++)
            {
                if (raw[i] == op)
                {
                    return new JsmSpan(i, 1);
                }
            }

            return new JsmSpan(parsed.Combo.End, 0);
        }

        private static bool HasError(List<JsmDiagnostic> found)
        {
            foreach (JsmDiagnostic diagnostic in found)
            {
                if (diagnostic.Severity == JsmSeverity.Error)
                {
                    return true;
                }
            }

            return false;
        }

        private static string FirstErrorMessage(List<JsmDiagnostic> found)
        {
            JsmDiagnostic first = null;
            foreach (JsmDiagnostic diagnostic in found)
            {
                if (diagnostic.Severity == JsmSeverity.Error &&
                    (first == null || CompareByColumn(diagnostic, first) < 0))
                {
                    first = diagnostic;
                }
            }

            return first == null ? string.Empty : first.Message;
        }

        private static int CompareByColumn(JsmDiagnostic a, JsmDiagnostic b)
        {
            int byStart = a.Span.Start.CompareTo(b.Span.Start);
            return byStart != 0 ? byStart : string.CompareOrdinal(a.Code, b.Code);
        }
    }
}

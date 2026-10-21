using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DS4MapperTest.ViewModels.Jsm
{
    // How a line looks in the editor because of one diagnostic.
    public enum JsmMarkLevel
    {
        // Nothing in the gutter, no underline: the note is only in the hover.
        None,

        // A small amber dot in the gutter.
        Warning,

        // A red dot in the gutter and a red wavy underline.
        Error,
    }

    // Everything the editor says to the user about the text, in plain words (JSM_PLAN.md 9.3). The
    // engine's diagnostics are written for developers and tests; this turns them into what a player
    // reads. Internal words never reach the screen: a test checks every string built here against
    // BannedTerms, and the code of a diagnostic only appears in the muted Details line of an error
    // or a warning.
    public static class JsmEditorText
    {
        public const string EditorName = "JSM Editor";

        // Words that describe the app's internals. The view model never shows them.
        public static readonly IReadOnlyList<string> BannedTerms = new[]
        {
            "pending", "preserved", "projection", "residue", "spike", "jsm_plan",
        };

        private static readonly Regex StepNumber = new Regex(@"\bstep \d+\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Code = new Regex(@"\bJSM\d{4}\b", RegexOptions.CultureInvariant);

        // True when the text holds an internal word (at the start of a word, so "depending" is fine),
        // a step number or a diagnostic code.
        public static bool HasBannedTerm(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return BannedTerms.Any(term => Regex.IsMatch(text, @"\b" + Regex.Escape(term), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) ||
                StepNumber.IsMatch(text) || Code.IsMatch(text);
        }

        // Codes whose line looks clean in the editor whatever their severity: valid JoyShockMapper the
        // app does not run, keeps as written, or leaves to its own settings.
        private static readonly HashSet<string> quietCodes = new HashSet<string>(StringComparer.Ordinal)
        {
            JsmDiagnosticCodes.Pending, JsmDiagnosticCodes.Preserved, JsmDiagnosticCodes.Ignored,
        };

        public static JsmMarkLevel LevelOf(JsmDiagnosticRow row)
        {
            if (row == null) return JsmMarkLevel.None;
            if (row.Severity == JsmSeverity.Error) return JsmMarkLevel.Error;
            if (row.Severity == JsmSeverity.Warning && !quietCodes.Contains(row.Code)) return JsmMarkLevel.Warning;
            return JsmMarkLevel.None;
        }

        // ---- diagnostics -------------------------------------------------------------------------

        // The diagnostic as one or two plain sentences.
        public static string Message(JsmDiagnosticRow row)
        {
            if (row == null) return string.Empty;
            string message = row.Message ?? string.Empty;
            switch (row.Code)
            {
                case JsmDiagnosticCodes.Pending:
                    if (message.Contains("*")) return "Diagonal presses are not supported in the app yet, so this line has no effect.";
                    if (message.Contains(","))
                    {
                        // "L,UP is planned ..." is a chord on a button the app cannot chord yet;
                        // "ZLF,GYRO_SENS is planned ..." is a mode shift (a chord on a setting).
                        Match chord = Regex.Match(message, @"^\S+,(\S+) ", RegexOptions.CultureInvariant);
                        return chord.Success && JsmButtons.TryParse(chord.Groups[1].Value, out _)
                            ? "A chord on this button is not supported in the app yet, so this line has no effect."
                            : "Mode shifts (a chord on a setting) are not supported in the app yet, so this line has no effect.";
                    }
                    return "The app does not support this command yet, so this line has no effect.";
                case JsmDiagnosticCodes.Preserved:
                    return message.Contains("this part is not applied")
                        ? "Part of this binding cannot run in the app yet, so that part is left out."
                        : "The app cannot do this yet, so this line has no effect. It is kept as you wrote it.";
                case JsmDiagnosticCodes.Ignored:
                    return "The app handles this setting itself, so this line has no effect here.";
                case JsmDiagnosticCodes.Overridden:
                    return "A later line sets this again, so this line has no effect.";
                case JsmDiagnosticCodes.LegacyName:
                    return "This is an older JoyShockMapper name. It still works.";
                case JsmDiagnosticCodes.MergedWithDifference:
                    return Sentence("Applied, but the app behaves slightly differently from JoyShockMapper here: " + AfterColon(message));
                case JsmDiagnosticCodes.OutOfRange:
                    Match applied = Regex.Match(message, @"^applied as ([^:]+): this app's maximum is", RegexOptions.CultureInvariant);
                    if (applied.Success) return "Applied as " + applied.Groups[1].Value + ": this is the highest value the app allows.";
                    break;
                case JsmDiagnosticCodes.Inert:
                    if (Regex.IsMatch(message, @" holds a \w+\.?$", RegexOptions.CultureInvariant))
                    {
                        return "This line has no effect, because this control is set up differently on the app's other pages.";
                    }

                    break;
                case JsmDiagnosticCodes.SyncConflict:
                    Match ui = Regex.Match(message, @"^The UI value is (.*); Apply will use the text value\.$", RegexOptions.CultureInvariant);
                    return ui.Success
                        ? "This was also changed in the app, to " + ui.Groups[1].Value + ". Apply will use the value in the text."
                        : "This was also changed in the app. Apply will use the value in the text.";
                case JsmDiagnosticCodes.InternalError:
                    return "Something went wrong inside the app while reading this text.";
            }

            return Sentence(Clean(message));
        }

        // "Did you mean GYRO_SENS?", or empty.
        public static string Suggestion(JsmDiagnosticRow row)
        {
            if (row?.Suggestions == null || row.Suggestions.Count == 0) return string.Empty;
            List<string> names = row.Suggestions.Take(3).ToList();
            string list = names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " or " + names[names.Count - 1];
            return "Did you mean " + list + "?";
        }

        // The muted line at the bottom of an error or warning: the codes, for a bug report.
        public static string Details(IEnumerable<JsmDiagnosticRow> rows)
        {
            List<JsmDiagnosticRow> shown = (rows ?? Enumerable.Empty<JsmDiagnosticRow>())
                .Where(row => LevelOf(row) != JsmMarkLevel.None)
                .ToList();
            if (shown.Count == 0) return string.Empty;
            return "Details: " + string.Join(", ", shown.Select(row => row.Code + " at " + row.Line.ToString(CultureInfo.InvariantCulture) +
                ":" + row.Column.ToString(CultureInfo.InvariantCulture)).Distinct(StringComparer.Ordinal));
        }

        // ---- commands ----------------------------------------------------------------------------

        // The first sentence of the command's help.
        public static string Description(JsmCommandInfo command)
        {
            if (command == null || string.IsNullOrWhiteSpace(command.Help)) return string.Empty;
            string help = command.Help.Trim();
            Match first = Regex.Match(help, @"^.*?[.!?](?=\s|$)", RegexOptions.Singleline | RegexOptions.CultureInvariant);
            return Sentence(Clean(first.Success ? first.Value : help));
        }

        // "GYRO_SENS = x [y]", "E = keys or actions", or the name of a macro.
        public static string Syntax(JsmCommandInfo command)
        {
            if (command == null) return string.Empty;
            switch (command.Kind)
            {
                case JsmCommandKind.Button:
                    return command.Name + " = keys or actions";
                case JsmCommandKind.Macro:
                    return string.IsNullOrEmpty(command.Syntax) ? command.Name : command.Name + " " + command.Syntax;
                default:
                    return string.IsNullOrEmpty(command.Syntax) ? command.Name : command.Name + " = " + command.Syntax;
            }
        }

        // "Default: 150 ms", or empty when the default is not known.
        public static string Default(JsmCommandInfo command)
        {
            if (command == null || string.IsNullOrEmpty(command.DefaultText)) return string.Empty;
            return "Default: " + command.DefaultText + (string.IsNullOrEmpty(command.Unit) ? string.Empty : " " + command.Unit);
        }

        // ---- helpers -----------------------------------------------------------------------------

        // Takes internal references out of an engine sentence: "(Step 12)", "arrive in Step 13" and the like.
        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string cleaned = Regex.Replace(text, @"\s*\([^()]*\bstep \d+[^()]*\)", string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            cleaned = Regex.Replace(cleaned, @"\b(arrives?|is planned|are planned)\s+(in|for|with)\s+[^;.]*?\bstep \d+", "are not supported in the app yet",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            cleaned = StepNumber.Replace(cleaned, "a later version");
            cleaned = Code.Replace(cleaned, string.Empty);
            cleaned = Regex.Replace(cleaned, @"\bUI[- ]only\b", "app only", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            cleaned = Regex.Replace(cleaned, @"\s{2,}", " ").Trim();
            return cleaned;
        }

        // Capital first letter and a full stop.
        public static string Sentence(string text)
        {
            text = (text ?? string.Empty).Trim();
            if (text.Length == 0) return text;
            text = char.ToUpperInvariant(text[0]) + text.Substring(1);
            char last = text[text.Length - 1];
            return last == '.' || last == '?' || last == '!' ? text : text + ".";
        }

        // "1 error", "3 errors".
        public static string Count(int count, string one, string many)
        {
            return count.ToString(CultureInfo.InvariantCulture) + " " + (count == 1 ? one : many);
        }

        private static string AfterColon(string message)
        {
            int colon = message.IndexOf(": ", StringComparison.Ordinal);
            return Clean(colon < 0 ? message : message.Substring(colon + 2));
        }
    }

    // What the editor shows when the pointer rests on a line: the problems first, then what the
    // command is. Every string is plain; Details (only for errors and warnings) is shown small and
    // muted at the bottom.
    public sealed class JsmHoverInfo
    {
        public string Title { get; }

        // Errors and warnings, worst first, each with its "did you mean" when there is one.
        public IReadOnlyList<(JsmMarkLevel Level, string Text)> Problems { get; }

        // Quiet notes: why a valid line does nothing, or behaves differently.
        public IReadOnlyList<string> Notes { get; }

        public string Description { get; }
        public string Syntax { get; }
        public string Default { get; }
        public string Details { get; }

        public JsmHoverInfo(string title, IReadOnlyList<(JsmMarkLevel, string)> problems, IReadOnlyList<string> notes,
            string description, string syntax, string defaultText, string details)
        {
            Title = title ?? string.Empty;
            Problems = problems ?? Array.Empty<(JsmMarkLevel, string)>();
            Notes = notes ?? Array.Empty<string>();
            Description = description ?? string.Empty;
            Syntax = syntax ?? string.Empty;
            Default = defaultText ?? string.Empty;
            Details = details ?? string.Empty;
        }

        public bool IsEmpty => Title.Length == 0 && Problems.Count == 0 && Notes.Count == 0 && Description.Length == 0;

        // Every visible string, in display order.
        public IEnumerable<string> Lines()
        {
            if (Title.Length > 0) yield return Title;
            foreach ((JsmMarkLevel _, string text) in Problems) yield return text;
            if (Description.Length > 0) yield return Description;
            if (Syntax.Length > 0) yield return Syntax;
            if (Default.Length > 0) yield return Default;
            foreach (string note in Notes) yield return note;
            if (Details.Length > 0) yield return Details;
        }

        public override string ToString() => string.Join("\n", Lines());
    }
}

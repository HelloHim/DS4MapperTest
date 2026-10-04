using DS4MapperTest.Jsm.Parsing;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Document
{
    // The shape of the part after the command name (JSM_PLAN.md 4.2).
    public enum JsmLineForm
    {
        None,       // blank and comment lines
        Query,      // NAME alone: JSM prints the value
        Help,       // NAME HELP...
        Assignment, // NAME = value
        Include,    // a line that names a file to load (see JsmLineParser)
        MacroCall,  // MACRO arguments: SLEEP 2, RECONNECT_CONTROLLERS SPLIT (Value holds the arguments)
        Malformed,  // something else after the name; JSM0205
    }

    // Everything the line parser knows about one line. Immutable. Spans are
    // column ranges in the line's Raw and are Empty (Length 0) when the part is
    // absent.
    public sealed class JsmParsedLine
    {
        public JsmLineKind Kind { get; internal set; }
        public JsmLineForm Form { get; internal set; }
        public JsmSpan Combo { get; internal set; }
        public char ComboOp { get; internal set; }
        public JsmSpan Name { get; internal set; }
        public JsmSpan Assign { get; internal set; }
        public JsmSpan Value { get; internal set; }
        public JsmSpan Comment { get; internal set; }
        public string Label { get; internal set; } = string.Empty;
        public string CommandKey { get; internal set; } = string.Empty;
        public bool IsReset { get; internal set; }
        public string IncludePath { get; internal set; } = string.Empty;
        public JsmBindingValue Binding { get; internal set; }
        public IReadOnlyList<JsmDiagnostic> Diagnostics { get; internal set; } = new JsmDiagnostic[0];
        public JsmLineStatus Status { get; internal set; }
        public string StatusReason { get; internal set; } = string.Empty;

        internal JsmParsedLine()
        {
        }
    }

    // Splits one line into its parts, hand written, case sensitive and without
    // regular expressions (JSM_PLAN.md 4.1, 4.2). It follows JoyShockMapper's
    // CmdRegistry::processLine, which cuts a line with
    //     ^\s*([+-]?\w*)\s*([,+\*]\s*([+-]?\w*))?\s*([^#\n]*)(#\s*(.*))?$
    // i.e. an optional sign and word, an optional chord operator and a second
    // name, the arguments up to the first '#', and a label after the '#'.
    //
    // It never throws. It does not know which commands exist: whether a name is
    // a command is Step 3. It only records structure, and the structural
    // diagnostics JSM0002 (control character) and JSM0205 (expected '='), plus
    // the binding value of a line whose name is a button.
    public static class JsmLineParser
    {
        // The longest binding value JSM accepts: its read buffer holds 128 bytes including the terminator.
        private const int MaxBindingBytes = 127;

        public static JsmParsedLine Parse(string raw)
        {
            raw = raw ?? string.Empty;
            JsmParsedLine parsed = new JsmParsedLine();
            parsed.Kind = JsmLine.Classify(raw);
            parsed.Form = JsmLineForm.None;
            parsed.ComboOp = '\0';

            if (parsed.Kind == JsmLineKind.Blank)
            {
                return parsed;
            }

            int hash = raw.IndexOf('#');
            if (hash >= 0)
            {
                parsed.Comment = new JsmSpan(hash, raw.Length - hash);
                int label = hash + 1;
                while (label < raw.Length && JsmLine.IsSpace(raw[label]))
                {
                    label++;
                }

                parsed.Label = raw.Substring(label);
            }

            if (parsed.Kind == JsmLineKind.Comment)
            {
                return parsed;
            }

            int limit = hash < 0 ? raw.Length : hash;
            List<JsmDiagnostic> diagnostics = new List<JsmDiagnostic>();
            CheckControlCharacters(raw, limit, diagnostics);

            int first = SkipSpace(raw, 0, limit);
            int firstNameEnd = ReadName(raw, first, limit);
            int afterHead = SkipSpace(raw, firstNameEnd, limit);

            JsmSpan nameSpan = new JsmSpan(first, firstNameEnd - first);
            if (afterHead < limit && IsComboOperator(raw[afterHead]))
            {
                parsed.Combo = nameSpan;
                parsed.ComboOp = raw[afterHead];
                int secondStart = SkipSpace(raw, afterHead + 1, limit);
                int secondEnd = ReadName(raw, secondStart, limit);
                nameSpan = new JsmSpan(secondStart, secondEnd - secondStart);
                afterHead = SkipSpace(raw, secondEnd, limit);
            }

            parsed.Name = nameSpan;
            string name = raw.Substring(nameSpan.Start, nameSpan.Length);

            if (afterHead >= limit)
            {
                parsed.Form = JsmLineForm.Query;
            }
            else if (string.CompareOrdinal(raw, afterHead, "HELP", 0, 4) == 0 && afterHead + 4 <= limit)
            {
                parsed.Form = JsmLineForm.Help;
            }
            else if (raw[afterHead] == '=')
            {
                parsed.Form = JsmLineForm.Assignment;
                ParseAssignment(raw, limit, afterHead, name, parsed, diagnostics);
            }
            else if (parsed.Combo.Length == 0 && JsmKeyNames.IsMacroCommandName(name))
            {
                // JSM macros take their arguments without an '=': SLEEP 2.
                parsed.Form = JsmLineForm.MacroCall;
                int argumentsEnd = limit;
                while (argumentsEnd > afterHead && JsmLine.IsSpace(raw[argumentsEnd - 1]))
                {
                    argumentsEnd--;
                }

                parsed.Value = new JsmSpan(afterHead, argumentsEnd - afterHead);
            }
            else
            {
                ParseMalformed(raw, first, limit, afterHead, parsed, diagnostics);
            }

            if (parsed.Form == JsmLineForm.Query || parsed.Form == JsmLineForm.Help ||
                parsed.Form == JsmLineForm.Assignment || parsed.Form == JsmLineForm.MacroCall)
            {
                parsed.CommandKey = BuildCommandKey(raw, parsed);
            }

            Finish(parsed, diagnostics);
            return parsed;
        }

        private static void ParseAssignment(string raw, int limit, int equalsIndex, string name,
            JsmParsedLine parsed, List<JsmDiagnostic> diagnostics)
        {
            parsed.Assign = new JsmSpan(equalsIndex, 1);
            int valueStart = SkipSpace(raw, equalsIndex + 1, limit);
            int valueEnd = limit;
            while (valueEnd > valueStart && JsmLine.IsSpace(raw[valueEnd - 1]))
            {
                valueEnd--;
            }

            parsed.Value = new JsmSpan(valueStart, valueEnd - valueStart);
            parsed.IsReset = string.CompareOrdinal(raw, valueStart, "DEFAULT", 0, 7) == 0 &&
                valueStart + 7 <= valueEnd;

            if (!parsed.IsReset && JsmKeyNames.IsButtonCommandName(name))
            {
                JsmBindingParseResult binding = JsmBindingValueParser.Parse(raw, valueStart, valueEnd);
                parsed.Binding = binding.Value;
                diagnostics.AddRange(binding.Diagnostics);
                // JSM reads a binding with getline into a 128 byte buffer. A longer value sets the
                // stream's failbit and the whole assignment is rejected (it is not cut short).
                int jsmEnd = limit < raw.Length && raw[limit] == '#' ? limit : valueEnd;
                int jsmBytes = System.Text.Encoding.UTF8.GetByteCount(raw.Substring(valueStart, jsmEnd - valueStart));
                if (jsmBytes > MaxBindingBytes)
                {
                    diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.BindingTooLong, parsed.Value,
                        "Shorten the binding or split it over several lines; JoyShockMapper ignores the whole line.", null, jsmBytes));
                }

            }
        }

        // JSM first tries to open every line as a file (loadConfigFile) and only
        // then parses it as a command. File names are Step 17; until then a line
        // that is not a valid command form and looks like a path is a file line.
        private static void ParseMalformed(string raw, int first, int limit, int afterHead,
            JsmParsedLine parsed, List<JsmDiagnostic> diagnostics)
        {
            int end = limit;
            while (end > first && JsmLine.IsSpace(raw[end - 1]))
            {
                end--;
            }

            string text = raw.Substring(first, end - first);
            if (LooksLikePath(text))
            {
                parsed.Kind = JsmLineKind.Include;
                parsed.Form = JsmLineForm.Include;
                parsed.IncludePath = StripQuotes(text);
                parsed.Name = JsmSpan.Empty;
                parsed.Combo = JsmSpan.Empty;
                parsed.ComboOp = '\0';
                return;
            }

            parsed.Form = JsmLineForm.Malformed;
            diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.ExpectedEquals,
                new JsmSpan(afterHead, Math.Max(1, end - afterHead)),
                "A setting or binding is written NAME = value. Write just NAME to show the current value."));
        }

        private static void CheckControlCharacters(string raw, int limit, List<JsmDiagnostic> diagnostics)
        {
            for (int i = 0; i < limit; i++)
            {
                char c = raw[i];
                if ((c < 0x20 && !JsmLine.IsSpace(c)) || c == 0x7F)
                {
                    diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.ControlCharacter, new JsmSpan(i, 1),
                        null, null, ((int)c).ToString("X2")));
                }
            }
        }

        private static void Finish(JsmParsedLine parsed, List<JsmDiagnostic> diagnostics)
        {
            diagnostics.Sort(CompareInLine);
            parsed.Diagnostics = diagnostics.AsReadOnly();
            parsed.Status = JsmLineStatus.Ok;
            foreach (JsmDiagnostic diagnostic in diagnostics)
            {
                if (diagnostic.Severity == JsmSeverity.Error)
                {
                    parsed.Status = JsmLineStatus.Error;
                    parsed.StatusReason = diagnostic.Message;
                    break;
                }
            }
        }

        private static int CompareInLine(JsmDiagnostic a, JsmDiagnostic b)
        {
            int result = a.Span.Start.CompareTo(b.Span.Start);
            return result != 0 ? result : string.CompareOrdinal(a.Code, b.Code);
        }

        // "ZLF,GYRO_SENS", "L+R", "N,N", "GYRO_SENS": the chord part, the
        // operator and the name with every space removed. Empty without a name.
        private static string BuildCommandKey(string raw, JsmParsedLine parsed)
        {
            if (parsed.Name.Length == 0)
            {
                return string.Empty;
            }

            string name = raw.Substring(parsed.Name.Start, parsed.Name.Length);
            if (parsed.ComboOp == '\0')
            {
                return name;
            }

            return raw.Substring(parsed.Combo.Start, parsed.Combo.Length) + parsed.ComboOp + name;
        }

        // [+-]?\w*
        private static int ReadName(string raw, int position, int limit)
        {
            if (position < limit && (raw[position] == '+' || raw[position] == '-'))
            {
                position++;
            }

            while (position < limit && JsmBindingValueParser.IsWordChar(raw[position]))
            {
                position++;
            }

            return position;
        }

        private static bool IsComboOperator(char c)
        {
            return c == ',' || c == '+' || c == '*';
        }

        private static int SkipSpace(string raw, int position, int limit)
        {
            while (position < limit && JsmLine.IsSpace(raw[position]))
            {
                position++;
            }

            return position;
        }

        // A path separator, or a file extension (a dot, a letter, up to three
        // more letters or digits, end of text). "0.5" is not an extension.
        internal static bool LooksLikePath(string text)
        {
            if (text.IndexOf('/') >= 0 || text.IndexOf('\\') >= 0)
            {
                return true;
            }

            int dot = text.LastIndexOf('.');
            if (dot < 0 || dot + 1 >= text.Length || text.Length - dot - 1 > 4)
            {
                return false;
            }

            if (!IsAsciiLetter(text[dot + 1]))
            {
                return false;
            }

            for (int i = dot + 2; i < text.Length; i++)
            {
                if (!IsAsciiLetter(text[i]) && !(text[i] >= '0' && text[i] <= '9'))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsAsciiLetter(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
        }

        private static string StripQuotes(string text)
        {
            if (text.Length >= 2 && text[0] == '"' && text[text.Length - 1] == '"')
            {
                return text.Substring(1, text.Length - 2);
            }

            return text;
        }
    }
}

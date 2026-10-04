using System;

namespace DS4MapperTest.Jsm.Document
{
    // One line of a JSM config, exactly as typed. Immutable.
    //
    // A line does not know its own position. JsmDocument shares unchanged
    // JsmLine instances between documents (so edits stay cheap and a line can
    // be told apart by reference), and a shared instance can sit at a
    // different position in each document.
    public sealed class JsmLine
    {
        public const string EolCrLf = "\r\n";
        public const string EolLf = "\n";
        public const string EolNone = "";

        // Without the line ending. Keeps leading and trailing whitespace, tabs,
        // the trailing comment and any lone '\r'.
        public string Raw { get; }

        // "\r\n", "\n", or "" for an unterminated final line.
        public string Eol { get; }

        public JsmLineKind Kind { get; }

        // Placeholders so the shape matches JSM_PLAN.md 5.1. The line parser
        // (Step 2) fills these in; until then they have safe empty values.
        public JsmSpan Combo => JsmSpan.Empty;
        public char ComboOp => '\0';
        public JsmSpan Name => JsmSpan.Empty;
        public JsmSpan Assign => JsmSpan.Empty;
        public JsmSpan Value => JsmSpan.Empty;
        public JsmSpan Comment => JsmSpan.Empty;
        public string Label => string.Empty;
        public string CommandKey => string.Empty;
        public JsmLineStatus Status => JsmLineStatus.Ok;
        public string StatusReason => string.Empty;

        internal JsmLine(string raw, string eol)
        {
            Raw = raw ?? throw new ArgumentNullException(nameof(raw));
            Eol = eol ?? throw new ArgumentNullException(nameof(eol));
            Kind = Classify(raw);
        }

        // Whitespace as JSM's strtrim/isspace sees it. A lone '\r' inside a
        // line counts as whitespace. U+FEFF and other characters do not.
        internal static bool IsSpace(char c)
        {
            return c == ' ' || c == '\t' || c == '\r' || c == '\v' || c == '\f';
        }

        internal static JsmLineKind Classify(string raw)
        {
            int i = 0;
            while (i < raw.Length && IsSpace(raw[i]))
            {
                i++;
            }

            if (i == raw.Length)
            {
                return JsmLineKind.Blank;
            }

            return raw[i] == '#' ? JsmLineKind.Comment : JsmLineKind.Command;
        }

        public override string ToString()
        {
            return Raw;
        }
    }
}

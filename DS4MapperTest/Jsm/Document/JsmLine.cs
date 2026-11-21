using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Parsing;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Document
{
    // One line of a JSM config, exactly as typed. Immutable.
    //
    // A line does not know its own position. JsmDocument shares unchanged
    // JsmLine instances between documents (so edits stay cheap and a line can
    // be told apart by reference), and a shared instance can sit at a
    // different position in each document. For the same reason the
    // diagnostics on a line have Line == 0; JsmDocument.Diagnostics adds the
    // line numbers.
    public sealed class JsmLine
    {
        public const string EolCrLf = "\r\n";
        public const string EolLf = "\n";
        public const string EolNone = "";

        private readonly JsmParsedLine parsed;

        // Without the line ending. Keeps leading and trailing whitespace, tabs,
        // the trailing comment and any lone '\r'.
        public string Raw { get; }

        // "\r\n", "\n", or "" for an unterminated final line.
        public string Eol { get; }

        // Blank, Comment, Command, or Include (a line that names a file to load,
        // recognised by its shape until a later step can resolve file names).
        public JsmLineKind Kind => parsed.Kind;

        // Query (NAME), Help (NAME HELP), Assignment (NAME = value), Include,
        // Malformed, or None for blank and comment lines.
        public JsmLineForm Form => parsed.Form;

        // The chord part of "A,B", "A+B" or "A*B". Empty when there is none.
        public JsmSpan Combo => parsed.Combo;

        // ',', '+' or '*' between the chord part and the name; '\0' when absent.
        public char ComboOp => parsed.ComboOp;

        // The command or button name (the part after the operator, if any).
        public JsmSpan Name => parsed.Name;

        // The '=' character.
        public JsmSpan Assign => parsed.Assign;

        // From the first non space after '=' to the last non space before '#'.
        public JsmSpan Value => parsed.Value;

        // From '#' to the end of Raw. Empty when the line has no comment.
        public JsmSpan Comment => parsed.Comment;

        // The text after "#" and the spaces that follow it.
        public string Label => parsed.Label;

        // Identity used to match lines to settings: "GYRO_SENS", "ZLF,GYRO_SENS",
        // "L+R", "N,N". Empty when the line has no command name.
        public string CommandKey => parsed.CommandKey;

        // True for "NAME = DEFAULT...", which resets the variable.
        public bool IsReset => parsed.IsReset;

        // The file a Kind == Include line names, without surrounding quotes.
        public string IncludePath => parsed.IncludePath;

        // The structurally parsed binding value, for an assignment to a button
        // name (see JsmKeyNames.ButtonCommandNames). Null otherwise: other
        // values are parsed once the command table knows each command's kind.
        public JsmBindingValue Binding => parsed.Binding;

        // The command this line names, from the command table. Null for blank and comment
        // lines, include lines, malformed lines, unknown commands, and a line parsed
        // without a table.
        public JsmCommandInfo Command { get; }

        // The table entry that handles Command (Apply, Read, Write). Null whenever Command is.
        public JsmCommand CommandHandler { get; }

        // Error when any diagnostic is an Error. Otherwise, with a command table, the
        // Support of the command: Ok (Implemented), Pending, Preserved or Ignored. Without
        // a table every line without an error is Ok.
        public JsmLineStatus Status { get; }

        // Why: the first error, or the command table's reason for Pending, Preserved and Ignored.
        public string StatusReason { get; }

        // Sorted by column. Line is 0 here; see JsmDocument.Diagnostics.
        public IReadOnlyList<JsmDiagnostic> Diagnostics { get; }

        internal JsmLine(string raw, string eol)
            : this(raw, eol, null)
        {
        }

        internal JsmLine(string raw, string eol, JsmCommandTable table)
        {
            Raw = raw ?? throw new ArgumentNullException(nameof(raw));
            Eol = eol ?? throw new ArgumentNullException(nameof(eol));
            parsed = JsmLineParser.Parse(raw);

            if (table == null)
            {
                Status = parsed.Status;
                StatusReason = parsed.StatusReason;
                Diagnostics = parsed.Diagnostics;
                return;
            }

            JsmCommandResolution resolution = JsmCommandResolver.Resolve(parsed, raw, table);
            CommandHandler = resolution.Handler;
            Command = resolution.Handler?.Info;
            Status = resolution.Status;
            StatusReason = resolution.StatusReason;
            Diagnostics = resolution.Diagnostics;
        }

        // Whitespace as JSM's strtrim/isspace sees it. A lone '\r' inside a
        // line counts as whitespace. U+FEFF and other characters do not.
        internal static bool IsSpace(char c)
        {
            return c == ' ' || c == '\t' || c == '\r' || c == '\v' || c == '\f';
        }

        // Blank, Comment or Command from the text alone (a later step's rule). The
        // line parser refines Command into Include.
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

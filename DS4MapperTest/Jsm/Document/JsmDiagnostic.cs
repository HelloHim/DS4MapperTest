using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Document
{
    // One problem found in a line (JSM_PLAN.md 5.1, 5.4). Immutable.
    //
    // A diagnostic created by the line parser has Line == 0 because a JsmLine
    // does not know its position (lines are shared between documents).
    // JsmDocument.Diagnostics returns copies with the one based Line filled in.
    public sealed class JsmDiagnostic
    {
        private static readonly IReadOnlyList<string> noSuggestions = Array.AsReadOnly(new string[0]);

        public string Code { get; }
        public JsmSeverity Severity { get; }

        // One based line number, or 0 when the diagnostic has not been placed
        // in a document yet.
        public int Line { get; }

        // The included file the line belongs to, or null for the document being interpreted
        // (only the interpreter sets it).
        public string File { get; }

        // Column range inside the line's Raw.
        public JsmSpan Span { get; }

        // Short text for the error list. Tests assert on Code, never on this.
        public string Message { get; }

        // Longer text for the hover. May be empty.
        public string Detail { get; }

        // "Did you mean" candidates, best first.
        public IReadOnlyList<string> Suggestions { get; }

        public JsmDiagnostic(string code, JsmSeverity severity, int line, JsmSpan span,
            string message, string detail = null, IReadOnlyList<string> suggestions = null, string file = null)
        {
            Code = code ?? throw new ArgumentNullException(nameof(code));
            Severity = severity;
            Line = line;
            Span = span;
            Message = message ?? string.Empty;
            Detail = detail ?? string.Empty;
            Suggestions = suggestions ?? noSuggestions;
            File = file;
        }

        public JsmDiagnostic WithLine(int line)
        {
            return new JsmDiagnostic(Code, Severity, line, Span, Message, Detail, Suggestions, File);
        }

        public JsmDiagnostic WithFile(string file)
        {
            return new JsmDiagnostic(Code, Severity, Line, Span, Message, Detail, Suggestions, file);
        }

        // The same diagnostic with its span moved by 'columns'. Used when a
        // value was parsed on its own and its columns are relative to it.
        public JsmDiagnostic Shifted(int columns)
        {
            return columns == 0
                ? this
                : new JsmDiagnostic(Code, Severity, Line, new JsmSpan(Span.Start + columns, Span.Length),
                    Message, Detail, Suggestions, File);
        }

        // Sort order for a document: line, then column, then code.
        public static int Compare(JsmDiagnostic a, JsmDiagnostic b)
        {
            int result = a.Line.CompareTo(b.Line);
            if (result != 0) return result;
            result = a.Span.Start.CompareTo(b.Span.Start);
            if (result != 0) return result;
            return string.CompareOrdinal(a.Code, b.Code);
        }

        public override string ToString()
        {
            return $"{Code} {Severity} {Line}:{Span.Start} {Message}";
        }
    }
}

using DS4MapperTest.Jsm.Document;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace DS4MapperTest.ViewModels.Jsm
{
    // One row of the JSM editor's error list (JSM_PLAN.md 9.3). Immutable.
    public sealed class JsmDiagnosticRow
    {
        public JsmSeverity Severity { get; }

        // One based; Column is the first column of the diagnostic's span.
        public int Line { get; }
        public int Column { get; }
        public int SpanLength { get; }

        public string Code { get; }
        public string Message { get; }
        public string Detail { get; }

        // "Did you mean" names, never null.
        public IReadOnlyList<string> Suggestions { get; }

        // The included file the line belongs to, or null for the text being edited.
        public string File { get; }

        public JsmDiagnosticRow(JsmDiagnostic diagnostic)
        {
            Severity = diagnostic.Severity;
            Line = diagnostic.Line;
            Column = diagnostic.Span.Start + 1;
            SpanLength = diagnostic.Span.Length;
            Code = diagnostic.Code;
            Message = diagnostic.Message;
            Detail = diagnostic.Detail;
            Suggestions = diagnostic.Suggestions ?? Array.Empty<string>();
            File = diagnostic.File;
        }

        // "12:5", or "0:1" for a diagnostic not tied to a line. Included files are named first.
        public string Location => (File == null ? string.Empty : File + " ") +
            Line.ToString(CultureInfo.InvariantCulture) + ":" + Column.ToString(CultureInfo.InvariantCulture);

        public bool IsError => Severity == JsmSeverity.Error;
        public bool IsWarning => Severity == JsmSeverity.Warning;
        public bool IsInfo => Severity == JsmSeverity.Info;

        public override string ToString() => Severity + " " + Location + " " + Code + " " + Message;
    }
}

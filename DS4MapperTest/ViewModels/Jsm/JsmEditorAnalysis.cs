using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.ViewModels.Jsm
{
    // What the editor shows about one draft: its diagnostics and the counts in the status bar.
    // Pure and immutable, so it is computed off the UI thread (JSM_PLAN.md 8.7, 8.9). It never
    // touches a profile or the runtime.
    public sealed class JsmEditorAnalysis
    {
        public static readonly JsmEditorAnalysis Empty = new JsmEditorAnalysis(string.Empty, Array.Empty<JsmDiagnosticRow>(), 0, 0);

        // The draft this describes.
        public string Text { get; }

        // The parser's and the interpreter's diagnostics, sorted by file (the draft first), line,
        // column and code.
        public IReadOnlyList<JsmDiagnosticRow> Rows { get; }

        public int ErrorCount { get; }
        public int WarningCount { get; }
        public int InfoCount { get; }

        // Lines whose effective status is Error: what Strict refuses and "Apply, skipping N
        // invalid lines" skips.
        public int ErrorLineCount { get; }

        // Lines whose effective status is Pending: valid JSM this version does not run yet.
        public int PendingLineCount { get; }

        public bool HasErrors => ErrorCount > 0 || ErrorLineCount > 0;

        private JsmEditorAnalysis(string text, IReadOnlyList<JsmDiagnosticRow> rows, int errorLineCount, int pendingLineCount)
        {
            Text = text;
            Rows = rows;
            ErrorCount = rows.Count(row => row.Severity == JsmSeverity.Error);
            WarningCount = rows.Count(row => row.Severity == JsmSeverity.Warning);
            InfoCount = rows.Count(row => row.Severity == JsmSeverity.Info);
            ErrorLineCount = errorLineCount;
            PendingLineCount = pendingLineCount;
        }

        public static JsmEditorAnalysis Analyze(string text)
        {
            text = text ?? string.Empty;
            JsmDocument document = JsmDocument.Parse(text, JsmCommandTable.Default);
            JsmInterpretResult run = JsmInterpreter.Run(document, null, null);
            List<JsmDiagnosticRow> rows = document.Diagnostics.Concat(run.Diagnostics)
                .OrderBy(diagnostic => diagnostic.File ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(diagnostic => diagnostic.Line)
                .ThenBy(diagnostic => diagnostic.Span.Start)
                .ThenBy(diagnostic => diagnostic.Code, StringComparer.Ordinal)
                .Select(diagnostic => new JsmDiagnosticRow(diagnostic))
                .ToList();
            int errorLines = run.LineStatuses.Count(status => status.File == null && status.Status == JsmLineStatus.Error);
            int pendingLines = run.LineStatuses.Count(status => status.File == null && status.Status == JsmLineStatus.Pending);
            return new JsmEditorAnalysis(text, rows.AsReadOnly(), errorLines, pendingLines);
        }

        // "2 errors, 5 warnings, 3 pending".
        public string StatusText =>
            Count(ErrorCount, "error", "errors") + ", " + Count(WarningCount, "warning", "warnings") + ", " +
            PendingLineCount.ToString(CultureInfo.InvariantCulture) + " pending";

        internal static string Count(int count, string one, string many)
        {
            return count.ToString(CultureInfo.InvariantCulture) + " " + (count == 1 ? one : many);
        }
    }
}

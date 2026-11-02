using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.ViewModels.Jsm
{
    // One place F8 stops at: the first error of a line.
    public readonly struct JsmErrorStop
    {
        public int Line { get; }
        public int Column { get; }
        public int Length { get; }

        public JsmErrorStop(int line, int column, int length)
        {
            Line = line;
            Column = column;
            Length = length;
        }

        public override string ToString() => Line + ":" + Column;
    }

    // What the editor shows about one draft: its diagnostics and the counts in the status bar.
    // Pure and immutable, so it is computed off the UI thread (JSM_PLAN.md 8.7, 8.9). It never
    // touches a profile or the runtime: the merge it runs for its notes works on a copy.
    public sealed class JsmEditorAnalysis
    {
        public static readonly JsmEditorAnalysis Empty = new JsmEditorAnalysis(string.Empty, Array.Empty<JsmDiagnosticRow>(),
            Array.Empty<int>(), false);

        // The draft this describes.
        public string Text { get; }

        // The parser's, the interpreter's and the merge's diagnostics, sorted by file (the draft
        // first), line, column and code.
        public IReadOnlyList<JsmDiagnosticRow> Rows { get; }

        // Lines whose effective status is Error: what Strict refuses and "Apply, skipping N
        // invalid lines" skips.
        public int ErrorLineCount { get; }

        // The errors the user sees: one per line with an error, or one for an error that belongs
        // to no line.
        public int ErrorCount { get; }

        // Lines with an amber dot: a warning and no error.
        public int WarningCount { get; }

        // Where F8 stops, in text order: the first error of each line of the draft.
        public IReadOnlyList<JsmErrorStop> ErrorStops { get; }

        public bool HasErrors => ErrorCount > 0;

        // A VIRTUAL_CONTROLLER line of the draft is overridden by the controller type chosen in the UI (JSM0413).
        public bool HasVirtualControllerOverride => Rows.Any(row => row.Code == JsmDiagnosticCodes.VirtualControllerOverridden);

        private JsmEditorAnalysis(string text, IReadOnlyList<JsmDiagnosticRow> rows, IReadOnlyList<int> errorLines, bool unplacedError)
        {
            Text = text;
            Rows = rows;
            ErrorLineCount = errorLines.Count;

            Dictionary<int, JsmDiagnosticRow> firstError = rows
                .Where(row => row.File == null && row.Line > 0 && JsmEditorText.LevelOf(row) == JsmMarkLevel.Error)
                .GroupBy(row => row.Line)
                .ToDictionary(group => group.Key, group => group.OrderBy(row => row.Column).First());
            ErrorStops = errorLines
                .Concat(firstError.Keys)
                .Distinct()
                .OrderBy(line => line)
                .Select(line => firstError.TryGetValue(line, out JsmDiagnosticRow row)
                    ? new JsmErrorStop(line, row.Column, row.SpanLength)
                    : new JsmErrorStop(line, 1, 0))
                .ToList()
                .AsReadOnly();
            ErrorCount = ErrorStops.Count > 0 ? ErrorStops.Count : unplacedError ? 1 : 0;

            HashSet<int> errored = new HashSet<int>(ErrorStops.Select(stop => stop.Line));
            WarningCount = rows
                .Where(row => row.File == null && JsmEditorText.LevelOf(row) == JsmMarkLevel.Warning && !errored.Contains(row.Line))
                .Select(row => row.Line)
                .Distinct()
                .Count();
        }

        // The draft's diagnostics. With a model, the merge onto a copy of it adds its notes (a value the
        // app limits, a line the app cannot run as written); without one only the text is checked. The
        // session's conflicts add a note (JSM0420) to the lines the app changed as well.
        public static JsmEditorAnalysis Analyze(string text, UniversalProfile model = null, IReadOnlyList<JsmSyncConflict> conflicts = null)
        {
            text = text ?? string.Empty;
            JsmDocument document = JsmDocument.Parse(text, JsmCommandTable.Default);
            JsmInterpretResult run = JsmInterpreter.Run(document, null, null);
            IEnumerable<JsmDiagnostic> diagnostics = document.Diagnostics.Concat(run.Diagnostics)
                .Concat(MergeNotes(model, run).Select(diagnostic => OnTheValue(document, diagnostic)))
                .Concat(ConflictNotes(document, conflicts));
            List<JsmDiagnosticRow> rows = diagnostics
                .GroupBy(diagnostic => (diagnostic.File, diagnostic.Line, diagnostic.Span.Start, diagnostic.Code, diagnostic.Message))
                .Select(group => group.First())
                .OrderBy(diagnostic => diagnostic.File ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(diagnostic => diagnostic.Line)
                .ThenBy(diagnostic => diagnostic.Span.Start)
                .ThenBy(diagnostic => diagnostic.Code, StringComparer.Ordinal)
                .Select(diagnostic => new JsmDiagnosticRow(diagnostic))
                .ToList();
            List<int> errorLines = run.LineStatuses
                .Where(status => status.File == null && status.Status == JsmLineStatus.Error)
                .Select(status => status.Line)
                .ToList();
            bool unplaced = run.HasErrors && errorLines.Count == 0;
            return new JsmEditorAnalysis(text, rows.AsReadOnly(), errorLines, unplaced);
        }

        // The merge's notes and warnings. Its errors are not the text's: Apply reports a failed merge.
        private static IEnumerable<JsmDiagnostic> MergeNotes(UniversalProfile model, JsmInterpretResult run)
        {
            if (model == null) return Enumerable.Empty<JsmDiagnostic>();
            try
            {
                return JsmMergeCompiler.Merge(model, run.State, JsmMergeOptions.KeepUiController).Diagnostics.Where(diagnostic => diagnostic.Severity != JsmSeverity.Error).ToList();
            }
            catch (Exception)
            {
                return Enumerable.Empty<JsmDiagnostic>();
            }
        }

        private static IEnumerable<JsmDiagnostic> ConflictNotes(JsmDocument document, IReadOnlyList<JsmSyncConflict> conflicts)
        {
            if (conflicts == null || conflicts.Count == 0) return Enumerable.Empty<JsmDiagnostic>();
            try
            {
                return JsmSyncCoordinator.ConflictNotes(document, conflicts);
            }
            catch (Exception)
            {
                return Enumerable.Empty<JsmDiagnostic>();
            }
        }

        // The merge points at the whole line it read; a value it limited is underlined under the value.
        private static JsmDiagnostic OnTheValue(JsmDocument document, JsmDiagnostic diagnostic)
        {
            if (diagnostic.Code != JsmDiagnosticCodes.OutOfRange || diagnostic.File != null ||
                diagnostic.Line < 1 || diagnostic.Line > document.Lines.Count)
            {
                return diagnostic;
            }

            JsmSpan value = document.Lines[diagnostic.Line - 1].Value;
            return value.Length == 0 ? diagnostic : new JsmDiagnostic(diagnostic.Code, diagnostic.Severity, diagnostic.Line, value,
                diagnostic.Message, diagnostic.Detail, diagnostic.Suggestions, diagnostic.File);
        }

        // The left of the status bar: "No problems", "2 errors" or, with no errors, "1 warning".
        public string StatusText =>
            ErrorCount > 0 ? JsmEditorText.Count(ErrorCount, "error", "errors")
            : WarningCount > 0 ? JsmEditorText.Count(WarningCount, "warning", "warnings")
            : "No problems";

        internal static string Count(int count, string one, string many) => JsmEditorText.Count(count, one, many);
    }
}

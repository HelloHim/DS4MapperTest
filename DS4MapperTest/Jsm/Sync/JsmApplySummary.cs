using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Translation;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DS4MapperTest.Jsm.Sync
{
    // What an Apply did or would do, for the non modal summary (JSM_PLAN.md 8.4 step 9, 8.6(c)).
    // Built from the merge report and the diagnostics; immutable.
    public sealed class JsmApplySummary
    {
        // Projections written from their lines, and actions or slots created for them.
        public IReadOnlyList<string> Changed { get; }

        // Projections reset to JSM's default only because their lines are gone (8.6(c)).
        public IReadOnlyList<string> ResetBecauseLineGone { get; }

        // UI only content kept next to a line that was written.
        public IReadOnlyList<string> KeptUiOnly { get; }

        // Known differences from JoyShockMapper of what was merged (JSM0411).
        public IReadOnlyList<string> Differences { get; }

        // Stick actions the text replaces although they hold settings the text cannot describe: one
        // sentence per stick, for the question Apply asks before doing it.
        public IReadOnlyList<string> ReplacedUiOnly { get; }

        // Lines, or parts of lines, not merged yet, with the step that will merge them.
        public IReadOnlyList<string> NotMergedYet { get; }

        // Warning diagnostics of the document, the run and the merge ("line 3: JSM0402 ...").
        public IReadOnlyList<string> Warnings { get; }

        // The lines skipped under SkipInvalidLines (their effective status is Error), one based.
        public IReadOnlyList<int> SkippedLines { get; }

        // True when the merged model is equivalent to the model it was merged onto
        // (JsmModelEquivalence): the Apply changed nothing the app can observe.
        public bool NoChanges { get; }

        public int SkippedLineCount => SkippedLines.Count;

        internal JsmApplySummary(JsmMergeReport report, IEnumerable<JsmDiagnostic> diagnostics, IEnumerable<int> skippedLines, bool noChanges)
        {
            report = report ?? new JsmMergeReport();
            Changed = report.Of(JsmMergeEntryKind.Changed).Concat(report.Of(JsmMergeEntryKind.Created)).Select(Describe).ToList();
            ResetBecauseLineGone = report.ResetBecauseLineGone;
            KeptUiOnly = report.Of(JsmMergeEntryKind.KeptUiOnly).Select(Describe).ToList();
            Differences = report.Of(JsmMergeEntryKind.Note).Select(Describe).ToList();
            NotMergedYet = report.Of(JsmMergeEntryKind.NotMerged).Select(Describe).ToList();
            ReplacedUiOnly = report.Of(JsmMergeEntryKind.ReplacedUiOnly).Select(entry => entry.Detail).ToList();
            Warnings = (diagnostics ?? Enumerable.Empty<JsmDiagnostic>())
                .Where(diagnostic => diagnostic.Severity == JsmSeverity.Warning)
                .Select(diagnostic => (diagnostic.File != null ? diagnostic.File + " " : string.Empty) + "line " +
                    diagnostic.Line.ToString(CultureInfo.InvariantCulture) + ": " + diagnostic.Code + " " + diagnostic.Message)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            SkippedLines = (skippedLines ?? Enumerable.Empty<int>()).ToList();
            NoChanges = noChanges;
        }

        private static string Describe(JsmMergeEntry entry)
        {
            StringBuilder text = new StringBuilder(entry.Subject);
            if (entry.Input.Length > 0) text.Append(" [").Append(entry.Input).Append(']');
            if (entry.Detail.Length > 0) text.Append(": ").Append(entry.Detail);
            if (entry.Step > 0) text.Append(" (Step ").Append(entry.Step.ToString(CultureInfo.InvariantCulture)).Append(')');
            if (entry.Line > 0) text.Append(" (line ").Append(entry.Line.ToString(CultureInfo.InvariantCulture)).Append(')');
            return text.ToString();
        }

        // Plain text, one item per line, "\r\n" line endings: for tests, logs and the summary panel.
        public string Render()
        {
            StringBuilder text = new StringBuilder();
            text.Append(NoChanges ? "No changes to the profile." : "The profile changed.").Append("\r\n");
            if (ResetBecauseLineGone.Count > 0)
            {
                text.Append("Reset to defaults because their lines are gone: ").Append(string.Join(", ", ResetBecauseLineGone)).Append("\r\n");
            }

            if (SkippedLines.Count > 0)
            {
                text.Append("Lines skipped (invalid): ").Append(SkippedLines.Count.ToString(CultureInfo.InvariantCulture)).Append(" (")
                    .Append(string.Join(", ", SkippedLines.Select(line => line.ToString(CultureInfo.InvariantCulture)))).Append(")\r\n");
            }

            Section(text, "Replaced, with settings the text cannot describe", ReplacedUiOnly);
            Section(text, "Changed", Changed);
            Section(text, "UI only content kept next to lines", KeptUiOnly);
            Section(text, "Differences from JoyShockMapper", Differences);
            Section(text, "Not merged yet", NotMergedYet);
            Section(text, "Warnings", Warnings);
            return text.ToString();
        }

        public override string ToString() => Render();

        private static void Section(StringBuilder text, string title, IReadOnlyList<string> items)
        {
            if (items.Count == 0)
            {
                return;
            }

            text.Append(title).Append(" (").Append(items.Count.ToString(CultureInfo.InvariantCulture)).Append(")\r\n");
            foreach (string item in items)
            {
                text.Append("  ").Append(item).Append("\r\n");
            }
        }
    }
}

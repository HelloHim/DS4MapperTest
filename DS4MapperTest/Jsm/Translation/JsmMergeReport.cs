using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DS4MapperTest.Jsm.Translation
{
    public enum JsmMergeEntryKind
    {
        // A slot was written from its text line.
        Changed,

        // A projection (a button slot, a gyro group, a profile setting, a timing setting) read as
        // exact but its line is gone: its JSM part went back to the JSM default (JSM_PLAN.md
        // 8.6(c)); its UI only part was kept. Used for nothing else, so the Apply summary can list
        // these as "reset because their lines are gone".
        Reset,

        // An action or a direction slot was created for a line.
        Created,

        // A line was written next to UI only content, which was kept.
        KeptUiOnly,

        // A line, or part of one, was not merged; Step names when it will be.
        NotMerged,

        // A line was merged, with a known difference from JoyShockMapper.
        Note,

        // A stick action was replaced because the text changed its mode, and it held settings the text
        // cannot describe; Apply asks before doing it (Detail is the question).
        ReplacedUiOnly,
    }

    public sealed class JsmMergeEntry
    {
        public JsmMergeEntryKind Kind { get; }

        // What it is about: a button name ("E", "ZLF"), "L,W" for a chord, a setting name.
        public string Subject { get; }

        // The app input written, or empty.
        public string Input { get; }

        public string Detail { get; }

        // The implementation step a NotMerged entry waits for, 0 when none is planned.
        public int Step { get; }

        // The script line the entry is about, 0 when none (a reset has no line).
        public int Line { get; }

        public JsmMergeEntry(JsmMergeEntryKind kind, string subject, string input, string detail, int step = 0, int line = 0)
        {
            Kind = kind;
            Subject = subject ?? string.Empty;
            Input = input ?? string.Empty;
            Detail = detail ?? string.Empty;
            Step = step;
            Line = line;
        }

        public override string ToString()
        {
            StringBuilder text = new StringBuilder();
            text.Append(Kind).Append(' ').Append(Subject);
            if (Input.Length > 0) text.Append(" [").Append(Input).Append(']');
            if (Detail.Length > 0) text.Append(": ").Append(Detail);
            if (Step > 0) text.Append(" (Step ").Append(Step.ToString(CultureInfo.InvariantCulture)).Append(')');
            return text.ToString();
        }
    }

    // What a merge did, in a stable order: by kind, then subject, input and detail.
    public sealed class JsmMergeReport
    {
        private readonly List<JsmMergeEntry> entries = new List<JsmMergeEntry>();

        public IReadOnlyList<JsmMergeEntry> Entries =>
            entries.OrderBy(entry => entry.Kind)
                .ThenBy(entry => entry.Subject, StringComparer.Ordinal)
                .ThenBy(entry => entry.Input, StringComparer.Ordinal)
                .ThenBy(entry => entry.Detail, StringComparer.Ordinal)
                .ToList();

        public IEnumerable<JsmMergeEntry> Of(JsmMergeEntryKind kind) => Entries.Where(entry => entry.Kind == kind);

        // The projections reset only because their lines are gone (JSM_PLAN.md 8.6(c)): one name per
        // projection (a button, a gyro group, a profile setting, a timing setting), in report order.
        public IReadOnlyList<string> ResetBecauseLineGone =>
            Of(JsmMergeEntryKind.Reset).Select(entry => entry.Subject).Distinct(StringComparer.Ordinal).ToList();

        // True when the merge changed nothing in the model.
        public bool NoChanges => !entries.Any(entry => entry.Kind == JsmMergeEntryKind.Changed ||
            entry.Kind == JsmMergeEntryKind.Reset || entry.Kind == JsmMergeEntryKind.Created);

        internal void Add(JsmMergeEntry entry)
        {
            entries.Add(entry);
        }

        // One entry per line, for tests and logs.
        public string Render()
        {
            return string.Join("\n", Entries.Select(entry => entry.ToString()));
        }

        public override string ToString() => Render();
    }
}

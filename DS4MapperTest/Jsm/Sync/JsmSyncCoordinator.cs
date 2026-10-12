using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Universal.Profiles;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Sync
{
    // A projection both views changed since the text last described the model: the draft keeps the
    // user's text (Apply will use it) and its lines carry JSM0420 with what the app has now. Immutable.
    public sealed class JsmSyncConflict
    {
        public string Projection { get; }

        // The app's value for each line key of the projection that it states ("GYRO_SENS" -> "3").
        public IReadOnlyDictionary<string, string> UiValues { get; }

        internal JsmSyncConflict(string projection, IReadOnlyDictionary<string, string> uiValues)
        {
            Projection = projection ?? throw new ArgumentNullException(nameof(projection));
            UiValues = uiValues ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }

        public override string ToString() => Projection + " (" + string.Join(", ", UiValues.Select(pair => pair.Key + " = " + pair.Value)) + ")";
    }

    // What one sync did to the two texts. Immutable.
    internal sealed class JsmSyncResult
    {
        public string AppliedText { get; }
        public string DraftText { get; }

        // The lines of the draft the sync wrote (Replace and Insert patches).
        public int DraftLinesChanged { get; }

        // Projections the draft keeps as the user typed them.
        public IReadOnlyList<JsmSyncConflict> Conflicts { get; }

        // Projections whose change the draft received (a conflict on them is over).
        public IReadOnlyList<string> PatchedInDraft { get; }

        public JsmPatchSet AppliedPatch { get; }
        public JsmPatchSet DraftPatch { get; }

        // The patch of the applied text failed (JSM0700): both texts are unchanged.
        public bool Failed { get; }

        public JsmSyncResult(string appliedText, string draftText, int draftLinesChanged, IReadOnlyList<JsmSyncConflict> conflicts,
            IReadOnlyList<string> patchedInDraft, JsmPatchSet appliedPatch, JsmPatchSet draftPatch, bool failed)
        {
            AppliedText = appliedText;
            DraftText = draftText;
            DraftLinesChanged = draftLinesChanged;
            Conflicts = conflicts ?? Array.Empty<JsmSyncConflict>();
            PatchedInDraft = patchedInDraft ?? Array.Empty<string>();
            AppliedPatch = appliedPatch;
            DraftPatch = draftPatch;
            Failed = failed;
        }
    }

    // Model to text for the two texts of a session (JSM_PLAN.md 8.5, Step 10). Pure: it only reads
    // the texts and the two models.
    //
    // The applied text is what the model last matched. The patch is computed against it and always
    // applied to it, so it describes the model again. The draft (what the editor shows, possibly with
    // edits that were never applied) gets the same change for a projection only when the user did not
    // touch that projection's lines: for each of its line keys, the winning line in the draft has the
    // same value as in the applied text, or neither text has one. Lines are matched by key, not by
    // position, so lines the user inserted, deleted or moved elsewhere do not matter. When the user
    // did touch them (both views changed it), the draft wins: it is left as typed and the lines get
    // JSM0420. A draft that equals the applied text simply becomes the patched applied text.
    internal static class JsmSyncCoordinator
    {
        public static JsmSyncResult Sync(string appliedText, string draftText, UniversalProfile baseline, UniversalProfile now,
            JsmProjectionRegistry registry = null)
        {
            registry = registry ?? JsmProjectionRegistry.Default;
            appliedText = appliedText ?? string.Empty;
            draftText = draftText ?? string.Empty;

            JsmDocument applied = JsmDocument.Parse(appliedText, JsmCommandTable.Default);
            JsmPatchSet appliedPatch = JsmLinePatcher.Patch(applied, baseline, now, registry, JsmPatchOptions.Default);
            if (appliedPatch.Failed)
            {
                return new JsmSyncResult(appliedText, draftText, 0, null, null, appliedPatch, null, true);
            }

            // The applied text itself said something else for these (saved text that was never applied).
            List<string> textWins = appliedPatch.Skipped.Where(skip => skip.Reason == JsmPatchSkipReason.Conflict)
                .Select(skip => skip.Projection).Distinct(StringComparer.Ordinal).ToList();

            if (string.Equals(draftText, appliedText, StringComparison.Ordinal))
            {
                return new JsmSyncResult(appliedPatch.Document.Text, appliedPatch.Document.Text, appliedPatch.ValueLines.Count(),
                    ConflictsOf(textWins, registry, now), appliedPatch.PatchedProjections, appliedPatch, appliedPatch, false);
            }

            JsmDocument draft = JsmDocument.Parse(draftText, JsmCommandTable.Default);
            JsmTextFacts appliedFacts = JsmTextFacts.Of(applied);
            JsmTextFacts draftFacts = JsmTextFacts.Of(draft);
            HashSet<string> untouched = new HashSet<string>(StringComparer.Ordinal);
            List<string> draftWins = new List<string>(textWins);
            foreach (string name in appliedPatch.PatchedProjections)
            {
                JsmProjectionEntry entry = registry.Entries.FirstOrDefault(found => found.Name == name);
                if (entry != null && SameLines(entry, appliedFacts, draftFacts))
                {
                    untouched.Add(name);
                }
                else
                {
                    draftWins.Add(name);
                }
            }

            JsmPatchSet draftPatch = null;
            string newDraft = draftText;
            if (untouched.Count > 0)
            {
                draftPatch = JsmLinePatcher.Patch(draft, baseline, now, registry,
                    new JsmPatchOptions { Only = untouched, CheckBaseline = false, SelfCheck = false });
                if (!draftPatch.Failed)
                {
                    newDraft = draftPatch.Document.Text;
                }
            }

            int changed = draftPatch == null || draftPatch.Failed ? 0 : draftPatch.ValueLines.Count();
            IReadOnlyList<string> patchedInDraft = draftPatch == null || draftPatch.Failed ? Array.Empty<string>() : draftPatch.PatchedProjections;
            return new JsmSyncResult(appliedPatch.Document.Text, newDraft, changed, ConflictsOf(draftWins, registry, now), patchedInDraft,
                appliedPatch, draftPatch, false);
        }

        // For every line key of the projection: the same winning value in both texts, or no winning line in either.
        private static bool SameLines(JsmProjectionEntry entry, JsmTextFacts applied, JsmTextFacts draft)
        {
            foreach (JsmEntryKey key in entry.Keys)
            {
                int a = applied.Winning(key);
                int d = draft.Winning(key);
                if (a < 0 && d < 0) continue;
                if (a < 0 || d < 0) return false;
                if (!string.Equals(ValueText(applied.Document.Lines[a]), ValueText(draft.Document.Lines[d]), StringComparison.Ordinal)) return false;
            }

            return true;
        }

        private static string ValueText(JsmLine line)
        {
            return line.Value.Length == 0 ? string.Empty : line.Raw.Substring(line.Value.Start, line.Value.Length);
        }

        private static List<JsmSyncConflict> ConflictsOf(IEnumerable<string> projections, JsmProjectionRegistry registry, UniversalProfile now)
        {
            List<JsmSyncConflict> conflicts = new List<JsmSyncConflict>();
            JsmProjectionContext context = new JsmProjectionContext(now);
            foreach (string name in projections.Distinct(StringComparer.Ordinal))
            {
                JsmProjectionEntry entry = registry.Entries.FirstOrDefault(found => found.Name == name);
                if (entry == null) continue;
                JsmProjectionRead read = JsmProjectionRegistry.SafeRead(entry, now, context);
                Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (JsmEntryKey key in entry.Keys)
                {
                    values[key.CommandKey] = JsmLinePatcher.UiValueText(key, read);
                }

                conflicts.Add(new JsmSyncConflict(name, values));
            }

            return conflicts;
        }

        // JSM0420 (Info) on the lines of 'document' that hold a conflict: the winning line of each key,
        // or its last line when none wins. A conflict whose lines are all gone has no note.
        public static IReadOnlyList<JsmDiagnostic> ConflictNotes(JsmDocument document, IEnumerable<JsmSyncConflict> conflicts,
            JsmProjectionRegistry registry = null)
        {
            List<JsmSyncConflict> list = (conflicts ?? Enumerable.Empty<JsmSyncConflict>()).ToList();
            if (document == null || list.Count == 0) return Array.Empty<JsmDiagnostic>();
            registry = registry ?? JsmProjectionRegistry.Default;
            JsmTextFacts facts = JsmTextFacts.Of(document.Table == null ? JsmDocument.Parse(document.Text, JsmCommandTable.Default) : document);
            List<JsmDiagnostic> notes = new List<JsmDiagnostic>();
            foreach (JsmSyncConflict conflict in list)
            {
                JsmProjectionEntry entry = registry.Entries.FirstOrDefault(found => found.Name == conflict.Projection);
                if (entry == null) continue;
                foreach (JsmEntryKey key in entry.Keys)
                {
                    int index = facts.Winning(key);
                    if (index < 0) index = facts.LastCandidate(key);
                    if (index < 0) continue;
                    JsmLine line = facts.Document.Lines[index];
                    string ui = conflict.UiValues.TryGetValue(key.CommandKey, out string value) ? value : JsmProjectionEntry.NeutralText(key) ?? "the default";
                    JsmSpan span = line.Value.Length > 0 ? line.Value : line.Name;
                    notes.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.SyncConflict, span, null, null, ui).WithLine(index + 1));
                }
            }

            return notes;
        }
    }
}

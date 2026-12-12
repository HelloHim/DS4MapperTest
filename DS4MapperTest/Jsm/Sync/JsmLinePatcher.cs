using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DS4MapperTest.Jsm.Sync
{
    // How JsmLinePatcher runs. The session patches its draft with Only set to the projections that
    // may change there, and without the two model checks (the draft may hold edits that were never
    // applied, so it is not meant to describe either model).
    internal sealed class JsmPatchOptions
    {
        public static readonly JsmPatchOptions Default = new JsmPatchOptions();

        // Only these projections are patched; null patches every projection whose read changed.
        public ISet<string> Only { get; set; }

        // Skip a projection the text does not describe as 'before' says (both views changed it).
        public bool CheckBaseline { get; set; } = true;

        // Merge the patched text onto 'after' and drop a change that does not give 'after' back.
        public bool SelfCheck { get; set; } = true;

        // Replaces JsmMergeCompiler.Merge (tests only).
        public Func<UniversalProfile, JsmScriptState, JsmMergeResult> Merge { get; set; }
    }

    // What the patcher reads off one text: the run, the last RESET_MAPPINGS, and for a line key the
    // line that wins.
    internal sealed class JsmTextFacts
    {
        private readonly Dictionary<string, List<int>> assignments = new Dictionary<string, List<int>>(StringComparer.Ordinal);

        public JsmDocument Document { get; }
        public JsmInterpretResult Run { get; }

        // Index of the last RESET_MAPPINGS line that ran, or -1.
        public int LastReset { get; }

        private JsmTextFacts(JsmDocument document)
        {
            Document = document;
            Run = JsmInterpreter.Run(document, null, null);
            LastReset = -1;
            for (int i = 0; i < document.Lines.Count; i++)
            {
                JsmLine line = document.Lines[i];
                if (line.Command != null && line.Command.Name == "RESET_MAPPINGS" && !IsError(i))
                {
                    LastReset = i;
                }

                if ((line.Form == JsmLineForm.Assignment || ((line.Form == JsmLineForm.Query || line.Form == JsmLineForm.MacroCall) && line.Command != null && line.Command.Kind == JsmCommandKind.Macro)) && line.CommandKey.Length > 0)
                {
                    if (!assignments.TryGetValue(line.CommandKey, out List<int> list))
                    {
                        list = new List<int>();
                        assignments[line.CommandKey] = list;
                    }

                    list.Add(i);
                }
            }
        }

        public static JsmTextFacts Of(JsmDocument document) => new JsmTextFacts(document);

        public bool IsError(int index)
        {
            return Run.TryGetStatus(index + 1, null, out JsmLineStatus status) && status == JsmLineStatus.Error;
        }

        // The last assignment for the key after the last RESET_MAPPINGS, effective or not; -1 when none.
        public int LastCandidate(JsmEntryKey key)
        {
            if (!assignments.TryGetValue(key.CommandKey, out List<int> list)) return -1;
            int last = list[list.Count - 1];
            return last > LastReset ? last : -1;
        }

        // The winning line: the last assignment for the key that the run kept for at least one of the
        // values it writes (a later line, RESET_MAPPINGS or NO_GYRO_BUTTON can take them all back). A
        // chord or double press "= NONE" removes its value, so it wins while nothing wrote it again.
        // -1 when there is none.
        public int Winning(JsmEntryKey key)
        {
            if (!assignments.TryGetValue(key.CommandKey, out List<int> list)) return -1;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (IsEffective(list[i], key))
                {
                    return list[i];
                }
            }

            return -1;
        }

        public bool IsEffective(int index, JsmEntryKey key)
        {
            if (index < 0 || index >= Document.Lines.Count || IsError(index)) return false;
            JsmLine line = Document.Lines[index];
            if (!string.Equals(line.CommandKey, key.CommandKey, StringComparison.Ordinal)) return false;

            List<string> slots = SlotsOf(key);
            if (slots.Count == 0) return true;
            bool removal = key.Chord.Kind != JsmChordKind.None &&
                string.Equals(JsmCommandApplier.JsmValueText(line), "NONE", StringComparison.Ordinal);
            foreach (string slot in slots)
            {
                if (Run.Origins.TryGet(slot, out JsmOrigin origin))
                {
                    if (origin.File == null && origin.Line == index + 1) return true;
                }
                else if (removal)
                {
                    return true;
                }
            }

            return false;
        }

        // The last line after the last RESET_MAPPINGS whose command is of this category; -1 when none
        // (the line then goes at the end of the document).
        public int Anchor(string category)
        {
            if (string.IsNullOrEmpty(category)) return -1;
            for (int i = Document.Lines.Count - 1; i > LastReset; i--)
            {
                JsmLine line = Document.Lines[i];
                if (line.Command != null && string.Equals(line.Command.Category, category, StringComparison.Ordinal) && !IsInsideInclude(i))
                {
                    return i;
                }
            }

            return -1;
        }

        // Includes cannot be resolved yet, so no line is inside one. A line must never be
        // inserted into the lines an include brings in.
        private static bool IsInsideInclude(int index) => false;

        private static List<string> SlotsOf(JsmEntryKey key)
        {
            List<string> slots = new List<string>();
            if (!JsmCommandTable.Default.TryGet(key.Command, out JsmCommand command)) return slots;
            JsmButton chord = key.Chord.Kind == JsmChordKind.None ? JsmButton.NONE : key.Chord.Button;
            switch (command.Info.Kind)
            {
                case JsmCommandKind.Setting:
                    JsmButton context = key.Chord.Kind == JsmChordKind.Chord ? chord : JsmButton.NONE;
                    slots.AddRange(JsmSettingKeys.KeysWrittenBy(command.Info.Name).Select(name => JsmLineMap.SettingSlot(name, context)));
                    break;
                case JsmCommandKind.Button:
                    if (JsmButtons.TryParse(key.Command, out JsmButton button))
                    {
                        slots.Add(JsmLineMap.ButtonSlot(button, key.Chord.Kind, chord));
                    }

                    break;
                case JsmCommandKind.Macro:
                    slots.Add(JsmLineMap.MacroSlot(command.Info.Name));
                    break;
            }

            return slots;
        }
    }

    // Model to text: writes into JSM text the changes between two models, touching
    // only the lines whose projection changed. Pure and deterministic; never throws.
    //
    //   1. Every projection of the registry is read on 'before' (what the text last described) and on
    //      'after' (the live model). A projection whose 'after' read is Exact or Default and says
    //      something else than its 'before' read is a change. UiOnly writes nothing: the text keeps
    //      describing what JSM can still say.
    //   2. A line key ("GYRO_SENS", "N,N") with a winning line gets the new value in place of the old
    //      one: only the value span changes; the indentation, the spacing around '=', the space before
    //      a comment, the comment and the line ending are kept byte for byte. The one exception is
    //      NONE: JoyShockMapper compares the text of a chord removal literally, so "NONE   # c" is not
    //      a removal; NONE is written with no space before the '#'.
    //   3. A key with no line gets "KEY = value" after the last line of its command table category
    //      (after the last RESET_MAPPINGS), or at the end of the document after one blank line. A key
    //      the 'after' read does not state but whose line still counts goes back to its default
    //      (NONE for a binding); such lines are never deleted, except chord, modeshift and simultaneous press lines
    //      (JsmProjectionEntry.RemovesLine): one without a comment is deleted, one with a comment
    //      gets NONE (JoyShockMapper's removal) and keeps the comment.
    //   4. The result is checked by running it: a written line with an error, or one that a later line
    //      overrides, moves to the end of the document; then the text is merged onto 'after' and every
    //      Exact or Default projection must come back as 'after' has it. A change that still fails is
    //      left out (JSM0700). After MaxSelfCheckPasses the original text is returned with JSM0700.
    //   5. A projection the text does not describe as 'before' does (it was edited in the text too) is
    //      not patched: the text wins and its lines get JSM0420.
    //
    // Never touched: comments, blank lines, the order of lines, lines of commands no projection owns
    // (Pending, Preserved, Ignored, unknown), lines whose projection did not change, lines with errors.
    public static class JsmLinePatcher
    {
        public const int MaxSelfCheckPasses = 5;

        public static JsmPatchSet Patch(JsmDocument document, UniversalProfile before, UniversalProfile after)
        {
            return Patch(document, before, after, JsmProjectionRegistry.Default, null);
        }

        internal static JsmPatchSet Patch(JsmDocument document, UniversalProfile before, UniversalProfile after,
            JsmProjectionRegistry registry, JsmPatchOptions options)
        {
            JsmDocument original = document == null || document.Table == null
                ? JsmDocument.Parse(document?.Text ?? string.Empty, JsmCommandTable.Default)
                : document;
            try
            {
                // X_ and PS_ bindings of a controller type the text cannot name are the text's while this document
                // has its own VIRTUAL_CONTROLLER line (JsmMergeCompiler.ExpressesGamepadOutputs).
                bool namesController = JsmMergeCompiler.NamesVirtualController(JsmTextFacts.Of(original).Run.State);
                using (JsmMergeCompiler.TextNamesVirtualController(namesController))
                {
                    return new Patching(original, before, after, registry ?? JsmProjectionRegistry.Default, options ?? JsmPatchOptions.Default).Run();
                }
            }
            catch (Exception exception)
            {
                return Failure(original, "internal error: " + exception.GetType().Name + ": " + exception.Message, Array.Empty<string>(), 0);
            }
        }

        private static JsmPatchSet Failure(JsmDocument original, string why, IReadOnlyList<string> changed, int passes)
        {
            JsmDiagnostic failure = JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.InternalError, new JsmSpan(0, 0),
                "The text could not be updated from the profile: " + why);
            return new JsmPatchSet(original, original, null, null, new[] { failure }, changed, null, true, passes);
        }

        // ---- one patch --------------------------------------------------------------------------------

        private enum Mode
        {
            InPlace,
            AtEnd,
            Dropped,
        }

        // One line the change wants: the key, its value, whether it only puts an old line back to its
        // default, and the winning line in the original text (-1 when none).
        private sealed class Target
        {
            public JsmEntryKey Key;
            public string Value;
            public bool Neutral;
            public int Index;
        }

        private sealed class Change
        {
            public JsmProjectionEntry Entry;
            public JsmProjectionRead Before;
            public JsmProjectionRead After;
            public Mode Mode;
            public List<Target> Targets;
        }

        // A candidate text and where everything in it went.
        private sealed class Built
        {
            public JsmDocument Document;
            public List<JsmPatch> Patches = new List<JsmPatch>();
            public List<(Change Change, Target Target, int Line)> Written = new List<(Change, Target, int)>();

            // Changes that deleted a line (no line of theirs is in Written).
            public List<Change> Deleted = new List<Change>();

            // Original line index -> line index in Document.
            public int[] NewIndex;
        }

        private sealed class Patching
        {
            private readonly JsmDocument original;
            private readonly UniversalProfile before;
            private readonly UniversalProfile after;
            private readonly JsmProjectionRegistry registry;
            private readonly JsmPatchOptions options;
            private readonly List<JsmSkippedPatch> skipped = new List<JsmSkippedPatch>();
            private readonly List<JsmDiagnostic> diagnostics = new List<JsmDiagnostic>();
            private readonly List<(JsmProjectionEntry Entry, JsmProjectionRead After)> conflicts = new List<(JsmProjectionEntry, JsmProjectionRead)>();
            private readonly Dictionary<string, JsmProjectionRead> afterReads = new Dictionary<string, JsmProjectionRead>(StringComparer.Ordinal);
            private readonly Dictionary<string, JToken> afterRegions = new Dictionary<string, JToken>(StringComparer.Ordinal);
            private JsmTextFacts facts;

            public Patching(JsmDocument original, UniversalProfile before, UniversalProfile after, JsmProjectionRegistry registry, JsmPatchOptions options)
            {
                this.original = original;
                this.before = before;
                this.after = after;
                this.registry = registry;
                this.options = options;
            }

            private bool Allowed(JsmProjectionEntry entry) => options.Only == null || options.Only.Contains(entry.Name);

            public JsmPatchSet Run()
            {
                if (before == null || after == null)
                {
                    return new JsmPatchSet(original, original, null, null, null, null, null, false, 0);
                }

                JsmProjectionContext beforeContext = new JsmProjectionContext(before);
                JsmProjectionContext afterContext = new JsmProjectionContext(after);
                List<Change> changes = new List<Change>();
                foreach (JsmProjectionEntry entry in registry.Entries)
                {
                    if (!Allowed(entry)) continue;
                    JsmProjectionRead r1 = JsmProjectionRegistry.SafeRead(entry, after, afterContext);
                    afterReads[entry.Name] = r1;
                    JsmProjectionRead r0 = JsmProjectionRegistry.SafeRead(entry, before, beforeContext);
                    if (r1.Kind == JsmReadKind.UiOnly || r1.SameText(r0)) continue;
                    changes.Add(new Change { Entry = entry, After = r1, Mode = Mode.InPlace, Before = r0 });
                }

                List<string> changed = changes.Select(change => change.Entry.Name).ToList();
                if (changes.Count == 0)
                {
                    return new JsmPatchSet(original, original, null, null, null, changed, null, false, 0);
                }

                facts = JsmTextFacts.Of(original);
                SkipErrorLines(changes);

                // What the text already gets wrong about 'after': the changes, and anything the patch is not to blame for.
                HashSet<string> failingBefore = (options.SelfCheck ? Failing(facts.Run.State, out _) : null) ??
                    new HashSet<string>(StringComparer.Ordinal);
                changes.RemoveAll(IsUpToDate);
                if (options.CheckBaseline)
                {
                    SkipConflicts(changes);
                }

                foreach (Change change in changes)
                {
                    change.Targets = Targets(change);
                }

                string lastProblem = null;
                for (int pass = 1; pass <= MaxSelfCheckPasses; pass++)
                {
                    (Built built, JsmTextFacts builtFacts) = BuildWithNeutrals(changes);
                    if (!changes.Any(change => change.Mode != Mode.Dropped))
                    {
                        return Result(built, builtFacts, changes, changed, pass);
                    }

                    List<(Change Change, string Why)> problems = Verify(built, builtFacts, changes, failingBefore);
                    if (problems.Count == 0)
                    {
                        return Result(built, builtFacts, changes, changed, pass);
                    }

                    lastProblem = problems[0].Why;
                    foreach (IGrouping<Change, (Change Change, string Why)> problem in problems.GroupBy(item => item.Change))
                    {
                        Escalate(problem.Key, problem.First().Why);
                    }
                }

                return Failure(original, "the text still does not describe the profile after " + MaxSelfCheckPasses + " checks: " + lastProblem,
                    changed, MaxSelfCheckPasses);
            }

            // ---- what to write ------------------------------------------------------------------------

            // A key the change writes whose last line has an error is not patched (8.5: never touch
            // an errored line); the user sees the error and fixes it.
            private void SkipErrorLines(List<Change> changes)
            {
                foreach (Change change in changes.ToList())
                {
                    foreach (JsmSettingLine line in change.After.Lines)
                    {
                        JsmEntryKey key = KeyOf(change.Entry, line.Command);
                        int candidate = facts.LastCandidate(key);
                        if (candidate >= 0 && facts.IsError(candidate))
                        {
                            skipped.Add(new JsmSkippedPatch(change.Entry.Name, key.CommandKey, JsmPatchSkipReason.ErrorLine,
                                "the line for " + key.CommandKey + " has an error", candidate + 1));
                            changes.Remove(change);
                            break;
                        }
                    }
                }
            }

            // The text must describe 'before' for a projection before its lines are rewritten: merged onto
            // 'before', the projection's part of the model stays as it is. Otherwise the text says something
            // else (it was edited there too), and the text wins.
            private void SkipConflicts(List<Change> changes)
            {
                JsmMergeResult merged = SafeMerge(before, facts.Run.State);
                if (merged == null || !merged.Succeeded) return;
                foreach (Change change in changes.ToList())
                {
                    if (change.Entry.Region == null || change.Before.Kind == JsmReadKind.UiOnly) continue;
                    JToken now = JsmProjectionRegistry.SafeRegion(change.Entry, merged.Model);
                    JToken was = JsmProjectionRegistry.SafeRegion(change.Entry, before);
                    if (JsmModelEquivalence.AreEquivalent(now, was)) continue;

                    skipped.Add(new JsmSkippedPatch(change.Entry.Name, string.Empty, JsmPatchSkipReason.Conflict,
                        "the text sets this to something else as well; the text wins", 0));
                    conflicts.Add((change.Entry, change.After));
                    changes.Remove(change);
                }
            }

            // The text already says what 'after' has: every line the read states is the winning line for its
            // key with that value, and every other key of the projection has no winning line or one at its
            // default. Patching twice, or with a text the user already brought up to date, changes nothing.
            private bool IsUpToDate(Change change)
            {
                HashSet<string> stated = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsmSettingLine line in change.After.Lines)
                {
                    JsmEntryKey key = KeyOf(change.Entry, line.Command);
                    stated.Add(key.CommandKey);
                    int index = facts.Winning(key);
                    if (index < 0 || !SameValue(key, original.Lines[index], line.Value)) return false;
                }

                foreach (JsmEntryKey key in change.Entry.Keys.Where(key => !stated.Contains(key.CommandKey)))
                {
                    int index = facts.Winning(key);
                    string neutral = JsmProjectionEntry.NeutralText(key);
                    if (index >= 0 && (neutral == null || !SameValue(key, original.Lines[index], neutral))) return false;
                }

                return true;
            }

            private List<Target> Targets(Change change)
            {
                List<Target> targets = new List<Target>();
                HashSet<string> stated = new HashSet<string>(change.After.Lines.Select(line => line.Command), StringComparer.Ordinal);
                foreach (JsmEntryKey key in change.Entry.Keys)
                {
                    if (stated.Contains(key.CommandKey)) continue;
                    int index = facts.Winning(key);
                    string neutral = JsmProjectionEntry.NeutralText(key);
                    if (index >= 0 && neutral != null)
                    {
                        targets.Add(new Target { Key = key, Value = neutral, Neutral = true, Index = index });
                    }
                }

                foreach (JsmSettingLine line in change.After.Lines)
                {
                    JsmEntryKey key = KeyOf(change.Entry, line.Command);
                    targets.Add(new Target { Key = key, Value = line.Value, Neutral = false, Index = facts.Winning(key) });
                }

                return targets;
            }

            private static JsmEntryKey KeyOf(JsmProjectionEntry entry, string commandKey)
            {
                foreach (JsmEntryKey key in entry.Keys)
                {
                    if (string.Equals(key.CommandKey, commandKey, StringComparison.Ordinal)) return key;
                }

                return new JsmEntryKey(commandKey);
            }

            private void Escalate(Change change, string why)
            {
                if (change.Mode == Mode.InPlace)
                {
                    change.Mode = Mode.AtEnd;
                    return;
                }

                change.Mode = Mode.Dropped;
                skipped.Add(new JsmSkippedPatch(change.Entry.Name, string.Empty, JsmPatchSkipReason.SelfCheck, why, 0));
                diagnostics.Add(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.InternalError, new JsmSpan(0, 0),
                    "The change to " + change.Entry.Feature + " could not be written into the text: " + why));
            }

            // ---- the text -----------------------------------------------------------------------------

            // First without any "back to the default" line; then with the ones whose old line still
            // counts in that text (a new line for the same value often takes it over, as GYRO_ON does
            // for an old GYRO_OFF line).
            private (Built, JsmTextFacts) BuildWithNeutrals(List<Change> changes)
            {
                Built plain = Build(changes, null);
                JsmTextFacts plainFacts = JsmTextFacts.Of(plain.Document);
                HashSet<Target> needed = new HashSet<Target>();
                foreach (Change change in changes.Where(change => change.Mode != Mode.Dropped))
                {
                    foreach (Target target in change.Targets.Where(target => target.Neutral))
                    {
                        if (plainFacts.IsEffective(plain.NewIndex[target.Index], target.Key))
                        {
                            needed.Add(target);
                        }
                    }
                }

                if (needed.Count == 0)
                {
                    return (plain, plainFacts);
                }

                Built built = Build(changes, needed);
                return (built, JsmTextFacts.Of(built.Document));
            }

            private Built Build(List<Change> changes, HashSet<Target> neutrals)
            {
                IReadOnlyList<JsmLine> lines = original.Lines;
                Dictionary<int, (Change Change, Target Target, string Raw)> replaces = new Dictionary<int, (Change, Target, string)>();
                Dictionary<int, Change> deletes = new Dictionary<int, Change>();
                SortedDictionary<int, List<(Change, Target)>> anchored = new SortedDictionary<int, List<(Change, Target)>>();
                List<(string Category, List<(Change, Target)> Lines)> atEnd = new List<(string, List<(Change, Target)>)>();
                List<(string Category, List<(Change, Target)> Lines)> forced = new List<(string, List<(Change, Target)>)>();

                foreach (Change change in changes.Where(change => change.Mode != Mode.Dropped))
                {
                    foreach (Target target in change.Targets)
                    {
                        if (target.Neutral && (neutrals == null || !neutrals.Contains(target))) continue;
                        if (change.Mode == Mode.AtEnd)
                        {
                            AddToGroup(forced, JsmProjectionEntry.CategoryOf(target.Key), change, target);
                            continue;
                        }

                        if (target.Index >= 0)
                        {
                            JsmLine line = lines[target.Index];
                            if (target.Neutral && change.Entry.RemovesLine(target.Key) && line.Comment.Length == 0)
                            {
                                deletes[target.Index] = change;
                                continue;
                            }

                            if (IsMacro(target.Key))
                            {
                                // No value to change: a line that still says it is kept, one that must go off says the opposite macro.
                                if (target.Neutral)
                                {
                                    // ONE_EURO_FILTER has no opposite macro, so a line that must go off (and has a comment to keep) is commented out.
                                    replaces[target.Index] = (change, target, target.Key.Command == "ONE_EURO_FILTER"
                                        ? "# " + line.Raw
                                        : line.Raw.Replace("COUNTER_OS_MOUSE_SPEED", "IGNORE_OS_MOUSE_SPEED"));
                                }

                                continue;
                            }

                            if (SameValue(target.Key, line, target.Value)) continue;
                            string raw = Rebuild(line, target.Value);
                            if (raw == null)
                            {
                                AddToGroup(forced, JsmProjectionEntry.CategoryOf(target.Key), change, target);
                                continue;
                            }

                            replaces[target.Index] = (change, target, raw);
                            continue;
                        }

                        if (target.Neutral) continue;
                        string category = JsmProjectionEntry.CategoryOf(target.Key);
                        int anchor = facts.Anchor(category);
                        if (anchor < 0)
                        {
                            AddToGroup(atEnd, category, change, target);
                        }
                        else
                        {
                            if (!anchored.TryGetValue(anchor, out List<(Change, Target)> list))
                            {
                                list = new List<(Change, Target)>();
                                anchored[anchor] = list;
                            }

                            list.Add((change, target));
                        }
                    }
                }

                List<(string, List<(Change, Target)>)> endGroups = atEnd.Concat(forced).ToList();
                string eol = original.DominantEol;
                StringBuilder text = new StringBuilder(original.Text.Length + 64);
                Built built = new Built { NewIndex = new int[lines.Count] };
                int count = 0;
                bool lastBlank = true;
                bool endingAdded = false;

                void Emit(string raw, string lineEol)
                {
                    text.Append(raw).Append(lineEol);
                    count++;
                }

                void EmitInsert(Change change, Target target)
                {
                    string raw = JsmFormat.Line(target.Key.CommandKey, target.Value);
                    Emit(raw, eol);
                    built.Patches.Add(new JsmPatch(change.Entry.Name, target.Key.CommandKey, JsmPatchKind.Insert, count, null, raw, target.Value));
                    built.Written.Add((change, target, count));
                    lastBlank = false;
                }

                for (int i = 0; i < lines.Count; i++)
                {
                    JsmLine line = lines[i];
                    bool followed = anchored.ContainsKey(i) || (i == lines.Count - 1 && endGroups.Count > 0);
                    string lineEol = line.Eol.Length == 0 && followed ? eol : line.Eol;
                    endingAdded |= line.Eol.Length == 0 && followed;
                    if (deletes.TryGetValue(i, out Change deleted))
                    {
                        built.Patches.Add(new JsmPatch(deleted.Entry.Name, line.CommandKey, JsmPatchKind.Delete, count + 1, line.Raw, string.Empty, null));
                        built.Deleted.Add(deleted);
                    }
                    else if (replaces.TryGetValue(i, out (Change Change, Target Target, string Raw) replace))
                    {
                        Emit(replace.Raw, lineEol);
                        built.Patches.Add(new JsmPatch(replace.Change.Entry.Name, replace.Target.Key.CommandKey, JsmPatchKind.Replace, count,
                            line.Raw, replace.Raw, replace.Target.Value));
                        built.Written.Add((replace.Change, replace.Target, count));
                        lastBlank = false;
                    }
                    else
                    {
                        Emit(line.Raw, lineEol);
                        lastBlank = line.Kind == JsmLineKind.Blank;
                    }

                    built.NewIndex[i] = count - 1;
                    if (anchored.TryGetValue(i, out List<(Change, Target)> inserts))
                    {
                        foreach ((Change change, Target target) in inserts)
                        {
                            EmitInsert(change, target);
                        }
                    }
                }

                foreach ((string category, List<(Change, Target)> group) in endGroups)
                {
                    if (count > 0 && !lastBlank)
                    {
                        Emit(string.Empty, eol);
                        built.Patches.Add(new JsmPatch(null, null, JsmPatchKind.BlankLine, count, null, string.Empty, null));
                        lastBlank = true;
                    }

                    foreach ((Change change, Target target) in group)
                    {
                        EmitInsert(change, target);
                    }
                }

                // A text that did not end with a line ending still does not (JsmDocument.InsertLine).
                if (endingAdded)
                {
                    text.Length -= eol.Length;
                }

                built.Document = original.WithText(text.ToString());
                return built;
            }

            private static void AddToGroup(List<(string Category, List<(Change, Target)> Lines)> groups, string category, Change change, Target target)
            {
                int found = groups.FindIndex(group => string.Equals(group.Category, category, StringComparison.Ordinal));
                if (found < 0)
                {
                    groups.Add((category, new List<(Change, Target)>()));
                    found = groups.Count - 1;
                }

                groups[found].Lines.Add((change, target));
            }

            // The value span replaced; everything around it kept. NONE gets no space before a '#'.
            internal static string Rebuild(JsmLine line, string value)
            {
                if (line.Value.Length == 0 || value == null || value.IndexOf('#') >= 0 || value.IndexOf('\n') >= 0 || value.IndexOf('\r') >= 0)
                {
                    return null;
                }

                string tail = string.Equals(value, "NONE", StringComparison.Ordinal) && line.Comment.Length > 0
                    ? line.Raw.Substring(line.Comment.Start)
                    : line.Raw.Substring(line.Value.End);
                return line.Raw.Substring(0, line.Value.Start) + value + tail;
            }

            private static bool IsMacro(JsmEntryKey key)
            {
                return JsmCommandTable.Default.TryGet(key.Command, out JsmCommand command) && command.Info.Kind == JsmCommandKind.Macro;
            }

            // True when the line already says the value: the same text, or a value its command reads as
            // the same. NONE followed by spaces before a '#' is not NONE to JoyShockMapper.
            private static bool SameValue(JsmEntryKey key, JsmLine line, string value)
            {
                if (line.Value.Length == 0) return false;
                if (string.Equals(value, "NONE", StringComparison.Ordinal))
                {
                    return string.Equals(JsmCommandApplier.JsmValueText(line), "NONE", StringComparison.Ordinal) ||
                        (line.Comment.Length == 0 && string.Equals(line.Raw.Substring(line.Value.Start, line.Value.Length), "NONE", StringComparison.Ordinal));
                }

                string old = line.Raw.Substring(line.Value.Start, line.Value.Length);
                if (string.Equals(old, value, StringComparison.Ordinal)) return true;
                if (!JsmCommandTable.Default.TryGet(key.Command, out JsmCommand command)) return false;
                JsmParseContext context = new JsmParseContext();
                return command.TryParse(old, context, out JsmValue was) && command.TryParse(value, new JsmParseContext(), out JsmValue now) &&
                    context.Diagnostics.Count == 0 && was != null && now != null && was.SameAs(now);
            }

            // ---- checking it ------------------------------------------------------------------------

            private List<(Change, string)> Verify(Built built, JsmTextFacts builtFacts, List<Change> changes, HashSet<string> failingBefore)
            {
                List<(Change, string)> problems = new List<(Change, string)>();
                foreach ((Change change, Target target, int line) in built.Written)
                {
                    if (builtFacts.IsError(line - 1))
                    {
                        problems.Add((change, "the line for " + target.Key.CommandKey + " would have an error"));
                    }
                    else if (!target.Neutral && builtFacts.Winning(target.Key) != line - 1)
                    {
                        problems.Add((change, "a later line overrides " + target.Key.CommandKey));
                    }
                }

                if (!options.SelfCheck || problems.Count > 0)
                {
                    return problems;
                }

                List<Change> active = changes.Where(change => change.Mode != Mode.Dropped).ToList();
                HashSet<string> failing = Failing(builtFacts.Run.State, out string why);
                if (failing == null)
                {
                    return active.Select(change => (change, "the text does not merge: " + why)).ToList();
                }

                foreach (string name in failing)
                {
                    Change owner = active.FirstOrDefault(change => change.Entry.Name == name);
                    if (owner != null)
                    {
                        problems.Add((owner, "merging its lines back does not give the profile's value"));
                    }
                    else if (!failingBefore.Contains(name))
                    {
                        problems.AddRange(active.Select(change => (change, "merging the text changes " + name)));
                    }
                }

                return problems;
            }

            // The projections whose part of 'after' a merge of this state onto 'after' changes, among the
            // ones the text should describe (Exact or Default after, not left to the text by a conflict).
            // Null when the merge fails.
            private HashSet<string> Failing(JsmScriptState state, out string why)
            {
                why = null;
                JsmMergeResult merged = SafeMerge(after, state);
                if (merged == null || !merged.Succeeded)
                {
                    why = merged == null ? "the merge failed" : string.Join("; ", merged.Diagnostics.Select(diagnostic => diagnostic.Message));
                    return null;
                }

                HashSet<string> failing = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsmProjectionEntry entry in registry.Entries)
                {
                    if (!afterReads.TryGetValue(entry.Name, out JsmProjectionRead read) || read.Kind == JsmReadKind.UiOnly || entry.Region == null) continue;
                    if (conflicts.Any(conflict => conflict.Entry.Name == entry.Name)) continue;
                    if (!afterRegions.TryGetValue(entry.Name, out JToken expected))
                    {
                        expected = JsmProjectionRegistry.SafeRegion(entry, after);
                        afterRegions[entry.Name] = expected;
                    }

                    if (!JsmModelEquivalence.AreEquivalent(JsmProjectionRegistry.SafeRegion(entry, merged.Model), expected))
                    {
                        failing.Add(entry.Name);
                    }
                }

                return failing;
            }

            private JsmMergeResult SafeMerge(UniversalProfile model, JsmScriptState state)
            {
                try
                {
                    return (options.Merge ?? JsmMergeCompiler.Merge)(model, state);
                }
                catch (Exception)
                {
                    return null;
                }
            }

            // ---- the result ---------------------------------------------------------------------------

            private JsmPatchSet Result(Built built, JsmTextFacts builtFacts, List<Change> changes, List<string> changed, int passes)
            {
                List<JsmDiagnostic> all = new List<JsmDiagnostic>();
                foreach ((JsmProjectionEntry entry, JsmProjectionRead read) in conflicts)
                {
                    all.AddRange(ConflictNotes(builtFacts, entry, read));
                }

                all.AddRange(diagnostics);
                List<string> patched = changes
                    .Where(change => change.Mode != Mode.Dropped && (built.Written.Any(written => ReferenceEquals(written.Change, change)) || built.Deleted.Contains(change)))
                    .Select(change => change.Entry.Name)
                    .ToList();
                List<JsmPatch> patches = changes.Any(change => change.Mode != Mode.Dropped) ? built.Patches : new List<JsmPatch>();
                JsmDocument document = patches.Count == 0 ? original : built.Document;
                return new JsmPatchSet(original, document, patches, skipped, all, changed, patched, false, passes);
            }
        }

        // JSM0420 on every line of a projection that both views changed: what the app now says, and
        // that Apply will use the text.
        internal static IEnumerable<JsmDiagnostic> ConflictNotes(JsmTextFacts textFacts, JsmProjectionEntry entry, JsmProjectionRead uiRead)
        {
            foreach (JsmEntryKey key in entry.Keys)
            {
                int index = textFacts.Winning(key);
                if (index < 0) index = textFacts.LastCandidate(key);
                if (index < 0) continue;

                JsmLine line = textFacts.Document.Lines[index];
                string ui = UiValueText(key, uiRead);
                JsmSpan span = line.Value.Length > 0 ? line.Value : line.Name;
                yield return JsmDiagnosticCodes.Create(JsmDiagnosticCodes.SyncConflict, span, null, null, ui).WithLine(index + 1);
            }
        }

        // The value the app has for a key, as the text would say it.
        internal static string UiValueText(JsmEntryKey key, JsmProjectionRead read)
        {
            JsmSettingLine stated = read?.Lines.FirstOrDefault(line => string.Equals(line.Command, key.CommandKey, StringComparison.Ordinal));
            return stated?.Value ?? JsmProjectionEntry.NeutralText(key) ?? "the default";
        }
    }
}

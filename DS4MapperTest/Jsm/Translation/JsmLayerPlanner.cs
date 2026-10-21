using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Translation
{
    // What happens to a chord layer the text owns (or owned).
    public enum JsmChordLayerFate
    {
        // A registered layer that the text still uses.
        Keep,

        // A new layer for a chord that has no registered layer yet.
        Create,

        // Its last line is gone and it holds nothing of the user's: removed. Only a layer with no
        // higher layer after it is removed, so no other layer changes its index (spike 8).
        Delete,

        // Its last line is gone and it holds nothing of the user's, but a higher layer follows it:
        // it is emptied and stays registered for the chord, so the layers above it keep their
        // indexes. It is used again when lines for the chord come back.
        KeepEmpty,

        // Its last line is gone but it holds content of the user's (UI only actions, or another
        // layer output names it): its JSM overrides are removed, the rest is kept, it is no longer
        // registered, and the hold func on its chord button stays as the user's.
        Unregister,
    }

    // Why a chord line is not planned.
    public enum JsmChordRefusal
    {
        // The chord button cannot hold a layer in the app.
        ChordButton,

        // The target has no slot a chord layer can hold yet.
        Target,

        // Nothing of the binding can be translated.
        Value,
    }

    // One chord binding planned into a chord layer: "C,T = value".
    public sealed class JsmPlannedChordBinding
    {
        public JsmButton Target { get; }
        public JsmButtonSlot Value { get; }

        // The ButtonAction a new slot gets (value plus hold funcs), for fixtures and creation.
        public JObject Payload { get; }

        // Chord layers held by this slot because the target is itself a chord button.
        public IReadOnlyList<int> HoldLayers { get; }

        // Parts of the binding that cannot be applied (the rest is).
        public IReadOnlyList<JsmTranslationProblem> Problems { get; }

        public int Line { get; }

        internal JsmPlannedChordBinding(JsmButton target, JsmButtonSlot value, JObject payload, IReadOnlyList<int> holdLayers,
            IReadOnlyList<JsmTranslationProblem> problems, int line)
        {
            Target = target;
            Value = value;
            Payload = payload;
            HoldLayers = holdLayers;
            Problems = problems;
            Line = line;
        }
    }

    // A chord layer after the merge (Keep or Create), with the chord lines it holds.
    public sealed class JsmPlannedChordLayer
    {
        public JsmButton Chord { get; }
        public int Index { get; }
        public string Name { get; }
        public JsmChordLayerFate Fate { get; }
        public IReadOnlyList<JsmPlannedChordBinding> Bindings { get; }

        internal JsmPlannedChordLayer(JsmButton chord, int index, string name, JsmChordLayerFate fate, IReadOnlyList<JsmPlannedChordBinding> bindings)
        {
            Chord = chord;
            Index = index;
            Name = name;
            Fate = fate;
            Bindings = bindings;
        }
    }

    // A registered layer whose chord has no line left (Delete, KeepEmpty or Unregister).
    public sealed class JsmRetiredChordLayer
    {
        public JsmButton Chord { get; }
        public int Index { get; }
        public string Name { get; }
        public JsmChordLayerFate Fate { get; }

        // For Unregister: what of the user's it holds.
        public string Reason { get; }

        internal JsmRetiredChordLayer(JsmButton chord, int index, string name, JsmChordLayerFate fate, string reason)
        {
            Chord = chord;
            Index = index;
            Name = name;
            Fate = fate;
            Reason = reason ?? string.Empty;
        }
    }

    // A compiler hold func: in layer 'Layer', on chord button 'Button''s slot, holding 'Holds'.
    public sealed class JsmPlannedHold
    {
        public int Layer { get; }
        public JsmButton Button { get; }
        public int Holds { get; }

        internal JsmPlannedHold(int layer, JsmButton button, int holds)
        {
            Layer = layer;
            Button = button;
            Holds = holds;
        }
    }

    // A chord line that is not planned, and why (the line stays unmerged).
    public sealed class JsmRefusedChord
    {
        public JsmButton Chord { get; }
        public JsmButton Target { get; }
        public JsmChordRefusal Kind { get; }

        // Why, for the merge report.
        public string Reason { get; }

        // Why, in words a player reads (the editor shows it): no internal terms.
        public string Message { get; }

        // The step whose projection will take it, 0 when none is planned.
        public int Step { get; }

        public int Line { get; }

        // For Kind Value: what could not be translated.
        public IReadOnlyList<JsmTranslationProblem> Problems { get; }

        internal JsmRefusedChord(JsmButton chord, JsmButton target, JsmChordRefusal kind, string reason, string message, int step, int line,
            IReadOnlyList<JsmTranslationProblem> problems = null)
        {
            Chord = chord;
            Target = target;
            Kind = kind;
            Reason = reason ?? string.Empty;
            Message = message ?? Reason;
            Step = step;
            Line = line;
            Problems = problems ?? Array.Empty<JsmTranslationProblem>();
        }

        public string Subject => JsmButtons.NameOf(Chord) + "," + JsmButtons.NameOf(Target);
    }

    // The chord layers a script needs on a given profile (JSM_PLAN.md 7.4, 8.6(c)(d)).
    public sealed class JsmLayerPlan
    {
        public static readonly JsmLayerPlan None = new JsmLayerPlan(Array.Empty<JsmPlannedChordLayer>(), Array.Empty<JsmRetiredChordLayer>(),
            Array.Empty<JsmPlannedHold>(), Array.Empty<JsmRefusedChord>(), Array.Empty<JsmChordLayerEntry>(), Array.Empty<int>());

        // The chord layers after the merge, in chord button order.
        public IReadOnlyList<JsmPlannedChordLayer> Layers { get; }

        // Registered layers whose chord is gone, in layer order.
        public IReadOnlyList<JsmRetiredChordLayer> Retired { get; }

        // Every compiler hold func the profile has after the merge.
        public IReadOnlyList<JsmPlannedHold> Holds { get; }

        public IReadOnlyList<JsmRefusedChord> Refused { get; }

        // ExtensionData["jsm"].chordLayers after the merge, in layer order.
        public IReadOnlyList<JsmChordLayerEntry> Registry { get; }

        // The layers whose hold funcs the merge owns: everything registered before or after the merge
        // except the layers that are unregistered (their funcs become the user's).
        public IReadOnlyList<int> ManagedLayers { get; }

        internal JsmLayerPlan(IReadOnlyList<JsmPlannedChordLayer> layers, IReadOnlyList<JsmRetiredChordLayer> retired, IReadOnlyList<JsmPlannedHold> holds,
            IReadOnlyList<JsmRefusedChord> refused, IReadOnlyList<JsmChordLayerEntry> registry, IReadOnlyList<int> managedLayers)
        {
            Layers = layers;
            Retired = retired;
            Holds = holds;
            Refused = refused;
            Registry = registry;
            ManagedLayers = managedLayers;
        }

        // The layers a slot's compiler funcs hold after the merge.
        public IReadOnlyList<int> HoldsOn(int layer, JsmButton button)
        {
            return Holds.Where(hold => hold.Layer == layer && hold.Button == button).Select(hold => hold.Holds).OrderBy(index => index).ToList();
        }

        // The whole plan as JSON, for fixtures and logs.
        public JObject ToJson()
        {
            return new JObject
            {
                ["layers"] = new JArray(Layers.Select(layer => new JObject
                {
                    ["chord"] = JsmButtons.NameOf(layer.Chord),
                    ["index"] = layer.Index,
                    ["name"] = layer.Name,
                    ["fate"] = layer.Fate.ToString(),
                    ["bindings"] = new JArray(layer.Bindings.Select(binding => new JObject
                    {
                        ["target"] = JsmButtons.NameOf(binding.Target),
                        ["line"] = binding.Line,
                        ["payload"] = binding.Payload.DeepClone(),
                    })),
                })),
                ["retired"] = new JArray(Retired.Select(layer => new JObject
                {
                    ["chord"] = JsmButtons.NameOf(layer.Chord),
                    ["index"] = layer.Index,
                    ["name"] = layer.Name,
                    ["fate"] = layer.Fate.ToString(),
                    ["reason"] = layer.Reason,
                })),
                ["holds"] = new JArray(Holds.Select(hold => new JObject
                {
                    ["layer"] = hold.Layer,
                    ["button"] = JsmButtons.NameOf(hold.Button),
                    ["holds"] = hold.Holds,
                })),
                ["refused"] = new JArray(Refused.Select(refused => new JObject
                {
                    ["chord"] = JsmButtons.NameOf(refused.Chord),
                    ["target"] = JsmButtons.NameOf(refused.Target),
                    ["kind"] = refused.Kind.ToString(),
                    ["reason"] = refused.Reason,
                    ["step"] = refused.Step,
                    ["line"] = refused.Line,
                })),
                ["registry"] = new JArray(Registry.Select(entry => entry.ToJson())),
                ["managed"] = new JArray(ManagedLayers),
            };
        }
    }

    // Plans the chord layers of a script (JSM_PLAN.md 7.4 as revised by the Step 11a spikes):
    //  - a chord button is every chord key of Buttons[*].Chords except a double press (N,N);
    //  - chord buttons are taken in JsmButton order; a registered layer is reused, a new chord gets
    //    the index max(layer index in set 0) + 1 (after the layers deleted by this plan) and the
    //    name "JSM chord <BUTTON>"; the index of an existing layer never changes;
    //  - each chord layer holds a ButtonAction for each of its chord bindings; the chord button
    //    gets a hold func for its layer in layer 0 and in every other chord layer that holds an
    //    action for it, so chords stack (latest pressed wins, spike 3);
    //  - chord buttons the app cannot use (no runtime input, a slot blocked by another action
    //    kind, a stick direction outside NO_MOUSE) and targets that are not plain buttons yet
    //    (D-pad and stick directions: Step 12, triggers: Step 13) are refused, never dropped;
    //  - a registered layer whose chord has no line left is deleted, emptied or unregistered
    //    (JsmChordLayerFate).
    // Pure and deterministic: the inputs are never changed. Layers and sets that are not
    // registered chord layers are never planned, read for content, renumbered or deleted; layer
    // 0 of set 0 is the only base.
    public static class JsmLayerPlanner
    {
        private const int BaseSet = 0;
        private const int BaseLayer = 0;

        private static readonly HashSet<string> layerOutputs = new HashSet<string>(StringComparer.Ordinal)
        {
            "HoldActionLayer", "ApplyActionLayer", "RemoveActionLayer", "SwitchActionLayer",
        };

        public static JsmLayerPlan Plan(JsmScriptState state, UniversalProfile model)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            state = state ?? new JsmScriptState();
            JsmChordLayerRegistry registry = JsmChordLayerRegistry.Read(model);
            UniversalProfileActionSet set = model.ActionSets.FirstOrDefault(item => item.Index == BaseSet);
            JsmTimingSettings timing = JsmBindingTranslator.TimingOf(state);
            bool pad = state.VirtualController != JsmVirtualController.NONE;
            IReadOnlyCollection<int> registered = registry.Layers;

            // 1. The chord lines of each chord button, and what of them can be planned.
            List<JsmRefusedChord> refused = new List<JsmRefusedChord>();
            SortedDictionary<JsmButton, List<(JsmButton Target, JsmTranslation Translation, int Line)>> wanted =
                new SortedDictionary<JsmButton, List<(JsmButton, JsmTranslation, int)>>();
            foreach (IGrouping<JsmButton, (JsmButton Chord, JsmButton Target, JsmBindingValue Value)> group in state.Buttons
                .SelectMany(pair => pair.Value.Chords.Where(chord => chord.Key != pair.Key).Select(chord => (Chord: chord.Key, Target: pair.Key, chord.Value)))
                .OrderBy(line => line.Chord).ThenBy(line => line.Target)
                .GroupBy(line => line.Chord))
            {
                JsmButton chord = group.Key;
                string chordProblem = ChordButtonProblem(chord, state, model, out int chordStep, out string chordMessage);
                foreach ((JsmButton _, JsmButton target, JsmBindingValue value) in group)
                {
                    int line = state.Origins.TryGetButton(target, JsmChordKind.Chord, chord, out JsmOrigin origin) ? origin.Line : 0;
                    if (chordProblem != null)
                    {
                        refused.Add(new JsmRefusedChord(chord, target, JsmChordRefusal.ChordButton, chordProblem, chordMessage, chordStep, line));
                        continue;
                    }

                    string targetProblem = TargetProblem(target, state, out int targetStep, out string targetMessage);
                    if (targetProblem != null)
                    {
                        refused.Add(new JsmRefusedChord(chord, target, JsmChordRefusal.Target, targetProblem, targetMessage, targetStep, line));
                        continue;
                    }

                    JsmTranslation translation = JsmBindingTranslator.Translate(value, null, null, timing, pad);
                    if (!translation.Mergeable)
                    {
                        string problems = string.Join("; ", translation.Problems.Select(problem => problem.Message));
                        refused.Add(new JsmRefusedChord(chord, target, JsmChordRefusal.Value, problems, problems, 0, line, translation.Problems));
                        continue;
                    }

                    if (!wanted.TryGetValue(chord, out List<(JsmButton, JsmTranslation, int)> list))
                    {
                        list = new List<(JsmButton, JsmTranslation, int)>();
                        wanted.Add(chord, list);
                    }

                    list.Add((target, translation, line));
                }
            }

            // 2. Registered layers whose chord is gone.
            List<(JsmChordLayerEntry Entry, string Residue)> gone = registry.Entries
                .Where(entry => !wanted.ContainsKey(entry.Chord))
                .Select(entry => (entry, Residue(model, entry.Layer, registered)))
                .ToList();
            SortedSet<int> indexes = new SortedSet<int>(set?.Layers.Select(layer => layer.Index) ?? Enumerable.Empty<int>()) { BaseLayer };
            HashSet<int> deleted = new HashSet<int>();
            HashSet<int> removable = new HashSet<int>(gone.Where(item => item.Residue == null).Select(item => item.Entry.Layer));
            foreach (int index in indexes.Reverse())
            {
                if (!removable.Contains(index)) break;
                deleted.Add(index);
            }

            List<JsmRetiredChordLayer> retired = gone
                .OrderBy(item => item.Entry.Layer)
                .Select(item => new JsmRetiredChordLayer(item.Entry.Chord, item.Entry.Layer, item.Entry.Name,
                    item.Residue != null ? JsmChordLayerFate.Unregister : deleted.Contains(item.Entry.Layer) ? JsmChordLayerFate.Delete : JsmChordLayerFate.KeepEmpty,
                    item.Residue))
                .ToList();

            // 3. A layer per planned chord button.
            int next = indexes.Where(index => !deleted.Contains(index)).Max() + 1;
            Dictionary<JsmButton, (int Index, string Name, JsmChordLayerFate Fate)> layerOf = new Dictionary<JsmButton, (int, string, JsmChordLayerFate)>();
            foreach (JsmButton chord in wanted.Keys)
            {
                layerOf[chord] = registry.TryGet(chord, out JsmChordLayerEntry entry)
                    ? (entry.Layer, entry.Name, JsmChordLayerFate.Keep)
                    : (next++, JsmChordLayerRegistry.LayerName(chord), JsmChordLayerFate.Create);
            }

            List<int> managed = registered.Where(index => !retired.Any(layer => layer.Index == index && layer.Fate == JsmChordLayerFate.Unregister))
                .Concat(layerOf.Values.Select(layer => layer.Index)).Distinct().OrderBy(index => index).ToList();

            // 4. Hold funcs: each chord button in layer 0 and in every other chord layer that keeps or
            // gets an action for it.
            List<JsmPlannedHold> holds = new List<JsmPlannedHold>();
            List<JsmPlannedChordLayer> layers = new List<JsmPlannedChordLayer>();
            foreach (KeyValuePair<JsmButton, List<(JsmButton Target, JsmTranslation Translation, int Line)>> pair in wanted)
            {
                (int index, string name, JsmChordLayerFate fate) = layerOf[pair.Key];
                holds.Add(new JsmPlannedHold(BaseLayer, pair.Key, index));

                List<JsmPlannedChordBinding> bindings = new List<JsmPlannedChordBinding>();
                foreach ((JsmButton target, JsmTranslation translation, int line) in pair.Value)
                {
                    List<int> held = new List<int>();
                    if (target != pair.Key && layerOf.TryGetValue(target, out (int Index, string, JsmChordLayerFate) targetLayer))
                    {
                        held.Add(targetLayer.Index);
                    }

                    JObject payload = JsmButtonSlot.Join(translation.Value, EmptyResidue, timing);
                    if (held.Count > 0)
                    {
                        payload["ActionMode"] = "ButtonAction";
                        JsmChordHolds.Reconcile(payload, managed, held);
                    }

                    bindings.Add(new JsmPlannedChordBinding(target, translation.Value, payload, held, translation.Problems, line));
                }

                layers.Add(new JsmPlannedChordLayer(pair.Key, index, name, fate, bindings));
            }

            foreach (JsmPlannedChordLayer layer in layers)
            {
                foreach (JsmButton chord in layerOf.Keys.Where(chord => chord != layer.Chord))
                {
                    bool planned = layer.Bindings.Any(binding => binding.Target == chord);
                    bool kept = layer.Fate == JsmChordLayerFate.Keep && KeepsUserSlot(model, layer.Index, chord, managed);
                    if (planned || kept)
                    {
                        holds.Add(new JsmPlannedHold(layer.Index, chord, layerOf[chord].Index));
                    }
                }
            }

            List<JsmChordLayerEntry> after = layers.Select(layer => new JsmChordLayerEntry(BaseSet, layer.Index, layer.Name, layer.Chord))
                .Concat(retired.Where(layer => layer.Fate == JsmChordLayerFate.KeepEmpty)
                    .Select(layer => new JsmChordLayerEntry(BaseSet, layer.Index, layer.Name, layer.Chord)))
                .OrderBy(entry => entry.Layer)
                .ToList();

            return new JsmLayerPlan(layers, retired,
                holds.OrderBy(hold => hold.Layer).ThenBy(hold => hold.Button).ThenBy(hold => hold.Holds).ToList(),
                refused, after, managed);
        }

        private static readonly JsmButtonResidue EmptyResidue =
            JsmButtonSlot.Split(new JObject { ["Id"] = 0, ["ActionMode"] = "ButtonNoAction" }).Residue;

        // Why a button cannot hold a chord layer in the app (for the report, and in plain words for
        // the editor), or null.
        internal static string ChordButtonProblem(JsmButton chord, JsmScriptState state, UniversalProfile model, out int step, out string message)
        {
            step = 0;
            message = null;
            string name = JsmButtons.NameOf(chord);
            if (!JsmButtonMap.TryGet(chord, out JsmButtonTarget target))
            {
                step = state.Table.TryGet(name, out JsmCommand command) && command.Info.Support == JsmSupport.Pending ? command.Info.PendingStep : 0;
                message = name + " cannot be used as a chord button in the app yet";
                return name + " cannot be used as a chord button yet: " + JsmButtonMap.Unmapped(chord);
            }

            UniversalInputId missing = target.Inputs.FirstOrDefault(input => !JsmButtonMap.HasRuntimeBinding(input));
            if (missing != default(UniversalInputId))
            {
                message = name + " cannot be used as a chord button: the app cannot read this button yet";
                return name + " cannot be used as a chord button: the app cannot read " + missing + " yet";
            }

            if (target.Kind == JsmSlotKind.StickDirection)
            {
                string modeKey = target.Inputs[0] == UniversalInputId.LeftStick ? "LEFT_STICK_MODE" : "RIGHT_STICK_MODE";
                string mode = state.Settings.Get(modeKey)?.Name ?? "NO_MOUSE";
                if (mode != "NO_MOUSE")
                {
                    step = 12;
                    message = name + " only works as a chord button while " + modeKey + " is NO_MOUSE";
                    return message + "; stick modes arrive in Step 12";
                }
            }

            string blocked = JsmMergeCompiler.Blocked(model, chord, out step);
            if (blocked == null)
            {
                return null;
            }

            message = name + " cannot be used as a chord button, because this control is set up differently on the app's other pages";
            return name + " cannot be used as a chord button while " + blocked;
        }

        // Why a chord layer cannot hold a binding for this button yet (for the report, and in plain
        // words for the editor), or null.
        internal static string TargetProblem(JsmButton target, JsmScriptState state, out int step, out string message)
        {
            step = 0;
            string name = JsmButtons.NameOf(target);
            message = "a chord on " + name + " is not supported in the app yet";
            if (!JsmButtonMap.TryGet(target, out JsmButtonTarget slot))
            {
                step = state.Table.TryGet(name, out JsmCommand command) && command.Info.Support == JsmSupport.Pending ? command.Info.PendingStep : 0;
                return "no model slot yet for " + name + ": " + JsmButtonMap.Unmapped(target);
            }

            switch (slot.Kind)
            {
                case JsmSlotKind.Button:
                    message = null;
                    return null;
                case JsmSlotKind.DPadDirection:
                case JsmSlotKind.StickDirection:
                    step = 12;
                    return "a chord on a D-pad or stick direction (" + name + ") arrives with Step 12";
                default:
                    step = 13;
                    return "a chord on a trigger (" + name + ") arrives with Step 13";
            }
        }

        // What of the user's a registered layer holds, or null when everything in it is the
        // compiler's: a button slot that is exactly a JSM binding (or a ButtonNoAction) and nothing
        // else. Anything else bound in it, an action no input is bound to, or a layer output
        // elsewhere in set 0 that names it (other than a compiler hold func) is the user's.
        internal static string Residue(UniversalProfile model, int layerIndex, IReadOnlyCollection<int> managed)
        {
            UniversalProfileActionLayer layer = Layer(model, layerIndex);
            if (layer == null)
            {
                return null;
            }

            List<UniversalProfileBinding> bindings = model.Bindings.Where(binding => binding.ActionSet == BaseSet && binding.ActionLayer == layerIndex).ToList();
            foreach (UniversalProfileBinding binding in bindings)
            {
                if (!IsButtonTargetInput(binding.Input))
                {
                    return binding.Input + " is bound in it";
                }

                JObject payload = PayloadOf(layer, binding.Action);
                if (payload == null || !IsPure(JsmChordHolds.Strip(payload, managed)))
                {
                    return binding.Input + " holds an action with UI only content";
                }
            }

            JObject unbound = layer.Actions.FirstOrDefault(action => !bindings.Any(binding => binding.Action == ActionId(action)));
            if (unbound != null)
            {
                return "it holds an action no input is bound to";
            }

            UniversalProfileActionSet set = model.ActionSets.First(item => item.Index == BaseSet);
            foreach (JObject output in set.Layers.SelectMany(item => item.Actions).SelectMany(action => action.DescendantsAndSelf().OfType<JObject>()))
            {
                if (output["Type"]?.Type == JTokenType.String && layerOutputs.Contains(output.Value<string>("Type")) &&
                    output["Layer"]?.Type == JTokenType.Integer && output.Value<int>("Layer") == layerIndex &&
                    JsmChordHolds.HeldLayerOfOutput(output) != layerIndex)
                {
                    return "another action's " + output.Value<string>("Type") + " output names it";
                }
            }

            return null;
        }

        // True when the chord layer has a slot for the chord button that the merge keeps (one that
        // is not exactly a JSM binding, so a missing line does not remove it).
        private static bool KeepsUserSlot(UniversalProfile model, int layerIndex, JsmButton button, IReadOnlyCollection<int> managed)
        {
            UniversalProfileActionLayer layer = Layer(model, layerIndex);
            if (layer == null || !JsmButtonMap.TryGet(button, out JsmButtonTarget target) || target.Kind != JsmSlotKind.Button)
            {
                return false;
            }

            foreach (UniversalInputId input in target.Inputs)
            {
                UniversalProfileBinding binding = model.Bindings.FirstOrDefault(item => item.ActionSet == BaseSet && item.ActionLayer == layerIndex && item.Input == input);
                JObject payload = binding == null ? null : PayloadOf(layer, binding.Action);
                if (payload != null && !IsPure(JsmChordHolds.Strip(payload, managed)))
                {
                    return true;
                }
            }

            return false;
        }

        // A ButtonAction or ButtonNoAction that is exactly what the merge writes for its JSM value:
        // nothing of the user's in it (no residue output, func option or key, not even an
        // option JSM lacks that the UI sets by default).
        internal static bool IsPure(JObject payload)
        {
            string mode = payload?["ActionMode"]?.Type == JTokenType.String ? payload.Value<string>("ActionMode") : null;
            if (mode != "ButtonAction" && mode != "ButtonNoAction")
            {
                return false;
            }

            try
            {
                JsmButtonSplit split = JsmButtonSlot.Split(payload);
                if (split.Read.Kind == JsmReadKind.UiOnly)
                {
                    return false;
                }

                return JToken.DeepEquals(NormalForm(JsmButtonSlot.Join(split.Value, EmptyResidue)), NormalForm(payload));
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException || exception is FormatException)
            {
                return false;
            }
        }

        // A payload without its Id and with the classic save's normal form taken out of its funcs.
        private static JObject NormalForm(JObject payload)
        {
            JObject copy = (JObject)payload.DeepClone();
            copy.Remove("Id");
            if (copy["Functions"] is JArray funcs)
            {
                for (int i = 0; i < funcs.Count; i++)
                {
                    if (funcs[i] is JObject func) funcs[i] = JsmChordHolds.WithoutSaveNoise(func);
                }
            }

            return copy;
        }

        internal static bool IsButtonTargetInput(UniversalInputId input)
        {
            return JsmButtonMap.Targets.Any(target => target.Kind == JsmSlotKind.Button && target.Inputs.Contains(input));
        }

        private static UniversalProfileActionLayer Layer(UniversalProfile model, int index)
        {
            return model.ActionSets.FirstOrDefault(set => set.Index == BaseSet)?.Layers.FirstOrDefault(layer => layer.Index == index);
        }

        private static JObject PayloadOf(UniversalProfileActionLayer layer, int actionId)
        {
            return layer.Actions.FirstOrDefault(action => ActionId(action) == actionId)?["payload"] as JObject;
        }

        private static int ActionId(JObject action)
        {
            JToken id = action["id"] ?? action["Id"];
            return id?.Type == JTokenType.Integer ? id.Value<int>() : -1;
        }
    }
}

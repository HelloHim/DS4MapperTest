using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Translation
{
    public sealed class JsmMergeResult
    {
        // The merged profile, or null when the merge failed validation (a compiler bug,
        // reported as JSM0700).
        public UniversalProfile Model { get; }
        public JsmMergeReport Report { get; }
        public IReadOnlyList<JsmDiagnostic> Diagnostics { get; }

        public bool Succeeded => Model != null;

        internal JsmMergeResult(UniversalProfile model, JsmMergeReport report, IReadOnlyList<JsmDiagnostic> diagnostics)
        {
            Model = model;
            Report = report;
            Diagnostics = diagnostics;
        }
    }

    // How the model reads one JSM button (Exact with its JSM text, Default, or UiOnly with why).
    public sealed class JsmButtonRead
    {
        public JsmButton Button { get; }
        public JsmReadKind Kind { get; }

        // The "N = ..." value and the "N,N = ..." value, each null when there is none.
        public string BaseText { get; }
        public string DoubleText { get; }
        public string Reason { get; }

        // For the generator: every UiOnly reason; the residue kept next to an Exact value; the value and
        // the timing it was read against (Exact only); and, for a slot whose input holds an action of
        // another kind, the step whose projection will read it (0 when none is planned).
        public IReadOnlyList<JsmUiOnlyReason> Reasons { get; }
        public IReadOnlyList<JsmUiOnlyReason> ResidueNotes { get; }
        internal JsmButtonSlot Value { get; }
        internal JsmTimingSettings Timing { get; }
        public int BlockedStep { get; }

        internal JsmButtonRead(JsmButton button, JsmReadKind kind, string baseText, string doubleText, string reason,
            IReadOnlyList<JsmUiOnlyReason> reasons = null, IReadOnlyList<JsmUiOnlyReason> residueNotes = null,
            JsmButtonSlot value = null, JsmTimingSettings timing = null, int blockedStep = 0)
        {
            Button = button;
            Kind = kind;
            BaseText = baseText;
            DoubleText = doubleText;
            Reason = reason ?? string.Empty;
            Reasons = reasons ?? (kind == JsmReadKind.UiOnly && Reason.Length > 0
                ? new[] { new JsmUiOnlyReason(string.Empty, Reason, true) }
                : Array.Empty<JsmUiOnlyReason>());
            ResidueNotes = residueNotes ?? Array.Empty<JsmUiOnlyReason>();
            Value = value;
            Timing = timing;
            BlockedStep = blockedStep;
        }

        public override string ToString() => JsmButtons.NameOf(Button) + " " + Kind + " " + (BaseText ?? Reason);
    }

    // Merges the button bindings of a JSM script into a UniversalProfile (JSM_PLAN.md 7.1, 8.4
    // step 5 and 8.6, buttons only, Step 5b). Base layer only: action set 0, layer 0. Pure: the
    // input model is cloned and never changed.
    //
    // For every button of JsmButtonMap, vText is the script's binding (unbound when no line)
    // and vModel is JsmButtonSlot.Split of the slot, read against the layer's timing consensus:
    //   Exact and equal to vText       the action is left untouched (not rewritten);
    //   Exact or Default and different  the text value is joined in, keeping the residue;
    //   Exact and no line               reset to JSM's default (8.6(c)): the JSM funcs go, the
    //                                   residue stays, ButtonNoAction when nothing is left;
    //   UiOnly and no line              left alone;
    //   UiOnly and a line               the JSM part is written, the residue kept and reported.
    // Everything else in the profile is residue and is never touched: other sets and layers,
    // gyro, stick and trigger settings, ProfileSettings, ExtensionData, inputs JSM has no name for.
    //
    // Model facts this relies on (checked in Step 5b, JsmButtonMergeTests):
    //  - an action is { "id", "type", "payload" }; a binding is (set, layer, input) -> id, one per
    //    input; ids are unique per layer. A new action gets the layer's highest id plus one.
    //  - the validator lets two inputs share an action, but the legacy loader then gives one
    //    MapAction to both inputs and overwrites its MappingId, so CAPTURE writes one identical
    //    action per input, and a button action shared with another input is copied before it is
    //    written.
    //  - the four D-pad inputs share one DPadAction (legacy binding "DPad").
    public static class JsmMergeCompiler
    {
        private const int BaseSet = 0;
        private const int BaseLayer = 0;

        // The Implemented commands this merge applies (each Implemented command has one consumer):
        // every button with a model slot (SL and SR stand for two side buttons each), the timing
        // settings the bindings are joined with, and RESET_MAPPINGS, whose cleared script state
        // resets every exact binding and setting that no later line states again (8.6(c)).
        internal static readonly string[] ImplementedCommands = JsmButtonMap.Targets.Select(target => target.Name)
            .Concat(new[] { "SL", "SR" })
            .Concat(JsmTimingSettings.Commands)
            .Concat(new[] { "RESET_MAPPINGS" })
            .ToArray();

        public static JsmMergeResult Merge(UniversalProfile baseModel, JsmScriptState state)
        {
            return Merge(baseModel, state, keepModelChords: false);
        }

        // keepModelChords: the chord layers, the registry and the hold funcs are left exactly as the
        // model has them and the script's chord lines are reported as not merged. The generator's
        // self check uses it: generated text has no chord lines yet (Step 11b), and merging it back
        // must not take the profile's chord layers away.
        internal static JsmMergeResult Merge(UniversalProfile baseModel, JsmScriptState state, bool keepModelChords)
        {
            if (baseModel == null) throw new ArgumentNullException(nameof(baseModel));
            state = state ?? new JsmScriptState();

            UniversalProfile model = baseModel.Clone();
            JsmMergeReport report = new JsmMergeReport();
            List<JsmDiagnostic> diagnostics = new List<JsmDiagnostic>();
            JsmLayerPlan plan = keepModelChords ? null : JsmLayerPlanner.Plan(state, model);
            IReadOnlyCollection<int> managed = plan?.ManagedLayers ?? JsmChordLayerRegistry.Read(model).Layers;
            Layer layer = Layer.Open(model, BaseLayer, create: true, null, managed);
            JsmTimingSettings consensus = Consensus(layer);
            JsmTimingSettings timing = JsmBindingTranslator.TimingOf(state);
            Merger merger = new Merger(layer, state, consensus, timing, report, diagnostics, plan);
            Dictionary<(int Layer, JsmButton Button), List<int>> holds = plan == null ? merger.ObservedHolds() : null;

            merger.ReportWhatIsNotMerged();
            foreach (JsmButtonTarget target in JsmButtonMap.Targets)
            {
                merger.MergeButton(target);
            }

            merger.ReportTimingResets();
            if (plan != null)
            {
                merger.MergeChordLayers();
                holds = plan.Holds.GroupBy(hold => (hold.Layer, hold.Button)).ToDictionary(group => group.Key, group => group.Select(hold => hold.Holds).ToList());
            }

            merger.ApplyHolds(holds);

            // The registry is written only when it changes, so stale or malformed stored entries are
            // left exactly as they are until then.
            if (plan != null && !plan.Registry.SequenceEqual(JsmChordLayerRegistry.Read(baseModel).Entries))
            {
                JsmProfileTextStore.WriteChordLayers(model, plan.Registry);
            }

            JsmGyroProjection.Merge(model, state, report, diagnostics);
            JsmProfileSettingsProjection.Merge(model, state, report, diagnostics);

            UniversalProfileValidationResult validation = UniversalProfileValidator.Validate(model);
            if (!validation.IsValid)
            {
                string issues = string.Join("; ", validation.Issues.Select(issue => issue.Location + ": " + issue.Message));
                diagnostics.Add(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.InternalError, new JsmSpan(0, 0),
                    "Internal error: the merged profile does not validate: " + issues));
                return new JsmMergeResult(null, report, Sorted(diagnostics));
            }

            return new JsmMergeResult(model, report, Sorted(diagnostics));
        }

        // The timing consensus of the profile's base layer (JSM_PLAN.md 8.6(a)).
        public static JsmTimingSettings Consensus(UniversalProfile model)
        {
            Layer layer = Layer.Open(model, create: false);
            return layer == null ? JsmTimingSettings.JsmDefaults : Consensus(layer);
        }

        // How the model reads a button against 'timing' (normally Consensus(model)). Stick
        // directions are read as JSM's default NO_MOUSE stick mode sees them.
        public static JsmButtonRead Read(UniversalProfile model, JsmButton button, JsmTimingSettings timing = null)
        {
            if (!JsmButtonMap.TryGet(button, out JsmButtonTarget target))
            {
                return new JsmButtonRead(button, JsmReadKind.UiOnly, null, null, JsmButtonMap.Unmapped(button));
            }

            Layer layer = Layer.Open(model, create: false);
            if (layer == null)
            {
                return new JsmButtonRead(button, JsmReadKind.Default, null, null, null);
            }

            return Read(layer, target, timing ?? Consensus(layer));
        }

        // The read of a button's slots in a layer; the compiler hold funcs of the layer's managed
        // layers are not part of the value (a registered chord button reads as its own binding).
        private static JsmButtonRead Read(Layer layer, JsmButtonTarget target, JsmTimingSettings timing)
        {
            JsmButton button = target.Button;
            UniversalProfile model = layer.Model;
            List<JsmButtonSplit> splits = new List<JsmButtonSplit>();
            foreach (Slot slot in Slot.All(layer, target))
            {
                if (slot.Blocked != null)
                {
                    return new JsmButtonRead(button, JsmReadKind.UiOnly, null, null, slot.Blocked, blockedStep: slot.BlockedStep);
                }

                splits.Add(JsmButtonSlot.Split(slot.Current ?? slot.Empty, timing));
            }

            JsmButtonSplit first = splits[0];
            if (splits.Any(split => split.Read.Kind != first.Read.Kind || !split.Value.SameAsText(first.Value)))
            {
                return new JsmButtonRead(button, JsmReadKind.UiOnly, null, null, "its inputs hold different bindings");
            }

            // Button gamepad outputs and VIRTUAL_CONTROLLER are one exactness decision:
            // when the profile output pad is disabled or a pad type JSM cannot name, the
            // output fragments are UI-only and omitted, so writing the script back leaves
            // them alone instead of resetting them through VIRTUAL_CONTROLLER = NONE.
            if (splits.Any(split => UsesGamepadOutput(split.Value)) && !ExpressesGamepadOutputs(model, out string outputReason))
            {
                return new JsmButtonRead(button, JsmReadKind.UiOnly, null, null, outputReason);
            }

            if (first.Read.Kind != JsmReadKind.Exact)
            {
                return new JsmButtonRead(button, first.Read.Kind, null, null, first.Read.Reason, first.Read.Reasons);
            }

            string baseText = first.Value.TryFormatBase(out string formatted) ? formatted : null;
            string doubleText = first.Value.TryFormatDoublePress(out string formattedDouble) ? formattedDouble : null;
            return new JsmButtonRead(button, JsmReadKind.Exact, baseText, doubleText, null,
                residueNotes: splits.SelectMany(split => split.ResidueNotes).Distinct(new ReasonComparer()).ToList(),
                value: first.Value, timing: timing);
        }

        private sealed class ReasonComparer : IEqualityComparer<JsmUiOnlyReason>
        {
            public bool Equals(JsmUiOnlyReason a, JsmUiOnlyReason b) => a.ToString() == b.ToString() && a.AffectsFeel == b.AffectsFeel;
            public int GetHashCode(JsmUiOnlyReason reason) => reason.ToString().GetHashCode();
        }

        // The JSON of a button's slots in the base layer, as stored, for the generator's self check: a
        // button whose slots changed after its text was merged back is the one to blame.
        internal static JToken SlotSnapshot(UniversalProfile model, JsmButton button)
        {
            if (!JsmButtonMap.TryGet(button, out JsmButtonTarget target))
            {
                return JValue.CreateNull();
            }

            Layer layer = Layer.Open(model, create: false);
            if (layer == null)
            {
                return JValue.CreateNull();
            }

            JArray slots = new JArray();
            foreach (Slot slot in Slot.All(layer, target))
            {
                slots.Add(slot.Blocked != null ? (JToken)("blocked: " + slot.Blocked) : slot.Raw?.DeepClone() ?? JValue.CreateNull());
            }

            return slots;
        }

        // Why a button's base layer slot cannot take a binding (its input holds an action of another
        // kind), with the step whose projection will read it; null when nothing blocks it.
        internal static string Blocked(UniversalProfile model, JsmButton button, out int step)
        {
            step = 0;
            Layer layer = JsmButtonMap.TryGet(button, out JsmButtonTarget target) ? Layer.Open(model, create: false) : null;
            Slot blocked = layer == null ? null : Slot.All(layer, target).FirstOrDefault(slot => slot.Blocked != null);
            if (blocked == null)
            {
                return null;
            }

            step = blocked.BlockedStep;
            return blocked.Blocked;
        }

        private static bool UsesGamepadOutput(JsmButtonSlot value)
        {
            string prefix = JsmOutputKind.Gamepad + ":";
            return value.Items.SelectMany(item => item.Outputs)
                .Any(output => output.Key.StartsWith(prefix, StringComparison.Ordinal));
        }

        internal static bool ExpressesGamepadOutputs(UniversalProfile model, out string reason)
        {
            JObject output = model.ProfileSettings?["OutputGamepadSettings"] as JObject;
            if (output == null || !(output.Value<bool?>("Enabled") ?? true))
            {
                reason = "virtual controller output is disabled, so gamepad outputs are UI-only";
                return false;
            }

            string type = output.Value<string>("OutputGamepad") ?? "Xbox360";
            if (type == "Xbox360" || type == "DualShock4")
            {
                reason = null;
                return true;
            }

            reason = "virtual controller output is " + type + ", which JSM cannot express";
            return false;
        }

        private static JsmTimingSettings Consensus(Layer layer)
        {
            return JsmTimingConsensus.Compute(layer.Actions
                .Select(action => action["payload"] as JObject)
                .Where(payload => payload != null)
                .SelectMany(payload => payload.DescendantsAndSelf().OfType<JObject>())
                .Where(obj => obj["Functions"] is JArray || obj["ActionMode"]?.ToString() == "ButtonNoAction")
                .ToList()).Settings;
        }

        private static IReadOnlyList<JsmDiagnostic> Sorted(List<JsmDiagnostic> diagnostics)
        {
            return diagnostics
                .OrderBy(diagnostic => diagnostic.File ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(diagnostic => diagnostic.Line)
                .ThenBy(diagnostic => diagnostic.Code, StringComparer.Ordinal)
                .ThenBy(diagnostic => diagnostic.Message, StringComparer.Ordinal)
                .ToList();
        }

        // ---- the merge of one script ------------------------------------------------------

        private sealed class Merger
        {
            private readonly Layer layer;
            private readonly JsmScriptState state;
            private readonly JsmTimingSettings consensus;
            private readonly JsmTimingSettings timing;
            private readonly JsmMergeReport report;
            private readonly List<JsmDiagnostic> diagnostics;

            // The chord layers to build, or null to leave the model's chord layers as they are.
            private readonly JsmLayerPlan plan;

            // The model values of the exact slots that have a line, for the timing resets.
            private readonly List<JsmButtonSlot> exactWithLine = new List<JsmButtonSlot>();

            public Merger(Layer layer, JsmScriptState state, JsmTimingSettings consensus, JsmTimingSettings timing,
                JsmMergeReport report, List<JsmDiagnostic> diagnostics, JsmLayerPlan plan)
            {
                this.layer = layer;
                this.state = state;
                this.consensus = consensus;
                this.timing = timing;
                this.report = report;
                this.diagnostics = diagnostics;
                this.plan = plan;
            }

            // Chords, setting modeshifts, diagonals and buttons without a slot.
            public void ReportWhatIsNotMerged()
            {
                foreach (KeyValuePair<JsmButton, JsmButtonBindings> pair in state.Buttons.OrderBy(pair => pair.Key))
                {
                    JsmButton button = pair.Key;
                    string name = JsmButtons.NameOf(button);
                    string unmapped = JsmButtonMap.Unmapped(button);
                    if (unmapped != null)
                    {
                        if (pair.Value.Base != null)
                        {
                            report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, name, null, "no model slot yet: " + unmapped,
                                StepOf(name), LineOf(button, JsmChordKind.None, JsmButton.NONE)));
                        }
                    }

                    // Button chords are the plan's (ReportChords); without a plan the model's chord
                    // layers are kept and the lines are only reported.
                    foreach (JsmButton chord in pair.Value.Chords.Keys.Where(chord => chord != button && plan == null))
                    {
                        string subject = JsmButtons.NameOf(chord) + "," + name;
                        report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, subject, null, "the profile's chord layers are kept as they are", 0,
                            LineOf(button, JsmChordKind.Chord, chord)));
                    }

                    // A diagonal is stored under both buttons: report it once.
                    foreach (JsmButton partner in pair.Value.Diagonals.Keys.Where(partner => button < partner))
                    {
                        string subject = name + "*" + JsmButtons.NameOf(partner);
                        report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, subject, null, "a diagonal press needs a new func (Step 15)", 15,
                            LineOf(button, JsmChordKind.Diagonal, partner)));
                        Diagnose(button, JsmChordKind.Diagonal, partner, JsmDiagnosticCodes.Create(JsmDiagnosticCodes.Pending, default(JsmSpan), null, null, subject, 15));
                    }

                    if (unmapped != null)
                    {
                        foreach (JsmButton partner in pair.Value.Simultaneous.Keys)
                        {
                            report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, name + "+" + JsmButtons.NameOf(partner), null,
                                "no model slot yet for " + name + ": " + unmapped, StepOf(name), LineOf(button, JsmChordKind.Simultaneous, partner)));
                        }
                    }
                }

                foreach (string key in state.Settings.Keys.OrderBy(key => key, StringComparer.Ordinal))
                {
                    foreach (JsmButton chord in state.Settings.ChordsOf(key).Where(chord => chord != JsmButton.NONE).OrderBy(chord => chord))
                    {
                        string subject = JsmButtons.NameOf(chord) + "," + key;
                        int line = state.Origins.TryGetSetting(key, chord, out JsmOrigin origin) ? origin.Line : 0;
                        report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, subject, null, "setting modeshifts (a chord on a setting) arrive in Step 11b", 11, line));
                        if (line > 0)
                        {
                            diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.Pending, origin.Span, null, null, subject, 11)
                                .WithLine(origin.Line).WithFile(origin.File));
                        }
                    }
                }
            }

            public void MergeButton(JsmButtonTarget target)
            {
                JsmButton button = target.Button;
                JsmButtonBindings bindings = state.ButtonOrNull(button);
                JsmBindingValue baseBinding = bindings?.Base;
                JsmBindingValue doublePress = bindings != null && bindings.Chords.TryGetValue(button, out JsmBindingValue dbl) ? dbl : null;
                bool hasLine = baseBinding != null || doublePress != null || (bindings?.Simultaneous.Count ?? 0) > 0;

                if (target.Kind == JsmSlotKind.StickDirection)
                {
                    string modeKey = target.Inputs[0] == UniversalInputId.LeftStick ? "LEFT_STICK_MODE" : "RIGHT_STICK_MODE";
                    string mode = state.Settings.Get(modeKey)?.Name ?? "NO_MOUSE";
                    if (mode != "NO_MOUSE")
                    {
                        // JoyShockMapper ignores stick directions in this mode (the interpreter
                        // reports JSM0402); the model's stick is left exactly as it is.
                        if (hasLine)
                        {
                            report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, target.Name, target.Inputs[0].ToString(),
                                "inert while " + modeKey + " is " + mode + "; stick modes arrive in Step 12", 12, LineOf(button, JsmChordKind.None, JsmButton.NONE)));
                        }

                        return;
                    }
                }

                List<JsmSimultaneousSource> simultaneous = new List<JsmSimultaneousSource>();
                foreach (KeyValuePair<JsmButton, JsmBindingValue> pair in bindings?.Simultaneous ?? new SortedDictionary<JsmButton, JsmBindingValue>())
                {
                    JoypadActionCodesOrNull partnerCode = PartnerCode(pair.Key);
                    if (target.ActivationCode == null || partnerCode.Code == null)
                    {
                        string why = target.ActivationCode == null
                            ? "the app cannot watch " + target.Name + " for a simultaneous press"
                            : partnerCode.Reason;
                        string subject = target.Name + "+" + JsmButtons.NameOf(pair.Key);
                        report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, subject, null, why, 0, LineOf(button, JsmChordKind.Simultaneous, pair.Key)));
                        Diagnose(button, JsmChordKind.Simultaneous, pair.Key,
                            JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Inert, default(JsmSpan), subject + " has no effect in the app: " + why + "."));
                        continue;
                    }

                    simultaneous.Add(new JsmSimultaneousSource(pair.Key, pair.Value, (uint)partnerCode.Code.Value));
                }

                JsmTranslation translation = JsmBindingTranslator.Translate(baseBinding, doublePress, simultaneous, timing,
                    state.VirtualController != JsmVirtualController.NONE);
                foreach (JsmTranslationProblem problem in translation.Problems)
                {
                    // A simultaneous press binding is stored under both buttons: report it once.
                    if (problem.Kind == JsmChordKind.Simultaneous && problem.Partner < button && JsmButtonMap.TryGet(problem.Partner, out _))
                    {
                        continue;
                    }

                    string subject = problem.Kind == JsmChordKind.Chord ? target.Name + "," + target.Name
                        : problem.Kind == JsmChordKind.Simultaneous ? target.Name + "+" + JsmButtons.NameOf(problem.Partner)
                        : target.Name;
                    JsmButton key = problem.Kind == JsmChordKind.Chord ? button : problem.Partner;
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, subject, null, problem.Message, 0, LineOf(button, problem.Kind, key)));
                    Diagnose(button, problem.Kind, key, JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Preserved, default(JsmSpan),
                        subject + ": " + problem.Message + "; this part is not applied."));
                }

                if (hasLine && !translation.Mergeable)
                {
                    return;
                }

                // With no line, only an Exact model value is reset to JSM default.
                // Default and UiOnly projections, including unsupported virtual-controller
                // output types, are residue and must be left alone.
                if (!hasLine && Read(layer, target, consensus).Kind != JsmReadKind.Exact)
                {
                    return;
                }

                bool wrote = false;
                foreach (Slot slot in Slot.All(layer, target))
                {
                    wrote |= MergeSlot(target, slot, translation.Value, hasLine);
                }

                if (wrote && hasLine)
                {
                    NoteDifferences(target, translation.Value);
                }
            }

            private bool MergeSlot(JsmButtonTarget target, Slot slot, JsmButtonSlot text, bool hasLine)
            {
                string input = slot.Input.ToString();
                int line = LineOf(target.Button, JsmChordKind.None, JsmButton.NONE);
                if (slot.Blocked != null)
                {
                    if (hasLine)
                    {
                        report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, target.Name, input,
                            "the line is valid but " + slot.Blocked, slot.BlockedStep, line));
                        Diagnose(target.Button, JsmChordKind.None, JsmButton.NONE, JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Inert,
                            default(JsmSpan), target.Name + " has no effect while " + slot.Blocked + "."));
                    }

                    return false;
                }

                JsmButtonSplit split = JsmButtonSlot.Split(slot.Current ?? slot.Empty, consensus);
                JsmButtonSlot value;
                JsmMergeEntryKind kind;
                switch (split.Read.Kind)
                {
                    case JsmReadKind.Exact:
                        if (hasLine)
                        {
                            exactWithLine.Add(split.Value);
                        }

                        if (!hasLine)
                        {
                            value = JsmButtonSlot.Empty;
                            kind = JsmMergeEntryKind.Reset;
                        }
                        else if (split.Value.SameAsText(text))
                        {
                            return false;
                        }
                        else
                        {
                            value = text;
                            kind = JsmMergeEntryKind.Changed;
                        }

                        break;
                    case JsmReadKind.Default:
                        if (!hasLine || text.IsEmpty)
                        {
                            return false;
                        }

                        value = text;
                        kind = JsmMergeEntryKind.Changed;
                        break;
                    default:
                        if (!hasLine)
                        {
                            return false;
                        }

                        value = text;
                        kind = JsmMergeEntryKind.Changed;
                        break;
                }

                JObject joined = JsmButtonSlot.Join(value, split.Residue, timing);
                if (slot.Current != null && JToken.DeepEquals(joined, slot.Current))
                {
                    return false;
                }

                string created = slot.Write(joined);
                if (created != null)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Created, target.Name, input, created, 0, line));
                }

                string detail = kind == JsmMergeEntryKind.Reset
                    ? "its line is gone: back to JoyShockMapper's default (unbound)"
                    : "now " + Describe(value);
                report.Add(new JsmMergeEntry(kind, target.Name, input, detail, 0, kind == JsmMergeEntryKind.Reset ? 0 : line));
                if (split.Read.Kind == JsmReadKind.UiOnly)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.KeptUiOnly, target.Name, input,
                        "UI only content kept next to the line: " + split.Read.Reason, 0, line));
                }
                else if (split.ResidueNotes.Count > 0)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.KeptUiOnly, target.Name, input,
                        "UI only content kept next to the line: " + string.Join("; ", split.ResidueNotes.Select(note => note.ToString())), 0, line));
                }

                return true;
            }

            // A timing setting whose line is gone (JSM_PLAN.md 8.6(c)): the bindings that have lines
            // took JSM's default time instead of the model's consensus. Reported when the generator
            // would have written the line: the consensus differs from JSM's default and an exact
            // binding with a line used it.
            public void ReportTimingResets()
            {
                List<JsmSlotItem> items = exactWithLine.SelectMany(value => value.Items).ToList();
                foreach (string command in JsmTimingSettings.Commands)
                {
                    int jsmDefault = JsmTimingSettings.JsmDefaults.ValueOf(command);
                    if (state.Settings.TryGetExplicit(command, JsmButton.NONE, out _) || consensus.ValueOf(command) == jsmDefault ||
                        timing.ValueOf(command) != jsmDefault || !items.Any(item => JsmTimingSettings.Uses(command, item)))
                    {
                        continue;
                    }

                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Reset, command, null,
                        "its line is gone: the bindings that have lines use JoyShockMapper's default (" + command + " = " +
                        jsmDefault.ToString(CultureInfo.InvariantCulture) + "); bindings without lines keep their own times"));
                }
            }

            // ---- chord layers (JSM_PLAN.md 7.4, 8.6(c)(d), Step 11a) ---------------------------------

            // The compiler hold funcs the profile has now, per (layer, chord button), in the base and
            // the registered chord layers: what keepModelChords leaves in place.
            public Dictionary<(int Layer, JsmButton Button), List<int>> ObservedHolds()
            {
                Dictionary<(int, JsmButton), List<int>> found = new Dictionary<(int, JsmButton), List<int>>();
                foreach (int index in new[] { BaseLayer }.Concat(layer.Managed).Distinct())
                {
                    Layer scanned = index == BaseLayer ? layer : Layer.Open(layer.Model, index, false, null, layer.Managed);
                    if (scanned == null) continue;
                    foreach (JsmButtonTarget target in JsmButtonMap.Targets)
                    {
                        List<int> held = Slot.All(scanned, target).Where(slot => slot.Raw != null)
                            .SelectMany(slot => JsmChordHolds.HeldLayers(slot.Raw))
                            .Where(heldLayer => layer.Managed.Contains(heldLayer))
                            .Distinct().OrderBy(heldLayer => heldLayer).ToList();
                        if (held.Count > 0) found[(index, target.Button)] = held;
                    }
                }

                return found;
            }

            // Builds the planned chord layers and retires the others.
            public void MergeChordLayers()
            {
                ReportChords();
                foreach (JsmRetiredChordLayer retired in plan.Retired)
                {
                    Retire(retired);
                }

                foreach (JsmPlannedChordLayer planned in plan.Layers)
                {
                    bool existed = Layer.Open(layer.Model, planned.Index, false, null, layer.Managed) != null;
                    Layer chordLayer = Layer.Open(layer.Model, planned.Index, true, planned.Name, layer.Managed);
                    bool changed = false;
                    foreach (JsmButtonTarget target in JsmButtonMap.Targets.Where(target => target.Kind == JsmSlotKind.Button))
                    {
                        JsmPlannedChordBinding binding = planned.Bindings.FirstOrDefault(item => item.Target == target.Button);
                        foreach (Slot slot in Slot.All(chordLayer, target))
                        {
                            changed |= MergeChordSlot(planned, target, slot, binding);
                        }
                    }

                    report.Add(new JsmChordLayerChange(JsmButtons.NameOf(planned.Chord), planned.Index, planned.Name,
                        !existed ? JsmChordLayerOutcome.Created : changed ? JsmChordLayerOutcome.Changed : JsmChordLayerOutcome.Unchanged));
                }
            }

            // One slot of a chord layer. With a line: the value is written (the residue kept, as in the
            // base layer). Without one: only a slot that is exactly what the text wrote is removed, so
            // the base binding applies under the chord again; a slot edited in the app is left alone
            // (writing chord lines from the app arrives in Step 11b).
            private bool MergeChordSlot(JsmPlannedChordLayer planned, JsmButtonTarget target, Slot slot, JsmPlannedChordBinding binding)
            {
                string subject = JsmButtons.NameOf(planned.Chord) + "," + target.Name;
                string input = slot.Input.ToString();
                if (slot.Blocked != null)
                {
                    if (binding != null)
                    {
                        report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, subject, input,
                            "the line is valid but in layer " + planned.Index + " " + slot.Blocked, 0, binding.Line));
                        Diagnose(target.Button, JsmChordKind.Chord, planned.Chord, JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Inert,
                            default(JsmSpan), subject + " has no effect while in layer " + planned.Index + " " + slot.Blocked + "."));
                    }

                    return false;
                }

                if (binding == null)
                {
                    if (slot.Current == null || !JsmLayerPlanner.IsPure(slot.Current))
                    {
                        return false;
                    }

                    slot.Remove();
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Reset, subject, input,
                        "its line is gone: the chord binding is removed from layer " + planned.Index));
                    return true;
                }

                JsmButtonSplit split = JsmButtonSlot.Split(slot.Current ?? slot.Empty, consensus);
                if (slot.Current != null && split.Read.Kind == JsmReadKind.Exact && split.Value.SameAsText(binding.Value))
                {
                    return false;
                }

                JObject joined = JsmButtonSlot.Join(binding.Value, split.Residue, timing);
                if (slot.Current != null && JToken.DeepEquals(joined, slot.Current))
                {
                    return false;
                }

                string created = slot.Write(joined);
                if (created != null)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Created, subject, input, created + " in layer " + planned.Index, 0, binding.Line));
                }

                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, subject, input, "now " + Describe(binding.Value) + " while " +
                    JsmButtons.NameOf(planned.Chord) + " is held (layer " + planned.Index + ")", 0, binding.Line));
                if (split.Read.Kind == JsmReadKind.UiOnly)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.KeptUiOnly, subject, input,
                        "UI only content kept next to the line: " + split.Read.Reason, 0, binding.Line));
                }

                return true;
            }

            private void Retire(JsmRetiredChordLayer retired)
            {
                string chord = JsmButtons.NameOf(retired.Chord);
                Layer chordLayer = Layer.Open(layer.Model, retired.Index, false, null, layer.Managed);
                if (chordLayer == null)
                {
                    return;
                }

                List<UniversalInputId> removable = layer.Model.Bindings
                    .Where(binding => binding.ActionSet == BaseSet && binding.ActionLayer == retired.Index)
                    .Where(binding => retired.Fate != JsmChordLayerFate.Unregister || JsmLayerPlanner.IsButtonTargetInput(binding.Input) &&
                        JsmLayerPlanner.IsPure(JsmChordHolds.Strip(Layer.Payload(chordLayer.Action(binding.Action) ?? new JObject()), layer.Managed)))
                    .Select(binding => binding.Input)
                    .ToList();
                foreach (UniversalInputId input in removable)
                {
                    JsmButtonTarget target = JsmButtonMap.Targets.FirstOrDefault(item => item.Kind == JsmSlotKind.Button && item.Inputs.Contains(input));
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Reset, chord + "," + (target?.Name ?? input.ToString()), input.ToString(),
                        "its line is gone: the chord binding is removed from layer " + retired.Index));
                    chordLayer.Unbind(input);
                }

                switch (retired.Fate)
                {
                    case JsmChordLayerFate.Delete:
                        layer.Model.ActionSets.First(set => set.Index == BaseSet).Layers.Remove(chordLayer.Value);
                        layer.Model.Bindings.RemoveAll(binding => binding.ActionSet == BaseSet && binding.ActionLayer == retired.Index);
                        report.Add(new JsmChordLayerChange(chord, retired.Index, retired.Name, JsmChordLayerOutcome.Removed));
                        break;
                    case JsmChordLayerFate.KeepEmpty:
                        bool hadContent = removable.Count > 0 || chordLayer.Actions.Count > 0;
                        chordLayer.Actions.Clear();
                        report.Add(new JsmChordLayerChange(chord, retired.Index, retired.Name,
                            hadContent ? JsmChordLayerOutcome.Emptied : JsmChordLayerOutcome.Unchanged));
                        break;
                    default:
                        report.Add(new JsmChordLayerChange(chord, retired.Index, retired.Name, JsmChordLayerOutcome.KeptAsUiLayer, retired.Reason));
                        break;
                }
            }

            // Makes the compiler hold funcs of the managed layers exactly 'holds' in the base layer and in
            // the chord layers the text owns. A chord button with no slot gets one holding only the func;
            // a slot left with nothing is a ButtonNoAction in the base and is removed in a chord layer.
            public void ApplyHolds(Dictionary<(int Layer, JsmButton Button), List<int>> holds)
            {
                IEnumerable<int> layers = new[] { BaseLayer }.Concat(plan != null ? plan.Layers.Select(item => item.Index) : layer.Managed);
                foreach (int index in layers.Distinct())
                {
                    Layer owner = index == BaseLayer ? layer : Layer.Open(layer.Model, index, false, null, layer.Managed);
                    if (owner == null) continue;
                    foreach (JsmButtonTarget target in JsmButtonMap.Targets.Where(target => index == BaseLayer || target.Kind == JsmSlotKind.Button))
                    {
                        List<int> wanted = holds.TryGetValue((index, target.Button), out List<int> list) ? list : new List<int>();
                        foreach (Slot slot in Slot.All(owner, target))
                        {
                            ReconcileHolds(owner, target, slot, wanted);
                        }
                    }
                }
            }

            private void ReconcileHolds(Layer owner, JsmButtonTarget target, Slot slot, List<int> wanted)
            {
                JObject source = slot.Blocked != null ? null : slot.Raw ?? (wanted.Count > 0 ? slot.Empty : null);
                if (source == null)
                {
                    return;
                }

                JObject work = (JObject)source.DeepClone();
                bool button = work.Value<string>("ActionMode") == "ButtonAction" || work.Value<string>("ActionMode") == "ButtonNoAction";
                if (wanted.Count > 0 && button)
                {
                    work["ActionMode"] = "ButtonAction";
                }

                if (!JsmChordHolds.Reconcile(work, layer.Managed, wanted) && JToken.DeepEquals(work, source))
                {
                    return;
                }

                if (button && work["Functions"] is JArray funcs && funcs.Count == 0)
                {
                    work = JsmButtonSlot.Join(JsmButtonSlot.Empty, JsmButtonSlot.Split(work).Residue);
                    if (owner.Index != BaseLayer && slot.Remove != null &&
                        work.Properties().All(property => property.Name == "Id" || property.Name == "ActionMode"))
                    {
                        slot.Remove();
                        return;
                    }
                }

                string created = slot.Write(work);
                string where = owner.Index == BaseLayer ? string.Empty : " in layer " + owner.Index;
                if (created != null)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Created, target.Name, slot.Input.ToString(), created + where));
                }

                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, target.Name, slot.Input.ToString(), (wanted.Count == 0
                    ? "no longer holds a chord layer"
                    : "holds chord layer " + string.Join(" and ", wanted) + " while pressed") + where));
            }

            // Diagnostics and report entries for the chord lines: those the plan refused, and the
            // known differences from JoyShockMapper of those it merged.
            private void ReportChords()
            {
                foreach (JsmRefusedChord refused in plan.Refused)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, refused.Subject, null, refused.Reason, refused.Step, refused.Line));
                    if (refused.Kind == JsmChordRefusal.Value)
                    {
                        foreach (JsmTranslationProblem problem in refused.Problems)
                        {
                            Diagnose(refused.Target, JsmChordKind.Chord, refused.Chord, JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Preserved,
                                default(JsmSpan), refused.Subject + ": " + problem.Message + "; this part is not applied."));
                        }
                    }
                    else if (refused.Kind == JsmChordRefusal.Target && refused.Step > 0)
                    {
                        Diagnose(refused.Target, JsmChordKind.Chord, refused.Chord,
                            JsmDiagnosticCodes.Create(JsmDiagnosticCodes.Pending, default(JsmSpan), null, null, refused.Subject, refused.Step));
                    }
                    else
                    {
                        Diagnose(refused.Target, JsmChordKind.Chord, refused.Chord, JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Inert,
                            default(JsmSpan), refused.Subject + " has no effect in the app: " + refused.Message + "."));
                    }
                }

                foreach (JsmPlannedChordLayer planned in plan.Layers)
                {
                    string chord = JsmButtons.NameOf(planned.Chord);
                    foreach (JsmPlannedChordBinding binding in planned.Bindings)
                    {
                        string subject = chord + "," + JsmButtons.NameOf(binding.Target);
                        string target = JsmButtons.NameOf(binding.Target);
                        foreach (JsmTranslationProblem problem in binding.Problems)
                        {
                            report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, subject, null, problem.Message, 0, binding.Line));
                            Diagnose(binding.Target, JsmChordKind.Chord, planned.Chord, JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Preserved,
                                default(JsmSpan), subject + ": " + problem.Message + "; this part is not applied."));
                        }

                        Diagnose(binding.Target, JsmChordKind.Chord, planned.Chord, JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.HeldButtonRebinds,
                            default(JsmSpan), "If " + target + " is held when " + chord + " is pressed or let go, the app switches " + target +
                            " to its other binding straight away. JoyShockMapper keeps the binding " + target + " had when it was pressed until it is released."));

                        List<string> notes = new List<string>();
                        if (binding.Value.Items.Any(item => item.Role.Kind == JsmFuncKind.Hold && item.Turbo))
                        {
                            notes.Add("app turbo starts with the key down and flips every TURBO_PERIOD (twice the period); JoyShockMapper lifts the key for 40 ms every TURBO_PERIOD");
                        }

                        if (JsmButtonMap.TryGet(binding.Target, out JsmButtonTarget slot))
                        {
                            notes.AddRange(slot.Inputs.Where(input => !JsmButtonMap.HasRuntimeBinding(input))
                                .Select(input => "the app cannot drive " + input + " yet, so the binding is kept but does nothing"));
                        }

                        if ((planned.Chord == JsmButton.ZLF || planned.Chord == JsmButton.ZRF) && binding == planned.Bindings[0])
                        {
                            string modeKey = planned.Chord == JsmButton.ZLF ? "ZL_MODE" : "ZR_MODE";
                            if ((state.Settings.Get(modeKey)?.Name ?? "NO_FULL") == "NO_FULL")
                            {
                                notes.Add("with " + modeKey + " = NO_FULL JoyShockMapper never presses " + chord + ", so this chord never applies there; the app applies it on a full pull (trigger modes arrive in Step 13)");
                            }
                        }

                        if (plan.Layers.Count > 1 && binding == planned.Bindings[0])
                        {
                            notes.Add("when two chord buttons are pressed or let go in the same controller report, the app applies only one of the changes, so a chord can stay on until its button is pressed again");
                        }

                        foreach (string why in notes)
                        {
                            report.Add(new JsmMergeEntry(JsmMergeEntryKind.Note, subject, null, why, 0, binding.Line));
                            Diagnose(binding.Target, JsmChordKind.Chord, planned.Chord,
                                JsmDiagnosticCodes.Create(JsmDiagnosticCodes.MergedWithDifference, default(JsmSpan), null, null, subject, why));
                        }
                    }
                }
            }

            // The known differences from JoyShockMapper of what was just merged (Step 5a spikes).
            private void NoteDifferences(JsmButtonTarget target, JsmButtonSlot value)
            {
                List<(JsmChordKind Kind, JsmButton Key, string Subject, string Why)> notes = new List<(JsmChordKind, JsmButton, string, string)>();
                foreach (JsmSlotItem item in value.Items)
                {
                    if (item.Role.Kind == JsmFuncKind.Simultaneous)
                    {
                        JsmButton partner = state.ButtonOrNull(target.Button).Simultaneous.Keys
                            .First(key => PartnerCode(key).Code is JoypadActionCodes code && (uint)code == item.Role.Trigger);
                        notes.Add((JsmChordKind.Simultaneous, partner, target.Name + "+" + JsmButtons.NameOf(partner),
                            "the app fires the combination whenever the partner is held during this button's window; JoyShockMapper only when both presses fall inside SIM_PRESS_WINDOW"));
                    }

                    if (item.Role.Kind == JsmFuncKind.Hold && item.Turbo)
                    {
                        notes.Add((JsmChordKind.None, JsmButton.NONE, target.Name,
                            "app turbo starts with the key down and flips every TURBO_PERIOD (twice the period); JoyShockMapper lifts the key for 40 ms every TURBO_PERIOD"));
                    }

                    if (item.Role.Kind == JsmFuncKind.Double && value.BaseItems.Any())
                    {
                        notes.Add((JsmChordKind.Chord, target.Button, target.Name + "," + target.Name,
                            "next to a regular binding the app also fires the regular binding on the second press, or delays the first"));
                    }
                }

                if (target.Kind == JsmSlotKind.TriggerFullPull)
                {
                    string modeKey = target.Button == JsmButton.ZLF ? "ZL_MODE" : "ZR_MODE";
                    string mode = state.Settings.Get(modeKey)?.Name ?? "NO_FULL";
                    if (mode == "NO_FULL")
                    {
                        notes.Add((JsmChordKind.None, JsmButton.NONE, target.Name,
                            "with " + modeKey + " = NO_FULL JoyShockMapper never fires " + target.Name + "; the app fires the full pull on its own (trigger modes arrive in Step 13)"));
                    }
                }

                foreach (UniversalInputId input in target.Inputs.Where(input => !JsmButtonMap.HasRuntimeBinding(input)))
                {
                    notes.Add((JsmChordKind.None, JsmButton.NONE, target.Name,
                        "the app cannot drive " + input + " yet, so the binding is kept but does nothing"));
                }

                foreach ((JsmChordKind kind, JsmButton key, string subject, string why) in notes)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Note, subject, null, why, 0, LineOf(target.Button, kind, key)));
                    Diagnose(target.Button, kind, key, JsmDiagnosticCodes.Create(JsmDiagnosticCodes.MergedWithDifference, default(JsmSpan), null, null, subject, why));
                }
            }

            private static string Describe(JsmButtonSlot value)
            {
                List<string> parts = new List<string>();
                if (value.TryFormatBase(out string baseText)) parts.Add(baseText);
                if (value.TryFormatDoublePress(out string doubleText)) parts.Add("double press " + doubleText);
                parts.AddRange(value.Items.Where(item => item.Role.Kind == JsmFuncKind.Simultaneous)
                    .Select(item => "simultaneous press " + string.Join(" ", item.Outputs.Select(output => output.ToString()))));
                return parts.Count == 0 ? "unbound" : string.Join(", ", parts);
            }

            private JoypadActionCodesOrNull PartnerCode(JsmButton partner)
            {
                if (!JsmButtonMap.TryGet(partner, out JsmButtonTarget partnerTarget))
                {
                    return new JoypadActionCodesOrNull(null, JsmButtons.NameOf(partner) + " has no model slot yet");
                }

                return partnerTarget.ActivationCode == null
                    ? new JoypadActionCodesOrNull(null, "the app cannot watch " + partnerTarget.Name + " for a simultaneous press (not an activation candidate)")
                    : new JoypadActionCodesOrNull(partnerTarget.ActivationCode, null);
            }

            private int LineOf(JsmButton button, JsmChordKind kind, JsmButton chord)
            {
                return state.Origins.TryGetButton(button, kind, chord, out JsmOrigin origin) ? origin.Line : 0;
            }

            private void Diagnose(JsmButton button, JsmChordKind kind, JsmButton chord, JsmDiagnostic diagnostic)
            {
                if (state.Origins.TryGetButton(button, kind, chord, out JsmOrigin origin))
                {
                    diagnostics.Add(new JsmDiagnostic(diagnostic.Code, diagnostic.Severity, origin.Line, origin.Span,
                        diagnostic.Message, diagnostic.Detail, diagnostic.Suggestions).WithFile(origin.File));
                }
                else
                {
                    diagnostics.Add(diagnostic);
                }
            }

            private int StepOf(string commandName)
            {
                return state.Table.TryGet(commandName, out JsmCommand command) && command.Info.Support == JsmSupport.Pending
                    ? command.Info.PendingStep
                    : 0;
            }
        }

        private readonly struct JoypadActionCodesOrNull
        {
            public JoypadActionCodes? Code { get; }
            public string Reason { get; }

            public JoypadActionCodesOrNull(JoypadActionCodes? code, string reason)
            {
                Code = code;
                Reason = reason;
            }
        }

        // ---- the base layer and its slots ---------------------------------------------------

        // A layer of set 0: the base layer, or a chord layer.
        private sealed class Layer
        {
            public UniversalProfile Model { get; }
            public UniversalProfileActionLayer Value { get; }
            public int Index => Value.Index;

            // The layers whose compiler hold funcs are not part of a slot's value: they are stripped
            // before a slot is read, and put back by the hold pass (JsmChordHolds).
            public IReadOnlyCollection<int> Managed { get; }

            public List<JObject> Actions => Value.Actions;

            private Layer(UniversalProfile model, UniversalProfileActionLayer layer, IReadOnlyCollection<int> managed)
            {
                Model = model;
                Value = layer;
                Managed = managed ?? Array.Empty<int>();
            }

            // The base layer; the registered chord layers' hold funcs are stripped from its slots.
            public static Layer Open(UniversalProfile model, bool create)
            {
                return Open(model, BaseLayer, create, null, JsmChordLayerRegistry.Read(model).Layers);
            }

            // Layer 'index' of set 0; 'create' adds it (named 'name') in index order when missing.
            public static Layer Open(UniversalProfile model, int index, bool create, string name, IReadOnlyCollection<int> managed)
            {
                UniversalProfileActionSet set = model.ActionSets.FirstOrDefault(item => item.Index == BaseSet);
                if (set == null)
                {
                    if (!create) return null;
                    set = new UniversalProfileActionSet { Index = BaseSet, Name = "Set 1" };
                    model.ActionSets.Insert(0, set);
                }

                UniversalProfileActionLayer layer = set.Layers.FirstOrDefault(item => item.Index == index);
                if (layer == null)
                {
                    if (!create) return null;
                    layer = new UniversalProfileActionLayer { Index = index, Name = name ?? "Default" };
                    int position = set.Layers.FindIndex(item => item.Index > index);
                    set.Layers.Insert(position < 0 ? set.Layers.Count : position, layer);
                }

                return new Layer(model, layer, managed);
            }

            public UniversalProfileBinding Binding(UniversalInputId input)
            {
                return Model.Bindings.FirstOrDefault(binding => binding.ActionSet == BaseSet && binding.ActionLayer == Index && binding.Input == input);
            }

            // Removes the input's binding, and its action when no other input of the layer uses it.
            public void Unbind(UniversalInputId input)
            {
                UniversalProfileBinding binding = Binding(input);
                if (binding == null)
                {
                    return;
                }

                Model.Bindings.Remove(binding);
                if (!Model.Bindings.Any(other => other.ActionSet == BaseSet && other.ActionLayer == Index && other.Action == binding.Action))
                {
                    Actions.RemoveAll(action => ActionId(action) == binding.Action);
                }
            }

            public JObject Action(int id)
            {
                return Actions.FirstOrDefault(action => ActionId(action) == id);
            }

            public static int ActionId(JObject action)
            {
                return (action["id"] ?? action["Id"])?.Value<int?>() ?? -1;
            }

            public static JObject Payload(JObject action)
            {
                return action["payload"] as JObject;
            }

            public static string ModeOf(JObject action)
            {
                return Payload(action)?["ActionMode"]?.ToString() ?? action["type"]?.ToString() ?? string.Empty;
            }

            public int NewId()
            {
                return Actions.Count == 0 ? 0 : Actions.Max(ActionId) + 1;
            }

            // Adds an action with this payload (its Id is set) and returns the action.
            public JObject AddAction(JObject payload)
            {
                int id = NewId();
                payload["Id"] = id;
                JObject action = new JObject
                {
                    ["id"] = id,
                    ["type"] = payload["ActionMode"]?.ToString(),
                    ["payload"] = payload,
                };
                Actions.Add(action);
                return action;
            }

            public void Bind(UniversalInputId input, int actionId)
            {
                UniversalProfileBinding existing = Binding(input);
                if (existing != null)
                {
                    existing.Action = actionId;
                    return;
                }

                Model.Bindings.Add(new UniversalProfileBinding
                {
                    ActionSet = BaseSet,
                    ActionLayer = Index,
                    Input = input,
                    ValueKind = UniversalInputCatalog.GetMetadata(input).ValueKind,
                    Action = actionId,
                    LegacyInput = UniversalLegacyBindingMap.TryGetBinding(input, out UniversalRuntimeBinding runtime) ? runtime.LegacyBindingId : string.Empty,
                });
            }

            // True when another input of the base layer is bound to the action.
            public bool Shared(int actionId, UniversalInputId input)
            {
                return Model.Bindings.Any(binding => binding.ActionSet == BaseSet && binding.ActionLayer == Index &&
                    binding.Action == actionId && binding.Input != input);
            }

            public static void SetPayload(JObject action, JObject payload)
            {
                payload["Id"] = ActionId(action);
                action["payload"] = payload;
                action["type"] = payload["ActionMode"]?.ToString();
            }
        }

        // One model slot of a JSM button: the JSON JsmButtonSlot.Split reads, and how to write a
        // joined slot back, creating the action, binding or direction entry when they are missing.
        private sealed class Slot
        {
            public UniversalInputId Input { get; private set; }

            // Why the line cannot land here (the input holds an action of another kind), or null.
            public string Blocked { get; private set; }
            public int BlockedStep { get; private set; }

            // The slot JSON without the compiler hold funcs of the layer's managed layers (a copy when
            // it had any), or null when the slot does not exist yet. This is what Split reads.
            public JObject Current { get; private set; }

            // The slot JSON as stored, hold funcs included, or null.
            public JObject Raw { get; private set; }

            // What Split reads when the slot does not exist.
            public JObject Empty { get; private set; }

            // Writes a joined slot; returns what had to be created, or null.
            public Func<JObject, string> Write { get; private set; }

            // Removes the slot (its binding, and its action when unshared). Button slots only.
            public Action Remove { get; private set; }

            public static IEnumerable<Slot> All(Layer layer, JsmButtonTarget target)
            {
                switch (target.Kind)
                {
                    case JsmSlotKind.Button:
                        return target.Inputs.Select(input => ButtonSlot(layer, input, target)).ToArray();
                    case JsmSlotKind.DPadDirection:
                        return new[] { DirectionSlot(layer, target, isDPad: true) };
                    case JsmSlotKind.StickDirection:
                        return new[] { DirectionSlot(layer, target, isDPad: false) };
                    case JsmSlotKind.TriggerSoftPull:
                        return new[] { TriggerSlot(layer, target, fullPull: false) };
                    default:
                        return new[] { TriggerSlot(layer, target, fullPull: true) };
                }
            }

            private static Slot Blocking(UniversalInputId input, string why, int step)
            {
                return new Slot { Input = input, Blocked = why, BlockedStep = step };
            }

            // A ButtonAction or ButtonNoAction bound to the input.
            private static Slot ButtonSlot(Layer layer, UniversalInputId input, JsmButtonTarget target)
            {
                UniversalProfileBinding binding = layer.Binding(input);
                JObject action = binding == null ? null : layer.Action(binding.Action);
                if (action != null)
                {
                    string mode = Layer.ModeOf(action);
                    if (mode != "ButtonAction" && mode != "ButtonNoAction")
                    {
                        return Blocking(input, input + " holds a " + mode, 0);
                    }
                }

                return new Slot
                {
                    Input = input,
                    Raw = action == null ? null : Layer.Payload(action),
                    Current = action == null ? null : JsmChordHolds.Strip(Layer.Payload(action), layer.Managed),
                    Empty = new JObject { ["Id"] = 0, ["ActionMode"] = "ButtonNoAction" },
                    Remove = () => layer.Unbind(input),
                    Write = joined =>
                    {
                        if (action == null)
                        {
                            JObject created = layer.AddAction(joined);
                            layer.Bind(input, Layer.ActionId(created));
                            return "a " + joined["ActionMode"] + " bound to " + input;
                        }

                        if (layer.Shared(Layer.ActionId(action), input))
                        {
                            JObject copy = layer.AddAction(joined);
                            layer.Bind(input, Layer.ActionId(copy));
                            return "a copy of the action " + input + " shared with another input";
                        }

                        Layer.SetPayload(action, joined);
                        return null;
                    },
                };
            }

            // One direction of the D-pad's DPadAction or a stick's StickPadAction.
            private static Slot DirectionSlot(Layer layer, JsmButtonTarget target, bool isDPad)
            {
                UniversalInputId[] inputs = isDPad
                    ? new[] { UniversalInputId.DPadUp, UniversalInputId.DPadDown, UniversalInputId.DPadLeft, UniversalInputId.DPadRight }
                    : new[] { target.Inputs[0] };
                UniversalInputId input = target.Inputs[0];
                string containerMode = isDPad ? "DPadAction" : "StickPadAction";
                string noActionMode = isDPad ? "DPadNoAction" : "StickNoAction";
                string what = isDPad ? "the D-pad" : (input == UniversalInputId.LeftStick ? "the left stick" : "the right stick");

                JObject action = inputs.Select(layer.Binding).Where(binding => binding != null)
                    .Select(binding => layer.Action(binding.Action)).FirstOrDefault(found => found != null);
                string mode = action == null ? null : Layer.ModeOf(action);
                if (mode != null && mode != containerMode && mode != noActionMode)
                {
                    return Blocking(input, what + " is a " + mode + " in the profile", 12);
                }

                JObject payload = mode == containerMode ? Layer.Payload(action) : null;
                if (payload != null && isDPad && payload["Settings"]?["PadMode"]?.ToString() == "FourWayDiagonal")
                {
                    return Blocking(input, what + " is in its four way diagonal mode", 12);
                }

                JObject current = payload?["Bindings"]?[target.Direction] as JObject;
                return new Slot
                {
                    Input = input,
                    Raw = current,
                    Current = JsmChordHolds.Strip(current, layer.Managed),
                    Empty = new JObject { ["Functions"] = new JArray() },
                    Write = joined =>
                    {
                        string created = null;
                        JObject container = payload;
                        if (container == null)
                        {
                            container = new JObject { ["ActionMode"] = containerMode, ["Bindings"] = new JObject() };
                            if (isDPad) container["Settings"] = new JObject { ["PadMode"] = "Standard" };
                            if (action != null)
                            {
                                Layer.SetPayload(action, container);
                                created = "a " + containerMode + " in place of the " + noActionMode + " (app defaults)";
                            }
                            else
                            {
                                JObject added = layer.AddAction(container);
                                foreach (UniversalInputId bound in inputs)
                                {
                                    if (layer.Binding(bound) == null) layer.Bind(bound, Layer.ActionId(added));
                                }

                                created = "a " + containerMode + " for " + what + " (app defaults)";
                            }
                        }

                        if (!(container["Bindings"] is JObject directions))
                        {
                            directions = new JObject();
                            container["Bindings"] = directions;
                        }

                        directions[target.Direction] = joined;
                        return created;
                    },
                };
            }

            // The soft pull or full pull of a trigger.
            private static Slot TriggerSlot(Layer layer, JsmButtonTarget target, bool fullPull)
            {
                UniversalInputId trigger = target.Inputs[0];
                UniversalProfileBinding binding = layer.Binding(trigger);
                JObject action = binding == null ? null : layer.Action(binding.Action);
                string mode = action == null ? null : Layer.ModeOf(action);
                string what = trigger == UniversalInputId.LeftTrigger ? "the left trigger" : "the right trigger";

                if (mode == "TriggerDualStageAction")
                {
                    JObject payload = Layer.Payload(action);
                    string key = fullPull ? "FullPull" : "SoftPull";
                    return new Slot
                    {
                        Input = trigger,
                        Raw = payload[key] as JObject,
                        Current = JsmChordHolds.Strip(payload[key] as JObject, layer.Managed),
                        Empty = new JObject { ["Functions"] = new JArray() },
                        Write = joined =>
                        {
                            payload[key] = joined;
                            return null;
                        },
                    };
                }

                if (fullPull)
                {
                    // Not a dual stage trigger: the full pull is its own button input.
                    return ButtonSlot(layer, target.Inputs[1], target);
                }

                if (mode == "ButtonAction" || mode == "ButtonNoAction")
                {
                    return ButtonSlot(layer, trigger, target);
                }

                if (mode == "TriggerButtonAction")
                {
                    return new Slot
                    {
                        Input = trigger,
                        Raw = Layer.Payload(action),
                        Current = JsmChordHolds.Strip(Layer.Payload(action), layer.Managed),
                        Empty = null,
                        Write = joined =>
                        {
                            Layer.SetPayload(action, joined);
                            return null;
                        },
                    };
                }

                if (mode != null && mode != "TriggerNoAction")
                {
                    return Blocking(trigger, what + " is a " + mode + " in the profile", 13);
                }

                return new Slot
                {
                    Input = trigger,
                    Current = null,
                    Empty = new JObject { ["Id"] = 0, ["ActionMode"] = "TriggerButtonAction", ["Functions"] = new JArray() },
                    Write = joined =>
                    {
                        if (action != null)
                        {
                            Layer.SetPayload(action, joined);
                            return "a TriggerButtonAction in place of the TriggerNoAction (app default threshold; TRIGGER_THRESHOLD arrives in Step 13)";
                        }

                        JObject added = layer.AddAction(joined);
                        layer.Bind(trigger, Layer.ActionId(added));
                        return "a TriggerButtonAction for " + what + " (app default threshold; TRIGGER_THRESHOLD arrives in Step 13)";
                    },
                };
            }
        }
    }
}

using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.ModeShifts;
using DS4MapperTest.Jsm.Projection;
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

        // The "A+B = ..." lines this button writes: its simultaneous presses with a partner
        // named after it (the lower button writes the line), by partner.
        public IReadOnlyList<(JsmButton Partner, string Text)> Simultaneous { get; }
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
            JsmButtonSlot value = null, JsmTimingSettings timing = null, int blockedStep = 0,
            IReadOnlyList<(JsmButton Partner, string Text)> simultaneous = null)
        {
            Button = button;
            Simultaneous = simultaneous ?? Array.Empty<(JsmButton, string)>();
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

    // Merges the button bindings of a JSM script into a UniversalProfile. Base layer only: action set 0, layer 0. Pure: the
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
    // Model facts this relies on (checked in a later step, JsmButtonMergeTests):
    //  - an action is { "id", "type", "payload" }; a binding is (set, layer, input) -> id, one per
    //    input; ids are unique per layer. A new action gets the layer's highest id plus one.
    //  - the validator lets two inputs share an action, but the legacy loader then gives one
    //    MapAction to both inputs and overwrites its MappingId, so CAPTURE writes one identical
    //    action per input, and a button action shared with another input is copied before it is
    //    written.
    //  - the four D-pad inputs share one DPadAction (legacy binding "DPad").
    // Button chords "A,B = keys" are merged after the bindings, onto B's Chorded press
    // (JsmMergeCompilerChords.cs).
    public static partial class JsmMergeCompiler
    {
        private const int BaseSet = 0;
        private const int BaseLayer = 0;

        // A stick setting held under a chord ("R,RIGHT_STICK_MODE = FLICK"): no app feature changes a stick
        // while a button is held (a later step spike g).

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
            return Merge(baseModel, state, JsmMergeOptions.Apply);
        }

        public static JsmMergeResult Merge(UniversalProfile baseModel, JsmScriptState state, JsmMergeOptions options)
        {
            if (baseModel == null) throw new ArgumentNullException(nameof(baseModel));
            state = state ?? new JsmScriptState();
            using (TextNamesVirtualController(NamesVirtualController(state)))
            {
                return MergeCore(baseModel, state, options ?? JsmMergeOptions.Apply);
            }
        }

        private static JsmMergeResult MergeCore(UniversalProfile baseModel, JsmScriptState state, JsmMergeOptions options)
        {

            UniversalProfile model = baseModel.Clone();
            JsmMergeReport report = new JsmMergeReport();
            List<JsmDiagnostic> diagnostics = new List<JsmDiagnostic>();
            Layer layer = Layer.Open(model, create: true);
            JsmTimingSettings consensus = Consensus(layer);
            JsmTimingSettings timing = JsmBindingTranslator.TimingOf(state);
            Merger merger = new Merger(layer, state, consensus, timing, report, diagnostics);

            // The sticks first: a stick the text sets to NO_MOUSE gets the directional pad its direction lines land in.
            JsmStickProjection.Merge(model, state, report, diagnostics);
            JsmTriggerProjection.Merge(model, state, report, diagnostics);
            JsmTouchpadProjection.Merge(model, state, report, diagnostics);
            merger.ReportWhatIsNotMerged();
            merger.ReadButtonsBeforeMerging();
            foreach (JsmButtonTarget target in JsmButtonMap.Targets)
            {
                merger.MergeButton(target);
            }

            foreach (JsmButtonTarget target in JsmButtonMap.Targets)
            {
                merger.MergeChord(target);
            }

            merger.ReportTimingResets();

            // Whether the override is the text's is read before the base gyro merge can change the base.
            JsmSettingRead modeshifts = JsmGyroProjection.ReadModeshifts(model);
            JsmSettingRead modeShiftsBefore = JsmModeShiftProjection.Read(model);
            JsmGyroProjection.Merge(model, state, report, diagnostics);
            JsmGyroProjection.MergeModeshifts(model, state, modeshifts, report, diagnostics);
            JsmVirtualStickProjection.Merge(model, state, report);
            JsmProfileSettingsProjection.Merge(model, state, report, diagnostics, options);
            JsmDeviceSettingsProjection.Merge(model, state, report);
            JsmModeShiftProjection.Merge(model, state, modeShiftsBefore, report, diagnostics);
            JsmOutputCapabilities.Report(model, state, diagnostics);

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

        // The timing consensus of the profile's base layer.
        public static JsmTimingSettings Consensus(UniversalProfile model)
        {
            Layer layer = Layer.Open(model, create: false);
            return layer == null ? JsmTimingSettings.JsmDefaults : Consensus(layer);
        }

        // How the model reads a button against 'timing' (normally Consensus(model)). Stick
        // directions are read as JSM's default NO_MOUSE stick mode sees them.
        public static JsmButtonRead Read(UniversalProfile model, JsmButton button, JsmTimingSettings timing = null)
        {
            return Read(model, button, timing, new HashSet<JsmButton>());
        }

        // 'reading': the buttons whose read asked for this one through a simultaneous press; their
        // pairs are not checked again.
        private static JsmButtonRead Read(UniversalProfile model, JsmButton button, JsmTimingSettings timing, HashSet<JsmButton> reading)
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

            if (target.Kind == JsmSlotKind.TriggerFullPull)
            {
                JsmTrigger side = button == JsmButton.ZLF ? JsmTrigger.Left : JsmTrigger.Right;
                JsmTriggerProjection.TriggerRead trigger = JsmTriggerProjection.ReadTrigger(model, side);
                JsmProjectionRead mode = JsmTriggerProjection.ReadMode(trigger);
                bool hasFullContent = (trigger.Payload?["FullPull"]?["Functions"] as JArray)?.Count > 0;
                if (mode.Kind == JsmReadKind.UiOnly && hasFullContent)
                    return new JsmButtonRead(button, JsmReadKind.UiOnly, null, null, "the full pull stays in the app because its trigger mode cannot be written exactly");
            }

            timing = timing ?? Consensus(layer);
            // The button's own lines (S,HOLD_PRESS_TIME and S,TURBO_PERIOD) set the times its own funcs are read against.
            JsmTimingSettings own = JsmPerButtonTiming.FromModel(model, target, timing);
            List<JsmButtonSplit> splits = new List<JsmButtonSplit>();
            foreach (Slot slot in Slot.All(layer, target))
            {
                if (slot.Blocked != null)
                {
                    return new JsmButtonRead(button, JsmReadKind.UiOnly, null, null, slot.Blocked, blockedStep: slot.BlockedStep);
                }

                // Written only when a mode shift can use it: JoyShockMapper's base mode ignores the line (JSM0402).
                if (slot.Dormant && slot.Current != null && !JsmStickProjection.ShiftsIntoPad(model, target.Inputs[0]))
                {
                    return new JsmButtonRead(button, JsmReadKind.UiOnly, null, null, "kept for a mode shift into NO_MOUSE, and the profile has none");
                }

                // The text's chord func is the "A,B" line's (ReadChord), not part of this binding.
                splits.Add(JsmButtonSlot.Split(JsmChordProjection.WithoutOwned(slot.Current ?? slot.Empty, button), own));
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

            List<(JsmButton Partner, string Text)> simultaneous = new List<(JsmButton, string)>();
            foreach (JsmSlotItem item in first.Value.Items.Where(item => item.Role.Kind == JsmFuncKind.Simultaneous))
            {
                if (!TryReadSimultaneous(layer, target, first.Value, item, timing, reading, out JsmButton partner, out string text, out string why))
                {
                    return new JsmButtonRead(button, JsmReadKind.UiOnly, null, null, why);
                }

                if (target.Button < partner) simultaneous.Add((partner, text));
            }

            string baseText = first.Value.TryFormatBase(out string formatted) ? formatted : null;
            string doubleText = first.Value.TryFormatDoublePress(out string formattedDouble) ? formattedDouble : null;
            return new JsmButtonRead(button, JsmReadKind.Exact, baseText, doubleText, null,
                residueNotes: splits.SelectMany(split => split.ResidueNotes).Distinct(new ReasonComparer()).ToList(),
                value: first.Value, timing: own,
                simultaneous: simultaneous);
        }

        // "A+B = keys" is one line for two buttons: JoyShockMapper stores it under both, and the app
        // has a Simultaneous Press on each that watches the other. A half is exact only when the
        // partner holds the mirrored half: the same keys and window, watching this button.
        private static bool TryReadSimultaneous(Layer layer, JsmButtonTarget target, JsmButtonSlot value, JsmSlotItem item,
            JsmTimingSettings timing, HashSet<JsmButton> reading, out JsmButton partner, out string text, out string why)
        {
            partner = JsmButton.NONE;
            text = null;
            JsmButtonTarget partnerTarget = JsmButtonMap.Targets.FirstOrDefault(other =>
                other.ActivationCode is JoypadActionCodes code && (uint)code == item.Role.Trigger);
            if (target.ActivationCode == null || partnerTarget == null || partnerTarget.Button == target.Button)
            {
                why = "the simultaneous press partner (" + (JoypadActionCodes)item.Role.Trigger + ") has no JSM button";
                return false;
            }

            partner = partnerTarget.Button;
            uint own = (uint)target.ActivationCode.Value;
            // The line is written by the lower button of the pair and merged into both, so the pair is
            // exact only when the partner's whole binding is.
            reading.Add(target.Button);
            bool partnerExact = reading.Contains(partner) ||
                Read(layer.Model, partner, timing, reading).Kind == JsmReadKind.Exact;
            if (!partnerExact)
            {
                why = "the simultaneous press with " + partnerTarget.Name + " stays in the app because " + partnerTarget.Name + "'s binding does";
                return false;
            }

            foreach (Slot slot in Slot.All(layer, partnerTarget))
            {
                JsmButtonSplit split = slot.Blocked == null
                    ? JsmButtonSlot.Split(JsmChordProjection.WithoutOwned(slot.Current ?? slot.Empty, partner), timing)
                    : null;
                JsmSlotItem mirror = split?.Value.Item(new JsmFuncRole(JsmFuncKind.Simultaneous, own));
                if (mirror == null || mirror.TimeMs != item.TimeMs || !mirror.Outputs.SequenceEqual(item.Outputs))
                {
                    why = "the simultaneous press with " + partnerTarget.Name + " is not the same on " + partnerTarget.Name;
                    return false;
                }
            }

            if (!value.TryFormatSimultaneous(item, out text) || !SimultaneousReadsBack(text, item))
            {
                why = "the simultaneous press with " + partnerTarget.Name + " has no JoyShockMapper spelling";
                return false;
            }

            why = null;
            return true;
        }

        private static bool SimultaneousReadsBack(string text, JsmSlotItem item)
        {
            JsmBindingParseResult parsed = JsmBindingValueParser.Parse(text);
            if (parsed.HasErrors) return false;
            JsmButtonSlot reread = JsmButtonSlot.FromBinding(null, parsed.Value, out IReadOnlyList<string> problems);
            JsmSlotItem read = reread.Items.FirstOrDefault();
            return problems.Count == 0 && read != null && !read.Toggle && read.Outputs.SequenceEqual(item.Outputs);
        }

        private sealed class ReasonComparer : IEqualityComparer<JsmUiOnlyReason>
        {
            public bool Equals(JsmUiOnlyReason a, JsmUiOnlyReason b) => a.ToString() == b.ToString() && a.AffectsFeel == b.AffectsFeel;
            public int GetHashCode(JsmUiOnlyReason reason) => reason.ToString().GetHashCode();
        }

        // The JSON of a button's slots in the base layer, as stored, for the generator's self check: a
        // button whose slots changed after its text was merged back is the one to blame. The text's
        // chord func is left out: it is the chord's (ChordSnapshot).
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
                slots.Add(slot.Blocked != null ? (JToken)("blocked: " + slot.Blocked)
                    : slot.Current == null ? JValue.CreateNull() : JsmChordProjection.WithoutOwned(slot.Current, button).DeepClone());
            }

            return slots;
        }

        private static bool UsesGamepadOutput(JsmButtonSlot value)
        {
            string prefix = JsmOutputKind.Gamepad + ":";
            return value.Items.SelectMany(item => item.Outputs)
                .Any(output => output.Key.StartsWith(prefix, StringComparison.Ordinal));
        }

        // X_ and PS_ outputs are logical controls, so the text can say them for any virtual controller type, but
        // JoyShockMapper rejects them without a VIRTUAL_CONTROLLER line (filterMapping). For a type the text can
        // name (Xbox 360, DualShock 4) the generator writes that line. For one it cannot (DualSense Edge, Switch
        // Pro Controller 2, chosen in the app) the outputs are the text's only while the document has its own
        // effective, overridden VIRTUAL_CONTROLLER line (JSM0413): then a UI edit of such a binding is written
        // to the text and a removed line resets it, as for Xbox. Without that line they stay the app's, so
        // text with no controller line can never reset them. The document in question is the one being
        // merged (Merge) or patched (JsmLinePatcher): TextNamesVirtualController says which.
        [ThreadStatic] private static bool textNamesVirtualController;

        internal static IDisposable TextNamesVirtualController(bool value)
        {
            bool old = textNamesVirtualController;
            textNamesVirtualController = value;
            return new Restore(() => textNamesVirtualController = old);
        }

        // The script has an effective VIRTUAL_CONTROLLER line that names a controller (not NONE).
        internal static bool NamesVirtualController(JsmScriptState state)
        {
            return state != null && state.Origins.TryGetSetting("VIRTUAL_CONTROLLER", JsmButton.NONE, out _) &&
                state.VirtualController != JsmVirtualController.NONE;
        }

        private sealed class Restore : IDisposable
        {
            private Action undo;
            public Restore(Action undo) => this.undo = undo;
            public void Dispose()
            {
                undo?.Invoke();
                undo = null;
            }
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
            if (type == "Xbox360" || type == "DualShock4" || textNamesVirtualController)
            {
                reason = null;
                return true;
            }

            reason = "the virtual controller is a " + JsmProfileSettingsProjection.OutputTypeTitle(type) +
                ", which no VIRTUAL_CONTROLLER line can name, and JoyShockMapper rejects X_ and PS_ outputs without one";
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

        private sealed partial class Merger
        {
            private readonly Layer layer;
            private readonly JsmScriptState state;
            private readonly JsmTimingSettings consensus;
            private readonly JsmTimingSettings timing;
            private readonly JsmMergeReport report;
            private readonly List<JsmDiagnostic> diagnostics;

            // The model values of the exact slots that have a line, for the timing resets.
            private readonly List<JsmButtonSlot> exactWithLine = new List<JsmButtonSlot>();

            // How each button read before any button was merged. A simultaneous press spans two
            // buttons, so the reset of a button whose line is gone is decided on the model as it
            // was, not after its partner was rewritten.
            private readonly Dictionary<JsmButton, JsmReadKind> readBefore = new Dictionary<JsmButton, JsmReadKind>();

            public void ReadButtonsBeforeMerging()
            {
                foreach (JsmButtonTarget target in JsmButtonMap.Targets)
                {
                    readBefore[target.Button] = Read(layer.Model, target.Button, consensus).Kind;
                }
            }

            public Merger(Layer layer, JsmScriptState state, JsmTimingSettings consensus, JsmTimingSettings timing,
                JsmMergeReport report, List<JsmDiagnostic> diagnostics)
            {
                this.layer = layer;
                this.state = state;
                this.consensus = consensus;
                this.timing = timing;
                this.report = report;
                this.diagnostics = diagnostics;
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

                    // Chords on a button with a slot are merged by MergeChord.
                    if (unmapped != null)
                    {
                        foreach (JsmButton chord in pair.Value.Chords.Keys.Where(chord => chord != button))
                        {
                            NotMergedChord(button, chord, "no model slot yet for " + name + ": " + unmapped,
                                "This button cannot be used in the app yet, so this chord has no effect.");
                        }
                    }

                    // A diagonal is stored under both buttons: report it once.
                    foreach (JsmButton partner in pair.Value.Diagonals.Keys.Where(partner => button < partner))
                    {
                        string subject = name + "*" + JsmButtons.NameOf(partner);
                        report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, subject, null, "a diagonal press needs a new func", 15,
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

                // Setting modeshifts other than the gyro sensitivity ones (JsmGyroProjection.MergeModeshifts)
                // are not supported yet: each line is reported once, in plain words.
                HashSet<(string, int)> noted = new HashSet<(string, int)>();
                foreach (string key in state.Settings.Keys.Where(key => !JsmGyroProjection.ModeshiftKeys.Contains(key) && key != JsmSettingKeys.GyroButton && !JsmModeShiftSettings.IsSupported(key)).OrderBy(key => key, StringComparer.Ordinal))
                {
                    foreach (JsmButton chord in state.Settings.ChordsOf(key).Where(chord => chord != JsmButton.NONE).OrderBy(chord => chord))
                    {
                        string subject = JsmButtons.NameOf(chord) + "," + key;
                        int line = state.Origins.TryGetSetting(key, chord, out JsmOrigin origin) ? origin.Line : 0;
                        string shiftMessage = null;
                        report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, subject, null,
                            shiftMessage ?? "mode shifts of this setting are not supported yet", 0, line));
                        if (line > 0 && noted.Add((origin.File, line)))
                        {
                            diagnostics.Add(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Pending, origin.Span,
                                subject + (shiftMessage != null ? ": " + shiftMessage : ": the app cannot change this setting while a button is held yet."))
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
                    if (JsmStickProjection.Supported(mode) != JsmStickProjection.NoMouse && !JsmStickProjection.ScrollDirection(mode, target.Direction))
                    {
                        // JoyShockMapper ignores stick directions in this mode (the interpreter reports JSM0402), and
                        // the model's stick is left exactly as it is; the line is kept aside (Slot.DormantSlot) for
                        // a mode shift that puts the stick into NO_MOUSE.
                        // Only a stick that holds an action has somewhere to keep it; the merge goes on into that slot.
                        if (!Slot.HasDormant(layer, target))
                        {
                            if (hasLine)
                            {
                                report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, target.Name, target.Inputs[0].ToString(),
                                    "inert while " + modeKey + " is " + mode, 0, LineOf(button, JsmChordKind.None, JsmButton.NONE)));
                            }

                            return;
                        }
                    }
                }

                string inert = JsmTriggerProjection.InertReason(state, button);
                if (inert != null)
                {
                    if (hasLine) report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, target.Name, target.Inputs[0].ToString(), inert,
                        0, LineOf(button, JsmChordKind.None, JsmButton.NONE)));
                    return;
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

                JsmTranslation translation = JsmBindingTranslator.Translate(baseBinding, doublePress, simultaneous, JsmPerButtonTiming.FromText(state, target, timing),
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
                if (!hasLine && (readBefore.TryGetValue(button, out JsmReadKind before) ? before : Read(layer.Model, button, consensus).Kind) != JsmReadKind.Exact)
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

                JsmButtonSplit split = JsmButtonSlot.Split(slot.Current ?? slot.Empty, JsmPerButtonTiming.FromModel(layer.Model, target, consensus));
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

                JObject joined = JsmButtonSlot.Join(value, split.Residue, JsmPerButtonTiming.FromText(state, target, timing));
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

            // A timing setting whose line is gone: the bindings that have lines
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

            // The known differences from JoyShockMapper of what was just merged.
            private void NoteDifferences(JsmButtonTarget target, JsmButtonSlot value)
            {
                List<(JsmChordKind Kind, JsmButton Key, string Subject, string Why)> notes = new List<(JsmChordKind, JsmButton, string, string)>();
                // What still differs from JoyShockMapper in a merged binding (the rest matches,
                // within one input poll: JsmToggleParityTests, JsmTurboParityTests,
                // JsmSimultaneousParityTests, JsmDoublePressParityTests).
                bool hasDouble = value.Items.Any(item => item.Role.Kind == JsmFuncKind.Double);
                bool hasSimultaneous = value.Items.Any(item => item.Role.Kind == JsmFuncKind.Simultaneous);
                foreach (JsmSlotItem item in value.Items)
                {
                    if (item.Role.Kind == JsmFuncKind.Start && (hasDouble || hasSimultaneous))
                    {
                        notes.Add((JsmChordKind.None, JsmButton.NONE, target.Name,
                            "an instant press next to a double or simultaneous press: JoyShockMapper ends it at a different time"));
                    }

                    if (item.Role.Kind == JsmFuncKind.Release && !item.Toggle && hasDouble)
                    {
                        notes.Add((JsmChordKind.None, JsmButton.NONE, target.Name,
                            "an instant release press next to a double press: JoyShockMapper keeps its pulse until the double press window ends"));
                    }

                    if (item.Role.Kind == JsmFuncKind.Press && item.Toggle && hasSimultaneous)
                    {
                        notes.Add((JsmChordKind.None, JsmButton.NONE, target.Name,
                            "a toggled press next to a simultaneous press toggles at once; JoyShockMapper waits for SIM_PRESS_WINDOW"));
                    }

                    if (item.Role.Kind == JsmFuncKind.Double && hasSimultaneous)
                    {
                        notes.Add((JsmChordKind.Chord, target.Button, target.Name + "," + target.Name,
                            "a double press and a simultaneous press on one button are not compared with JoyShockMapper"));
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

        private sealed class Layer
        {
            public UniversalProfile Model { get; }
            public UniversalProfileActionLayer Value { get; }

            public List<JObject> Actions => Value.Actions;

            private Layer(UniversalProfile model, UniversalProfileActionLayer layer)
            {
                Model = model;
                Value = layer;
            }

            public static Layer Open(UniversalProfile model, bool create)
            {
                UniversalProfileActionSet set = model.ActionSets.FirstOrDefault(item => item.Index == BaseSet);
                if (set == null)
                {
                    if (!create) return null;
                    set = new UniversalProfileActionSet { Index = BaseSet, Name = "Set 1" };
                    model.ActionSets.Insert(0, set);
                }

                UniversalProfileActionLayer layer = set.Layers.FirstOrDefault(item => item.Index == BaseLayer);
                if (layer == null)
                {
                    if (!create) return null;
                    layer = new UniversalProfileActionLayer { Index = BaseLayer, Name = "Default" };
                    set.Layers.Insert(0, layer);
                }

                return new Layer(model, layer);
            }

            public UniversalProfileBinding Binding(UniversalInputId input)
            {
                return Model.Bindings.FirstOrDefault(binding => binding.ActionSet == BaseSet && binding.ActionLayer == BaseLayer && binding.Input == input);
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
                    ActionLayer = BaseLayer,
                    Input = input,
                    ValueKind = UniversalInputCatalog.GetMetadata(input).ValueKind,
                    Action = actionId,
                    LegacyInput = UniversalLegacyBindingMap.TryGetBinding(input, out UniversalRuntimeBinding runtime) ? runtime.LegacyBindingId : string.Empty,
                });
            }

            // True when another input of the base layer is bound to the action.
            public bool Shared(int actionId, UniversalInputId input)
            {
                return Model.Bindings.Any(binding => binding.ActionSet == BaseSet && binding.ActionLayer == BaseLayer &&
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

            // A stick direction kept aside for a mode shift into NO_MOUSE (DormantSlot).
            public bool Dormant { get; private set; }

            // Why the line cannot land here (the input holds an action of another kind), or null.
            public string Blocked { get; private set; }
            public int BlockedStep { get; private set; }

            // The slot JSON, or null when it does not exist yet.
            public JObject Current { get; private set; }

            // What Split reads when the slot does not exist.
            public JObject Empty { get; private set; }

            // Writes a joined slot; returns what had to be created, or null.
            public Func<JObject, string> Write { get; private set; }

            public static IEnumerable<Slot> All(Layer layer, JsmButtonTarget target)
            {
                switch (target.Kind)
                {
                    case JsmSlotKind.Button:
                        return target.Inputs.Select(input => ButtonSlot(layer, input, target)).ToArray();
                    case JsmSlotKind.DPadDirection:
                        return new[] { DirectionSlot(layer, target, isDPad: true) };
                    case JsmSlotKind.StickDirection:
                        return new[] { ScrollSlot(layer, target) ?? DormantSlot(layer, target) ?? DirectionSlot(layer, target, isDPad: false) };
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
                    Current = action == null ? null : Layer.Payload(action),
                    Empty = new JObject { ["Id"] = 0, ["ActionMode"] = "ButtonNoAction" },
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
            // SCROLL_WHEEL: a stick that is a Circular in pulse mode holds LLEFT (RLEFT) as its counter-clockwise binding and
            // LRIGHT (RRIGHT) as its clockwise one (JoyShock.cpp 73-74, ScrollAxis::init). Null for anything else.
            private static Slot ScrollSlot(Layer layer, JsmButtonTarget target)
            {
                if (target.Direction != "Left" && target.Direction != "Right") return null;
                UniversalProfileBinding binding = layer.Binding(target.Inputs[0]);
                JObject action = binding == null ? null : layer.Action(binding.Action);
                JObject payload = action == null ? null : Layer.Payload(action);
                if (payload == null || Layer.ModeOf(action) != JsmStickProjection.CircularType ||
                    !JsmStickProjection.CircularPulses(payload["Settings"] as JObject)) return null;

                string key = target.Direction == "Left" ? "CounterClockwise" : "Clockwise";
                return new Slot
                {
                    Input = target.Inputs[0],
                    Current = payload[key] as JObject,
                    Empty = new JObject { ["Functions"] = new JArray() },
                    Write = joined =>
                    {
                        payload[key] = joined;
                        return null;
                    },
                };
            }

            // A stick that is not in NO_MOUSE (an Aim, a Flick Stick and so on) has no directional pad, and JoyShockMapper reads its
            // direction lines only in NO_MOUSE. The lines are kept in the profile's settings all the same, so that a mode shift into
            // NO_MOUSE finds them: ProfileSettings["DormantStickDirections"][stick][direction] is the slot JSON of the direction.
            // Null when the stick is a directional pad (or has no action), which holds its own directions.
            internal static bool HasDormant(Layer layer, JsmButtonTarget target) => DormantSlot(layer, target) != null;

            private static Slot DormantSlot(Layer layer, JsmButtonTarget target)
            {
                UniversalInputId input = target.Inputs[0];
                UniversalProfileBinding binding = layer.Binding(input);
                JObject action = binding == null ? null : layer.Action(binding.Action);
                if (action == null) return null;
                string mode = Layer.ModeOf(action);
                if (mode == "StickPadAction" || mode == "StickNoAction") return null;
                if (!JsmStickProjection.IsDescribable(layer.Model, input)) return null;

                JObject settings = layer.Model.ProfileSettings;
                string stick = input.ToString();
                return new Slot
                {
                    Dormant = true,
                    Input = input,
                    Current = settings?[JsmStickProjection.DormantDirectionsKey]?[stick]?[target.Direction] as JObject,
                    Empty = new JObject { ["Functions"] = new JArray() },
                    Write = joined =>
                    {
                        JObject root = layer.Model.ProfileSettings ?? (layer.Model.ProfileSettings = new JObject());
                        JObject all = root[JsmStickProjection.DormantDirectionsKey] as JObject;
                        bool empty = joined["Functions"] is JArray functions && functions.Count == 0;
                        if (empty)
                        {
                            // An unbound direction is no entry: nothing stays behind when the last line goes.
                            JObject sticks = all?[stick] as JObject;
                            sticks?.Remove(target.Direction);
                            if (sticks != null && !sticks.HasValues) all.Remove(stick);
                            if (all != null && !all.HasValues) root.Remove(JsmStickProjection.DormantDirectionsKey);
                            return null;
                        }

                        if (all == null) root[JsmStickProjection.DormantDirectionsKey] = all = new JObject();
                        if (!(all[stick] is JObject directions)) all[stick] = directions = new JObject();
                        directions[target.Direction] = joined;
                        return null;
                    },
                };
            }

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
                    Current = current,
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
                        Current = payload[key] as JObject,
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
                    UniversalProfileBinding separate = layer.Binding(target.Inputs[1]);
                    if (separate == null)
                        return new Slot { Input = trigger, Empty = new JObject { ["Functions"] = new JArray() } };
                    return Blocking(trigger, what + " has no full stage in the text; its separate full pull button stays in the app", 0);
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
                        Current = Layer.Payload(action),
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
                    return Blocking(trigger, what + " uses a mode without a light press binding", 0);
                }

                return new Slot
                {
                    Input = trigger,
                    Current = null,
                    Empty = JsmTriggerProjection.BaselinePayload("NO_FULL"),
                    Write = joined =>
                    {
                        if (action != null)
                        {
                            Layer.SetPayload(action, joined);
                            return "a light press binding with Trigger Threshold 0.02";
                        }

                        JObject added = layer.AddAction(joined);
                        layer.Bind(trigger, Layer.ActionId(added));
                        return "a light press binding for " + what + " with Trigger Threshold 0.02";
                    },
                };
            }
        }
    }
}

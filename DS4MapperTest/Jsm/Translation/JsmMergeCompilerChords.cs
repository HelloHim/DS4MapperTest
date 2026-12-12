using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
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
    // How the model reads the chord of one JSM button: Default (no chord of the text's shape), Exact
    // with the "A,B = keys" line, or UiOnly with why.
    public sealed class JsmChordRead
    {
        public JsmReadKind Kind { get; }
        public JsmChordValue Chord { get; }
        public string Reason { get; }
        public int BlockedStep { get; }

        internal JsmChordRead(JsmReadKind kind, JsmChordValue chord, string reason, int blockedStep = 0)
        {
            Kind = kind;
            Chord = chord;
            Reason = reason ?? string.Empty;
            BlockedStep = blockedStep;
        }

        public override string ToString() => Kind + " " + (Chord?.ToString() ?? Reason);
    }

    // Button chords (JsmChordProjection): "A,B = keys" is the text's Chorded press on B's slot in
    // set 0, layer 0. One chord per button: the first chord line for B in text order is merged and
    // every other one is reported. A chord line removed from the text removes only its func (8.6(c));
    // every other func of the slot, other Chorded presses included, is left as it is.
    public static partial class JsmMergeCompiler
    {
        public static JsmChordRead ReadChord(UniversalProfile model, JsmButton button)
        {
            if (!JsmButtonMap.TryGet(button, out JsmButtonTarget target))
            {
                return new JsmChordRead(JsmReadKind.Default, null, null);
            }

            Layer layer = Layer.Open(model, create: false);
            if (layer == null)
            {
                return new JsmChordRead(JsmReadKind.Default, null, null);
            }

            if (target.Kind == JsmSlotKind.TriggerFullPull && Read(model, button).Kind == JsmReadKind.UiOnly)
                return new JsmChordRead(JsmReadKind.UiOnly, null, "the full pull stays in the app because its trigger mode cannot be written exactly");

            List<JsmChordValue> chords = new List<JsmChordValue>();
            foreach (Slot slot in Slot.All(layer, target))
            {
                if (slot.Blocked != null)
                {
                    // The button's own read reports the slot; the text cannot reach a chord there.
                    return new JsmChordRead(JsmReadKind.Default, null, null);
                }

                JsmChordProjection.OwnedIndex(slot.Current, button, out JsmChordValue chord, ChordTimingOf(model));
                chords.Add(chord);
            }

            JsmChordValue first = chords[0];
            if (chords.Any(chord => (chord == null) != (first == null) || (chord != null && !chord.SameAs(first))))
            {
                return new JsmChordRead(JsmReadKind.UiOnly, null, "its inputs hold different chords");
            }

            if (first == null)
            {
                return new JsmChordRead(JsmReadKind.Default, null, null);
            }

            bool gamepad = first.Value.Items[0].Outputs.Any(output => output.Key.StartsWith(JsmOutputKind.Gamepad + ":", StringComparison.Ordinal));
            if (gamepad && !ExpressesGamepadOutputs(model, out string outputReason))
            {
                return new JsmChordRead(JsmReadKind.UiOnly, null, outputReason);
            }

            return new JsmChordRead(JsmReadKind.Exact, first, null);
        }

        // The text's chord func of each of a button's slots (null where there is none), for the self
        // checks: the part of the model the chord line owns.
        internal static JToken ChordSnapshot(UniversalProfile model, JsmButton button)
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
                int index = slot.Blocked != null ? -1 : JsmChordProjection.OwnedIndex(slot.Current, button, out _, ChordTimingOf(model));
                slots.Add(index < 0 ? JValue.CreateNull() : slot.Current["Functions"][index].DeepClone());
            }

            return slots;
        }

        // A chord on R reads its turbo time against the layer's with R's own "R,TURBO_PERIOD" line.
        private static Func<JsmButtonTarget, JsmTimingSettings> ChordTimingOf(UniversalProfile model)
        {
            // Worked out only when a chord with a turbo is read: the consensus reads every slot.
            Lazy<JsmTimingSettings> layer = new Lazy<JsmTimingSettings>(() => Consensus(model));
            return chord => JsmPerButtonTiming.FromModel(model, chord, layer.Value);
        }

        private sealed partial class Merger
        {
            private Func<JsmButtonTarget, JsmTimingSettings> ChordTimingOfModel => chord => JsmPerButtonTiming.FromModel(layer.Model, chord, consensus);

            public void MergeChord(JsmButtonTarget target)
            {
                JsmButton button = target.Button;
                JsmButtonBindings bindings = state.ButtonOrNull(button);
                List<JsmButton> lines = (bindings?.Chords.Keys ?? Enumerable.Empty<JsmButton>())
                    .Where(chord => chord != button)
                    .OrderBy(chord => LineOf(button, JsmChordKind.Chord, chord))
                    .ThenBy(chord => chord)
                    .ToList();

                string inert = JsmTriggerProjection.InertReason(state, button);
                if (inert != null)
                {
                    foreach (JsmButton chord in lines)
                        report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, chord + "," + target.Name, target.Inputs[0].ToString(), inert,
                            0, LineOf(button, JsmChordKind.Chord, chord)));
                    return;
                }

                foreach (JsmButton extra in lines.Skip(1))
                {
                    NotMergedChord(button, extra, "only one chord per button: the first one in the text is used",
                        "Only one chord per button is supported at the moment. This line is not applied.");
                }

                // With no line, only a chord the model reads exactly goes (8.6(c)).
                if (lines.Count == 0 && ReadChord(layer.Model, button).Kind != JsmReadKind.Exact)
                {
                    return;
                }

                JsmChordValue wanted = null;
                if (lines.Count > 0)
                {
                    wanted = Wanted(target, lines[0], bindings.Chords[lines[0]]);
                    if (wanted == null)
                    {
                        // A line the app cannot run leaves the slot's chord as it is.
                        return;
                    }
                }

                foreach (Slot slot in Slot.All(layer, target))
                {
                    MergeChordSlot(target, slot, wanted);
                }
            }

            // The chord the first line asks for, or null (reported) when the app cannot run it.
            private JsmChordValue Wanted(JsmButtonTarget target, JsmButton chordButton, JsmBindingValue binding)
            {
                string chordName = JsmButtons.NameOf(chordButton);
                if (!JsmButtonMap.TryGet(chordButton, out JsmButtonTarget chord) || !JsmChordProjection.IsChordButton(chordButton))
                {
                    NotMergedChord(target.Button, chordButton, chordName + " is not on the Chorded press trigger list",
                        "This button cannot start a chord in the app.");
                    return null;
                }

                if (target.Kind == JsmSlotKind.StickDirection)
                {
                    string modeKey = target.Inputs[0] == UniversalInputId.LeftStick ? "LEFT_STICK_MODE" : "RIGHT_STICK_MODE";
                    string mode = state.Settings.Get(modeKey)?.Name ?? "NO_MOUSE";
                    if (JsmStickProjection.Supported(mode) != JsmStickProjection.NoMouse)
                    {
                        NotMergedChord(target.Button, chordButton, JsmStickProjection.ScrollDirection(mode, target.Direction)
                                ? "chords on the scroll wheel directions are not supported in the app yet" : "inert while " + modeKey + " is " + mode,
                            JsmStickProjection.ScrollDirection(mode, target.Direction)
                                ? "Chords on SCROLL_WHEEL directions are not supported in the app yet, so this line has no effect."
                                : "This chord has no effect while " + modeKey + " is " + mode + ".");
                        return null;
                    }
                }

                JsmButtonSlot value = JsmChordProjection.Translate(binding, out string problem);
                if (value == null)
                {
                    NotMergedChord(target.Button, chordButton, problem, problem);
                    return null;
                }

                value.TryFormatBase(out string text);
                return new JsmChordValue(chord, value, text);
            }

            private void MergeChordSlot(JsmButtonTarget target, Slot slot, JsmChordValue wanted)
            {
                string input = slot.Input.ToString();
                if (slot.Blocked != null)
                {
                    if (wanted != null)
                    {
                        NotMergedChord(target.Button, wanted.Chord.Button, "the line is valid but " + slot.Blocked,
                            "This chord has no effect, because this control is set up differently on the app's other pages.");
                    }

                    return;
                }

                JObject current = slot.Current ?? slot.Empty;
                int index = JsmChordProjection.OwnedIndex(slot.Current, target.Button, out JsmChordValue owned, ChordTimingOfModel);
                if (wanted == null && index < 0) return;
                if (wanted != null && owned != null && owned.SameAs(wanted)) return;

                JArray funcs = current["Functions"] is JArray existing ? (JArray)existing.DeepClone() : new JArray();
                string subject;
                string detail;
                JsmMergeEntryKind kind;
                int line;
                if (wanted == null)
                {
                    funcs.RemoveAt(index);
                    subject = owned.Chord.Name + "," + target.Name;
                    detail = "its line is gone: the Chorded press is removed";
                    kind = JsmMergeEntryKind.Reset;
                    line = 0;
                }
                else
                {
                    JObject func = JsmChordProjection.CreateFunc(wanted.Chord, wanted.Value, JsmPerButtonTiming.FromText(state, wanted.Chord, timing));
                    if (index >= 0) funcs[index] = func;
                    else funcs.Add(func);
                    subject = wanted.Chord.Name + "," + target.Name;
                    detail = "now a Chorded press on " + wanted.Chord.Name + " sending " + wanted.Text;
                    kind = JsmMergeEntryKind.Changed;
                    line = LineOf(target.Button, JsmChordKind.Chord, wanted.Chord.Button);
                }

                string created = slot.Write(JsmChordProjection.WithFunctions(current, funcs));
                if (created != null)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Created, subject, input, created, 0, line));
                }

                report.Add(new JsmMergeEntry(kind, subject, input, detail, 0, line));
            }

            // A chord line that is not applied: in the report, and on its line in plain words.
            private void NotMergedChord(JsmButton button, JsmButton chord, string why, string message)
            {
                string subject = JsmButtons.NameOf(chord) + "," + JsmButtons.NameOf(button);
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, subject, null, why, 0, LineOf(button, JsmChordKind.Chord, chord)));
                Diagnose(button, JsmChordKind.Chord, chord, JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Inert, default(JsmSpan), message));
            }
        }
    }
}

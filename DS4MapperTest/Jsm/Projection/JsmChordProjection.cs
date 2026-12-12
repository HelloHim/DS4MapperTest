using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // One chord as the text says it: "A,B = keys", A the chord button, the value one regular press.
    public sealed class JsmChordValue
    {
        public JsmButtonTarget Chord { get; }

        // A single Press item: the keys sent together while B is held.
        public JsmButtonSlot Value { get; }

        // The value text ("X", "X\ Y\").
        public string Text { get; }

        internal JsmChordValue(JsmButtonTarget chord, JsmButtonSlot value, string text)
        {
            Chord = chord;
            Value = value;
            Text = text;
        }

        public bool SameAs(JsmChordValue other)
        {
            return other != null && other.Chord.Button == Chord.Button && Value.SameAsText(other.Value);
        }

        public override string ToString() => Chord.Name + " " + Text;
    }

    // Button chords "A,B = keys" as the app's Chorded press. The text describes action set 0, layer 0 only; a chord is one ChordedPress func on B's
    // slot whose Trigger is A. Since the Chorded press claims B's press while A is held and lasts until
    // B's release, this is JoyShockMapper's chord for one chord per button.
    //
    // A ChordedPress func belongs to the text when it has exactly the shape the text writes:
    //   {"Type":"ChordedPress","OutputActions":[keys JSM can name],"Settings":{"Trigger":A}}
    // with A one of ChordButtons, at least one output, nothing else in the func, and the outputs read
    // as one JSM regular press. Only the first such func of a slot is the text's; every other
    // ChordedPress func (Unbound, another trigger, extra settings or outputs, a second chord) is UI
    // only and never touched.
    public static class JsmChordProjection
    {
        public const string FuncType = "ChordedPress";

        // The buttons that can start a chord: the Chorded press trigger list (UniversalMapper's
        // activation candidates) that JSM has a name for. Not the D-pad, the stick directions, MIC or
        // TOUCH.
        public static IReadOnlyList<JsmButtonTarget> ChordButtons { get; } =
            JsmButtonMap.Targets.Where(target => target.ActivationCode != null).ToArray();

        public static bool IsChordButton(JsmButton button)
        {
            return ChordButtons.Any(target => target.Button == button);
        }

        // The chord button whose activation code is 'code' (aliases share a value).
        public static bool TryChordButton(uint code, out JsmButtonTarget chord)
        {
            chord = code == (uint)JoypadActionCodes.Empty ? null
                : ChordButtons.FirstOrDefault(target => (uint)target.ActivationCode.Value == code);
            return chord != null;
        }

        // Reads a func on the button 'target' as a text chord; false for anything that is not exactly
        // the text's shape. A func whose trigger is the button itself is not a chord ("E,E" is a
        // double press in JoyShockMapper).
        public static bool TryRead(JObject func, JsmButton target, out JsmChordValue chord, Func<JsmButtonTarget, JsmTimingSettings> timingOf = null)
        {
            chord = null;
            if (func == null || func["Type"]?.Type != JTokenType.String || (string)func["Type"] != FuncType) return false;
            if (func.Properties().Any(property => property.Name != "Type" && property.Name != "OutputActions" && property.Name != "Settings")) return false;
            if (!(func["Settings"] is JObject settings) || settings["Trigger"] == null ||
                settings.Properties().Any(property => property.Name != "Trigger" && property.Name != "TurboEnabled" && property.Name != "TurboDurationMs")) return false;
            if (!(func["OutputActions"] is JArray outputs) || outputs.Count == 0) return false;
            if (!TryChordButton(JsmFuncRoles.ReadTrigger(func), out JsmButtonTarget button) || button.Button == target) return false;

            JObject press = new JObject
            {
                ["Functions"] = new JArray(new JObject
                {
                    ["Type"] = JsmFuncRoles.NormalPress,
                    ["OutputActions"] = outputs.DeepClone(),
                    ["Settings"] = PressSettings(settings),
                }),
            };
            JsmButtonSplit split = JsmButtonSlot.Split(press, timingOf?.Invoke(button) ?? JsmTimingSettings.JsmDefaults);
            if (split.Read.Kind != JsmReadKind.Exact || split.ResidueNotes.Count > 0 || !IsChordValue(split.Value) ||
                !split.Value.TryFormatBase(out string text))
            {
                return false;
            }

            chord = new JsmChordValue(button, split.Value, text);
            return true;
        }

        // The index of the text's chord func in a slot (the first func of the exact shape), or -1.
        public static int OwnedIndex(JObject slot, JsmButton target, out JsmChordValue chord, Func<JsmButtonTarget, JsmTimingSettings> timingOf = null)
        {
            chord = null;
            int index = 0;
            foreach (JToken token in slot?["Functions"] as JArray ?? new JArray())
            {
                if (TryRead(token as JObject, target, out chord, timingOf)) return index;
                index++;
            }

            chord = null;
            return -1;
        }

        // The slot without the text's chord func (the same object when it has none).
        public static JObject WithoutOwned(JObject slot, JsmButton target)
        {
            int index = OwnedIndex(slot, target, out _);
            if (index < 0) return slot;
            JArray funcs = (JArray)slot["Functions"].DeepClone();
            funcs.RemoveAt(index);
            return WithFunctions(slot, funcs);
        }

        // The slot with these funcs. A ButtonAction or ButtonNoAction payload says by its funcs which
        // one it is (JsmButtonResidue.Join does the same); any other slot keeps its Functions array.
        public static JObject WithFunctions(JObject slot, JArray funcs)
        {
            JObject result = (JObject)slot.DeepClone();
            string mode = result["ActionMode"]?.ToString();
            if (mode == "ButtonAction" || mode == "ButtonNoAction")
            {
                if (funcs.Count == 0)
                {
                    result["ActionMode"] = "ButtonNoAction";
                    result.Remove("Functions");
                }
                else
                {
                    result["ActionMode"] = "ButtonAction";
                    result["Functions"] = funcs;
                }
            }
            else
            {
                result["Functions"] = funcs;
            }

            return result;
        }

        // Text to value. Null with a plain message when the binding is not one regular press of one or
        // more keys sent together (JSM "X" or "X\ Y\").
        public static JsmButtonSlot Translate(JsmBindingValue binding, out string problem)
        {
            JsmButtonSlot value = JsmButtonSlot.FromBinding(binding, null, out IReadOnlyList<string> problems);
            if (problems.Count > 0)
            {
                problem = "This chord uses an action the app cannot run in a chord yet, so it is not applied.";
                return null;
            }

            if (value.Items.Count != 1 || value.Items[0].Role.Kind != JsmFuncKind.Press)
            {
                problem = "This chord uses tap or hold items, which the app cannot run yet.";
                return null;
            }

            if (value.Items[0].Toggle)
            {
                problem = "This chord uses a toggle, which the app cannot run yet.";
                return null;
            }

            if (value.Items[0].Outputs.Count == 0)
            {
                problem = "This chord sends nothing, so it is not applied.";
                return null;
            }

            problem = null;
            return value;
        }

        private static bool IsChordValue(JsmButtonSlot value)
        {
            return value.Items.Count == 1 && value.Items[0].Role.Kind == JsmFuncKind.Press && !value.Items[0].Toggle &&
                value.Items[0].Outputs.Count > 0;
        }

        // The func the text writes for a chord.
        public static JObject CreateFunc(JsmButtonTarget chord, JsmButtonSlot value, JsmTimingSettings timing = null)
        {
            timing = timing ?? JsmTimingSettings.JsmDefaults;
            JObject press = JsmRoleResidue.Create(value.Items[0], timing);
            return new JObject
            {
                ["Type"] = FuncType,
                ["OutputActions"] = press["OutputActions"].DeepClone(),
                ["Settings"] = ChordSettings(chord, press, timing),
            };
        }

        // The chord func's settings: its trigger, and K+ (turbo and its phase time) when the value has it.
        private static JObject ChordSettings(JsmButtonTarget chord, JObject press, JsmTimingSettings timing)
        {
            JObject settings = new JObject { ["Trigger"] = TriggerName(chord.ActivationCode.Value) };
            JObject from = press["Settings"] as JObject;
            if (from?["TurboEnabled"] != null && (bool)from["TurboEnabled"])
            {
                settings["TurboEnabled"] = true;
                settings["TurboDurationMs"] = from["TurboDurationMs"] != null ? (int)from["TurboDurationMs"] : timing.TurboPeriodMs;
            }

            return settings;
        }

        // The settings of the regular press a chord is read as: no interrupt wait, and the chord's turbo.
        private static JObject PressSettings(JObject chordSettings)
        {
            JObject settings = new JObject { ["Interruptable"] = false };
            if (chordSettings["TurboEnabled"] != null) settings["TurboEnabled"] = chordSettings["TurboEnabled"].DeepClone();
            if (chordSettings["TurboDurationMs"] != null) settings["TurboDurationMs"] = chordSettings["TurboDurationMs"].DeepClone();
            return settings;
        }

        // The name the app's serializer writes for a code (several names share a value).
        private static string TriggerName(JoypadActionCodes code)
        {
            return JoypadActionCodeNames.Name(code);
        }
    }
}

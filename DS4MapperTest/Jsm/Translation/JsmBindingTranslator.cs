using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Projection;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Translation
{
    // A simultaneous press binding of a button: the partner, what "A+B = v" binds, and the
    // JoypadActionCodes the SimultaneousPress func watches.
    public sealed class JsmSimultaneousSource
    {
        public JsmButton Partner { get; }
        public JsmBindingValue Value { get; }
        public uint TriggerCode { get; }

        public JsmSimultaneousSource(JsmButton partner, JsmBindingValue value, uint triggerCode)
        {
            Partner = partner;
            Value = value;
            TriggerCode = triggerCode;
        }
    }

    // One part of a binding that has no app func or output yet. The rest of the binding is
    // still merged; this part is reported.
    public sealed class JsmTranslationProblem
    {
        // None for the "N = ..." binding, Chord for "N,N = ..." (keyed by the button itself),
        // Simultaneous for "A+B = ..." (Partner is B).
        public JsmChordKind Kind { get; }
        public JsmButton Partner { get; }
        public string Message { get; }

        public JsmTranslationProblem(JsmChordKind kind, JsmButton partner, string message)
        {
            Kind = kind;
            Partner = partner;
            Message = message ?? string.Empty;
        }

        public override string ToString() => Message;
    }

    public sealed class JsmTranslation
    {
        // The button's value, every time resolved.
        public JsmButtonSlot Value { get; }
        public IReadOnlyList<JsmTranslationProblem> Problems { get; }

        // False when every item of the bindings had a problem: nothing of them can be merged,
        // so the slot is left alone (writing an empty value would delete what the line meant).
        public bool Mergeable { get; }

        internal JsmTranslation(JsmButtonSlot value, IReadOnlyList<JsmTranslationProblem> problems, bool mergeable)
        {
            Value = value;
            Problems = problems;
            Mergeable = mergeable;
        }
    }

    // A parsed JSM binding to the JsmButtonSlot value of Step 5a, by table 2.2 of JSM_PLAN.md
    // as revised by the 5a spikes:
    //   K, K\    regular press (NormalPress)        !K\   instant press (StartPress, 40 ms)
    //   K'       tap (Release, max hold)            K_    hold (HoldPress, HOLD_PRESS_TIME)
    //   !K/ ^K/  release press (Release)            K+    HoldPress with turbo (Partial)
    //   ^        toggle on the func                 NONE  a func with no output
    // and "N,N = K" (DoublePress) and "A+B = K" (SimultaneousPress) with start press items.
    // Times come from the script's HOLD_PRESS_TIME, TURBO_PERIOD, SIM_PRESS_WINDOW and
    // DBL_PRESS_WINDOW. A regular press created from text gets Interruptable=false (8.8); that is
    // done by Join when it creates the func.
    public static class JsmBindingTranslator
    {
        // The four timing settings of a script, as whole milliseconds.
        public static JsmTimingSettings TimingOf(JsmScriptState state)
        {
            if (state == null) return JsmTimingSettings.JsmDefaults;
            return new JsmTimingSettings(
                Millis(state, "HOLD_PRESS_TIME", JsmTimingSettings.JsmDefaults.HoldPressTimeMs),
                Millis(state, "TURBO_PERIOD", JsmTimingSettings.JsmDefaults.TurboPeriodMs),
                Millis(state, "SIM_PRESS_WINDOW", JsmTimingSettings.JsmDefaults.SimPressWindowMs),
                Millis(state, "DBL_PRESS_WINDOW", JsmTimingSettings.JsmDefaults.DblPressWindowMs));
        }

        private static int Millis(JsmScriptState state, string key, int fallback)
        {
            JsmValue value = state.Settings.Get(key);
            return value == null ? fallback : (int)Math.Round(value.X, MidpointRounding.AwayFromZero);
        }

        // 'virtualController' is false when VIRTUAL_CONTROLLER is NONE: X_* and PS_* outputs are
        // then refused (the interpreter already rejects such lines, JSM0408; this is the guard).
        public static JsmTranslation Translate(JsmBindingValue baseBinding, JsmBindingValue doublePress,
            IEnumerable<JsmSimultaneousSource> simultaneous, JsmTimingSettings timing, bool virtualController)
        {
            timing = timing ?? JsmTimingSettings.JsmDefaults;
            List<JsmTranslationProblem> problems = new List<JsmTranslationProblem>();
            List<JsmSlotItem> items = new List<JsmSlotItem>();
            int itemCount = 0;

            if (baseBinding != null)
            {
                itemCount += baseBinding.Items.Count;
                JsmButtonSlot slot = JsmButtonSlot.FromBinding(Filter(baseBinding, virtualController, JsmChordKind.None, JsmButton.NONE, problems),
                    null, out IReadOnlyList<string> found);
                problems.AddRange(found.Select(message => new JsmTranslationProblem(JsmChordKind.None, JsmButton.NONE, message)));

                // A binding that sends nothing at all ("E = NONE", "E =") unbinds the button.
                if (slot.Items.All(item => item.Outputs.Count == 0))
                {
                    slot = JsmButtonSlot.Empty;
                }

                items.AddRange(slot.Items);
            }

            if (doublePress != null)
            {
                itemCount += doublePress.Items.Count;
                JsmButtonSlot slot = JsmButtonSlot.FromBinding(null, Filter(doublePress, virtualController, JsmChordKind.Chord, JsmButton.NONE, problems),
                    out IReadOnlyList<string> found);
                problems.AddRange(found.Select(message => new JsmTranslationProblem(JsmChordKind.Chord, JsmButton.NONE, message)));
                items.AddRange(slot.Items);
            }

            foreach (JsmSimultaneousSource source in simultaneous ?? Enumerable.Empty<JsmSimultaneousSource>())
            {
                itemCount += source.Value.Items.Count;
                JsmButtonSlot slot = JsmButtonSlot.FromBinding(null, Filter(source.Value, virtualController, JsmChordKind.Simultaneous, source.Partner, problems),
                    out IReadOnlyList<string> found);
                problems.AddRange(found.Select(message => new JsmTranslationProblem(JsmChordKind.Simultaneous, source.Partner,
                    message.Replace("double press", "simultaneous press", StringComparison.Ordinal))));
                // "A+B = NONE" removes the pair. JoyShockMapper keeps a do-nothing pair on the second
                // button (the listener gives it "NONE"); the app removes both halves.
                JsmSlotItem asDouble = slot.Items.FirstOrDefault(item => item.Outputs.Count > 0);
                if (asDouble == null)
                {
                    continue;
                }

                if (asDouble.Toggle)
                {
                    problems.Add(new JsmTranslationProblem(JsmChordKind.Simultaneous, source.Partner,
                        "a toggle on a simultaneous press has no app func"));
                    continue;
                }

                items.Add(new JsmSlotItem(new JsmFuncRole(JsmFuncKind.Simultaneous, source.TriggerCode), asDouble.Outputs));
            }

            JsmButtonSlot value = new JsmButtonSlot(items).Resolve(timing);
            bool mergeable = items.Count > 0 || problems.Count == 0 || itemCount == 0;
            return new JsmTranslation(value, problems, mergeable);
        }

        // The items that can be translated; X_* and PS_* without a virtual controller are
        // reported and left out. Event defaults were fixed by the parser, so removing an item
        // does not change the others.
        private static JsmBindingValue Filter(JsmBindingValue binding, bool virtualController, JsmChordKind kind, JsmButton partner,
            List<JsmTranslationProblem> problems)
        {
            if (virtualController)
            {
                return binding;
            }

            List<JsmBindingItem> kept = new List<JsmBindingItem>();
            foreach (JsmBindingItem item in binding.Items)
            {
                if (item.KeyKind == JsmKeyKind.Gamepad)
                {
                    problems.Add(new JsmTranslationProblem(kind, partner, string.Format(CultureInfo.InvariantCulture,
                        "'{0}' needs VIRTUAL_CONTROLLER to be set first", item.Key)));
                    continue;
                }

                kept.Add(item);
            }

            return kept.Count == binding.Items.Count ? binding : new JsmBindingValue(binding.Text, kept);
        }
    }
}

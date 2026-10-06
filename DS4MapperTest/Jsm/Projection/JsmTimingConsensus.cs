using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // The consensus rule for timing (JSM_PLAN.md 8.6(a)). JSM has one
    // HOLD_PRESS_TIME, TURBO_PERIOD, SIM_PRESS_WINDOW and DBL_PRESS_WINDOW; the
    // app keeps a time per func. The generated value of each is the time used by
    // the most funcs of a layer that would be exact with it (ties: the smallest),
    // or JSM's default when no func votes. A func whose time differs then reads
    // as UiOnly through Split, and only its binding is affected.
    //
    // Who votes. HOLD_PRESS_TIME: HoldPress (HoldTime) and tap Release funcs
    // (MaxHoldTimeMs). DBL_PRESS_WINDOW: DoublePress (DurationMs). TURBO_PERIOD:
    // HoldPress funcs with turbo. SIM_PRESS_WINDOW: SimultaneousPress. A func
    // votes only when it is exact apart from the time it votes on; turbo and
    // simultaneous funcs are never exact (spikes 7 and 8), so those two always
    // come out at JSM's default.
    public sealed class JsmTimingConsensus
    {
        public JsmTimingSettings Settings { get; }

        // Time -> number of funcs that voted for it.
        public IReadOnlyDictionary<int, int> HoldPressTimeVotes { get; }
        public IReadOnlyDictionary<int, int> TurboPeriodVotes { get; }
        public IReadOnlyDictionary<int, int> SimPressWindowVotes { get; }
        public IReadOnlyDictionary<int, int> DblPressWindowVotes { get; }

        private JsmTimingConsensus(Dictionary<int, int> hold, Dictionary<int, int> turbo, Dictionary<int, int> sim, Dictionary<int, int> dbl)
        {
            HoldPressTimeVotes = hold;
            TurboPeriodVotes = turbo;
            SimPressWindowVotes = sim;
            DblPressWindowVotes = dbl;
            JsmTimingSettings defaults = JsmTimingSettings.JsmDefaults;
            int simWindow = Pick(sim, defaults.SimPressWindowMs);

            // JoyShockMapper rejects a HOLD_PRESS_TIME that is not above SIM_PRESS_WINDOW
            // (filterHoldPressDelay), so such a time cannot win: its funcs then read UiOnly.
            Settings = new JsmTimingSettings(
                Pick(hold.Where(pair => pair.Key > simWindow).ToDictionary(pair => pair.Key, pair => pair.Value), defaults.HoldPressTimeMs),
                Pick(turbo, defaults.TurboPeriodMs),
                simWindow,
                Pick(dbl, defaults.DblPressWindowMs));
        }

        // 'slots' are the button slots of one layer (ButtonAction payloads and
        // the other Functions holders JsmButtonSlot.Split accepts).
        public static JsmTimingConsensus Compute(IEnumerable<JObject> slots)
        {
            Dictionary<int, int> hold = new Dictionary<int, int>();
            Dictionary<int, int> turbo = new Dictionary<int, int>();
            Dictionary<int, int> sim = new Dictionary<int, int>();
            Dictionary<int, int> dbl = new Dictionary<int, int>();
            JsmTimingSettings defaults = JsmTimingSettings.JsmDefaults;

            foreach (JObject slot in slots ?? Enumerable.Empty<JObject>())
            {
                JsmButtonResidue residue = JsmButtonResidue.Build(slot, out List<JsmSlotItem> items);
                JsmButtonSlot value = new JsmButtonSlot(items);

                Vote(slot, value, residue, JsmTimingField.HoldPressTime, hold,
                    item => !item.Turbo && (item.Role.Kind == JsmFuncKind.Hold || item.Role.Kind == JsmFuncKind.Tap) ? item.TimeMs : null);
                Vote(slot, value, residue, JsmTimingField.DblPressWindow, dbl,
                    item => item.Role.Kind == JsmFuncKind.Double ? item.TimeMs : null);
                Vote(slot, value, residue, JsmTimingField.TurboPeriod, turbo,
                    item => item.Role.Kind == JsmFuncKind.Hold && item.Turbo
                        ? JsmFuncRoles.ReadInt(JsmFuncRoles.Find(slot, item.Role), "TurboDurationMs", JsmFuncRoles.TurboDurationDefault)
                        : (int?)null);
                Vote(slot, value, residue, JsmTimingField.SimPressWindow, sim,
                    item => item.Role.Kind == JsmFuncKind.Simultaneous ? item.TimeMs : null);
            }

            return new JsmTimingConsensus(hold, turbo, sim, dbl);
        }

        private static void Vote(JObject slot, JsmButtonSlot value, JsmButtonResidue residue, JsmTimingField field,
            Dictionary<int, int> votes, Func<JsmSlotItem, int?> timeOf)
        {
            JsmSlotAnalysis analysis = JsmSlotAnalysis.Analyse(slot, value, residue, JsmTimingSettings.JsmDefaults, field);
            foreach (JsmSlotItem item in value.Items)
            {
                int? time = timeOf(item);
                if (time == null) continue;
                JsmFuncRead read = analysis.Funcs.First(func => func.Role.HasValue && func.Role.Value.Equals(item.Role));
                if (read.Kind != JsmReadKind.Exact) continue;
                votes.TryGetValue(time.Value, out int count);
                votes[time.Value] = count + 1;
            }
        }

        private static int Pick(Dictionary<int, int> votes, int fallback)
        {
            if (votes.Count == 0) return fallback;
            return votes.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key).First().Key;
        }
    }
}

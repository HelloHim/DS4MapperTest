using System;

namespace DS4MapperTest.Jsm.Projection
{
    // The four JSM timing settings the button funcs carry (JSM_PLAN.md 2.8).
    // JSM keeps one value each; the app keeps one per func, so the generator
    // uses the consensus value (JsmTimingConsensus) and Join writes these into
    // the funcs it creates or changes. Whole milliseconds, like the funcs.
    public sealed class JsmTimingSettings : IEquatable<JsmTimingSettings>
    {
        // JoyShockMapper's MAGIC_TAP_DURATION and MAGIC_INSTANT_DURATION (both
        // 40 ms, JoyShockMapper.h): how long a tap and an instant press hold the key.
        public const int MagicPulseMs = 40;

        // JoyShockMapper's defaults (JoyShockMapper.h / main.cpp at bb69784):
        // HOLD_PRESS_TIME 150, TURBO_PERIOD 80, SIM_PRESS_WINDOW 50, DBL_PRESS_WINDOW 150.
        // The one place these numbers live; JsmTimingSettingsTests checks the
        // command table's defaults agree.
        public static readonly JsmTimingSettings JsmDefaults = new JsmTimingSettings(150, 80, 50, 150);

        public int HoldPressTimeMs { get; }
        public int TurboPeriodMs { get; }
        public int SimPressWindowMs { get; }
        public int DblPressWindowMs { get; }

        public JsmTimingSettings(int holdPressTimeMs, int turboPeriodMs, int simPressWindowMs, int dblPressWindowMs)
        {
            HoldPressTimeMs = holdPressTimeMs;
            TurboPeriodMs = turboPeriodMs;
            SimPressWindowMs = simPressWindowMs;
            DblPressWindowMs = dblPressWindowMs;
        }

        public JsmTimingSettings WithHoldPressTime(int value) => new JsmTimingSettings(value, TurboPeriodMs, SimPressWindowMs, DblPressWindowMs);
        public JsmTimingSettings WithTurboPeriod(int value) => new JsmTimingSettings(HoldPressTimeMs, value, SimPressWindowMs, DblPressWindowMs);
        public JsmTimingSettings WithSimPressWindow(int value) => new JsmTimingSettings(HoldPressTimeMs, TurboPeriodMs, value, DblPressWindowMs);
        public JsmTimingSettings WithDblPressWindow(int value) => new JsmTimingSettings(HoldPressTimeMs, TurboPeriodMs, SimPressWindowMs, value);

        public bool Equals(JsmTimingSettings other)
        {
            return other != null &&
                HoldPressTimeMs == other.HoldPressTimeMs &&
                TurboPeriodMs == other.TurboPeriodMs &&
                SimPressWindowMs == other.SimPressWindowMs &&
                DblPressWindowMs == other.DblPressWindowMs;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as JsmTimingSettings);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(HoldPressTimeMs, TurboPeriodMs, SimPressWindowMs, DblPressWindowMs);
        }

        public override string ToString()
        {
            return "HOLD_PRESS_TIME " + HoldPressTimeMs + ", TURBO_PERIOD " + TurboPeriodMs +
                ", SIM_PRESS_WINDOW " + SimPressWindowMs + ", DBL_PRESS_WINDOW " + DblPressWindowMs;
        }
    }
}

using System;

namespace DS4MapperTest.Jsm.Projection
{
    // The four JSM timing settings the button funcs carry.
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

        // The four commands, in the order the generator writes them.
        public static readonly string[] Commands = { "HOLD_PRESS_TIME", "TURBO_PERIOD", "SIM_PRESS_WINDOW", "DBL_PRESS_WINDOW" };

        // The value of one of the four commands.
        public int ValueOf(string command)
        {
            switch (command)
            {
                case "HOLD_PRESS_TIME": return HoldPressTimeMs;
                case "TURBO_PERIOD": return TurboPeriodMs;
                case "SIM_PRESS_WINDOW": return SimPressWindowMs;
                case "DBL_PRESS_WINDOW": return DblPressWindowMs;
                default: throw new ArgumentException("not a timing command: " + command, nameof(command));
            }
        }

        // True when a binding item takes its time from the command: holds, taps and the double
        // press's first press limit from HOLD_PRESS_TIME, turbo from TURBO_PERIOD, simultaneous and
        // double presses from their windows.
        public static bool Uses(string command, JsmSlotItem item)
        {
            switch (command)
            {
                case "HOLD_PRESS_TIME": return item.Role.Kind == JsmFuncKind.Hold || item.Role.Kind == JsmFuncKind.Tap || item.Role.Kind == JsmFuncKind.Double;
                case "TURBO_PERIOD": return item.Turbo && (item.Role.Kind == JsmFuncKind.Press || item.Role.Kind == JsmFuncKind.Start);
                case "SIM_PRESS_WINDOW": return item.Role.Kind == JsmFuncKind.Simultaneous;
                case "DBL_PRESS_WINDOW": return item.Role.Kind == JsmFuncKind.Double;
                default: throw new ArgumentException("not a timing command: " + command, nameof(command));
            }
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

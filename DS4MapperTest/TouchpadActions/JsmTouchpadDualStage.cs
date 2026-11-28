using DS4MapperTest.MapperUtil;
using System;
using static DS4MapperTest.TriggerActions.TriggerDualStageAction;

namespace DS4MapperTest.TouchpadActions
{
    // JoyShockMapper's TOUCHPAD_DUAL_STAGE_MODE. The touchpad is a two stage trigger: touching it is the soft stage (the
    // TOUCH binding) and clicking it is the full stage (CAPTURE). NO_SKIP, JoyShockMapper's default, keeps both
    // bindings as they are; the other modes decide when the soft binding is held back or released (main.cpp 1413-1416
    // feeds JoyShock::handleTriggerChange 0.99 for a touch and 1.0 for a click).
    public enum JsmTouchpadDualStageMode
    {
        NoSkip,
        NoFull,
        NoSkipExclusive,
        MaySkip,
        MustSkip,
        MaySkipR,
        MustSkipR,
    }

    // Runs the trigger dual stage machine (MapperUtil.DualStageEvaluator, a port of handleTriggerChange) on the touchpad's
    // touch and click. The skip delay is counted in poll time, so it is the same in a replay as it is live.
    public sealed class JsmTouchpadDualStage
    {
        public const double DefaultSkipDelayMs = 150.0;

        private sealed class PollClock : TimeProvider
        {
            public long Ticks;
            public override long GetTimestamp() => Ticks;
            public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        }

        private readonly DualStageEvaluatorState state = new DualStageEvaluatorState();
        private readonly PollClock clock = new PollClock();

        public JsmTouchpadDualStage()
        {
            state.Clock = clock;
        }

        // What the stages hold after the last Update, and what they held before it.
        public bool Soft { get; private set; }
        public bool Full { get; private set; }
        public bool PreviousSoft { get; private set; }
        public bool PreviousFull { get; private set; }

        public void Reset()
        {
            state.ResetStageState();
            Soft = Full = PreviousSoft = PreviousFull = false;
        }

        public void Update(JsmTouchpadDualStageMode mode, bool touched, bool clicked, double elapsedSeconds, double skipDelayMs)
        {
            clock.Ticks += (long)Math.Round(Math.Max(0.0, elapsedSeconds) * TimeSpan.TicksPerSecond);
            PreviousSoft = Soft;
            PreviousFull = Full;
            bool soft = touched || clicked;
            bool full = clicked && mode != JsmTouchpadDualStageMode.NoFull;
            ActiveZoneButtons held = DualStageEvaluator.ProcessCurrentStage(Convert(mode), soft ? 1.0 : 0.0, full, false, skipDelayMs, state);
            Soft = (held & ActiveZoneButtons.SoftPull) != 0;
            Full = (held & ActiveZoneButtons.FullPull) != 0;
        }

        private static DualStageMode Convert(JsmTouchpadDualStageMode mode)
        {
            switch (mode)
            {
                case JsmTouchpadDualStageMode.NoSkipExclusive: return DualStageMode.NoSkipExclusive;
                case JsmTouchpadDualStageMode.MaySkip: return DualStageMode.MaySkip;
                case JsmTouchpadDualStageMode.MustSkip: return DualStageMode.MustSkip;
                case JsmTouchpadDualStageMode.MaySkipR: return DualStageMode.MaySkipR;
                case JsmTouchpadDualStageMode.MustSkipR: return DualStageMode.MustSkipR;
                default: return DualStageMode.NoSkip;
            }
        }
    }
}

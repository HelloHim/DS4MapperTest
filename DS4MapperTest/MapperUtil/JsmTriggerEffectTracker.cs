using DS4MapperTest.TriggerActions;
using System;
using static DS4MapperTest.TriggerActions.TriggerDualStageAction;

namespace DS4MapperTest.MapperUtil
{
    // JoyShockMapper's dynamic adaptive trigger effect: the trigger_rumble JoyShock::handleTriggerChange keeps for each
    // trigger and sends while ADAPTIVE_TRIGGER is ON and the trigger's effect is ON (JoyShock.cpp 553-850 at
    // JSM_custom_curve 0ace2da). The dual stage modes follow the stage the app's DualStageEvaluator was in before this
    // poll and the one it moved to; NO_FULL keeps its own soft press; X_LT and X_RT are a light resistance. The force grows
    // by TICK_TIME's default of 3 ms each poll, as JoyShockMapper's does at its default tick.
    public sealed class JsmTriggerEffectTracker
    {
        public const float TickTime = 3.0f;

        public AdaptiveTriggerSetting Effect;
        private bool noFullPressed;

        public void Reset()
        {
            Effect = default;
            noFullPressed = false;
        }

        // getTriggerEffectStartPos: the threshold (no hair trigger while adaptive triggers are on) plus 0.05.
        private static float StartPos(float threshold) => Math.Clamp(Math.Max(0.0f, threshold) + 0.05f, 0.0f, 1.0f);

        private static ushort U16(double value) => (ushort)(int)value;

        // A dual stage trigger: 'before' is the stage before this poll's DualStageEvaluator step.
        internal void UpdateDualStage(DualStageEvaluatorState state, DualStageEvaluatorState.DstState before, DualStageMode mode,
            float position, float threshold, byte offset, byte range)
        {
            DualStageEvaluatorState.DstState after = state.Stage;
            switch (before)
            {
                case DualStageEvaluatorState.DstState.NoPress:
                    Effect.Mode = AdaptiveTriggerMode.Segment;
                    Effect.Force = U16(0.1 * ushort.MaxValue);
                    Effect.Start = U16(offset + StartPos(threshold) * range);
                    Effect.End = U16(offset + Math.Min(1.0f, StartPos(threshold) + 0.1f) * range);
                    break;
                case DualStageEvaluatorState.DstState.PressStart:
                    if (after == DualStageEvaluatorState.DstState.SoftPress && mode == DualStageMode.MustSkip)
                    {
                        Effect.Start = U16(offset + (position + 0.05) * range);
                    }

                    break;
                case DualStageEvaluatorState.DstState.PressStartResp:
                    if (after == DualStageEvaluatorState.DstState.SoftPress && mode == DualStageMode.MustSkipR)
                    {
                        Effect.Start = U16(offset + (position + 0.05) * range);
                    }

                    break;
                case DualStageEvaluatorState.DstState.QuickFullPress:
                case DualStageEvaluatorState.DstState.QuickFullRelease:
                case DualStageEvaluatorState.DstState.ExclFullPress:
                    FullSegment(0.89, offset, range);
                    break;
                case DualStageEvaluatorState.DstState.DelayFullPress:
                    FullSegment(0.8, offset, range);
                    break;
                case DualStageEvaluatorState.DstState.SoftPress:
                    if (after == DualStageEvaluatorState.DstState.NoPress) break;
                    if (mode == DualStageMode.NoSkip || mode == DualStageMode.MaySkip || mode == DualStageMode.MaySkipR ||
                        mode == DualStageMode.NoSkipExclusive)
                    {
                        GrowForce();
                        Effect.Start = U16(Math.Min(offset + 0.89 * range, Effect.Start + 1 / 150.0 * TickTime * range));
                        Effect.End = U16(Effect.Start + 0.1 * range);
                    }
                    else
                    {
                        Effect.Mode = AdaptiveTriggerMode.ResistanceRaw;
                        GrowForce();
                    }

                    break;
            }
        }

        // NO_FULL: the soft press alone, pressed above the threshold.
        public void UpdateNoFull(bool softPressed, float threshold, byte offset, byte range)
        {
            if (!noFullPressed)
            {
                Effect.Mode = AdaptiveTriggerMode.ResistanceRaw;
                Effect.Force = ushort.MaxValue;
                Effect.Start = U16(offset + StartPos(threshold) * range);
                noFullPressed = softPressed;
            }
            else if (!softPressed)
            {
                noFullPressed = false;
            }
            else
            {
                Effect.Mode = AdaptiveTriggerMode.ResistanceRaw;
                GrowForce();
            }
        }

        // X_LT and X_RT: the trigger passes through with a light resistance.
        public void UpdateVirtualTrigger(byte offset, byte range)
        {
            Effect.Mode = AdaptiveTriggerMode.ResistanceRaw;
            Effect.Force = 0;
            Effect.Start = U16(offset + 0.05 * range);
        }

        private void FullSegment(double start, byte offset, byte range)
        {
            Effect.Mode = AdaptiveTriggerMode.Segment;
            Effect.Force = ushort.MaxValue;
            Effect.Start = U16(offset + start * range);
            Effect.End = U16(offset + 0.99 * range);
        }

        private void GrowForce()
        {
            Effect.Force = (ushort)Math.Min(ushort.MaxValue, Effect.Force + (int)(1 / 30.0f * TickTime * ushort.MaxValue));
        }
    }
}

// Ports JoyShockMapper's handleTriggerChange / DstState from JoyShock.cpp at
// bb69784488937e0a5e21988b966eccd9f04d504e (MIT licence).
// https://github.com/Electronicks/JoyShockMapper
// NO_SKIP_EXCLUSIVE deliberately follows the README: hold soft until full.
using System;
using static DS4MapperTest.TriggerActions.TriggerDualStageAction;

namespace DS4MapperTest.MapperUtil
{
    public class DualStageEvaluatorState
    {
        internal enum DstState
        {
            NoPress, PressStart, PressStartResp, QuickSoftTap, QuickFullPress,
            QuickFullRelease, SoftPress, DelayFullPress, ExclFullPress,
        }

        internal DstState Stage;
        internal ActiveZoneButtons Buttons;
        internal readonly TriggerHairFilter Hair = new TriggerHairFilter();
        public TimeProvider Clock { get; set; } = TimeProvider.System;
        private long pressTimestamp;
        internal double ElapsedMilliseconds => Clock.GetElapsedTime(pressTimestamp).TotalMilliseconds;

        internal void StartTimer()
        {
            pressTimestamp = Clock.GetTimestamp();
        }

        public void ResetStageState()
        {
            Stage = DstState.NoPress;
            Buttons = ActiveZoneButtons.None;
            pressTimestamp = 0;
            Hair.Reset();
        }

        internal void Soft(bool pressed)
        {
            if (pressed) Buttons |= ActiveZoneButtons.SoftPull;
            else Buttons &= ~ActiveZoneButtons.SoftPull;
        }

        internal void Full(bool pressed)
        {
            if (pressed) Buttons |= ActiveZoneButtons.FullPull;
            else Buttons &= ~ActiveZoneButtons.FullPull;
        }
    }

    public static class DualStageEvaluator
    {
        public static ActiveZoneButtons ProcessCurrentStage(DualStageMode mode, double axisNorm,
            bool fullPullClick, bool forceHipTime, double skipDelayMs, DualStageEvaluatorState state,
            bool hairTrigger = false, float position = 0)
        {
            return Evaluate(mode, axisNorm > 0, fullPullClick, forceHipTime, skipDelayMs,
                state, state.ElapsedMilliseconds, hairTrigger, position);
        }

        // The elapsed-time argument also lets replay callers use their own monotonic
        // clock. The wrapper uses monotonic timestamps from TimeProvider in the live mapper.
        internal static ActiveZoneButtons Evaluate(DualStageMode mode, bool aboveThreshold,
            bool full, bool forceDelay, double skipDelayMs, DualStageEvaluatorState state,
            double elapsedMs, bool hairTrigger = false, float position = 0)
        {
            bool SoftPressed()
            {
                return hairTrigger ? state.Hair.IsPressed(position,
                    state.Stage != DualStageEvaluatorState.DstState.NoPress &&
                    state.Stage != DualStageEvaluatorState.DstState.QuickSoftTap) : aboveThreshold;
            }

            switch (state.Stage)
            {
                case DualStageEvaluatorState.DstState.NoPress:
                    if (SoftPressed())
                    {
                        if (mode == DualStageMode.MaySkip || mode == DualStageMode.MustSkip)
                        {
                            state.Stage = DualStageEvaluatorState.DstState.PressStart;
                            state.StartTimer();
                        }
                        else if (mode == DualStageMode.MaySkipR || mode == DualStageMode.MustSkipR)
                        {
                            state.Stage = DualStageEvaluatorState.DstState.PressStartResp;
                            state.StartTimer();
                            state.Soft(true);
                        }
                        else
                        {
                            state.Stage = DualStageEvaluatorState.DstState.SoftPress;
                            state.Soft(true);
                        }
                    }
                    else state.Soft(false);
                    break;
                case DualStageEvaluatorState.DstState.PressStart:
                    if (!SoftPressed())
                    {
                        state.Stage = DualStageEvaluatorState.DstState.QuickSoftTap;
                        state.Soft(true);
                    }
                    else if (full && (!forceDelay || elapsedMs >= skipDelayMs))
                    {
                        state.Stage = DualStageEvaluatorState.DstState.QuickFullPress;
                        state.Full(true);
                    }
                    else if (elapsedMs >= skipDelayMs)
                    {
                        state.Stage = DualStageEvaluatorState.DstState.SoftPress;
                        state.StartTimer();
                        state.Soft(true);
                    }
                    break;
                case DualStageEvaluatorState.DstState.PressStartResp:
                    if (!SoftPressed())
                    {
                        state.Stage = DualStageEvaluatorState.DstState.NoPress;
                        state.Soft(false);
                    }
                    else if (full && (!forceDelay || elapsedMs >= skipDelayMs))
                    {
                        state.Stage = DualStageEvaluatorState.DstState.QuickFullPress;
                        state.Soft(false);
                        state.Full(true);
                    }
                    else
                    {
                        if (elapsedMs >= skipDelayMs) state.Stage = DualStageEvaluatorState.DstState.SoftPress;
                        state.Soft(true);
                    }
                    break;
                case DualStageEvaluatorState.DstState.QuickSoftTap:
                    state.Stage = DualStageEvaluatorState.DstState.NoPress;
                    state.Soft(false);
                    break;
                case DualStageEvaluatorState.DstState.QuickFullPress:
                    if (!full)
                    {
                        state.Stage = DualStageEvaluatorState.DstState.QuickFullRelease;
                        state.Full(false);
                    }
                    else state.Full(true);
                    break;
                case DualStageEvaluatorState.DstState.QuickFullRelease:
                    if (!SoftPressed()) state.Stage = DualStageEvaluatorState.DstState.NoPress;
                    else if (full)
                    {
                        state.Stage = DualStageEvaluatorState.DstState.QuickFullPress;
                        state.Full(true);
                    }
                    break;
                case DualStageEvaluatorState.DstState.SoftPress:
                    if (!SoftPressed())
                    {
                        state.Soft(false);
                        state.Stage = DualStageEvaluatorState.DstState.NoPress;
                    }
                    else if (mode == DualStageMode.NoSkip || mode == DualStageMode.MaySkip || mode == DualStageMode.MaySkipR)
                    {
                        state.Soft(true);
                        if (full)
                        {
                            state.Stage = DualStageEvaluatorState.DstState.DelayFullPress;
                            state.Full(true);
                        }
                    }
                    else if (mode == DualStageMode.NoSkipExclusive)
                    {
                        // The upstream code releases soft on every SoftPress poll.
                        // Our stated deviation implements the README's held soft stage.
                        state.Soft(!full);
                        if (full)
                        {
                            state.Stage = DualStageEvaluatorState.DstState.ExclFullPress;
                            state.Full(true);
                        }
                    }
                    else state.Soft(true);
                    break;
                case DualStageEvaluatorState.DstState.DelayFullPress:
                    if (!full)
                    {
                        state.Stage = DualStageEvaluatorState.DstState.SoftPress;
                        state.Full(false);
                    }
                    else state.Full(true);
                    state.Soft(true);
                    break;
                case DualStageEvaluatorState.DstState.ExclFullPress:
                    if (!full)
                    {
                        state.Stage = DualStageEvaluatorState.DstState.SoftPress;
                        state.Full(false);
                        state.Soft(true);
                    }
                    else state.Full(true);
                    break;
                default:
                    state.ResetStageState();
                    break;
            }

            return state.Buttons;
        }
    }
}
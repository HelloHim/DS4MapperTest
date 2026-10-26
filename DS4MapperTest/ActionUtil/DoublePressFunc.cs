using System.Collections.Generic;
using System.Diagnostics;
using DS4MapperTest.MapperUtil;

namespace DS4MapperTest.ActionUtil
{
    // Double press, following JoyShockMapper's DblPressStart/DblPressNoPress/DblPressNoPressTap
    // states (src/DigitalButton.cpp, https://github.com/Electronicks/JoyShockMapper, MIT
    // licence): the second press of a double press belongs to it alone (it claims the press,
    // so the button's other funcs do not run for it), and a tap on the button waits for the
    // window to pass (ButtonAction defers it).
    public class DoublePressFunc : ActionFunc
    {
        public const int DEFAULT_TAP_WINDOW_MS = 150;
        public const int FIRST_PRESS_LIMIT_DEFAULT = 0;

        // JoyShockMapper's MAGIC_TAP_DURATION: after a short press is let go the button stays
        // in its tap state until a poll has seen more than this; a press in that time is a
        // plain press that cannot start a double press.
        private const int TAP_STATE_MS = 40;

        private enum TapStatus : uint
        {
            Inactive,
            FirstPress,
            WaitingForSecondPress,
            SecondPress,
            // A press that cannot be the first of a double press (see TAP_STATE_MS).
            PlainPress,
        }

        private bool status;
        private int durationMs = DEFAULT_TAP_WINDOW_MS;
        public int DurationMs { get => durationMs; set => durationMs = value; }

        // 0: the window always starts at the first release (the app's original behaviour).
        // Otherwise a first press held longer than this (JoyShockMapper's HOLD_PRESS_TIME,
        // which the text writes) counts the window from the start of that press instead.
        private int firstPressLimitMs = FIRST_PRESS_LIMIT_DEFAULT;
        public int FirstPressLimitMs { get => firstPressLimitMs; set => firstPressLimitMs = value; }

        // Set only when an old profile saved Interruptable as off on this activator; it is
        // folded into the regular press by ButtonAction.MigrateLegacyInterruptable.
        public bool LegacyNonInterruptable;

        // Time since the first release, plus windowOffsetMs when the window started at the
        // first press instead.
        private readonly Stopwatch elapsed = new Stopwatch();
        private long windowOffsetMs;

        // Time since the button entered its tap state (TAP_STATE_MS).
        private readonly Stopwatch tapState = new Stopwatch();

        private TapStatus currentTapStatus;
        private bool toggledOn;

        public DoublePressFunc()
        {
            canPressInterrupt = true;
            canClaimPress = true;
        }

        public DoublePressFunc(DoublePressFunc srcFunc)
        {
            srcFunc.CopyTo(this);
            durationMs = srcFunc.durationMs;
            firstPressLimitMs = srcFunc.firstPressLimitMs;
            toggleEnabled = srcFunc.toggleEnabled;
            canPressInterrupt = true;
            canClaimPress = true;
            LegacyNonInterruptable = srcFunc.LegacyNonInterruptable;
        }

        // True while the window for a second press is open.
        public bool IsWaitingForSecondPress =>
            currentTapStatus == TapStatus.WaitingForSecondPress && WindowMs <= durationMs;

        private long WindowMs => elapsed.ElapsedMilliseconds + windowOffsetMs;

        public override void PrepareState(Mapper mapper, ActionFunc secondFunc)
        {
            base.PrepareState(mapper, secondFunc);
            if (secondFunc is DoublePressFunc tempFunc)
            {
                currentTapStatus = tempFunc.currentTapStatus;
            }
        }

        public override void Prepare(Mapper mapper, bool state, ActionFuncStateData stateData)
        {
            if (status == state) return;

            status = state;
            activeEvent = true;
            if (status) HandlePress();
            else HandleRelease(stateData?.elapsed.ElapsedMilliseconds ?? 0);
        }

        // A toggled double press keeps its outputs on between double presses.
        private bool HeldByToggle => toggleEnabled && toggledOn;

        private void HandlePress()
        {
            if (currentTapStatus == TapStatus.WaitingForSecondPress && WindowMs <= durationMs)
            {
                currentTapStatus = TapStatus.SecondPress;
                elapsed.Reset();
                tapState.Reset();
                if (toggleEnabled)
                {
                    // JoyShockMapper "N,N = ^K\": each double press flips the toggle.
                    // Turning off keeps the func active with its outputs up until the
                    // release.
                    toggledOn = !toggledOn;
                }

                active = true;
                outputActive = !toggleEnabled || toggledOn;
                finished = false;
                claimsPress = true;
                return;
            }

            // After a short first press whose window ran out, the button goes through its tap
            // state (DblPressNoPressTap -> TapPress) before it can start a new pair; so it does
            // straight after a short second press or plain press.
            bool inTapState = currentTapStatus == TapStatus.WaitingForSecondPress
                ? windowOffsetMs == 0 && WindowMs <= durationMs + 1 + TAP_STATE_MS + 1
                : tapState.IsRunning && tapState.ElapsedMilliseconds <= TAP_STATE_MS + 1;

            currentTapStatus = inTapState ? TapStatus.PlainPress : TapStatus.FirstPress;
            elapsed.Reset();
            tapState.Reset();
            windowOffsetMs = 0;
            active = outputActive = HeldByToggle;
            finished = false;
        }

        private void HandleRelease(long pressMs)
        {
            bool longPress = firstPressLimitMs > 0 && pressMs > firstPressLimitMs;
            switch (currentTapStatus)
            {
                case TapStatus.FirstPress:
                    currentTapStatus = TapStatus.WaitingForSecondPress;
                    elapsed.Restart();
                    windowOffsetMs = longPress ? pressMs : 0;
                    active = outputActive = HeldByToggle;
                    finished = false;
                    break;
                case TapStatus.SecondPress:
                    elapsed.Reset();
                    currentTapStatus = TapStatus.Inactive;
                    claimsPress = false;
                    if (!longPress) tapState.Restart();
                    if (!HeldByToggle)
                    {
                        active = outputActive = false;
                        finished = true;
                    }
                    break;
                case TapStatus.PlainPress:
                    currentTapStatus = TapStatus.Inactive;
                    if (!longPress) tapState.Restart();
                    active = outputActive = HeldByToggle;
                    break;
                default:
                    active = outputActive = HeldByToggle;
                    break;
            }
        }

        public override void Event(Mapper mapper, ActionFuncStateData stateData)
        {
        }

        public override void Release(Mapper mapper)
        {
            status = false;
            active = outputActive = false;
            activeEvent = false;
            finished = false;
            claimsPress = false;
            elapsed.Reset();
            tapState.Reset();
            windowOffsetMs = 0;
            currentTapStatus = TapStatus.Inactive;
            toggledOn = false;
        }

        public override bool IsToggledOn => toggleEnabled && toggledOn;

        public override void ClearToggle()
        {
            toggledOn = false;
            active = outputActive = false;
            finished = true;
        }

        public void Reset()
        {
            currentTapStatus = TapStatus.Inactive;
            elapsed.Reset();
            tapState.Reset();
            windowOffsetMs = 0;
        }

        public override string Describe(Mapper mapper)
        {
            List<string> descriptions = new List<string>();
            foreach (OutputActionData data in outputActions)
            {
                descriptions.Add(data.Describe(mapper));
            }

            return descriptions.Count > 0 ? $"DP({string.Join(", ", descriptions)})" : "";
        }

        public override string DescribeOutputActions(Mapper mapper)
        {
            List<string> descriptions = new List<string>();
            foreach (OutputActionData data in outputActions)
            {
                descriptions.Add(data.Describe(mapper));
            }

            return descriptions.Count > 0 ? string.Join(", ", descriptions) : "Unbound";
        }
    }
}

using System.Collections.Generic;
using System.Diagnostics;
using DS4MapperTest.MapperUtil;

namespace DS4MapperTest.ActionUtil
{
    public class DoublePressFunc : ActionFunc
    {
        public const int DEFAULT_TAP_WINDOW_MS = 150;

        private enum TapStatus : uint
        {
            Inactive,
            FirstPress,
            WaitingForSecondPress,
            SecondPress,
        }

        private bool status;
        private int durationMs = DEFAULT_TAP_WINDOW_MS;
        public int DurationMs { get => durationMs; set => durationMs = value; }

        // Set only when an old profile saved Interruptable as off on this activator; it is
        // folded into the regular press by ButtonAction.MigrateLegacyInterruptable.
        public bool LegacyNonInterruptable;

        // The window begins on the first release, so a longer first tap does
        // not steal time from the configured second-tap window.
        private readonly Stopwatch elapsed = new Stopwatch();
        private TapStatus currentTapStatus;
        private bool toggledOn;

        public DoublePressFunc()
        {
            canPressInterrupt = true;
        }

        public DoublePressFunc(DoublePressFunc srcFunc)
        {
            srcFunc.CopyTo(this);
            durationMs = srcFunc.durationMs;
            toggleEnabled = srcFunc.toggleEnabled;
            canPressInterrupt = true;
            LegacyNonInterruptable = srcFunc.LegacyNonInterruptable;
        }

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
            else HandleRelease();
        }

        // A toggled double press keeps its outputs on between double presses.
        private bool HeldByToggle => toggleEnabled && toggledOn;

        private void HandlePress()
        {
            if (currentTapStatus == TapStatus.WaitingForSecondPress &&
                elapsed.ElapsedMilliseconds <= durationMs)
            {
                currentTapStatus = TapStatus.SecondPress;
                elapsed.Reset();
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
            }
            else
            {
                // This is a first press, or the old window expired and this
                // press must become the new first tap.
                currentTapStatus = TapStatus.FirstPress;
                elapsed.Reset();
                active = outputActive = HeldByToggle;
                finished = false;
            }
        }

        private void HandleRelease()
        {
            switch (currentTapStatus)
            {
                case TapStatus.FirstPress:
                    currentTapStatus = TapStatus.WaitingForSecondPress;
                    elapsed.Restart();
                    active = outputActive = HeldByToggle;
                    finished = false;
                    break;
                case TapStatus.SecondPress:
                    elapsed.Reset();
                    currentTapStatus = TapStatus.Inactive;
                    if (!HeldByToggle)
                    {
                        active = outputActive = false;
                        finished = true;
                    }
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
            elapsed.Reset();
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

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DS4MapperTest.MapperUtil;

namespace DS4MapperTest.ActionUtil
{
    public class HoldPressFunc : ActionFunc
    {
        public const int DEFAULT_DURATION_MS = 450;

        // What a Hold Press made in the editor starts at: JSM's HOLD_PRESS_TIME and TURBO_PERIOD. The
        // loader default above stays 450 so a saved profile that left the time out keeps its hold time.
        public const int EDITOR_DEFAULT_DURATION_MS = 150;
        public const int EDITOR_DEFAULT_TURBO_MS = 80;

        public static HoldPressFunc CreateForEditor()
        {
            return new HoldPressFunc { DurationMs = EDITOR_DEFAULT_DURATION_MS, TurboDurationMs = EDITOR_DEFAULT_TURBO_MS };
        }

        private bool status;

        // Toggle only: whether the outputs are toggled on. Each hold flips it.
        private bool toggledOn;
        public override bool IsToggledOn => toggleEnabled && toggledOn;

        public override void ClearToggle()
        {
            toggledOn = false;
            active = false;
            outputActive = false;
            finished = true;
        }

        private int durationMs = DEFAULT_DURATION_MS;
        public int DurationMs { get => durationMs; set => durationMs = value; }

        // Set only when an old profile saved Interruptable as off on this activator; it is
        // folded into the regular press by ButtonAction.MigrateLegacyInterruptable.
        public bool LegacyNonInterruptable;

        private bool waited;

        private bool turboEnabled;
        public bool TurboEnabled { get => turboEnabled; set => turboEnabled = value; }

        private int turboDurationMs;
        public int TurboDurationMs { get => turboDurationMs; set => turboDurationMs = value; }

        // !K_ (instant tap on hold): when the hold time passes, the outputs get one short tap
        // (down, then up after INSTANT_TAP_MS) instead of being held until the release.
        public const int INSTANT_TAP_MS = 40;
        private bool instantTap;
        public bool InstantTap { get => instantTap; set => instantTap = value; }

        // JoyShockMapper turbo (K+, ActiveHoldPress in DigitalButton.cpp): from the hold,
        // each TURBO_PERIOD (TurboDurationMs) starts by letting the outputs go and presses
        // them again once more than 40 ms (MAGIC_INSTANT_DURATION) of the period have
        // passed. The counters follow JoyShockMapper's arithmetic on the press time.
        private const float TURBO_LIFT_MS = 40f;
        private int turboApplies;
        private int turboReleases;
        private int turboPendingPresses;
        // The poll the hold fires in only applies the first lift, as JoyShockMapper's
        // OnEntry does; the period checks start with the next poll.
        private bool turboEntryPoll;

        public HoldPressFunc()
        {
            canPressInterrupt = true;
        }

        public HoldPressFunc(HoldPressFunc srcFunc)
        {
            srcFunc.CopyTo(this);

            canPressInterrupt = true;
            LegacyNonInterruptable = srcFunc.LegacyNonInterruptable;
            durationMs = srcFunc.durationMs;
            turboEnabled = srcFunc.turboEnabled;
            turboDurationMs = srcFunc.turboDurationMs;
            instantTap = srcFunc.instantTap;
        }

        public override void Prepare(Mapper mapper, bool state, ActionFuncStateData stateData)
        {
            if (this.status != state)
            {
                this.status = state;
                waited = false;
                activeEvent = true;

                if (status)
                {
                    // A toggle changes when the hold fires, never at the press.
                    finished = false;
                }
                else
                {
                    if (!toggleEnabled || !toggledOn)
                    {
                        active = false;
                        outputActive = active;
                        finished = true;
                    }
                    else
                    {
                        // Toggled on: stays on after the release.
                        active = true;
                        finished = false;
                    }

                    if (!active)
                    {
                        ResetTurbo();
                    }
                }
            }

            CheckHold(stateData);
        }

        // The hold fires once per press. Called from Prepare while the func is a candidate
        // and from Event once it is active: a toggled-on hold is already active when the
        // button is pressed again, and only that second hold turns it off.
        private void CheckHold(ActionFuncStateData stateData)
        {
            if (status && !finished && !waited)
            {
                if (stateData.elapsed.ElapsedMilliseconds >= durationMs)
                {
                    waited = true;
                    active = true;
                    activeEvent = true;
                    if (toggleEnabled)
                    {
                        // JoyShockMapper ^K_: each hold flips the toggle. A hold that turns it
                        // off keeps the func active with its outputs up until the release.
                        toggledOn = !toggledOn;
                    }

                    outputActive = !toggleEnabled || toggledOn;
                    if (turboEnabled && outputActive)
                    {
                        // The first turbo event: the outputs go up and their press waits
                        // for the lift to end.
                        outputActive = false;
                        turboApplies = 1;
                        turboReleases = 0;
                        turboPendingPresses = 1;
                        turboEntryPoll = true;
                    }
                }
            }
        }

        public override void Event(Mapper mapper, ActionFuncStateData stateData)
        {
            if (stateData != null)
            {
                CheckHold(stateData);
            }

            if (toggleEnabled && !toggledOn)
            {
                outputActive = false;
                activeEvent = false;
                return;
            }

            if (instantTap && !turboEnabled && !toggleEnabled)
            {
                outputActive = active && status && stateData != null &&
                    stateData.elapsed.ElapsedMilliseconds < durationMs + INSTANT_TAP_MS;
                activeEvent = false;
                return;
            }

            if (!turboEnabled)
            {
                outputActive = active;
            }
            else if (!active)
            {
                ResetTurbo();
                outputActive = false;
            }
            else if (turboEntryPoll)
            {
                turboEntryPoll = false;
            }
            else if (status && waited && stateData != null)
            {
                // ActiveHoldPress::Pressed: a new period lifts the outputs and queues
                // their press; the queued presses fire once more than 40 ms of the
                // current period have passed.
                float elapsedMs = stateData.elapsed.ElapsedMilliseconds;
                float holdMs = durationMs;
                float periodMs = turboDurationMs;
                if (MathF.Floor((elapsedMs - holdMs) / periodMs) >= turboApplies)
                {
                    outputActive = false;
                    turboPendingPresses++;
                    turboApplies++;
                }

                if (elapsedMs > holdMs + turboReleases * periodMs + TURBO_LIFT_MS)
                {
                    if (turboPendingPresses > 0)
                    {
                        outputActive = true;
                        turboPendingPresses = 0;
                    }

                    turboReleases++;
                }
            }

            activeEvent = false;
        }

        private void ResetTurbo()
        {
            turboApplies = 0;
            turboReleases = 0;
            turboPendingPresses = 0;
            turboEntryPoll = false;
        }

        public override void Release(Mapper mapper)
        {
            status = false;
            active = false;
            outputActive = active;
            activeEvent = false;
            waited = false;
            finished = false;
            toggledOn = false;
            ResetTurbo();
        }

        public override string Describe(Mapper mapper)
        {
            string result = "";
            List<string> tempList = new List<string>();
            foreach (OutputActionData data in outputActions)
            {
                tempList.Add(data.Describe(mapper));
            }

            if (tempList.Count > 0)
            {
                result = $"H({string.Join(", ", tempList)})";
            }

            return result;
        }

        public override string DescribeOutputActions(Mapper mapper)
        {
            string result = "";
            List<string> tempList = new List<string>();
            foreach (OutputActionData data in outputActions)
            {
                tempList.Add(data.Describe(mapper));
            }

            if (tempList.Count > 0)
            {
                result = $"{string.Join(", ", tempList)}";
            }
            else
            {
                result = "Unbound";
            }

            return result;
        }
    }
}

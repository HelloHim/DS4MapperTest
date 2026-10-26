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

        private Stopwatch turboStopwatch = new Stopwatch();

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

                    if (!active && turboEnabled && turboStopwatch.IsRunning)
                    {
                        turboStopwatch.Reset();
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
                        turboStopwatch.Restart();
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

            if (!turboEnabled)
            {
                outputActive = active;
            }
            else
            {
                if (active)
                {
                    if (turboStopwatch.ElapsedMilliseconds >= turboDurationMs)
                    {
                        // Make state change occur
                        turboStopwatch.Restart();
                        outputActive = !outputActive;
                    }
                }
                else if (!active)
                {
                    turboStopwatch.Reset();
                    outputActive = false;
                }
            }

            activeEvent = false;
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
            if (turboEnabled && turboStopwatch.IsRunning)
            {
                turboStopwatch.Reset();
            }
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

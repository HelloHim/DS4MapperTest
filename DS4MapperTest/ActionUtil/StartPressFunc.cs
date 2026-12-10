using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DS4MapperTest.MapperUtil;

namespace DS4MapperTest.ActionUtil
{
    public class StartPressFunc : ActionFunc
    {
        private const int DEFAULT_DURATION_MS = 40;

        private bool status;

        // Toggle only: whether the outputs are toggled on. Each press flips it.
        private bool toggledOn;
        public override bool IsToggledOn => Latching && toggledOn;

        public override void ClearToggle()
        {
            toggledOn = false;
            active = false;
            outputActive = false;
            finished = true;
        }

        private int durationMs = DEFAULT_DURATION_MS;
        public int DurationMs
        {
            get => durationMs;
            set => durationMs = value;
        }

        private bool waited;

        public const int DEFAULT_TURBO_DURATION_MS = 80;

        // !K+ (instant turbo): from the press until the release, a short tap (DurationMs, down then
        // up) at the start of every TurboDurationMs, and the outputs up for the rest of the period.
        // It starts at the press and lets go the moment the button is released.
        private bool turboEnabled;
        public bool TurboEnabled { get => turboEnabled; set => turboEnabled = value; }

        private int turboDurationMs = DEFAULT_TURBO_DURATION_MS;
        public int TurboDurationMs { get => turboDurationMs; set => turboDurationMs = value; }

        // A toggled instant press latches; with turbo on the toggle is only the spelling (^!K+) and
        // the outputs follow the button, so nothing is left held after the release.
        private bool Latching => toggleEnabled && !turboEnabled;


        public StartPressFunc()
        {
        }

        public StartPressFunc(StartPressFunc srcFunc)
        {
            srcFunc.CopyTo(this);

            durationMs = srcFunc.durationMs;
            turboEnabled = srcFunc.turboEnabled;
            turboDurationMs = srcFunc.turboDurationMs;
        }

        private void TurboStep(ActionFuncStateData stateData)
        {
            if (!status || finished || stateData == null)
            {
                return;
            }

            // A period shorter than the tap would never let the key up.
            int period = Math.Max(turboDurationMs, durationMs + 1);
            active = true;
            outputActive = stateData.elapsed.ElapsedMilliseconds % period < durationMs;
        }

        public override void Prepare(Mapper mapper, bool state,
            ActionFuncStateData stateData)
        {
            if (this.status != state)
            {
                this.status = state;
                waited = false;
                activeEvent = true;


                if (status)
                {
                    if (!Latching)
                    {
                        active = false;
                        outputActive = false;
                        finished = false;
                    }
                    else
                    {
                        // A toggled start press is on from one press to the next, like a
                        // toggled regular press; its duration does not apply. Turning off
                        // keeps the func active with its outputs up until the release.
                        toggledOn = !toggledOn;
                        waited = true;
                        active = true;
                        outputActive = toggledOn;
                        finished = false;
                    }
                }
                else
                {
                    if (!Latching || !toggledOn)
                    {
                        // End Func
                        active = false;
                        outputActive = active;
                        finished = true;
                    }
                }
            }

            if (turboEnabled)
            {
                TurboStep(stateData);
                return;
            }

            if (status && !finished && !waited)
            {
                if (stateData.elapsed.ElapsedMilliseconds <= durationMs)
                {
                    active = true;
                    outputActive = true;
                    activeEvent = true;
                    finished = false;
                }
                else
                {
                    waited = true;

                    if (!Latching)
                    {
                        // Event passed
                        active = false;
                        outputActive = false;
                        finished = true;
                    }
                }
            }
        }

        public override void Event(Mapper mapper, ActionFuncStateData stateData)
        {
            if (turboEnabled)
            {
                TurboStep(stateData);
                return;
            }

            if (status && !finished && !waited)
            {
                if (stateData.elapsed.ElapsedMilliseconds > durationMs)
                {
                    waited = true;

                    // Only change state if Toggle is not in use
                    if (!Latching)
                    {
                        active = false;
                        outputActive = false;
                        finished = true;
                    }
                }
            }
        }

        public override void Release(Mapper mapper)
        {
            status = false;
            active = false;
            outputActive = false;
            activeEvent = false;
            waited = false;
            finished = false;
            toggledOn = false;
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

                result = $"S({string.Join(", ", tempList)})";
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

            return result;
        }
    }
}

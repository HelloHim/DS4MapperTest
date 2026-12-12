using System;
using System.Collections.Generic;
using DS4MapperTest.MapperUtil;

namespace DS4MapperTest.ActionUtil
{
    public class SimultaneousPressFunc : ActionFunc
    {
        // JoyShockMapper's SIM_PRESS_WINDOW default
        public const int DEFAULT_SIM_PRESS_MS = 50;

        private bool status;
        private JoypadActionCodes triggerButton;

        public JoypadActionCodes TriggerButton
        {
            get => triggerButton;
            set => triggerButton = value;
        }

        private int simultaneousPressTimeMs = DEFAULT_SIM_PRESS_MS;
        public int SimultaneousPressTimeMs { get => simultaneousPressTimeMs; set => simultaneousPressTimeMs = value; }

        // Set only when an old profile saved Interruptable as off on this activator; it is
        // folded into the regular press by ButtonAction.MigrateLegacyInterruptable.
        public bool LegacyNonInterruptable;

        // Whether the trigger button has already been resolved for this
        // press: either it matched (simMatched) or the window ran out.
        private bool waited;
        private bool simMatched;

        public SimultaneousPressFunc()
        {
            canPressInterrupt = true;
            canClaimPress = true;
        }

        public SimultaneousPressFunc(SimultaneousPressFunc srcFunc)
        {
            srcFunc.CopyTo(this);
            triggerButton = srcFunc.triggerButton;
            simultaneousPressTimeMs = srcFunc.simultaneousPressTimeMs;
            canPressInterrupt = true;
            canClaimPress = true;
            LegacyNonInterruptable = srcFunc.LegacyNonInterruptable;
        }

        public override void Prepare(Mapper mapper, bool state, ActionFuncStateData stateData)
        {
            if (status != state)
            {
                status = state;
                activeEvent = true;

                if (status)
                {
                    waited = false;
                    simMatched = false;
                    claimsPress = false;
                    active = false;
                    outputActive = false;
                    finished = false;
                }
                else
                {
                    active = false;
                    outputActive = false;
                    finished = true;
                    waited = false;
                    simMatched = false;
                    claimsPress = false;
                }
            }

            if (status && !waited)
            {
                // JoyShockMapper (WaitSim) pairs two buttons only while both are still
                // waiting: the second press must come within the window of the first,
                // whichever came first. A partner held from long before does not pair.
                long ownMs = stateData?.elapsed.ElapsedMilliseconds ?? 0;
                if (mapper.IsButtonActive(triggerButton) &&
                    mapper.TryGetButtonPressAgeMs(triggerButton, out long partnerMs) &&
                    Math.Abs(ownMs - partnerMs) <= simultaneousPressTimeMs)
                {
                    waited = true;
                    simMatched = true;
                    active = true;
                    outputActive = true;
                    claimsPress = true;
                }
                else if (ownMs > simultaneousPressTimeMs)
                {
                    // Window expired with no matching press; let the regular
                    // press win.
                    waited = true;
                    simMatched = false;
                    active = false;
                    outputActive = false;
                    finished = true;
                }
            }
        }

        public override void Event(Mapper mapper, ActionFuncStateData stateData)
        {
            if (status && simMatched && !mapper.IsButtonActive(triggerButton))
            {
                // The trigger button let go first; the combo ends here and
                // does not re-arm until this button is released and pressed
                // again.
                active = false;
                outputActive = false;
                finished = true;
            }

            activeEvent = false;
        }

        public override void Release(Mapper mapper)
        {
            status = false;
            claimsPress = false;
            active = false;
            outputActive = false;
            activeEvent = false;
            finished = false;
            waited = false;
            simMatched = false;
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
                result = $"Sim({string.Join(", ", tempList)})";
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

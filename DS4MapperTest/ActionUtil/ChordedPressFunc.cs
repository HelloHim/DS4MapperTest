using System;
using System.Collections.Generic;
using DS4MapperTest.MapperUtil;

namespace DS4MapperTest.ActionUtil
{
    public class ChordedPressFunc : ActionFunc
    {
        private bool inputStatus;
        private JoypadActionCodes triggerButton;
        private bool chordActive;

        public const int DEFAULT_TURBO_DURATION_MS = 80;

        // K+ on a chord: while the chord is held the outputs are down for TurboDurationMs, up for
        // TurboDurationMs, and so on from the press; they go up the moment the input is released.
        private bool turboEnabled;
        public bool TurboEnabled { get => turboEnabled; set => turboEnabled = value; }

        private int turboDurationMs = DEFAULT_TURBO_DURATION_MS;
        public int TurboDurationMs { get => turboDurationMs; set => turboDurationMs = value; }

        public JoypadActionCodes TriggerButton
        {
            get => triggerButton;
            set => triggerButton = value;
        }

        public ChordedPressFunc()
        {
            onChorded = true;
        }

        public ChordedPressFunc(ChordedPressFunc secondFunc)
        {
            onChorded = true;
            secondFunc.CopyTo(this);
            triggerButton = secondFunc.triggerButton;
            turboEnabled = secondFunc.turboEnabled;
            turboDurationMs = secondFunc.turboDurationMs;
        }

        // True when the trigger is held as the input is pressed, so this press belongs
        // to the chord (ButtonAction.ClaimChordedPress). Unbound never claims.
        public bool ClaimsPress(Mapper mapper)
        {
            return triggerButton != JoypadActionCodes.Empty &&
                mapper.IsButtonActive(triggerButton);
        }

        public override void Prepare(Mapper mapper, bool state,
            ActionFuncStateData stateData)
        {
            if (inputStatus != state)
            {
                inputStatus = state;
                activeEvent = true;

                if (inputStatus)
                {
                    bool triggerActive = mapper.IsButtonActive(triggerButton);
                    chordActive = triggerActive;
                    active = chordActive;
                    finished = false;
                    outputActive = active;
                }
                else
                {
                    chordActive = false;
                    active = false;
                    finished = true;
                    outputActive = active;
                }
            }
        }

        public override void Event(Mapper mapper, ActionFuncStateData stateData)
        {
            if (inputStatus)
            {
                // A chord keeps its outputs until the input is released, even when
                // the trigger is let go first. Unbound still re-reads its trigger.
                bool stillActive = triggerButton == JoypadActionCodes.Empty
                    ? mapper.IsButtonActive(triggerButton)
                    : chordActive;
                if (stillActive)
                {
                    active = true;
                    outputActive = active;
                    if (turboEnabled && stateData != null)
                    {
                        int phase = Math.Max(turboDurationMs, 1);
                        outputActive = (stateData.elapsed.ElapsedMilliseconds / phase) % 2 == 0;
                    }

                    finished = false;
                }
                else
                {
                    active = false;
                    outputActive = active;
                    finished = true;
                }
            }
            else
            {
                active = false;
                outputActive = active;
                finished = true;
                chordActive = false;
            }

            activeEvent = false;
        }

        public override void Release(Mapper mapper)
        {
            inputStatus = false;
            active = false;
            outputActive = active;
            activeEvent = false;
            finished = true;
            chordActive = false;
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

                result = $"Chord({string.Join(", ", tempList)})";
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

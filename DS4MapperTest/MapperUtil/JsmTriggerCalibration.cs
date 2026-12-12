// CALIBRATE_TRIGGERS of JoyShockMapper-CC: main.cpp calibrateTriggers (lines 308 to 424) at
// https://github.com/evan1mclean/JSM_custom_curve (no licence file), commit 0ace2daec59816d35e2859dcf2b2fc27d5958863.
// The same steps in the same order; the console prompts are the Message, and JoyShockMapper's TICK_TIME changes (100 ms while it waits
// for the player, 40 ms while the trigger is pressed through its range) are the step interval, counted in poll time.
using DS4MapperTest.TriggerActions;
using System;

namespace DS4MapperTest.MapperUtil
{
    public sealed class JsmTriggerCalibration
    {
        private int step;
        private double tickMs = 100.0;
        private double accumulatedMs;

        public bool Active => step != 0;

        // What to tell the player now (JoyShockMapper prints it to its console).
        public string Message { get; private set; } = string.Empty;

        // The effects to send while the calibration runs (a segment of full force that starts where the calibration is up to).
        public AdaptiveTriggerSetting LeftEffect { get; private set; }
        public AdaptiveTriggerSetting RightEffect { get; private set; }

        // The result, in trigger units, once Completed is true.
        public int LeftOffset { get; private set; }
        public int LeftRange { get; private set; }
        public int RightOffset { get; private set; }
        public int RightRange { get; private set; }
        public bool Completed { get; private set; }

        public void Start()
        {
            step = 1;
            tickMs = 100.0;
            accumulatedMs = 0.0;
            Completed = false;
            Message = string.Empty;
        }

        public void Abandon(string message = "Calibration abandoned.")
        {
            step = 0;
            Message = message;
        }

        // One poll. Positions are 0 to 1; the buttons are the D-pad down (right trigger step), the south face button (left trigger
        // step) and HOME (abandon). 'elapsedMs' is the poll's time.
        public void Update(double elapsedMs, float leftPosition, float rightPosition, bool dpadDown, bool south, bool home)
        {
            if (step == 0) return;
            if (home)
            {
                Abandon();
                return;
            }

            // The steps that only wait for a button or print run every poll; the ones that move the effect run on the tick.
            switch (step)
            {
                case 1:
                    Message = "Softly press on the right trigger until you just feel the resistance, then press D-pad down to go on, or HOME to abandon.";
                    tickMs = 100.0;
                    RightEffect = Segment(0);
                    step = 2;
                    return;
                case 2:
                    if (dpadDown) step = 3;
                    return;
                case 6:
                    Message = "Softly press on the left trigger until you just feel the resistance, then press the south button (cross) to go on, or HOME to abandon.";
                    tickMs = 100.0;
                    LeftEffect = Segment(0);
                    step = 7;
                    return;
                case 7:
                    if (south) step = 8;
                    return;
                case 11:
                    Message = "Your triggers have been calibrated. The offsets and ranges are saved in the profile.";
                    step = 0;
                    Completed = true;
                    return;
            }

            accumulatedMs += elapsedMs;
            if (accumulatedMs < tickMs) return;
            accumulatedMs -= tickMs;
            if (accumulatedMs > tickMs) accumulatedMs = 0.0;

            int rightValue = (int)(rightPosition * 255.0f);
            int leftValue = (int)(leftPosition * 255.0f);
            switch (step)
            {
                case 3:
                    if (rightValue > 0)
                    {
                        RightOffset = RightEffect.Start;
                        tickMs = 40.0;
                        step = 4;
                    }

                    RightEffect = Segment(RightEffect.Start + 1);
                    break;
                case 4:
                    if (rightValue > 240)
                    {
                        tickMs = 100.0;
                        step = 5;
                    }

                    RightEffect = Segment(RightEffect.Start + 1);
                    break;
                case 5:
                    if (rightValue == 255)
                    {
                        step = 6;
                        RightRange = RightEffect.Start - RightOffset;
                    }

                    RightEffect = Segment(RightEffect.Start + 1);
                    break;
                case 8:
                    if (leftValue > 0)
                    {
                        LeftOffset = LeftEffect.Start;
                        tickMs = 40.0;
                        step = 9;
                    }

                    LeftEffect = Segment(LeftEffect.Start + 1);
                    break;
                case 9:
                    if (leftValue > 240)
                    {
                        tickMs = 100.0;
                        step = 10;
                    }

                    LeftEffect = Segment(LeftEffect.Start + 1);
                    break;
                case 10:
                    if (leftValue == 255)
                    {
                        step = 11;
                        LeftRange = LeftEffect.Start - LeftOffset;
                    }

                    LeftEffect = Segment(LeftEffect.Start + 1);
                    break;
            }
        }

        private static AdaptiveTriggerSetting Segment(int start)
        {
            return new AdaptiveTriggerSetting
            {
                Mode = AdaptiveTriggerMode.Segment,
                Start = (ushort)Math.Clamp(start, 0, 255),
                End = 255,
                Force = 255,
            };
        }
    }
}

// Reference port of handleTriggerChange, DstState and isSoftPullPressed from
// JoyShockMapper JoyShock.cpp, bb69784488937e0a5e21988b966eccd9f04d504e.
// https://github.com/Electronicks/JoyShockMapper (MIT licence; acknowledgement
// and full licence in JsmCorpus/LICENSE-JoyShockMapper.md).
// Adaptive effects and DigitalButton's binding functions are outside this port.
namespace DS4MapperUnitTests.Jsm
{
    internal sealed class JsmDualStageReference
    {
        private enum DstState
        {
            NoPress, PressStart, PressStartResp, QuickSoftTap, QuickFullPress,
            QuickFullRelease, SoftPress, DelayFullPress, ExclFullPress,
        }

        private DstState state;
        private readonly Queue<float> previous = new Queue<float>(Enumerable.Repeat(0f, 5));
        private int pressTime;
        public string Mode;
        public float Threshold;
        public double SkipDelay = 150;
        // True reproduces the upstream CODE's one-poll pulse. False reproduces
        // the README contract chosen by the owner for this app.
        public bool UseUpstreamNoSkipExclusivePulse;
        public bool Soft { get; private set; }
        public bool Full { get; private set; }

        // A supplied click substitutes for JSM's position == 1 comparison, solely
        // to model a controller with a physical second-stage switch.
        public void Tick(int now, float position, bool? click = null)
        {
            bool full = click ?? position == 1f;
            switch (state)
            {
                case DstState.NoPress:
                    if (IsSoftPullPressed(position))
                    {
                        if (Mode == "MAY_SKIP" || Mode == "MUST_SKIP")
                        {
                            state = DstState.PressStart;
                            pressTime = now;
                        }
                        else if (Mode == "MAY_SKIP_R" || Mode == "MUST_SKIP_R")
                        {
                            state = DstState.PressStartResp;
                            pressTime = now;
                            Soft = true;
                        }
                        else
                        {
                            state = DstState.SoftPress;
                            Soft = true;
                        }
                    }
                    else Soft = false;
                    break;
                case DstState.PressStart:
                    if (!IsSoftPullPressed(position))
                    {
                        state = DstState.QuickSoftTap;
                        Soft = true;
                    }
                    else if (full)
                    {
                        state = DstState.QuickFullPress;
                        Full = true;
                    }
                    else if (now - pressTime >= SkipDelay)
                    {
                        state = DstState.SoftPress;
                        pressTime = now;
                        Soft = true;
                    }
                    break;
                case DstState.PressStartResp:
                    if (!IsSoftPullPressed(position))
                    {
                        state = DstState.NoPress;
                        Soft = false;
                    }
                    else if (full)
                    {
                        state = DstState.QuickFullPress;
                        Soft = false;
                        Full = true;
                    }
                    else
                    {
                        if (now - pressTime >= SkipDelay) state = DstState.SoftPress;
                        Soft = true;
                    }
                    break;
                case DstState.QuickSoftTap:
                    state = DstState.NoPress;
                    Soft = false;
                    break;
                case DstState.QuickFullPress:
                    if (!full)
                    {
                        state = DstState.QuickFullRelease;
                        Full = false;
                    }
                    else Full = true;
                    break;
                case DstState.QuickFullRelease:
                    if (!IsSoftPullPressed(position)) state = DstState.NoPress;
                    else if (full)
                    {
                        state = DstState.QuickFullPress;
                        Full = true;
                    }
                    break;
                case DstState.SoftPress:
                    if (!IsSoftPullPressed(position))
                    {
                        Soft = false;
                        state = DstState.NoPress;
                    }
                    else if (Mode == "NO_SKIP" || Mode == "MAY_SKIP" || Mode == "MAY_SKIP_R")
                    {
                        Soft = true;
                        if (full)
                        {
                            state = DstState.DelayFullPress;
                            Full = true;
                        }
                    }
                    else if (Mode == "NO_SKIP_EXCLUSIVE")
                    {
                        Soft = UseUpstreamNoSkipExclusivePulse ? false : !full;
                        if (full)
                        {
                            state = DstState.ExclFullPress;
                            Full = true;
                        }
                    }
                    else Soft = true; // NO_FULL, MUST_SKIP, MUST_SKIP_R
                    break;
                case DstState.DelayFullPress:
                    if (!full)
                    {
                        state = DstState.SoftPress;
                        Full = false;
                    }
                    else Full = true;
                    Soft = true;
                    break;
                case DstState.ExclFullPress:
                    if (!full)
                    {
                        state = DstState.SoftPress;
                        Full = false;
                        Soft = true;
                    }
                    else Full = true;
                    break;
            }
        }

        private bool IsSoftPullPressed(float position)
        {
            if (Threshold >= 0) return position > Threshold;
            float[] samples = previous.ToArray();
            float sum = 0;
            for (int i = 0; i < 3; ++i) sum += samples[i];
            float avgTm3 = sum / 3f;
            sum = sum - samples[0] + samples[3];
            float avgTm2 = sum / 3f;
            sum = sum - samples[1] + samples[4];
            float avgTm1 = sum / 3f;
            sum = sum - samples[2] + position;
            float avgT0 = sum / 3f;
            bool result;
            if (avgT0 > avgTm1 && avgTm1 > avgTm2 && avgTm2 > avgTm3) result = true;
            else if (avgT0 < avgTm1 && avgTm1 < avgTm2 && avgTm2 < avgTm3) result = false;
            else result = state != DstState.NoPress && state != DstState.QuickSoftTap;
            previous.Dequeue();
            previous.Enqueue(position);
            return result;
        }
    }
}
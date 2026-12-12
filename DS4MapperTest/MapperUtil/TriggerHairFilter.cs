// Ports JoyShockMapper's isSoftPullPressed three-sample moving averages from
// JoyShock.cpp at bb69784488937e0a5e21988b966eccd9f04d504e (MIT licence).
// https://github.com/Electronicks/JoyShockMapper
using System;

namespace DS4MapperTest.MapperUtil
{
    internal sealed class TriggerHairFilter
    {
        private readonly float[] previous = new float[5];

        public bool IsPressed(float position, bool wasPressed)
        {
            // Preserve the upstream single-precision operation order. The caller
            // samples only in the DstState branches that call isSoftPullPressed.
            float sum = 0;
            for (int i = 0; i < 3; i++) sum += previous[i];
            float tm3 = sum / 3.0f;
            sum = sum - previous[0] + previous[3];
            float tm2 = sum / 3.0f;
            sum = sum - previous[1] + previous[4];
            float tm1 = sum / 3.0f;
            sum = sum - previous[2] + position;
            float now = sum / 3.0f;
            bool pressed = now > tm1 && tm1 > tm2 && tm2 > tm3 ? true
                : now < tm1 && tm1 < tm2 && tm2 < tm3 ? false : wasPressed;
            Array.Copy(previous, 1, previous, 0, 4);
            previous[4] = position;
            return pressed;
        }

        public void Reset()
        {
            Array.Clear(previous, 0, previous.Length);
        }
    }
}
// JoyShockMapper's gyro trackball, ported from the JoyShockMapper custom curve fork
// https://github.com/evan1mclean/JSM_custom_curve (commit 0ace2daec59816d35e2859dcf2b2fc27d5958863):
//   JoyShockMapper/src/main.cpp      joyShockPollCallback, the GYRO_TRACK_X, GYRO_TRACK_Y and GYRO_TRACKBALL block
//   JoyShockMapper/include/JoyShock.h  NUM_LAST_GYRO_SAMPLES, lastGyroX, lastGyroY, lastGyroAbsX, lastGyroAbsY
// Arithmetic is single precision, as in JoyShockMapper, so the same input gives the same output.
using System;

namespace DS4MapperTest.GyroActions
{
    // While an axis is held as a trackball, the gyro on it is replaced by the average of the last samples from
    // before the hold, which decays with TRACKBALL_DECAY, so the cursor keeps rolling and slows down. One instance
    // per gyro action; it keeps the samples.
    public sealed class JsmGyroTrackball
    {
        // JoyShock::NUM_LAST_GYRO_SAMPLES.
        public const int MaxSamples = 100;

        private readonly float[] lastX = new float[MaxSamples];
        private readonly float[] lastY = new float[MaxSamples];
        private float lastAbsX;
        private float lastAbsY;
        private int indexX;
        private int indexY;

        public void Reset()
        {
            Array.Clear(lastX, 0, MaxSamples);
            Array.Clear(lastY, 0, MaxSamples);
            lastAbsX = 0.0f;
            lastAbsY = 0.0f;
            indexX = 0;
            indexY = 0;
        }

        // x and y are the gyro speed in degrees a second after the smoothing and cutoff. deltaTime is the time since
        // the last poll in seconds and decaySetting is TRACKBALL_DECAY.
        public void Apply(ref float x, ref float y, float deltaTime, float decaySetting, bool holdX, bool holdY)
        {
            float decay = MathF.Pow(2.0f, -deltaTime * decaySetting);
            int maxSamples = 1;
            if (deltaTime > 0.0f)
            {
                float rate = 1.0f / deltaTime * 0.125f;
                maxSamples = Math.Max(1, Math.Min(MaxSamples, rate >= MaxSamples ? MaxSamples : (int)rate));
            }

            if (!holdX && !holdY)
            {
                lastAbsX = MathF.Abs(x);
                lastAbsY = MathF.Abs(y);
            }

            if (!holdX)
            {
                indexX = (indexX + 1) % maxSamples;
                lastX[indexX] = x;
            }
            else
            {
                x = Roll(lastX, maxSamples, decay, lastAbsX);
            }

            if (!holdY)
            {
                indexY = (indexY + 1) % maxSamples;
                lastY[indexY] = y;
            }
            else
            {
                y = Roll(lastY, maxSamples, decay, lastAbsY);
            }
        }

        private static float Roll(float[] samples, int count, float decay, float limit)
        {
            float sum = 0.0f;
            for (int i = 0; i < count; i++)
            {
                sum += samples[i];
                samples[i] *= decay;
            }

            sum /= count;
            float abs = MathF.Abs(sum);
            if (abs > limit)
            {
                sum *= limit / abs;
            }

            return sum;
        }
    }
}

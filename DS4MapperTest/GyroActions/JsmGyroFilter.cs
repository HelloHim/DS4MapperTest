// JoyShockMapper's gyro smoothing and gyro cutoff, ported from
// https://github.com/Electronicks/JoyShockMapper (MIT licence, Copyright 2018-2021 Julian "Jibb" Smart;
// Copyright 2021- Nicolas Lessard):
//   JoyShockMapper/src/JoyShock.cpp  JoyShock::getSmoothedGyro
//   JoyShockMapper/src/main.cpp      joyShockPollCallback, "do gyro smoothing" and "honour gyro_cutoff_speed"
// Arithmetic is single precision, as in JoyShockMapper, so the same input gives the same output.
using System;

namespace DS4MapperTest.GyroActions
{
    // GYRO_SMOOTH_TIME and GYRO_SMOOTH_THRESHOLD: a moving average of the gyro over a window, applied in full below
    // half the threshold and fading out to nothing at the threshold. One instance per gyro action; it keeps the window.
    public sealed class JsmGyroSmoother
    {
        // JoyShock::MAX_GYRO_SAMPLES.
        public const int MaxSamples = 256;

        // JoyShockMapper's default TICK_TIME, in milliseconds, for a poll with no elapsed time.
        public const float DefaultTickMs = 3.0f;

        private readonly float[] samplesX = new float[MaxSamples];
        private readonly float[] samplesY = new float[MaxSamples];
        private int front;

        public void Reset()
        {
            Array.Clear(samplesX, 0, MaxSamples);
            Array.Clear(samplesY, 0, MaxSamples);
            front = 0;
        }

        // The number of polls in the window: GYRO_SMOOTH_TIME over the poll time, at least one.
        public static int WindowSamples(float smoothTime, float tickMs)
        {
            if (tickMs <= 0.0f) tickMs = DefaultTickMs;
            float samples = smoothTime * 1000.0f / tickMs;
            if (samples < 1) samples = 1;
            // Not capped to the buffer: like JoyShockMapper, a window longer than the buffer wraps around it.
            return (int)samples;
        }

        // JoyShock::getSmoothedGyro. 'length' is the gyro's speed before smoothing, in degrees a second.
        public void Apply(float x, float y, float smoothTime, float threshold, float tickMs, out float outX, out float outY)
        {
            float length = MathF.Sqrt(x * x + y * y);
            int maxSamples = WindowSamples(smoothTime, tickMs);
            ApplyWindow(x, y, length, threshold / 2.0f, threshold, maxSamples, out outX, out outY);
        }

        private void ApplyWindow(float x, float y, float length, float bottomThreshold, float topThreshold, int maxSamples,
            out float outX, out float outY)
        {
            front--;
            if (front < 0) front = MaxSamples - 1;
            float immediateFactor;
            if (topThreshold <= bottomThreshold)
            {
                immediateFactor = length < bottomThreshold ? 0.0f : 1.0f;
            }
            else
            {
                immediateFactor = (length - bottomThreshold) / (topThreshold - bottomThreshold);
            }

            if (immediateFactor < 0.0f)
            {
                immediateFactor = 0.0f;
            }
            else if (immediateFactor > 1.0f)
            {
                immediateFactor = 1.0f;
            }

            float smoothFactor = 1.0f - immediateFactor;
            samplesX[front] = x * smoothFactor;
            samplesY[front] = y * smoothFactor;
            float xResult = samplesX[front] / maxSamples;
            float yResult = samplesY[front] / maxSamples;
            for (int i = 1; i < maxSamples; i++)
            {
                int rotatedIndex = (front + i) % MaxSamples;
                xResult += samplesX[rotatedIndex] / maxSamples;
                yResult += samplesY[rotatedIndex] / maxSamples;
            }

            outX = xResult + x * immediateFactor;
            outY = yResult + y * immediateFactor;
        }
    }

    // GYRO_CUTOFF_SPEED and GYRO_CUTOFF_RECOVERY: a gyro dead zone on the speed. Below the cutoff speed the gyro is
    // ignored; between it and the recovery speed the gyro is scaled up from nothing to full.
    public static class JsmGyroCutoff
    {
        public static void Apply(ref float x, ref float y, float cutoffSpeed, float cutoffRecovery)
        {
            float length = MathF.Sqrt(x * x + y * y);
            if (cutoffRecovery > cutoffSpeed)
            {
                float ignoreFactor = (length - cutoffSpeed) / (cutoffRecovery - cutoffSpeed);
                if (ignoreFactor < 1.0f)
                {
                    if (ignoreFactor <= 0.0f)
                    {
                        x = y = 0.0f;
                    }
                    else
                    {
                        x *= ignoreFactor;
                        y *= ignoreFactor;
                    }
                }
            }
            else if (cutoffSpeed > 0.0f && length < cutoffSpeed)
            {
                // The recovery is something odd, so it is a hard threshold.
                x = y = 0.0f;
            }
        }
    }
}

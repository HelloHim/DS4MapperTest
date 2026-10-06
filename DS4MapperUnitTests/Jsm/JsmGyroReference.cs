// A reference for the gyro to mouse step of JoyShockMapper, ported from
// https://github.com/Electronicks/JoyShockMapper at commit bb69784 (MIT licence,
// Copyright 2018-2021 Julian "Jibb" Smart; Copyright 2021- Nicolas Lessard; see JsmCorpus/LICENSE-JoyShockMapper.md):
//   JoyShockMapper/src/main.cpp     joyShockPollCallback, the gyro block (local axis selection,
//                                   GYRO_SPACE, smoothing, cutoff, GYRO_AXIS signs, the MIN/MAX
//                                   sensitivity blend over the thresholds, mouse calibration)
//   JoyShockMapper/src/JoyShock.cpp JoyShock::getSmoothedGyro
//   JoyShockMapper/include/InputHelpers.h shapedSensitivityMoveMouse
//   JoyShockMapper/src/win32/InputHelpers.cpp moveMouse (float accumulation, truncation to int)
// It covers what a JSM-text profile can say today: no trackball, no gyro buttons, gyro output
// MOUSE, os_mouse_speed 1 (the Windows default). The gravity spaces go through the app's
// GyroSpaceResolver, itself a line by line port of the same block (GyroSpaceResolverTests).
// Arithmetic is single precision, as in JoyShockMapper.
using DS4MapperTest.GyroActions;

namespace DS4MapperUnitTests.Jsm
{
    internal sealed class JsmGyroReference
    {
        // JoyShockMapper's GyroAxisMask.
        [Flags]
        public enum AxisMask
        {
            None = 0,
            X = 1,
            Y = 2,
            Z = 4,
        }

        // JoyShock::MAX_GYRO_SAMPLES.
        private const int MaxGyroSamples = 256;

        public float MinSensX;
        public float MinSensY;
        public float MaxSensX;
        public float MaxSensY;
        public float MinThreshold;
        public float MaxThreshold;
        public GyroSpaceChoice Space = GyroSpaceChoice.LocalSpace;
        public AxisMask MouseXFromGyroAxis = AxisMask.Y;
        public AxisMask MouseYFromGyroAxis = AxisMask.X;
        public float GyroAxisX = 1.0f;
        public float GyroAxisY = 1.0f;
        public float RealWorldCalibration = 40.0f;
        public float InGameSens = 1.0f;
        public float OsMouseSpeed = 1.0f;
        public float GyroCutoffSpeed;
        public float GyroCutoffRecovery;
        public float GyroSmoothThreshold;
        public float GyroSmoothTime = 0.125f;
        public float TickTimeMs = 3.0f;

        private readonly float[] samplesX = new float[MaxGyroSamples];
        private readonly float[] samplesY = new float[MaxGyroSamples];
        private int frontGyroSample;
        private float accumulatedX;
        private float accumulatedY;
        public int TotalX { get; private set; }
        public int TotalY { get; private set; }

        // GYRO_SENS = x y sets both MIN_ and MAX_GYRO_SENS.
        public JsmGyroReference SetGyroSens(float x, float y)
        {
            MinSensX = MaxSensX = x;
            MinSensY = MaxSensY = y;
            return this;
        }

        // One poll. Gyro in deg/s and gravity in JoyShockLibrary's axes; returns the whole counts
        // moveMouse sends and the per-poll movement before rounding.
        public (int X, int Y, float RawX, float RawY) Step(float inGyroX, float inGyroY, float inGyroZ,
            float inGravX, float inGravY, float inGravZ, float deltaTime)
        {
            float gyroX = 0.0f;
            float gyroY = 0.0f;
            if (Space == GyroSpaceChoice.LocalSpace)
            {
                if ((MouseXFromGyroAxis & AxisMask.X) != 0) gyroX += inGyroX;
                if ((MouseXFromGyroAxis & AxisMask.Y) != 0) gyroX -= inGyroY;
                if ((MouseXFromGyroAxis & AxisMask.Z) != 0) gyroX -= inGyroZ;
                if ((MouseYFromGyroAxis & AxisMask.X) != 0) gyroY -= inGyroX;
                if ((MouseYFromGyroAxis & AxisMask.Y) != 0) gyroY += inGyroY;
                if ((MouseYFromGyroAxis & AxisMask.Z) != 0) gyroY += inGyroZ;
            }
            else
            {
                GyroSpaceResolver.Resolve(Space, inGyroX, inGyroY, inGyroZ, inGravX, inGravY, inGravZ,
                    out double horizontal, out double vertical);
                gyroX = (float)horizontal;
                gyroY = (float)vertical;
            }

            float gyroLength = MathF.Sqrt(gyroX * gyroX + gyroY * gyroY);

            // gyro smoothing
            float numGyroSamples = GyroSmoothTime * 1000.0f / TickTimeMs;
            if (numGyroSamples < 1) numGyroSamples = 1;
            GetSmoothedGyro(gyroX, gyroY, gyroLength, GyroSmoothThreshold / 2.0f, GyroSmoothThreshold,
                (int)numGyroSamples, out gyroX, out gyroY);

            // gyro_cutoff_speed
            gyroLength = MathF.Sqrt(gyroX * gyroX + gyroY * gyroY);
            if (GyroCutoffRecovery > GyroCutoffSpeed)
            {
                float gyroIgnoreFactor = (gyroLength - GyroCutoffSpeed) / (GyroCutoffRecovery - GyroCutoffSpeed);
                if (gyroIgnoreFactor < 1.0f)
                {
                    if (gyroIgnoreFactor <= 0.0f)
                    {
                        gyroX = gyroY = 0.0f;
                    }
                    else
                    {
                        gyroX *= gyroIgnoreFactor;
                        gyroY *= gyroIgnoreFactor;
                    }
                }
            }
            else if (GyroCutoffSpeed > 0.0f && gyroLength < GyroCutoffSpeed)
            {
                gyroX = gyroY = 0.0f;
            }

            float gyroXVelocity = gyroX * GyroAxisX;
            float gyroYVelocity = gyroY * GyroAxisY;

            float magnitude = MathF.Sqrt(gyroX * gyroX + gyroY * gyroY);
            magnitude -= MinThreshold;
            if (magnitude < 0.0f) magnitude = 0.0f;
            float denom = MaxThreshold - MinThreshold;
            float newSensitivity;
            if (denom <= 0.0f)
            {
                newSensitivity = magnitude > 0.0f ? 1.0f : 0.0f;
            }
            else
            {
                newSensitivity = magnitude / denom;
            }

            if (newSensitivity > 1.0f) newSensitivity = 1.0f;

            gyroXVelocity *= MinSensX * (1.0f - newSensitivity) + MaxSensX * newSensitivity;
            gyroYVelocity *= MinSensY * (1.0f - newSensitivity) + MaxSensY * newSensitivity;

            float mouseCalibration = RealWorldCalibration / OsMouseSpeed / InGameSens;

            // shapedSensitivityMoveMouse(x, y, deltaTime, 0, -0) then moveMouse
            float rawX = gyroXVelocity * mouseCalibration * deltaTime + 0.0f;
            float rawY = gyroYVelocity * mouseCalibration * deltaTime + -0.0f;
            accumulatedX += rawX;
            accumulatedY += rawY;
            int applicableX = (int)accumulatedX;
            int applicableY = (int)accumulatedY;
            accumulatedX -= applicableX;
            accumulatedY -= applicableY;
            TotalX += applicableX;
            TotalY += applicableY;
            return (applicableX, applicableY, rawX, rawY);
        }

        private void GetSmoothedGyro(float x, float y, float length, float bottomThreshold, float topThreshold,
            int maxSamples, out float outX, out float outY)
        {
            frontGyroSample--;
            if (frontGyroSample < 0) frontGyroSample = MaxGyroSamples - 1;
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
            samplesX[frontGyroSample] = x * smoothFactor;
            samplesY[frontGyroSample] = y * smoothFactor;
            float xResult = samplesX[frontGyroSample] / maxSamples;
            float yResult = samplesY[frontGyroSample] / maxSamples;
            for (int i = 1; i < maxSamples; i++)
            {
                int rotatedIndex = (frontGyroSample + i) % MaxGyroSamples;
                xResult += samplesX[rotatedIndex] / maxSamples;
                yResult += samplesY[rotatedIndex] / maxSamples;
            }

            outX = xResult + x * immediateFactor;
            outY = yResult + y * immediateFactor;
        }
    }
}

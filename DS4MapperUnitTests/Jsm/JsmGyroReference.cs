// A reference for the gyro to mouse step of JoyShockMapper, ported from
// https://github.com/Electronicks/JoyShockMapper at commit bb69784 (MIT licence,
// Copyright 2018-2021 Julian "Jibb" Smart; Copyright 2021- Nicolas Lessard; see JsmCorpus/LICENSE-JoyShockMapper.md):
//   JoyShockMapper/src/main.cpp     joyShockPollCallback, the gyro block (local axis selection,
//                                   GYRO_SPACE, smoothing, cutoff, GYRO_AXIS signs, the MIN/MAX
//                                   sensitivity blend over the thresholds, mouse calibration)
//   JoyShockMapper/src/JoyShock.cpp JoyShock::getSmoothedGyro
//   JoyShockMapper/include/InputHelpers.h shapedSensitivityMoveMouse
//   JoyShockMapper/src/win32/InputHelpers.cpp moveMouse (float accumulation, truncation to int)
// The JSM_custom_curve additions are ported from https://github.com/evan1mclean/JSM_custom_curve at commit
// 0ace2daec59816d35e2859dcf2b2fc27d5958863 (a fork of the MIT licensed JoyShockMapper; the fork states no licence of its own):
//   JoyShockMapper/src/main.cpp      joyShockPollCallback (YAW_PLUS_ROLL, One Euro, decel brake, angle snap, ACCEL_CURVE dispatch)
//   JoyShockMapper/src/JoyShock.cpp  JoyShock::applyGyroDecaySmoothing, OneEuroFilter::filter
//   JoyShockMapper/src/NaturalCurve.cpp, PowerCurve.cpp, QuadraticCurve.cpp, SigmoidCurve.cpp, JumpCurve.cpp
// The brake's clock is the sum of the poll times in whole microseconds, where JSM-CC reads the wall clock.
// It covers what a JSM-text profile can say today: no trackball, no gyro buttons, gyro output
// MOUSE, os_mouse_speed 1 (the Windows default). The gravity spaces go through the app's
// GyroSpaceResolver, itself a line by line port of the same block (GyroSpaceResolverTests).
// Arithmetic is single precision, as in JoyShockMapper.
using DS4MapperTest.GyroActions;
using System.Collections.Generic;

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

        // The gyro trackball (main.cpp joyShockPollCallback): TRACKBALL_DECAY, the axes the held button controls and
        // whether it is held this poll. JoyShock::NUM_LAST_GYRO_SAMPLES is 100.
        public float TrackballDecay = 1.0f;
        public bool TrackballX;
        public bool TrackballY;
        public bool TrackballHeld;
        private const int NumLastGyroSamples = 100;
        private readonly float[] lastGyroX = new float[NumLastGyroSamples];
        private readonly float[] lastGyroY = new float[NumLastGyroSamples];
        private float lastGyroAbsX;
        private float lastGyroAbsY;
        private int lastGyroIndexX;
        private int lastGyroIndexY;

        // JSM-CC.
        public enum Curve
        {
            Linear,
            Natural,
            Power,
            Quadratic,
            Sigmoid,
            Jump,
        }

        public Curve AccelCurve = Curve.Linear;
        public float NaturalVHalf = 200.0f;
        public float PowerVRef = 0.01f;
        public float PowerExponent = 0.5f;
        public float SigmoidMid = 20.0f;
        public float SigmoidWidth = 8.0f;
        public float JumpTau = 1.5f;
        public bool GyroSmoothingDecay;
        public bool OneEuro;
        public float OneEuroMinCutoff = 6.0f;
        public float OneEuroSpeedCoeff = 0.3f;
        public float GyroAngleSnap;
        public bool GyroAngleSnapEase;
        public float DecelBrakeStrength;
        public float DecelBrakeThreshold = 25.0f;
        public bool YawPlusRoll;
        public float RollContribution;

        private float decayX, decayY;
        private bool decayInit, decayEnabledLast;
        private readonly OneEuroAxis euroX = new OneEuroAxis();
        private readonly OneEuroAxis euroY = new OneEuroAxis();
        private readonly List<(long Time, float Omega)> brakeHistory = new List<(long, float)>();
        private long brakeNowUs;
        private float brakeEngagement;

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
            if (YawPlusRoll)
            {
                float rollContribution = RollContribution / 100.0f;
                gyroX -= inGyroY;
                gyroX -= inGyroZ * rollContribution;
                gyroY -= inGyroX;
            }
            else if (Space == GyroSpaceChoice.LocalSpace)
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
            if (GyroSmoothingDecay)
            {
                ApplyGyroDecaySmoothing(gyroX, gyroY, deltaTime, GyroSmoothTime, GyroSmoothThreshold, out gyroX, out gyroY);
            }
            else
            {
                decayEnabledLast = false;
                decayInit = false;
                float numGyroSamples = GyroSmoothTime * 1000.0f / TickTimeMs;
                if (numGyroSamples < 1) numGyroSamples = 1;
                GetSmoothedGyro(gyroX, gyroY, gyroLength, GyroSmoothThreshold / 2.0f, GyroSmoothThreshold,
                    (int)numGyroSamples, out gyroX, out gyroY);
            }

            if (OneEuro)
            {
                gyroX = euroX.Filter(gyroX, deltaTime, OneEuroMinCutoff, OneEuroSpeedCoeff);
                gyroY = euroY.Filter(gyroY, deltaTime, OneEuroMinCutoff, OneEuroSpeedCoeff);
            }

            float decelBrakeOmegaRaw = MathF.Sqrt(gyroX * gyroX + gyroY * gyroY);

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

            {
                bool trackballXPressed = TrackballHeld && TrackballX;
                bool trackballYPressed = TrackballHeld && TrackballY;
                float decay = MathF.Pow(2.0f, -deltaTime * TrackballDecay);
                int maxTrackballSamples = Math.Max(1, Math.Min(NumLastGyroSamples, (int)(1.0f / deltaTime * 0.125f)));
                if (!trackballXPressed && !trackballYPressed)
                {
                    lastGyroAbsX = MathF.Abs(gyroX);
                    lastGyroAbsY = MathF.Abs(gyroY);
                }

                if (!trackballXPressed)
                {
                    int gyroSampleIndex = lastGyroIndexX = (lastGyroIndexX + 1) % maxTrackballSamples;
                    lastGyroX[gyroSampleIndex] = gyroX;
                }
                else
                {
                    float averaged = 0.0f;
                    for (int index = 0; index < maxTrackballSamples; index++)
                    {
                        averaged += lastGyroX[index];
                        lastGyroX[index] *= decay;
                    }

                    averaged /= maxTrackballSamples;
                    float averagedAbs = MathF.Abs(averaged);
                    if (averagedAbs > lastGyroAbsX)
                    {
                        averaged *= lastGyroAbsX / averagedAbs;
                    }

                    gyroX = averaged;
                }

                if (!trackballYPressed)
                {
                    int gyroSampleIndex = lastGyroIndexY = (lastGyroIndexY + 1) % maxTrackballSamples;
                    lastGyroY[gyroSampleIndex] = gyroY;
                }
                else
                {
                    float averaged = 0.0f;
                    for (int index = 0; index < maxTrackballSamples; index++)
                    {
                        averaged += lastGyroY[index];
                        lastGyroY[index] *= decay;
                    }

                    averaged /= maxTrackballSamples;
                    float averagedAbs = MathF.Abs(averaged);
                    if (averagedAbs > lastGyroAbsY)
                    {
                        averaged *= lastGyroAbsY / averagedAbs;
                    }

                    gyroY = averaged;
                }
            }

            float gyroXVelocity = gyroX * GyroAxisX;
            float gyroYVelocity = gyroY * GyroAxisY;

            float omega = MathF.Sqrt(gyroXVelocity * gyroXVelocity + gyroYVelocity * gyroYVelocity);
            float decelBrakeMultiplier = DecelBrake(decelBrakeOmegaRaw, omega, deltaTime);

            ApplyAngleSnap(ref gyroXVelocity, ref gyroYVelocity);
            omega = MathF.Sqrt(gyroXVelocity * gyroXVelocity + gyroYVelocity * gyroYVelocity);

            float omegaAdjusted = MathF.Max(0.0f, omega - MinThreshold);
            float denom = MaxThreshold - MinThreshold;
            float normalizedPreCurve = denom > 0.0f ? Math.Clamp(omegaAdjusted / denom, 0.0f, 1.0f)
                : (omegaAdjusted > 0.0f ? 1.0f : 0.0f);
            float appliedSensX, appliedSensY;
            switch (AccelCurve)
            {
                case Curve.Natural:
                    appliedSensX = Natural(omegaAdjusted, MinSensX, MaxSensX, NaturalVHalf);
                    appliedSensY = Natural(omegaAdjusted, MinSensY, MaxSensY, NaturalVHalf);
                    break;
                case Curve.Power:
                    appliedSensX = Power(omegaAdjusted, MinSensX, MaxSensX, PowerVRef, PowerExponent);
                    appliedSensY = Power(omegaAdjusted, MinSensY, MaxSensY, PowerVRef, PowerExponent);
                    break;
                case Curve.Quadratic:
                    appliedSensX = Quadratic(omegaAdjusted, MinSensX, MaxSensX, MaxThreshold);
                    appliedSensY = Quadratic(omegaAdjusted, MinSensY, MaxSensY, MaxThreshold);
                    break;
                case Curve.Sigmoid:
                    appliedSensX = Sigmoid(omegaAdjusted, MinSensX, MaxSensX, SigmoidMid, SigmoidWidth);
                    appliedSensY = Sigmoid(omegaAdjusted, MinSensY, MaxSensY, SigmoidMid, SigmoidWidth);
                    break;
                case Curve.Jump:
                    appliedSensX = Jump(omegaAdjusted, MinSensX, MaxSensX, MaxThreshold, JumpTau);
                    appliedSensY = Jump(omegaAdjusted, MinSensY, MaxSensY, MaxThreshold, JumpTau);
                    break;
                default:
                    appliedSensX = MinSensX * (1.0f - normalizedPreCurve) + MaxSensX * normalizedPreCurve;
                    appliedSensY = MinSensY * (1.0f - normalizedPreCurve) + MaxSensY * normalizedPreCurve;
                    break;
            }

            gyroXVelocity *= appliedSensX;
            gyroYVelocity *= appliedSensY;
            if (decelBrakeMultiplier < 1.0f)
            {
                gyroXVelocity *= decelBrakeMultiplier;
                gyroYVelocity *= decelBrakeMultiplier;
            }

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

        // ---- JSM-CC, from the C++ ----------------------------------------------------------------

        private static float Natural(float omega, float sMin, float sMax, float vHalf)
        {
            if (vHalf <= 0.0f) return sMax;
            float delta = sMax - sMin;
            float k = MathF.Log(2.0f) / vHalf;
            return sMax - delta * MathF.Exp(-k * omega);
        }

        private static float Power(float omega, float sMin, float sMax, float vRef, float exponent)
        {
            if (vRef <= 0.0f) return sMax;
            if (exponent <= 0.0f) return sMin;
            if (omega <= 0.0f) return sMin;
            float x = omega / vRef;
            float u = MathF.Pow(x, exponent);
            float t = 1.0f - MathF.Exp(-u);
            if (t < 0.0f) t = 0.0f;
            if (t > 1.0f) t = 1.0f;
            return sMin + (sMax - sMin) * t;
        }

        private static float Quadratic(float omega, float sMin, float sMax, float vCap)
        {
            if (vCap <= 0.0f) return sMax;
            if (omega >= vCap) return sMax;
            float t = omega / vCap;
            return sMin + (sMax - sMin) * t * t;
        }

        private static float Sigmoid(float omega, float sMin, float sMax, float vMid, float width)
        {
            float w = width > 0.0f ? width : 1e-6f;
            float Raw(float x) { float z = (x - vMid) / w; return 1.0f / (1.0f + MathF.Exp(-z)); }
            float sigma = Raw(omega);
            float sigma0 = Raw(0.0f);
            float t = 0.0f;
            float denom = 1.0f - sigma0;
            if (denom > 0.0f) t = (sigma - sigma0) / denom;
            if (t < 0.0f) t = 0.0f;
            if (t > 1.0f) t = 1.0f;
            return sMin + (sMax - sMin) * t;
        }

        private static float Jump(float omega, float sBase, float sPeak, float vJump, float tau)
        {
            if (tau <= 0.0f) return omega < vJump ? sBase : sPeak;
            float Raw(float x) { if (x >= vJump) return 1.0f; float z = (x - vJump) / tau; return MathF.Exp(z); }
            float raw0 = Raw(0.0f);
            float denom = 1.0f - raw0;
            float r = Raw(omega);
            float t = 0.0f;
            if (denom > 0.0f) t = (r - raw0) / denom;
            if (t < 0.0f) t = 0.0f;
            if (t > 1.0f) t = 1.0f;
            return sBase + (sPeak - sBase) * t;
        }

        private void ApplyGyroDecaySmoothing(float rawX, float rawY, float deltaTime, float smoothingTime, float threshold,
            out float outX, out float outY)
        {
            if (!decayEnabledLast) decayInit = false;
            decayEnabledLast = true;
            if (smoothingTime <= 0.0f || threshold <= 0.0f)
            {
                decayInit = false;
                outX = rawX;
                outY = rawY;
                return;
            }

            float speed = MathF.Sqrt(rawX * rawX + rawY * rawY);
            float x = Math.Clamp(speed / threshold, 0.0f, 1.0f);
            float g = (1.0f - x) * (1.0f - x);
            float immediateFactor = 1.0f - g;
            float targetX = rawX * g;
            float targetY = rawY * g;
            float effectiveTime = smoothingTime * g;
            if (deltaTime <= 0.0f)
            {
                if (!decayInit) { decayX = targetX; decayY = targetY; decayInit = true; }
                outX = decayX + rawX * immediateFactor;
                outY = decayY + rawY * immediateFactor;
                return;
            }

            float alpha = effectiveTime <= 1e-6f ? 1.0f : (1.0f - MathF.Exp(-deltaTime / effectiveTime));
            if (!decayInit) { decayX = targetX; decayY = targetY; decayInit = true; }
            decayX += alpha * (targetX - decayX);
            decayY += alpha * (targetY - decayY);
            outX = decayX + rawX * immediateFactor;
            outY = decayY + rawY * immediateFactor;
        }

        private sealed class OneEuroAxis
        {
            private float xFiltPrev, dxFiltPrev, xPrev;
            private bool xFiltInit, dxFiltInit, initialized;

            private static float Alpha(float cutoff, float dt)
            {
                float tau = 1.0f / (6.2831853f * cutoff);
                return 1.0f / (1.0f + tau / dt);
            }

            public float Filter(float x, float dt, float minCutoff, float beta)
            {
                float dx = initialized ? (x - xPrev) / dt : 0.0f;
                xPrev = x;
                initialized = true;
                if (!dxFiltInit) { dxFiltPrev = dx; dxFiltInit = true; }
                float alphaD = Alpha(1.0f, dt);
                dxFiltPrev = alphaD * dx + (1.0f - alphaD) * dxFiltPrev;
                float edx = dxFiltPrev;
                float cutoff = minCutoff + beta * MathF.Abs(edx);
                if (!xFiltInit) { xFiltPrev = x; xFiltInit = true; }
                float alphaX = Alpha(cutoff, dt);
                xFiltPrev = alphaX * x + (1.0f - alphaX) * xFiltPrev;
                return xFiltPrev;
            }
        }

        private float DecelBrake(float decelBrakeOmegaRaw, float omega, float deltaTime)
        {
            const float kWindowSeconds = 0.010f;
            const float kSpeedMin = 2.0f;
            const float kSpeedMax = 60.0f;
            const float kEngageTime = 0.010f;
            const float kReleaseTime = 0.006f;
            const float kFullBrakeFactor = 3.5f;
            const long kHistoryWindowUs = 50000;

            brakeNowUs += (long)Math.Round(deltaTime * 1000000.0);
            float strength = Math.Clamp(DecelBrakeStrength, 0.0f, 1.0f);
            float threshold = MathF.Max(0.0f, DecelBrakeThreshold);
            float multiplier = 1.0f;
            if (strength <= 0.0f)
            {
                brakeEngagement = 0.0f;
                return multiplier;
            }

            brakeHistory.Add((brakeNowUs, decelBrakeOmegaRaw));
            while (brakeHistory.Count > 0 && brakeNowUs - brakeHistory[0].Time > kHistoryWindowUs) brakeHistory.RemoveAt(0);
            float sOld = decelBrakeOmegaRaw;
            long targetTs = brakeNowUs - 10000;
            for (int i = brakeHistory.Count - 1; i >= 0; i--)
            {
                if (brakeHistory[i].Time <= targetTs) { sOld = brakeHistory[i].Omega; break; }
            }

            float slope = (decelBrakeOmegaRaw - sOld) / kWindowSeconds;
            float dNeg = MathF.Max(0.0f, -slope);
            float d0 = kWindowSeconds > 0.0f ? threshold / kWindowSeconds : 0.0f;
            float d1 = d0 * kFullBrakeFactor;
            float denom = d1 > d0 ? (d1 - d0) : 1e-6f;
            float bInst = 0.0f;
            bool speedGate = omega >= kSpeedMin && omega <= kSpeedMax;
            if (speedGate) bInst = Math.Clamp((dNeg - d0) / denom, 0.0f, 1.0f);
            if (speedGate && bInst > 0.0f) brakeEngagement += (deltaTime / kEngageTime) * bInst;
            else brakeEngagement -= deltaTime / kReleaseTime;
            brakeEngagement = Math.Clamp(brakeEngagement, 0.0f, 1.0f);
            if (strength > 0.0f && brakeEngagement > 0.0f) multiplier = 1.0f - strength * brakeEngagement;
            return multiplier;
        }

        private void ApplyAngleSnap(ref float gyroXVelocity, ref float gyroYVelocity)
        {
            float gyroAngleSnapDeg = GyroAngleSnap;
            if (!(gyroAngleSnapDeg > 0.0f && (gyroXVelocity != 0.0f || gyroYVelocity != 0.0f))) return;
            bool smoothSnap = GyroAngleSnapEase;
            float snapRad = gyroAngleSnapDeg * MathF.PI / 180.0f;
            float referenceAngle = gyroXVelocity == 0.0f ? MathF.PI / 2.0f : MathF.Atan(MathF.Abs(gyroYVelocity / gyroXVelocity));
            float mag = MathF.Sqrt(gyroXVelocity * gyroXVelocity + gyroYVelocity * gyroYVelocity);
            if (!(mag > 0.0f)) return;
            if (smoothSnap)
            {
                float Smoothstep01(float x) { x = MathF.Min(MathF.Max(x, 0.0f), 1.0f); return x * x * (3.0f - 2.0f * x); }
                if (referenceAngle > MathF.PI / 2.0f - snapRad)
                {
                    float x = 1.0f - ((MathF.PI / 2.0f - referenceAngle) / snapRad);
                    float snap = Smoothstep01(x);
                    gyroXVelocity *= (1.0f - snap);
                    gyroYVelocity = MathF.CopySign(mag, gyroYVelocity);
                }
                else if (referenceAngle < snapRad)
                {
                    float x = 1.0f - (referenceAngle / snapRad);
                    float snap = Smoothstep01(x);
                    gyroYVelocity *= (1.0f - snap);
                    gyroXVelocity = MathF.CopySign(mag, gyroXVelocity);
                }
            }
            else
            {
                if (referenceAngle > MathF.PI / 2.0f - snapRad)
                {
                    gyroXVelocity = 0.0f;
                    gyroYVelocity = MathF.CopySign(mag, gyroYVelocity);
                }
                else if (referenceAngle < snapRad)
                {
                    gyroXVelocity = MathF.CopySign(mag, gyroXVelocity);
                    gyroYVelocity = 0.0f;
                }
            }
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

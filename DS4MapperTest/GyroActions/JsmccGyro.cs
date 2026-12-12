// The gyro maths JSM_custom_curve (JSMCC) adds to JoyShockMapper, ported from
// https://github.com/evan1mclean/JSM_custom_curve (a fork of the MIT licensed JoyShockMapper; the fork states no
// licence of its own), commit 0ace2daec59816d35e2859dcf2b2fc27d5958863:
//   JoyShockMapper/src/NaturalCurve.cpp, PowerCurve.cpp, QuadraticCurve.cpp, SigmoidCurve.cpp, JumpCurve.cpp
//   JoyShockMapper/src/JoyShock.cpp  JoyShock::applyGyroDecaySmoothing, OneEuroFilter::filter
//   JoyShockMapper/src/main.cpp      joyShockPollCallback, the decel brake block
// Arithmetic is single precision, as in JSMCC, so the same input gives the same output.
using System;
using System.Collections.Generic;

namespace DS4MapperTest.GyroActions
{
    // ACCEL_CURVE: the gyro sensitivity as a function of the gyro speed past MIN_GYRO_THRESHOLD, between the
    // sensitivities at the bottom and the top of the range. The speed is the one JSMCC calls omegaAdjusted.
    public static class JsmccCurves
    {
        public static float Natural(float omega, float sMin, float sMax, float vHalf)
        {
            // Avoid division by zero; an invalid vHalf falls back to the top sensitivity.
            if (vHalf <= 0.0f)
            {
                return sMax;
            }

            float delta = sMax - sMin;
            float k = MathF.Log(2.0f) / vHalf;
            return sMax - delta * MathF.Exp(-k * omega);
        }

        public static float Power(float omega, float sMin, float sMax, float vRef, float exponent)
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

        // vCap is JSMCC's MAX_GYRO_THRESHOLD; the app passes the width of its threshold range (see GyroMouse).
        public static float Quadratic(float omega, float sMin, float sMax, float vCap)
        {
            if (vCap <= 0.0f)
            {
                return sMax;
            }

            if (omega >= vCap)
            {
                return sMax;
            }

            float t = omega / vCap;
            return sMin + (sMax - sMin) * t * t;
        }

        public static float Sigmoid(float omega, float sMin, float sMax, float vMid, float width)
        {
            float w = width > 0.0f ? width : 1e-6f;
            float Raw(float x)
            {
                float z = (x - vMid) / w;
                return 1.0f / (1.0f + MathF.Exp(-z));
            }

            float sigma = Raw(omega);
            float sigma0 = Raw(0.0f);
            float t = 0.0f;
            float denom = 1.0f - sigma0;
            if (denom > 0.0f)
            {
                t = (sigma - sigma0) / denom;
            }

            if (t < 0.0f) t = 0.0f;
            if (t > 1.0f) t = 1.0f;
            return sMin + (sMax - sMin) * t;
        }

        // vJump is JSMCC's MAX_GYRO_THRESHOLD; the app passes the width of its threshold range (see GyroMouse).
        public static float Jump(float omega, float sBase, float sPeak, float vJump, float tau)
        {
            // A degenerate tau is an instant jump at vJump.
            if (tau <= 0.0f)
            {
                return omega < vJump ? sBase : sPeak;
            }

            float Raw(float x)
            {
                if (x >= vJump) return 1.0f;
                float z = (x - vJump) / tau;
                return MathF.Exp(z);
            }

            float raw0 = Raw(0.0f);
            float denom = 1.0f - raw0;
            float r = Raw(omega);
            float t = 0.0f;
            if (denom > 0.0f)
            {
                t = (r - raw0) / denom;
            }

            if (t < 0.0f) t = 0.0f;
            if (t > 1.0f) t = 1.0f;
            return sBase + (sPeak - sBase) * t;
        }
    }

    // GYRO_SMOOTHING_DECAY: JSMCC's speed dependent smoothing, used in place of the smoothing window. One instance per
    // gyro action; it keeps the filtered gyro.
    public sealed class JsmccDecaySmoother
    {
        private float decayX;
        private float decayY;
        private bool init;

        public void Reset()
        {
            decayX = decayY = 0.0f;
            init = false;
        }

        // JoyShock::applyGyroDecaySmoothing. 'deltaTime' is in seconds, 'smoothingTime' is GYRO_SMOOTH_TIME and
        // 'threshold' is GYRO_SMOOTH_THRESHOLD.
        public void Apply(float rawX, float rawY, float deltaTime, float smoothingTime, float threshold, out float outX, out float outY)
        {
            if (smoothingTime <= 0.0f || threshold <= 0.0f)
            {
                init = false;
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
                if (!init)
                {
                    decayX = targetX;
                    decayY = targetY;
                    init = true;
                }

                outX = decayX + rawX * immediateFactor;
                outY = decayY + rawY * immediateFactor;
                return;
            }

            float alpha = effectiveTime <= 1e-6f ? 1.0f : (1.0f - MathF.Exp(-deltaTime / effectiveTime));
            if (!init)
            {
                decayX = targetX;
                decayY = targetY;
                init = true;
            }

            decayX += alpha * (targetX - decayX);
            decayY += alpha * (targetY - decayY);
            outX = decayX + rawX * immediateFactor;
            outY = decayY + rawY * immediateFactor;
        }
    }

    // ONE_EURO_FILTER with ONE_EURO_MIN_CUTOFF and ONE_EURO_SPEED_COEFF: JSMCC's One Euro filter on the gyro, one per
    // axis. It is not the app's own One Euro smoothing of the mouse output (SmoothingFilterSettings).
    public sealed class JsmccOneEuro
    {
        private struct LowPass
        {
            public float Prev;
            public bool Initialized;

            public float Filter(float x, float alpha)
            {
                if (!Initialized)
                {
                    Prev = x;
                    Initialized = true;
                }

                Prev = alpha * x + (1.0f - alpha) * Prev;
                return Prev;
            }
        }

        private struct Axis
        {
            public LowPass X;
            public LowPass Dx;
            public float XPrev;
            public bool Initialized;
        }

        // OneEuroFilter::dCutoff.
        private const float DerivativeCutoff = 1.0f;

        private Axis axisX;
        private Axis axisY;

        public void Reset()
        {
            axisX = default;
            axisY = default;
        }

        private static float Alpha(float cutoff, float dt)
        {
            float tau = 1.0f / (6.2831853f * cutoff);
            return 1.0f / (1.0f + tau / dt);
        }

        private static float Filter(ref Axis axis, float x, float dt, float minCutoff, float beta)
        {
            float dx = axis.Initialized ? (x - axis.XPrev) / dt : 0.0f;
            axis.XPrev = x;
            axis.Initialized = true;
            float edx = axis.Dx.Filter(dx, Alpha(DerivativeCutoff, dt));
            float cutoff = minCutoff + beta * MathF.Abs(edx);
            return axis.X.Filter(x, Alpha(cutoff, dt));
        }

        // JoyShock::applyOneEuroFilter. With no time passed (or a cutoff of nothing) the gyro goes through as it is;
        // JSMCC would divide by zero there.
        public void Apply(float rawX, float rawY, float deltaTime, float minCutoff, float beta, out float outX, out float outY)
        {
            if (!(deltaTime > 0.0f))
            {
                outX = rawX;
                outY = rawY;
                return;
            }

            outX = Filter(ref axisX, rawX, deltaTime, minCutoff, beta);
            outY = Filter(ref axisY, rawY, deltaTime, minCutoff, beta);
        }
    }

    // DECEL_BRAKE_STRENGTH and DECEL_BRAKE_THRESHOLD: JSMCC's brake on the gyro while it slows down. JSMCC stamps the
    // speed history with the wall clock; here the clock is the sum of the poll times, in whole microseconds, so a
    // stream gives the same brake every time.
    public sealed class JsmccDecelBrake
    {
        private const float WindowSeconds = 0.010f;
        private const float SpeedMin = 2.0f;
        private const float SpeedMax = 60.0f;
        private const float EngageTime = 0.010f;
        private const float ReleaseTime = 0.006f;
        private const float FullBrakeFactor = 3.5f;
        private const long HistoryWindowUs = 50000;
        private const long LookbackUs = 10000;

        private readonly List<(long Time, float Omega)> history = new List<(long, float)>();
        private long nowUs;
        private float engagement;

        public float Engagement => engagement;

        public void Reset()
        {
            history.Clear();
            engagement = 0.0f;
        }

        // The multiplier for this poll's gyro velocity. 'omegaRaw' is the gyro speed after smoothing and before the
        // cutoff (decelBrakeOmegaRaw), 'omega' the speed the sensitivity curve sees.
        public float Step(float omegaRaw, float omega, float deltaTime, float strength, float threshold)
        {
            nowUs += (long)Math.Round(deltaTime * 1000000.0);
            strength = Math.Clamp(strength, 0.0f, 1.0f);
            threshold = MathF.Max(0.0f, threshold);
            float multiplier = 1.0f;
            if (strength <= 0.0f)
            {
                engagement = 0.0f;
                return multiplier;
            }

            history.Add((nowUs, omegaRaw));
            while (history.Count > 0 && nowUs - history[0].Time > HistoryWindowUs)
            {
                history.RemoveAt(0);
            }

            float sOld = omegaRaw;
            long targetUs = nowUs - LookbackUs;
            for (int i = history.Count - 1; i >= 0; i--)
            {
                if (history[i].Time <= targetUs)
                {
                    sOld = history[i].Omega;
                    break;
                }
            }

            float slope = (omegaRaw - sOld) / WindowSeconds;
            float dNeg = MathF.Max(0.0f, -slope);
            float d0 = WindowSeconds > 0.0f ? threshold / WindowSeconds : 0.0f;
            float d1 = d0 * FullBrakeFactor;
            float denom = d1 > d0 ? (d1 - d0) : 1e-6f;

            float bInst = 0.0f;
            bool speedGate = omega >= SpeedMin && omega <= SpeedMax;
            if (speedGate)
            {
                bInst = Math.Clamp((dNeg - d0) / denom, 0.0f, 1.0f);
            }

            if (speedGate && bInst > 0.0f)
            {
                engagement += (deltaTime / EngageTime) * bInst;
            }
            else
            {
                engagement -= deltaTime / ReleaseTime;
            }

            engagement = Math.Clamp(engagement, 0.0f, 1.0f);
            if (strength > 0.0f && engagement > 0.0f)
            {
                multiplier = 1.0f - strength * engagement;
            }

            return multiplier;
        }
    }
}

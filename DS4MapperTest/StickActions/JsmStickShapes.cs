// The _ANGLE_TO_X, _ANGLE_TO_Y and _WIND_X stick modes of JoyShockMapper-CC: JoyShock::processStick at
// https://github.com/evan1mclean/JSM_custom_curve (no licence file), commit 0ace2daec59816d35e2859dcf2b2fc27d5958863,
// JoyShockMapper/src/JoyShock.cpp lines 1263 to 1415. Single precision, as there.
using System;

namespace DS4MapperTest.StickActions
{
    // The virtual stick's own dead zone settings (LEFT_ or RIGHT_STICK_UNDEADZONE_INNER, _OUTER and _UNPOWER).
    public readonly struct JsmUndeadzone
    {
        public readonly float Inner, Outer, Unpower;

        public JsmUndeadzone(float inner, float outer, float unpower)
        {
            Inner = inner;
            Outer = outer;
            Unpower = unpower;
        }

        // The end of both modes: the 0..1 value through the unpower curve and the game's dead zones. False when the
        // settings leave no live range (JoyShockMapper then writes nothing).
        internal bool Apply(float value, out float result)
        {
            result = value;
            float livezoneSize = 1.0f - Outer - Inner;
            if (livezoneSize <= 0.0f) return false;
            if (Unpower != 0.0f) result = MathF.Pow(result, 1.0f / Unpower);
            if (result < 1.0f) result = Inner + result * livezoneSize;
            return true;
        }
    }

    public sealed class JsmStickShapes
    {
        private float windingAngle;

        public float WindingAngle => windingAngle;

        public void Reset() => windingAngle = 0.0f;

        // _ANGLE_TO_X (isX) and _ANGLE_TO_Y: the angle of the processed stick, from straight up or across, as one axis.
        // 'stickX' and 'stickY' are the stick after its dead zones. False when nothing is written.
        public static bool AngleTo(float stickX, float stickY, bool isX, float angleInner, float angleOuter, float stickPower,
            JsmUndeadzone undeadzone, out float value)
        {
            value = 0.0f;
            float stickLength = MathF.Sqrt(stickX * stickX + stickY * stickY);
            if (!(stickLength > 0.0f)) return false;
            float absX = MathF.Abs(stickX);
            float absY = MathF.Abs(stickY);
            float stickAngle = isX ? MathF.Atan2(stickX, absY) : MathF.Atan2(stickY, absX);
            float absAngle = MathF.Abs(stickAngle * 180.0f / MathF.PI);
            float signAngle = stickAngle < 0.0f ? -1.0f : 1.0f;
            float absStickValue = Math.Clamp((absAngle - angleInner) / (90.0f - angleOuter - angleInner), 0.0f, 1.0f);
            absStickValue *= MathF.Pow(stickLength, stickPower);
            if (!undeadzone.Apply(absStickValue, out absStickValue)) return false;
            value = signAngle * absStickValue;
            return true;
        }

        // _WIND_X: turning the stick round winds an angle up, which is the stick's X. 'lastX' and 'lastY' are the stick of
        // the last poll after its dead zones. Runs every poll, since it unwinds by itself.
        public bool Wind(float stickX, float stickY, float lastX, float lastY, float deltaTime, float range, float power,
            float unwindRate, JsmUndeadzone undeadzone, out float value)
        {
            float stickLength = MathF.Sqrt(stickX * stickX + stickY * stickY);
            if (stickLength > 0.0f && lastX != 0.0f && lastY != 0.0f)
            {
                float stickAngle = MathF.Atan2(-stickX, stickY);
                float lastStickAngle = MathF.Atan2(-lastX, lastY);
                float angleChange = FMod((stickAngle - lastStickAngle) + MathF.PI, 2.0f * MathF.PI);
                if (angleChange < 0) angleChange += 2.0f * MathF.PI;
                angleChange -= MathF.PI;
                windingAngle -= angleChange * stickLength * 180.0f / MathF.PI;
            }

            if (stickLength < 1.0f)
            {
                float absWindingAngle = MathF.Abs(windingAngle);
                float unwindAmount = unwindRate * (1.0f - stickLength) * deltaTime;
                float windingSign = windingAngle < 0.0f ? -1.0f : 1.0f;
                if (absWindingAngle <= unwindAmount) windingAngle = 0.0f;
                else windingAngle -= unwindAmount * windingSign;
            }

            float newWindingSign = windingAngle < 0.0f ? -1.0f : 1.0f;
            float newAbsWindingAngle = MathF.Abs(windingAngle);
            if (power == 0.0f) power = 1.0f;
            float windingRemapped = MathF.Min(MathF.Pow(newAbsWindingAngle / range * 2.0f, power), 1.0f);
            if (!undeadzone.Apply(windingRemapped, out windingRemapped))
            {
                value = 0.0f;
                return false;
            }

            value = newWindingSign * windingRemapped;
            return true;
        }

        // C's fmodf: the remainder with the sign of the dividend.
        private static float FMod(float x, float y) => x % y;
    }
}

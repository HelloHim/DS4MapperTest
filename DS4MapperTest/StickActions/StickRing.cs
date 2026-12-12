using System;

namespace DS4MapperTest.StickActions
{
    // JoyShockMapper's RingMode: where a stick's ring button (LRING, RRING, MRING, TRING) is pressed. OUTER is its default.
    public enum StickRingMode
    {
        Outer,
        Inner,
    }

    // The stick ring button, in every stick mode: JoyShock::processStick (JoyShock.cpp 1135-1154 at JSM_custom_curve
    // 0ace2da) after JoyShock::processDeadZones (853-877). Single precision, as JoyShockMapper.
    public static class StickRing
    {
        // JoyShockMapper's STICK_DEADZONE_INNER and STICK_DEADZONE_OUTER defaults.
        public const double DefaultDeadZoneInner = 0.15;
        public const double DefaultDeadZoneOuter = 0.1;

        // The length past which the outer ring is pressed and below which the inner ring is.
        public const float RingRadius = 0.7f;

        public static StickRingMode Parse(string text)
        {
            return Enum.TryParse(text, true, out StickRingMode parsed) && Enum.IsDefined(typeof(StickRingMode), parsed)
                ? parsed
                : StickRingMode.Outer;
        }

        // x and y are the stick from -1 to 1 after STICK_AXIS and CONTROLLER_ORIENTATION; innerDeadzone and
        // outerDeadzone the STICK_DEADZONE_INNER and STICK_DEADZONE_OUTER settings (the outer one measured from the edge).
        public static bool IsPressed(float x, float y, StickRingMode mode, float innerDeadzone, float outerDeadzone)
        {
            float stickLength = ProcessedLength(x, y, innerDeadzone, 1.0f - outerDeadzone);
            return mode == StickRingMode.Inner
                ? stickLength > 0.0f && stickLength < RingRadius
                : stickLength > RingRadius;
        }

        // The stick's length after JoyShockMapper's dead zones, outerEdge being 1 - STICK_DEADZONE_OUTER.
        public static float ProcessedLength(float x, float y, float innerDeadzone, float outerEdge)
        {
            float length = MathF.Sqrt(x * x + y * y);
            if (length <= innerDeadzone)
            {
                return 0.0f;
            }

            if (length >= outerEdge)
            {
                x /= length;
                y /= length;
            }
            else
            {
                float scaledLength = (length - innerDeadzone) / (outerEdge - innerDeadzone);
                float rescale = scaledLength / length;
                x *= rescale;
                y *= rescale;
            }

            return MathF.Sqrt(x * x + y * y);
        }

        // The stick action's own dead zones as JoyShockMapper's STICK_DEADZONE_INNER and _OUTER, the way the JSM text
        // reads them from it (JsmStickProjection): a Directional Pad, Joystick Mouse, virtual stick, Mouse Ring, Hybrid
        // Aim or Scroll Wheel's DeadZone; MaxZone = 1 - outer; a flick stick's thresholds. A zone the action has no
        // setting for keeps JoyShockMapper's default (0.15 and 0.1), as does a stick with nothing bound.
        public static void DeadZonesOf(StickMapAction action, ref double inner, ref double outer)
        {
            switch (action)
            {
                case StickPadAction pad:
                    inner = pad.DeadMod.DeadZone;
                    break;
                case StickMouse mouse:
                    inner = mouse.DeadMod.DeadZone;
                    outer = 1.0 - mouse.DeadMod.MaxZone;
                    break;
                case StickTranslate translate:
                    inner = translate.DeadMod.DeadZone;
                    outer = 1.0 - translate.DeadMod.MaxZone;
                    break;
                case StickHybridAim hybrid:
                    inner = hybrid.DeadMod.DeadZone;
                    outer = 1.0 - hybrid.DeadMod.MaxZone;
                    break;
                case StickMouseRing ring:
                    inner = ring.DeadMod.DeadZone;
                    break;
                case StickCircular circular:
                    inner = circular.DeadMod.DeadZone;
                    break;
                case StickFlickStick flick:
                    // FLICK's threshold is the outer edge and its release is 90% of the way from the inner zone to it.
                    double edge = flick.FlickThreshold;
                    outer = 1.0 - edge;
                    if (flick.HasReleaseThreshold)
                    {
                        inner = Math.Clamp((flick.ReleaseThreshold - FlickReleaseShare * edge) / (1.0 - FlickReleaseShare), 0.0, edge);
                    }

                    break;
            }
        }

        // JsmStickProjection.FlickReleaseShare.
        private const double FlickReleaseShare = 0.9;
    }
}

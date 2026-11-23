using DS4MapperTest.StickActions;
using System;

namespace DS4MapperTest.GyroActions
{
    // MOTION_STICK_MODE values the app runs for the motion stick: the directions and the ring.
    public enum JsmMotionStickMode
    {
        NoMouse,
        InnerRing,
        OuterRing,
    }

    public struct JsmMotionStickSettings
    {
        public JsmMotionStickMode Mode;
        public StickRingMode RingMode;
        public bool InvertX;
        public bool InvertY;

        // MOTION_DEADZONE_INNER and MOTION_DEADZONE_OUTER and LEAN_THRESHOLD, in degrees as the text says them.
        public float InnerDeadzone;
        public float OuterDeadzone;
        public float LeanThreshold;
        public ControllerOrientationChoice Orientation;
    }

    public struct JsmMotionStickOutput
    {
        public bool Up;
        public bool Down;
        public bool Left;
        public bool Right;
        public bool Ring;
        public bool LeanLeft;
        public bool LeanRight;
    }

    // JoyShockMapper's motion stick and leaning from the gravity direction: main.cpp joyShockPollCallback (JSM_custom_curve
    // 0ace2da, 1280-1327) with the ring and direction part of JoyShock::processStick (JoyShock.cpp 1103-1154, 1243-1254).
    // The motion dead zones are degrees, which JoyShock::getSetting divides by 180 (JoyShock.cpp 159-162). The gravity is
    // GamepadMotion's, in its controller space (x right, y up, z towards the player), with no neutral rotation
    // (SET_MOTION_STICK_NEUTRAL is not supported). Single precision, as JoyShockMapper.
    public static class JsmMotionStick
    {
        public const float DefaultInnerDeadzone = 15.0f;
        public const float DefaultOuterDeadzone = 135.0f;
        public const float DefaultLeanThreshold = 15.0f;

        public static JsmMotionStickOutput Process(in JsmMotionStickSettings settings, float gravX, float gravY, float gravZ)
        {
            JsmMotionStickOutput output = default;

            // Use the gravity vector's deflection.
            float calX = gravX * (settings.InvertX ? -1.0f : 1.0f);
            float calY = -gravZ * (settings.InvertY ? -1.0f : 1.0f);
            float gravLength2D = MathF.Sqrt(gravX * gravX + gravZ * gravZ);
            float gravStickDeflection = (float)(MathF.Atan2(gravLength2D, -gravY) / Math.PI);
            if (gravLength2D > 0)
            {
                calX *= gravStickDeflection / gravLength2D;
                calY *= gravStickDeflection / gravLength2D;
            }

            // processStick: the orientation, the dead zones, the ring and the directions.
            float stickX = calX, stickY = calY, temp;
            switch (settings.Orientation)
            {
                case ControllerOrientationChoice.Left:
                    temp = stickX;
                    stickX = -stickY;
                    stickY = temp;
                    break;
                case ControllerOrientationChoice.Right:
                    temp = stickX;
                    stickX = stickY;
                    stickY = -temp;
                    break;
                case ControllerOrientationChoice.Backward:
                    stickX = -stickX;
                    stickY = -stickY;
                    break;
            }

            float innerDeadzone = settings.InnerDeadzone / 180.0f;
            float outerDeadzone = 1.0f - settings.OuterDeadzone / 180.0f;
            ProcessDeadZones(ref stickX, ref stickY, innerDeadzone, outerDeadzone);
            float absX = MathF.Abs(stickX);
            float absY = MathF.Abs(stickY);
            float stickLength = MathF.Sqrt(stickX * stickX + stickY * stickY);
            output.Ring = settings.RingMode == StickRingMode.Inner && stickLength > 0.0f && stickLength < StickRing.RingRadius ||
                settings.RingMode == StickRingMode.Outer && stickLength > StickRing.RingRadius;
            output.Left = stickX < -0.5f * absY;
            output.Right = stickX > 0.5f * absY;
            output.Down = stickY < -0.5f * absX;
            output.Up = stickY > 0.5f * absX;

            // Leaning, with the side the way the controller is held.
            float gravLength3D = MathF.Sqrt(gravX * gravX + gravY * gravY + gravZ * gravZ);
            if (gravLength3D > 0)
            {
                float gravSideDir;
                switch (settings.Orientation)
                {
                    case ControllerOrientationChoice.Left:
                        gravSideDir = gravZ;
                        break;
                    case ControllerOrientationChoice.Right:
                        gravSideDir = -gravZ;
                        break;
                    case ControllerOrientationChoice.Backward:
                        gravSideDir = -gravX;
                        break;
                    default:
                        gravSideDir = gravX;
                        break;
                }

                float gravDirX = gravSideDir / gravLength3D;
                float sinLeanThreshold = (float)Math.Sin(settings.LeanThreshold * Math.PI / 180.0f);
                output.LeanLeft = gravDirX < -sinLeanThreshold;
                output.LeanRight = gravDirX > sinLeanThreshold;
            }

            return output;
        }

        // JoyShock::processDeadZones.
        private static void ProcessDeadZones(ref float x, ref float y, float innerDeadzone, float outerDeadzone)
        {
            float length = MathF.Sqrt(x * x + y * y);
            if (length <= innerDeadzone)
            {
                x = 0.0f;
                y = 0.0f;
                return;
            }

            if (length >= outerDeadzone)
            {
                x /= length;
                y /= length;
                return;
            }

            float scaledLength = (length - innerDeadzone) / (outerDeadzone - innerDeadzone);
            float rescale = scaledLength / length;
            x *= rescale;
            y *= rescale;
        }
    }
}

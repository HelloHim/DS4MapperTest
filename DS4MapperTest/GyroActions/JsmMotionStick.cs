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

        // The modes that drive a virtual stick (a virtual controller is needed): the stick itself, JSM-CC's angle to an axis, winding,
        // and steering by leaning (the motion stick's own).
        LeftStick,
        RightStick,
        LeftAngleToX,
        LeftAngleToY,
        RightAngleToX,
        RightAngleToY,
        LeftWindX,
        RightWindX,
        LeftSteerX,
        RightSteerX,

        // The mouse modes: the stick runs a stick action of its own (the Motion Stick input), as the left and right sticks do.
        Aim,
        Flick,
        FlickOnly,
        RotateOnly,
        MouseRing,
        MouseArea,
        HybridAim,
        ScrollWheel,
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

        // The stick after the orientation and the dead zones (stick space, y up), its length, and the same for the last poll's
        // gravity (PreviousX and PreviousY), which JoyShockMapper's virtual stick output and winding use.
        public float StickX, StickY, StickLength;
        public float PreviousX, PreviousY;

        // The raw deflection of this poll (before the orientation), to give back next poll.
        public float CalX, CalY;

        // Steering: the sideways lean of the gravity as the sine of the angle, and whether the controller is upside down.
        public float GravDirX;
        public bool GravityHasLength;
        public bool UpsideDown;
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

        public static JsmMotionStickOutput Process(in JsmMotionStickSettings settings, float gravX, float gravY, float gravZ,
            float previousCalX = 0.0f, float previousCalY = 0.0f)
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

            output.CalX = calX;
            output.CalY = calY;

            // processStick: the orientation, the dead zones, the ring and the directions.
            float stickX = calX, stickY = calY;
            float lastX = previousCalX, lastY = previousCalY;
            Orient(settings.Orientation, ref stickX, ref stickY);
            Orient(settings.Orientation, ref lastX, ref lastY);

            float innerDeadzone = settings.InnerDeadzone / 180.0f;
            float outerDeadzone = 1.0f - settings.OuterDeadzone / 180.0f;
            ProcessDeadZones(ref lastX, ref lastY, innerDeadzone, outerDeadzone);
            ProcessDeadZones(ref stickX, ref stickY, innerDeadzone, outerDeadzone);
            output.PreviousX = lastX;
            output.PreviousY = lastY;
            output.StickX = stickX;
            output.StickY = stickY;
            float absX = MathF.Abs(stickX);
            float absY = MathF.Abs(stickY);
            float stickLength = MathF.Sqrt(stickX * stickX + stickY * stickY);
            output.Ring = settings.RingMode == StickRingMode.Inner && stickLength > 0.0f && stickLength < StickRing.RingRadius ||
                settings.RingMode == StickRingMode.Outer && stickLength > StickRing.RingRadius;
            output.StickLength = stickLength;

            // The directions belong to NO_MOUSE (JoyShock.cpp 1243-1254); the ring is set whatever the mode.
            if (settings.Mode == JsmMotionStickMode.NoMouse || settings.Mode == JsmMotionStickMode.InnerRing || settings.Mode == JsmMotionStickMode.OuterRing)
            {
                output.Left = stickX < -0.5f * absY;
                output.Right = stickX > 0.5f * absY;
                output.Down = stickY < -0.5f * absX;
                output.Up = stickY > 0.5f * absX;
            }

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
                output.GravDirX = gravDirX;
                output.GravityHasLength = true;
                output.UpsideDown = gravY > 0.0f;
                float sinLeanThreshold = (float)Math.Sin(settings.LeanThreshold * Math.PI / 180.0f);
                output.LeanLeft = gravDirX < -sinLeanThreshold;
                output.LeanRight = gravDirX > sinLeanThreshold;
            }

            return output;
        }

        // The controller orientation of JoyShock::processStick (JoyShock.cpp 1106-1131).
        private static void Orient(ControllerOrientationChoice orientation, ref float x, ref float y)
        {
            float temp;
            switch (orientation)
            {
                case ControllerOrientationChoice.Left:
                    temp = x;
                    x = -y;
                    y = temp;
                    break;
                case ControllerOrientationChoice.Right:
                    temp = x;
                    x = y;
                    y = -temp;
                    break;
                case ControllerOrientationChoice.Backward:
                    x = -x;
                    y = -y;
                    break;
            }
        }

        // The steering mode of the motion stick (main.cpp 1330-1375): the sideways lean of the gravity as one axis of the
        // virtual stick, through that stick's dead zone settings. False when nothing is written.
        public static bool Steer(in JsmMotionStickOutput motion, float motionInner, float motionOuter, float stickPower, JsmUndeadzone undeadzone, out float value)
        {
            value = 0.0f;
            if (!motion.GravityHasLength) return false;
            float leanAngle = MathF.Asin(Math.Clamp(motion.GravDirX, -1.0f, 1.0f)) * 180.0f / MathF.PI;
            float leanSign = leanAngle < 0.0f ? -1.0f : 1.0f;
            float absLeanAngle = MathF.Abs(leanAngle);
            if (motion.UpsideDown) absLeanAngle = 180.0f - absLeanAngle;
            float remapped = MathF.Pow(Math.Clamp((absLeanAngle - motionInner) / (180.0f - motionOuter - motionInner), 0.0f, 1.0f), stickPower);
            if (!undeadzone.Apply(remapped, out remapped)) return false;
            value = leanSign * remapped;
            return true;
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

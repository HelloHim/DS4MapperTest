using DS4MapperTest.StickActions;
using System;

namespace DS4MapperTest.TouchpadActions
{
    // JoyShockMapper's TOUCHPAD_MODE for a touchpad with no action of the app's own: GRID_AND_STICK (the default) or MOUSE.
    // PS_TOUCHPAD is the app's Touchpad Passthrough action instead.
    public enum JsmTouchpadMode
    {
        GridAndStick,
        Mouse,
    }

    // TOUCH_STICK_MODE values the app runs for the touch stick: the directions and the ring.
    public enum JsmTouchStickMode
    {
        NoMouse,
        InnerRing,
        OuterRing,

        // The modes that drive a virtual stick (a virtual controller is needed), as for the motion stick.
        LeftStick,
        RightStick,
        LeftAngleToX,
        LeftAngleToY,
        RightAngleToX,
        RightAngleToY,
        LeftWindX,
        RightWindX,

        // The mouse modes: the touch stick runs a stick action of its own (the Touch Stick input).
        Aim,
        Flick,
        FlickOnly,
        RotateOnly,
        MouseRing,
        MouseArea,
        HybridAim,
        ScrollWheel,
    }

    // The settings JsmTouchpad reads each poll (Profile).
    public struct JsmTouchpadSettings
    {
        public JsmTouchpadMode Mode;
        public float GridX;
        public float GridY;
        public float SensX;
        public float SensY;
        public JsmTouchStickMode StickMode;
        public StickRingMode RingMode;
        public bool InvertX;
        public bool InvertY;
        public float Radius;
        public float InnerDeadzone;
        public ControllerOrientationChoice Orientation;
    }

    // What JsmTouchpad decided this poll: the virtual buttons and the mouse motion.
    public struct JsmTouchpadOutput
    {
        // Bit i: touch grid button i + 1 (T1 to T25).
        public int Grid;
        public bool Up;
        public bool Down;
        public bool Left;
        public bool Right;
        public bool Ring;
        public float MouseX;
        public float MouseY;

        // The two touch sticks after the orientation and dead zones, for the virtual stick modes.
        public JsmVirtualStickInput Stick0, Stick1;
    }

    // JoyShockMapper's touchpad, for the first two touch points: main.cpp touchCallback (JSM_custom_curve 0ace2da, 162-293)
    // with TOUCH_POINT (127-150), JoyShock::handleTouchStickChange (JoyShock.cpp 1556-1592) and the ring and direction
    // part of JoyShock::processStick (1103-1154, 1243-1254). Single precision, as JoyShockMapper. The touchpad is
    // SDLWrapper's 1920 x 920 (GetTouchpadDimension), positions 0 to 1 from the top left.
    public sealed class JsmTouchpad
    {
        public const float TouchpadWidth = 1920.0f;
        public const float TouchpadHeight = 920.0f;
        public const int MaxGridButtons = 25;

        // A touch point now and the poll before: position, or null when lifted.
        private readonly (float X, float Y)?[] previous = new (float, float)?[2];
        private readonly TouchStick[] sticks = { new TouchStick(), new TouchStick() };

        private sealed class TouchStick
        {
            public float LocationX;
            public float LocationY;
            public bool PrevDown;
            // The stick of the last poll, after the axis signs and before the orientation (Stick::lastX and lastY).
            public float LastX;
            public float LastY;
        }

        public void Reset()
        {
            previous[0] = previous[1] = null;
            foreach (TouchStick stick in sticks)
            {
                stick.LocationX = stick.LocationY = 0.0f;
                stick.PrevDown = false;
                stick.LastX = stick.LastY = 0.0f;
            }
        }

        // point0 and point1: the first two touch points, null when not touching.
        public JsmTouchpadOutput Process(in JsmTouchpadSettings settings, (float X, float Y)? point0, (float X, float Y)? point1)
        {
            JsmTouchpadOutput output = default;
            TouchPoint p0 = new TouchPoint(point0, previous[0]);
            TouchPoint p1 = new TouchPoint(point1, previous[1]);
            previous[0] = point0;
            previous[1] = point1;

            if (settings.Mode == JsmTouchpadMode.GridAndStick)
            {
                int index0 = -1, index1 = -1;
                if (p0.IsDown)
                {
                    p0.PosY += 1e-6f;
                    float row = MathF.Ceiling(p0.PosY * settings.GridY) - 1.0f;
                    float col = MathF.Ceiling(p0.PosX * settings.GridX) - 1.0f;
                    index0 = (int)(row * settings.GridX + col);
                }

                if (p1.IsDown)
                {
                    float row = MathF.Ceiling(p1.PosY * settings.GridY) - 1.0f;
                    float col = MathF.Ceiling(p1.PosX * settings.GridX) - 1.0f;
                    index1 = (int)(row * settings.GridX + col);
                }

                int count = Math.Min(MaxGridButtons, (int)(settings.GridX * settings.GridY));
                for (int i = 0; i < count; i++)
                {
                    if (i == index0 || i == index1) output.Grid |= 1 << i;
                }

                TouchStickChange(settings, sticks[0], p0.IsDown, p0.MovX, p0.MovY, ref output, ref output.Stick0);
                TouchStickChange(settings, sticks[1], p1.IsDown, p1.MovX, p1.MovY, ref output, ref output.Stick1);
            }
            else
            {
                // MOUSE: the first point that is down moves the mouse; the second is ignored.
                if (p0.IsDown || p1.IsDown)
                {
                    TouchPoint down = p0.IsDown ? p0 : p1;
                    output.MouseX = down.MovX * settings.SensX;
                    output.MouseY = down.MovY * settings.SensY;
                }

                foreach (TouchStick stick in sticks)
                {
                    stick.LocationX = stick.LocationY = 0.0f;
                    stick.PrevDown = false;
                }
            }

            return output;
        }

        private static void TouchStickChange(in JsmTouchpadSettings settings, TouchStick ts, bool down, short movX, short movY, ref JsmTouchpadOutput output, ref JsmVirtualStickInput virtualInput)
        {
            float stickX = down ? Math.Clamp((ts.LocationX + movX) / settings.Radius, -1.0f, 1.0f) : 0.0f;
            float stickY = down ? Math.Clamp((ts.LocationY - movY) / settings.Radius, -1.0f, 1.0f) : 0.0f;
            stickX *= settings.InvertX ? -1.0f : 1.0f;
            stickY *= settings.InvertY ? -1.0f : 1.0f;

            // processStick: the orientation, the dead zones (the touch stick has no outer one), the directions and the ring.
            float rawX = stickX, rawY = stickY;
            float lastX = ts.LastX, lastY = ts.LastY;
            Orient(settings.Orientation, ref stickX, ref stickY);
            Orient(settings.Orientation, ref lastX, ref lastY);
            ProcessDeadZones(ref lastX, ref lastY, settings.InnerDeadzone, 1.0f);
            ProcessDeadZones(ref stickX, ref stickY, settings.InnerDeadzone, 1.0f);
            ts.LastX = rawX;
            ts.LastY = rawY;
            virtualInput = new JsmVirtualStickInput
            {
                StickX = stickX, StickY = stickY, StickLength = MathF.Sqrt(stickX * stickX + stickY * stickY), PreviousX = lastX, PreviousY = lastY,
                Idle = !down && !ts.PrevDown,
            };
            // The directions belong to NO_MOUSE (the ring is set whatever the mode).
            bool directions = settings.StickMode == JsmTouchStickMode.NoMouse || settings.StickMode == JsmTouchStickMode.InnerRing || settings.StickMode == JsmTouchStickMode.OuterRing;
            float absX = MathF.Abs(stickX);
            float absY = MathF.Abs(stickY);
            float stickLength = MathF.Sqrt(stickX * stickX + stickY * stickY);
            bool ring = settings.RingMode == StickRingMode.Inner && stickLength > 0.0f && stickLength < StickRing.RingRadius ||
                settings.RingMode == StickRingMode.Outer && stickLength > StickRing.RingRadius;
            output.Ring |= ring;
            if (directions)
            {
                output.Left |= stickX < -0.5f * absY;
                output.Right |= stickX > 0.5f * absY;
                output.Down |= stickY < -0.5f * absX;
                output.Up |= stickY > 0.5f * absX;
            }

            if (!down && ts.PrevDown)
            {
                ts.LocationX = ts.LocationY = 0.0f;
            }
            else
            {
                ts.LocationX += movX;
                ts.LocationY -= movY;
            }

            ts.PrevDown = down;
        }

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

        // TOUCH_POINT: the position (-1 when lifted) and the movement since the last poll in touchpad units.
        private struct TouchPoint
        {
            public float PosX;
            public float PosY;
            public short MovX;
            public short MovY;

            public TouchPoint((float X, float Y)? now, (float X, float Y)? before)
            {
                PosX = PosY = -1.0f;
                MovX = MovY = 0;
                if (now.HasValue)
                {
                    (float X, float Y) position = now.Value;
                    PosX = position.X;
                    PosY = position.Y;
                    if (before.HasValue)
                    {
                        (float X, float Y) last = before.Value;
                        MovX = unchecked((short)(int)((position.X - last.X) * TouchpadWidth));
                        MovY = unchecked((short)(int)((position.Y - last.Y) * TouchpadHeight));
                    }
                }
            }

            public bool IsDown => PosX >= 0.0f && PosX <= 1.0f && PosY >= 0.0f && PosY <= 1.0f;
        }
    }
}

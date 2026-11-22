using System;

namespace DS4MapperTest.StickActions
{
    // JoyShockMapper's CONTROLLER_ORIENTATION: how the controller is held. JOYCON_SIDEWAYS is LEFT for a left Joy-Con,
    // RIGHT for a right Joy-Con and FORWARD for anything else (main.cpp, the CONTROLLER_ORIENTATION setting read); the app
    // reads one controller per profile and never a half of a Joy-Con pair, so it is FORWARD.
    public enum ControllerOrientationChoice
    {
        Forward,
        Left,
        Right,
        Backward,
        JoyconSideways,
    }

    // What JoyShockMapper does to each stick poll before any stick mode sees it: LEFT_STICK_AXIS and RIGHT_STICK_AXIS
    // flip the raw stick (main.cpp 1259-1276, calX = GetLeftX * axisSign.first), then CONTROLLER_ORIENTATION turns it
    // (JoyShock::processStick, JoyShock.cpp 1106-1131), and the last poll's stick the same way, whatever the stick is bound to.
    public static class StickInputTransform
    {
        public static ControllerOrientationChoice ParseOrientation(string text)
        {
            return Enum.TryParse(text, true, out ControllerOrientationChoice parsed) && Enum.IsDefined(typeof(ControllerOrientationChoice), parsed)
                ? parsed
                : ControllerOrientationChoice.Forward;
        }

        // x is right positive and y up positive, in whole stick units (the app's integer stick axis).
        public static (int X, int Y) Apply(int x, int y, bool invertX, bool invertY, ControllerOrientationChoice orientation)
        {
            if (invertX) x = -x;
            if (invertY) y = -y;
            switch (orientation)
            {
                case ControllerOrientationChoice.Left:
                    return (-y, x);
                case ControllerOrientationChoice.Right:
                    return (y, -x);
                case ControllerOrientationChoice.Backward:
                    return (-x, -y);
                default:
                    return (x, y);
            }
        }
    }
}

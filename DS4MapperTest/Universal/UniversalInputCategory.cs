namespace DS4MapperTest.Universal
{
    public enum UniversalInputCategory
    {
        FaceButton,
        DPad,
        Shoulder,
        Trigger,
        Stick,
        StickClick,
        StickTouch,
        Menu,
        System,
        Capture,
        Mute,
        QuickAccess,
        RearControl,
        SideControl,
        TouchSurface,
        TouchSurfaceClick,
        MotionSensor,
        Miscellaneous,

        // Buttons the mapper works out from another input (stick rings, motion stick, touch grid).
        Virtual,
    }
}

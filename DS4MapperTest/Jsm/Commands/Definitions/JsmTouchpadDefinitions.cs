// Generated from the JoyShockMapper sources pinned in JsmCorpus/jsm-3.6.2-commands.txt (and JSM-CC for
// the Jsmcc file) with the status of each command from JSM_PLAN.md section 2. Help text is JoyShockMapper's
// own (MIT licence), shortened where it is very long.
using DS4MapperTest.Jsm.Parsing;

namespace DS4MapperTest.Jsm.Commands
{
    // Touchpad settings (JSM_PLAN.md 2.9).
    internal static class JsmTouchpadDefinitions
    {
        public static void Register(JsmCommandTableBuilder t)
        {
            t.Pending("TOUCHPAD_MODE", 15, valueKind: JsmValueKind.Enum,
                category: "Touchpad",
                help: "Assign a mode to the touchpad. Valid values are GRID_AND_STICK or MOUSE.",
                syntax: "GRID_AND_STICK | MOUSE | PS_TOUCHPAD",
                example: "TOUCHPAD_MODE = GRID_AND_STICK",
                defaultText: "GRID_AND_STICK",
                enumValues: new[] { "GRID_AND_STICK", "MOUSE", "PS_TOUCHPAD" });
            t.Pending("GRID_SIZE", 15, valueKind: JsmValueKind.FloatXY,
                category: "Touchpad",
                help: "When TOUCHPAD_MODE is set to GRID_AND_STICK, this variable sets the number of rows and columns in the grid. The product of the two numbers need to be between 1 and 25.",
                syntax: "x [y]",
                example: "GRID_SIZE = 2 1",
                defaultText: "2 1",
                chordable: false);
            t.Pending("TOUCHPAD_SENS", 15, valueKind: JsmValueKind.FloatXY,
                category: "Touchpad",
                help: "Changes the sensitivity of the touchpad when set as a mouse. Enter a second value for a different vertical sensitivity.",
                syntax: "x [y]",
                example: "TOUCHPAD_SENS = 1",
                defaultText: "1");
            t.Preserved("TOUCH_STICK_MODE", "The touch stick is outside version 1 (JSM_PLAN.md 2.9).", valueKind: JsmValueKind.Enum,
                category: "Touchpad",
                help: "Set a mouse mode for the touchpad stick. Valid values are the following: NO_MOUSE, AIM, FLICK, FLICK_ONLY, ROTATE_ONLY, MOUSE_RING, MOUSE_AREA, OUTER_RING, INNER_RING",
                syntax: "VALUE",
                example: "TOUCH_STICK_MODE = NO_MOUSE",
                defaultText: "NO_MOUSE",
                enumValues: new[] { "NO_MOUSE", "AIM", "FLICK", "FLICK_ONLY", "ROTATE_ONLY", "MOUSE_RING", "MOUSE_AREA", "OUTER_RING", "INNER_RING", "SCROLL_WHEEL", "HYBRID_AIM", "LEFT_STICK", "RIGHT_STICK", "LEFT_ANGLE_TO_X", "LEFT_ANGLE_TO_Y", "RIGHT_ANGLE_TO_X", "RIGHT_ANGLE_TO_Y", "LEFT_STEER_X", "RIGHT_STEER_X", "LEFT_WIND_X", "RIGHT_WIND_X" });
            t.Preserved("TOUCH_RING_MODE", "The touch stick is outside version 1 (JSM_PLAN.md 2.9).", valueKind: JsmValueKind.Enum,
                category: "Touchpad",
                help: "Sets the ring mode for the touch stick. Valid values are INNER and OUTER",
                syntax: "OUTER | INNER",
                example: "TOUCH_RING_MODE = OUTER",
                defaultText: "OUTER",
                enumValues: new[] { "OUTER", "INNER" });
            t.Preserved("TOUCH_STICK_AXIS", "The touch stick is outside version 1 (JSM_PLAN.md 2.9).", valueKind: JsmValueKind.AxisSignPair,
                category: "Touchpad",
                help: "When in AIM mode, set stick X axis inversion. Valid values are the following: STANDARD or 1, and INVERTED or -1",
                syntax: "AXIS [AXIS]",
                example: "TOUCH_STICK_AXIS = STANDARD",
                defaultText: "STANDARD");
            t.Preserved("TOUCH_STICK_RADIUS", "The touch stick is outside version 1 (JSM_PLAN.md 2.9).", valueKind: JsmValueKind.Float,
                category: "Touchpad",
                help: "Set the radius of the touchpad stick. The center of the stick is always the first point of contact. Use a very large value (ex: 800) to use it as swipe gesture.",
                syntax: "x",
                example: "TOUCH_STICK_RADIUS = 300",
                defaultText: "300",
                unit: "px");
            t.Preserved("TOUCH_DEADZONE_INNER", "The touch stick is outside version 1 (JSM_PLAN.md 2.9).", valueKind: JsmValueKind.Float,
                category: "Touchpad",
                help: "Sets the radius of the circle in which a touch stick input sends no output.",
                syntax: "x",
                example: "TOUCH_DEADZONE_INNER = 0.3",
                defaultText: "0.3");
            t.Preserved("TOUCHPAD_DUAL_STAGE_MODE", "The touchpad click has no dual stage mode in the app (JSM_PLAN.md 2.9).", valueKind: JsmValueKind.TriggerMode,
                category: "Touchpad",
                help: "Dual stage mode for the touchpad TOUCH and CAPTURE (i.e. click) bindings.",
                syntax: "MODE",
                example: "TOUCHPAD_DUAL_STAGE_MODE = NO_SKIP",
                defaultText: "NO_SKIP");
        }
    }
}

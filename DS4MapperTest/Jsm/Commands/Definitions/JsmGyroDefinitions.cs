// Generated from the JoyShockMapper sources pinned in JsmCorpus/jsm-3.6.2-commands.txt (and JSM-CC for
// the Jsmcc file) with the status of each command from JSM_PLAN.md section 2. Help text is JoyShockMapper's
// own (MIT licence), shortened where it is very long.
using DS4MapperTest.Jsm.Parsing;

namespace DS4MapperTest.Jsm.Commands
{
    // Gyro settings (JSM_PLAN.md 2.5).
    internal static class JsmGyroDefinitions
    {
        public static void Register(JsmCommandTableBuilder t)
        {
            t.Implemented("GYRO_SENS", valueKind: JsmValueKind.FloatXY,
                category: "Gyro",
                help: "Sets a gyro sensitivity to use. This sets both MIN_GYRO_SENS and MAX_GYRO_SENS to the same values. You can assign a second value as a different vertical sensitivity.",
                syntax: "x [y]",
                example: "GYRO_SENS = 0",
                defaultText: "0");
            t.Implemented("MIN_GYRO_SENS", valueKind: JsmValueKind.FloatXY,
                category: "Gyro",
                help: "Minimum gyro sensitivity when turning controller at or below MIN_GYRO_THRESHOLD. You can assign a second value as a different vertical sensitivity.",
                syntax: "x [y]",
                example: "MIN_GYRO_SENS = 0",
                defaultText: "0");
            t.Implemented("MAX_GYRO_SENS", valueKind: JsmValueKind.FloatXY,
                category: "Gyro",
                help: "Maximum gyro sensitivity when turning controller at or above MAX_GYRO_THRESHOLD. You can assign a second value as a different vertical sensitivity.",
                syntax: "x [y]",
                example: "MAX_GYRO_SENS = 0",
                defaultText: "0");
            t.Implemented("MIN_GYRO_THRESHOLD", valueKind: JsmValueKind.Float,
                category: "Gyro",
                help: "Degrees per second at and below which to apply minimum gyro sensitivity.",
                syntax: "x",
                example: "MIN_GYRO_THRESHOLD = 0",
                defaultText: "0",
                unit: "deg/s");
            t.Implemented("MAX_GYRO_THRESHOLD", valueKind: JsmValueKind.Float,
                category: "Gyro",
                help: "Degrees per second at and above which to apply maximum gyro sensitivity.",
                syntax: "x",
                example: "MAX_GYRO_THRESHOLD = 0",
                defaultText: "0",
                unit: "deg/s");
            t.Implemented("GYRO_SPACE", valueKind: JsmValueKind.Enum,
                category: "Gyro",
                help: "How gyro input is converted to 2D input. With LOCAL, your MOUSE_X_FROM_GYRO_AXIS and MOUSE_Y_FROM_GYRO_AXIS settings decide which local angular axis maps to which 2D mouse axis. Your other options are PLAYER_TURN and PLAYER_LEAN. These both take gravity into account to combine your axes more reliably.",
                syntax: "LOCAL | PLAYER_TURN | PLAYER_LEAN | WORLD_TURN | WORLD_LEAN | YAW_PLUS_ROLL",
                example: "GYRO_SPACE = LOCAL",
                defaultText: "LOCAL",
                enumValues: new[] { "LOCAL", "PLAYER_TURN", "PLAYER_LEAN", "WORLD_TURN", "WORLD_LEAN", "YAW_PLUS_ROLL" });
            t.Implemented("MOUSE_X_FROM_GYRO_AXIS", valueKind: JsmValueKind.Enum,
                category: "Gyro",
                help: "Pick a gyro axis to operate on the mouse's X axis. Valid values are the following: X, Y and Z.",
                syntax: "NONE | X | Y | Z",
                example: "MOUSE_X_FROM_GYRO_AXIS = Y",
                defaultText: "Y",
                enumValues: new[] { "NONE", "X", "Y", "Z" });
            t.Implemented("MOUSE_Y_FROM_GYRO_AXIS", valueKind: JsmValueKind.Enum,
                category: "Gyro",
                help: "Pick a gyro axis to operate on the mouse's Y axis. Valid values are the following: X, Y and Z.",
                syntax: "NONE | X | Y | Z",
                example: "MOUSE_Y_FROM_GYRO_AXIS = X",
                defaultText: "X",
                enumValues: new[] { "NONE", "X", "Y", "Z" });
            t.Implemented("GYRO_AXIS_X", valueKind: JsmValueKind.Enum,
                category: "Gyro",
                help: "Set gyro Y axis inversion. Valid values are the following: STANDARD or 1, and INVERTED or -1",
                syntax: "STANDARD | INVERTED | 1 | -1",
                example: "GYRO_AXIS_X = STANDARD",
                defaultText: "STANDARD",
                enumValues: new[] { "STANDARD", "INVERTED", "1", "-1" });
            t.Implemented("GYRO_AXIS_Y", valueKind: JsmValueKind.Enum,
                category: "Gyro",
                help: "Set gyro X axis inversion. Valid values are the following: STANDARD or 1, and INVERTED or -1",
                syntax: "STANDARD | INVERTED | 1 | -1",
                example: "GYRO_AXIS_Y = STANDARD",
                defaultText: "STANDARD",
                enumValues: new[] { "STANDARD", "INVERTED", "1", "-1" });
            t.Implemented("GYRO_ON", valueKind: JsmValueKind.GyroButton,
                category: "Gyro",
                help: "Assign a controller button to enable the gyro when pressed.",
                syntax: "BUTTON",
                example: "GYRO_ON = NONE",
                defaultText: "NONE");
            t.Implemented("GYRO_OFF", valueKind: JsmValueKind.GyroButton,
                category: "Gyro",
                help: "Assign a controller button to disable the gyro when pressed.",
                syntax: "BUTTON",
                example: "GYRO_OFF = NONE",
                defaultText: "NONE");
            t.Pending("GYRO_CUTOFF_SPEED", 14, valueKind: JsmValueKind.Float,
                category: "Gyro",
                help: "Gyro deadzone. Gyro input will be ignored when below this angular velocity (in degrees per second). This should be a last-resort stability option.",
                syntax: "x",
                example: "GYRO_CUTOFF_SPEED = 0",
                defaultText: "0",
                unit: "deg/s");
            t.Pending("GYRO_CUTOFF_RECOVERY", 14, valueKind: JsmValueKind.Float,
                category: "Gyro",
                help: "Below this threshold (in degrees per second), gyro sensitivity is pushed down towards zero. This can tighten and steady aim without a deadzone.",
                syntax: "x",
                example: "GYRO_CUTOFF_RECOVERY = 0",
                defaultText: "0",
                unit: "deg/s");
            t.Pending("GYRO_SMOOTH_THRESHOLD", 14, valueKind: JsmValueKind.Float,
                category: "Gyro",
                help: "When the controller's angular velocity is below this threshold (in degrees per second), smoothing will be applied.",
                syntax: "x",
                example: "GYRO_SMOOTH_THRESHOLD = 0",
                defaultText: "0",
                unit: "deg/s");
            t.Pending("GYRO_SMOOTH_TIME", 14, valueKind: JsmValueKind.Float,
                category: "Gyro",
                help: "This length of the smoothing window in seconds. Smoothing is only applied below the GYRO_SMOOTH_THRESHOLD, with a smooth transition to full smoothing.",
                syntax: "x",
                example: "GYRO_SMOOTH_TIME = 0.125",
                defaultText: "0.125",
                unit: "s");
            t.Pending("TRACKBALL_DECAY", 14, valueKind: JsmValueKind.Float,
                category: "Gyro",
                help: "Choose the rate at which trackball gyro slows down. 0 means no decay, 1 means it'll halve each second, 2 to halve each 1/2 seconds, etc.",
                syntax: "x",
                example: "TRACKBALL_DECAY = 1",
                defaultText: "1");
            t.Implemented("GYRO_OUTPUT", valueKind: JsmValueKind.Enum,
                category: "Gyro",
                help: "Whether gyro should be converted to mouse, left stick, or right stick movement. If you don't want to use gyro aiming, simply leave GYRO_SENS set to 0.",
                syntax: "MOUSE | LEFT_STICK | RIGHT_STICK | PS_MOTION",
                example: "GYRO_OUTPUT = MOUSE",
                defaultText: "MOUSE",
                enumValues: new[] { "MOUSE", "LEFT_STICK", "RIGHT_STICK", "PS_MOTION" });
            t.Pending("CONTROLLER_ORIENTATION", 12, valueKind: JsmValueKind.Enum,
                category: "Gyro",
                help: "Let the stick modes account for how you're holding the controller: FORWARD, LEFT, RIGHT, BACKWARD",
                syntax: "FORWARD | LEFT | RIGHT | BACKWARD | JOYCON_SIDEWAYS",
                example: "CONTROLLER_ORIENTATION = FORWARD",
                defaultText: "FORWARD",
                enumValues: new[] { "FORWARD", "LEFT", "RIGHT", "BACKWARD", "JOYCON_SIDEWAYS" });
        }
    }
}

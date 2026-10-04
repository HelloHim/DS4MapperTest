// Generated from the JoyShockMapper sources pinned in JsmCorpus/jsm-3.6.2-commands.txt (and JSM-CC for
// the Jsmcc file) with the status of each command from JSM_PLAN.md section 2. Help text is JoyShockMapper's
// own (MIT licence), shortened where it is very long.
using DS4MapperTest.Jsm.Parsing;

namespace DS4MapperTest.Jsm.Commands
{
    // JSM-CC additions (JSM_PLAN.md 2.11).
    internal static class JsmJsmccDefinitions
    {
        public static void Register(JsmCommandTableBuilder t)
        {
            t.Pending("ACCEL_CURVE", 14, valueKind: JsmValueKind.Enum,
                category: "JSM-CC",
                help: "Selects gyro acceleration curve. Options: LINEAR (default), NATURAL, POWER, QUADRATIC, SIGMOID, JUMP.",
                syntax: "LINEAR | NATURAL | POWER | QUADRATIC | SIGMOID | JUMP",
                example: "ACCEL_CURVE = LINEAR",
                defaultText: "LINEAR",
                enumValues: new[] { "LINEAR", "NATURAL", "POWER", "QUADRATIC", "SIGMOID", "JUMP" },
                jsmcc: true);
            t.Pending("ACCEL_NATURAL_VHALF", 14, valueKind: JsmValueKind.Float,
                category: "JSM-CC",
                help: "Natural curve: velocity at which sensitivity reaches midpoint between MIN_GYRO_SENS and MAX_GYRO_SENS.",
                syntax: "x",
                example: "ACCEL_NATURAL_VHALF = 200",
                defaultText: "200",
                unit: "deg/s",
                jsmcc: true);
            t.Pending("ACCEL_POWER_VREF", 14, valueKind: JsmValueKind.Float,
                category: "JSM-CC",
                help: "Power curve: scale applied to gyro speed before exponent.",
                syntax: "x",
                example: "ACCEL_POWER_VREF = 0.01",
                defaultText: "0.01",
                jsmcc: true);
            t.Pending("ACCEL_POWER_EXPONENT", 14, valueKind: JsmValueKind.Float,
                category: "JSM-CC",
                help: "Power curve: exponent applied to scaled gyro speed.",
                syntax: "x",
                example: "ACCEL_POWER_EXPONENT = 0.5",
                defaultText: "0.5",
                jsmcc: true);
            t.Pending("ACCEL_SIGMOID_MID", 14, valueKind: JsmValueKind.Float,
                category: "JSM-CC",
                help: "Sigmoid curve: input speed at the midpoint between MIN_GYRO_SENS and MAX_GYRO_SENS.",
                syntax: "x",
                example: "ACCEL_SIGMOID_MID = 20",
                defaultText: "20",
                unit: "deg/s",
                jsmcc: true);
            t.Pending("ACCEL_SIGMOID_WIDTH", 14, valueKind: JsmValueKind.Float,
                category: "JSM-CC",
                help: "Sigmoid curve: width/steepness; larger values give gentler transitions.",
                syntax: "x",
                example: "ACCEL_SIGMOID_WIDTH = 8",
                defaultText: "8",
                jsmcc: true);
            t.Pending("ACCEL_JUMP_TAU", 14, valueKind: JsmValueKind.Float,
                category: "JSM-CC",
                help: "Jump curve: rise length (smaller = steeper) before reaching peak sensitivity.",
                syntax: "x",
                example: "ACCEL_JUMP_TAU = 1.5",
                defaultText: "1.5",
                jsmcc: true);
            t.Pending("ONE_EURO_MIN_CUTOFF", 14, valueKind: JsmValueKind.Float,
                category: "JSM-CC",
                help: "Minimum cutoff frequency for One Euro filter. Lower this value to reduce slow speed jitter.",
                syntax: "x",
                example: "ONE_EURO_MIN_CUTOFF = 6",
                defaultText: "6",
                unit: "Hz",
                jsmcc: true);
            t.Pending("ONE_EURO_SPEED_COEFF", 14, valueKind: JsmValueKind.Float,
                category: "JSM-CC",
                help: "Speed coefficient for One Euro filter. Raise this value to reduce speed lag.",
                syntax: "x",
                example: "ONE_EURO_SPEED_COEFF = 0.3",
                defaultText: "0.3",
                jsmcc: true);
            t.Pending("ONE_EURO_FILTER", 14, kind: JsmCommandKind.Macro,
                category: "JSM-CC",
                help: "Enable the One Euro adaptive filter on gyro input. Reduces jitter at low speeds without adding latency at high speeds.",
                example: "ONE_EURO_FILTER",
                jsmcc: true);
            t.Pending("GYRO_ANGLE_SNAP", 14, valueKind: JsmValueKind.Float,
                category: "JSM-CC",
                help: "Degrees of angle snapping for gyro input. Snaps movement to horizontal/vertical when within this angle. 0 disables snapping. (Range: 0-45)",
                syntax: "x",
                example: "GYRO_ANGLE_SNAP = 0",
                defaultText: "0",
                unit: "deg",
                jsmcc: true);
            t.Pending("GYRO_ANGLE_SNAP_EASE", 14, valueKind: JsmValueKind.Switch,
                category: "JSM-CC",
                help: "When ON, applies a smooth transition into angle snapping instead of a hard snap.",
                syntax: "ON | OFF",
                example: "GYRO_ANGLE_SNAP_EASE = OFF",
                defaultText: "OFF",
                jsmcc: true);
            t.Pending("ROLL_CONTRIBUTION", 14, valueKind: JsmValueKind.Float,
                category: "JSM-CC",
                help: "When GYRO_SPACE is YAW_PLUS_ROLL, adds roll to horizontal turn as a percentage of yaw sensitivity. Valid range is -100 to 100.",
                syntax: "x",
                example: "ROLL_CONTRIBUTION = 0",
                defaultText: "0",
                unit: "percent",
                jsmcc: true);
            t.Pending("GYRO_SMOOTHING_DECAY", 14, valueKind: JsmValueKind.Switch,
                category: "JSM-CC",
                help: "When ON, uses speed-decay EMA smoothing instead of the legacy moving-average gyro smoothing.",
                syntax: "ON | OFF",
                example: "GYRO_SMOOTHING_DECAY = OFF",
                defaultText: "OFF",
                jsmcc: true);
            t.Pending("DECEL_BRAKE_STRENGTH", 14, valueKind: JsmValueKind.Float,
                category: "JSM-CC",
                help: "Deceleration brake strength (0-1). Higher values apply more braking when stopping.",
                syntax: "x",
                example: "DECEL_BRAKE_STRENGTH = 0",
                defaultText: "0",
                jsmcc: true);
            t.Pending("DECEL_BRAKE_THRESHOLD", 14, valueKind: JsmValueKind.Float,
                category: "JSM-CC",
                help: "Deceleration brake trigger threshold (deg/s drop over a short window). Lower values trigger more easily.",
                syntax: "x",
                example: "DECEL_BRAKE_THRESHOLD = 25",
                defaultText: "25",
                unit: "deg/s",
                jsmcc: true);
            t.Ignored("IGNORE_GYRO_DEVICES", "Owned by the controller layer (which devices supply motion).", valueKind: JsmValueKind.Text,
                category: "JSM-CC",
                help: "Space-separated list of VID:PID pairs (hex) whose gyro should be ignored, e.g. IGNORE_GYRO_DEVICES = 0x054c:0x0ce6",
                syntax: "text",
                example: "IGNORE_GYRO_DEVICES = text",
                jsmcc: true);
            t.Ignored("TELEMETRY_ENABLED", "The app draws its own live curve; there is no UDP telemetry stream.", valueKind: JsmValueKind.Switch,
                category: "JSM-CC",
                help: "Enable or disable the UDP telemetry stream used by the viewer. Valid values are ON and OFF.",
                syntax: "ON | OFF",
                example: "TELEMETRY_ENABLED = OFF",
                defaultText: "OFF",
                jsmcc: true);
            t.Ignored("TELEMETRY_PORT", "The app draws its own live curve; there is no UDP telemetry stream.", valueKind: JsmValueKind.Float,
                category: "JSM-CC",
                help: "Set the UDP port that telemetry packets are sent to (default 8974). Valid range: 1024-65535.",
                syntax: "x",
                example: "TELEMETRY_PORT = 8974",
                defaultText: "8974",
                jsmcc: true);
        }
    }
}

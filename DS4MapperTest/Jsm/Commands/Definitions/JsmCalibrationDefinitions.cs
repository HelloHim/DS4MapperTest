// Generated from the JoyShockMapper sources pinned in JsmCorpus/jsm-3.6.2-commands.txt (and JSM-CC for
// the Jsmcc file) with the status of each command from JSM_PLAN.md section 2. Help text is JoyShockMapper's
// own (MIT licence), shortened where it is very long.
using DS4MapperTest.Jsm.Parsing;

namespace DS4MapperTest.Jsm.Commands
{
    // Calibration settings and macros (JSM_PLAN.md 2.5).
    internal static class JsmCalibrationDefinitions
    {
        public static void Register(JsmCommandTableBuilder t)
        {
            t.Implemented("REAL_WORLD_CALIBRATION", valueKind: JsmValueKind.Float,
                category: "Calibration",
                help: "Calibration value mapping mouse values to in game degrees. This value is used for FLICK mode, and to make GYRO and stick AIM sensitivities use real world values.",
                syntax: "x",
                example: "REAL_WORLD_CALIBRATION = 40",
                defaultText: "40");
            t.Implemented("IN_GAME_SENS", valueKind: JsmValueKind.Float,
                category: "Calibration",
                help: "Set this value to the sensitivity you use in game. It is used by stick FLICK and AIM modes as well as GYRO aiming.",
                syntax: "x",
                example: "IN_GAME_SENS = 1",
                defaultText: "1");
            t.Pending("COUNTER_OS_MOUSE_SPEED", 15, kind: JsmCommandKind.Macro,
                category: "Calibration",
                help: "JoyShockMapper will load the user's OS mouse sensitivity value to consider it in its calculations.",
                example: "COUNTER_OS_MOUSE_SPEED");
            t.Pending("IGNORE_OS_MOUSE_SPEED", 15, kind: JsmCommandKind.Macro,
                category: "Calibration",
                help: "Disable JoyShockMapper's consideration of the the user's OS mouse sensitivity value.",
                example: "IGNORE_OS_MOUSE_SPEED");
        }
    }
}

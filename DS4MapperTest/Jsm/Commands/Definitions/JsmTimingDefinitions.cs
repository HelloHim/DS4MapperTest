// Generated from the JoyShockMapper sources pinned in JsmCorpus/jsm-3.6.2-commands.txt (and JSM-CC for
// the Jsmcc file) with the status of each command from JSM_PLAN.md section 2. Help text is JoyShockMapper's
// own (MIT licence), shortened where it is very long.
using DS4MapperTest.Jsm.Parsing;

namespace DS4MapperTest.Jsm.Commands
{
    // Timing settings (JSM_PLAN.md 2.8).
    internal static class JsmTimingDefinitions
    {
        public static void Register(JsmCommandTableBuilder t)
        {
            t.Implemented("HOLD_PRESS_TIME", valueKind: JsmValueKind.Float,
                category: "Timing",
                help: "Sets the amount of time in milliseconds to hold a button before the hold press is enabled. Releasing the button before this time will trigger the tap press. Turbo press only starts after this delay.",
                syntax: "x",
                example: "HOLD_PRESS_TIME = 150",
                defaultText: "150",
                unit: "ms");
            t.Implemented("TURBO_PERIOD", valueKind: JsmValueKind.Float,
                category: "Timing",
                help: "Sets the time in milliseconds to wait between each turbo activation.",
                syntax: "x",
                example: "TURBO_PERIOD = 80",
                defaultText: "80",
                unit: "ms");
            t.Implemented("SIM_PRESS_WINDOW", valueKind: JsmValueKind.Float,
                category: "Timing",
                help: "Sets the amount of time in milliseconds within which both buttons of a simultaneous press needs to be pressed before enabling the sim press mappings. This setting does not support modeshift.",
                syntax: "x",
                example: "SIM_PRESS_WINDOW = 50",
                defaultText: "50",
                unit: "ms",
                chordable: false);
            t.Implemented("DBL_PRESS_WINDOW", valueKind: JsmValueKind.Float,
                category: "Timing",
                help: "Sets the amount of time in milliseconds within which the user needs to press a button twice before enabling the double press mappings. This setting does not support modeshift.",
                syntax: "x",
                example: "DBL_PRESS_WINDOW = 150",
                defaultText: "150",
                unit: "ms");
        }
    }
}

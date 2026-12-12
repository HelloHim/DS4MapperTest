// Generated from the JoyShockMapper sources pinned in JsmCorpus/jsm-3.6.2-commands.txt (and JSM-CC for
// the Jsmcc file) with the status of each command. Help text is JoyShockMapper's
// own (MIT licence), shortened where it is very long.
using DS4MapperTest.Jsm.Parsing;

namespace DS4MapperTest.Jsm.Commands
{
    // Macros the app will run.
    internal static class JsmMacroDefinitions
    {
        public static void Register(JsmCommandTableBuilder t)
        {
            t.Implemented("RESET_MAPPINGS", kind: JsmCommandKind.Macro,
                category: "Macros",
                help: "Delete all custom bindings and reset to default, and run script OnReset.txt in JSM_DIRECTORY.",
                example: "RESET_MAPPINGS");
            t.Implemented("NO_GYRO_BUTTON", kind: JsmCommandKind.Macro,
                category: "Macros",
                help: "Enable gyro at all times, without any GYRO_OFF binding.",
                example: "NO_GYRO_BUTTON");
        }
    }
}

// Generated from the JoyShockMapper sources pinned in JsmCorpus/jsm-3.6.2-commands.txt (and JSM-CC for
// the Jsmcc file) with the status of each command from JSM_PLAN.md section 2. Help text is JoyShockMapper's
// own (MIT licence), shortened where it is very long.
using DS4MapperTest.Jsm.Parsing;

namespace DS4MapperTest.Jsm.Commands
{
    // Output settings (JSM_PLAN.md 2.10).
    internal static class JsmOutputDefinitions
    {
        public static void Register(JsmCommandTableBuilder t)
        {
            t.Implemented("VIRTUAL_CONTROLLER", valueKind: JsmValueKind.Enum,
                category: "Output",
                help: "Sets the vigem virtual controller type. Can be NONE (default), XBOX (360) or DS4 (PS4).",
                syntax: "NONE | XBOX | DS4",
                example: "VIRTUAL_CONTROLLER = NONE",
                defaultText: "NONE",
                enumValues: new[] { "NONE", "XBOX", "DS4" },
                chordable: false);
            t.Implemented("LIGHT_BAR", valueKind: JsmValueKind.Color,
                category: "Output",
                help: "Changes the color bar of the DS4. Either enter as a hex code (xRRGGBB), as three decimal values between 0 and 255 (RRR GGG BBB), or as a common color name in all caps and underscores.",
                syntax: "xRRGGBB | R G B | NAME",
                example: "LIGHT_BAR = xFFFFFF",
                defaultText: "xFFFFFF");
            t.Preserved("RUMBLE", "The app cannot send rumble to the physical controller yet: its controller backend has no rumble output, so the game's rumble is not relayed and this setting has no effect.", valueKind: JsmValueKind.Switch,
                category: "Output",
                help: "Disable the rumbling feature from vigem. Valid values are ON and OFF.",
                syntax: "ON | OFF",
                example: "RUMBLE = ON",
                defaultText: "ON",
                chordable: false);
        }
    }
}

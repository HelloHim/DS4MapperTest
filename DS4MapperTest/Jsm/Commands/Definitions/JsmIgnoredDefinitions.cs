// Generated from the JoyShockMapper sources pinned in JsmCorpus/jsm-3.6.2-commands.txt (and JSM-CC for
// the Jsmcc file) with the status of each command from JSM_PLAN.md section 2. Help text is JoyShockMapper's
// own (MIT licence), shortened where it is very long.
using DS4MapperTest.Jsm.Parsing;

namespace DS4MapperTest.Jsm.Commands
{
    // Commands that belong to the host app or are console only (JSM_PLAN.md 2.5 and 2.8 to 2.10).
    internal static class JsmIgnoredDefinitions
    {
        public static void Register(JsmCommandTableBuilder t)
        {
            t.Ignored("AUTOLOAD", "Per-game profile switching is a profile setting in this app, not a config command (Step 17).", valueKind: JsmValueKind.Switch,
                category: "App",
                help: "AUTOLOAD will attempt to load a file from the AutoLoad folder when a window with a matching executable name enters focus. Valid values are ON and OFF.",
                syntax: "ON | OFF",
                example: "AUTOLOAD = ON",
                defaultText: "ON",
                chordable: false);
            t.Ignored("AUTOCONNECT", "Device hotplugging belongs to the controller layer (the device list), not to a profile.", valueKind: JsmValueKind.Switch,
                category: "App",
                help: "Enable or disable device hotplugging. Valid values are ON and OFF.",
                syntax: "ON | OFF",
                example: "AUTOCONNECT = ON",
                defaultText: "ON",
                chordable: false);
            t.Ignored("HIDE_MINIMIZED", "Window state belongs to the app, not to a profile.", valueKind: JsmValueKind.Switch,
                category: "App",
                help: "JSM will be hidden in the notification area when minimized if this setting is ON. Otherwise it stays in the taskbar.",
                syntax: "ON | OFF",
                example: "HIDE_MINIMIZED = OFF",
                defaultText: "OFF",
                chordable: false);
            t.Ignored("JSM_DIRECTORY", "The data folder belongs to the app, not to a profile.", valueKind: JsmValueKind.Path,
                category: "App",
                help: "If AUTOLOAD doesn't work properly, set this value to the path to the directory holding the JoyShockMapper.exe file. Make sure a folder named \"AutoLoad\" exists there.",
                syntax: "path",
                example: "JSM_DIRECTORY = (the working directory)",
                defaultText: "(the working directory)",
                chordable: false);
            t.Ignored("TICK_TIME", "Polling rate is app wide: Polling Rate panel (AppSettingsStore.PollRateCapHz).", valueKind: JsmValueKind.Float,
                category: "App",
                help: "Sets the time in milliseconds that JoyShockMaper waits before reading from each controller again.",
                syntax: "x",
                example: "TICK_TIME = 3",
                defaultText: "3",
                unit: "ms",
                chordable: false);
            t.Ignored("WHITELIST_SHOW", "HidHide is used instead (HidHideVisibilityManager).", kind: JsmCommandKind.Macro,
                category: "App",
                help: "Open the whitelister application",
                example: "WHITELIST_SHOW");
            t.Ignored("WHITELIST_ADD", "HidHide is used instead (HidHideVisibilityManager).", kind: JsmCommandKind.Macro,
                category: "App",
                help: "Add JoyShockMapper to the whitelisted applications.",
                example: "WHITELIST_ADD");
            t.Ignored("WHITELIST_REMOVE", "HidHide is used instead (HidHideVisibilityManager).", kind: JsmCommandKind.Macro,
                category: "App",
                help: "Remove JoyShockMapper from whitelisted applications.",
                example: "WHITELIST_REMOVE");
            t.Ignored("RECONNECT_CONTROLLERS", "JoyShockMapper console command; the app has no console (controllers are managed in its device list).", kind: JsmCommandKind.Macro,
                valueKind: JsmValueKind.Text,
                category: "App",
                help: "Look for newly connected controllers. Specify MERGE (default) or SPLIT whether you want to consider joycons as a single or separate controllers.",
                syntax: "text",
                example: "RECONNECT_CONTROLLERS");
            t.Ignored("SET_MOTION_STICK_NEUTRAL", "JoyShockMapper console command; the app has no console.", kind: JsmCommandKind.Macro,
                category: "App",
                help: "Set the neutral orientation for motion stick to whatever the orientation of the controller is.",
                example: "SET_MOTION_STICK_NEUTRAL");
            t.Ignored("CALCULATE_REAL_WORLD_CALIBRATION", "JoyShockMapper console command; the app has a calibration wizard instead.", kind: JsmCommandKind.Macro,
                valueKind: JsmValueKind.Text,
                category: "App",
                help: "Get JoyShockMapper to recommend you a REAL_WORLD_CALIBRATION value after performing the calibration sequence.",
                syntax: "text",
                example: "CALCULATE_REAL_WORLD_CALIBRATION");
            t.Ignored("SLEEP", "JoyShockMapper console command; a config file in this app cannot pause.", kind: JsmCommandKind.Macro,
                valueKind: JsmValueKind.Float,
                category: "App",
                help: "Sleep for the given number of seconds, or one second if no number is given. Can't sleep more than 10 seconds per command.",
                syntax: "x",
                example: "SLEEP",
                unit: "s");
            t.Ignored("CLEAR", "JoyShockMapper console command; the app has no console.", kind: JsmCommandKind.Macro,
                category: "App",
                help: "Removes all text in the console screen",
                example: "CLEAR");
            t.Ignored("QUIT", "JoyShockMapper console command; a config must not close the app.", kind: JsmCommandKind.Macro,
                category: "App",
                help: "Close the application.",
                example: "QUIT");
            t.Ignored("README", "JoyShockMapper console command; it opens the JoyShockMapper README in a browser.", kind: JsmCommandKind.Macro,
                category: "App",
                help: "Open the latest JoyShockMapper README in your browser.",
                example: "README");
            t.Ignored("HELP", "JoyShockMapper console command; help is shown in the editor instead.", kind: JsmCommandKind.Macro,
                valueKind: JsmValueKind.Text,
                category: "App",
                help: "HELP [cmd1] [cmd2] ... shows details on specific commands, or lists all commands when given none.",
                syntax: "text",
                example: "HELP");
            t.Ignored("AUTO_CALIBRATE_GYRO", "Manual calibration like JSM default; auto calibration is not ported.", valueKind: JsmValueKind.Switch,
                category: "App",
                help: "Gyro calibration happens automatically when this setting is ON. Otherwise you'll need to calibrate the gyro manually when using gyro aiming.",
                syntax: "ON | OFF",
                example: "AUTO_CALIBRATE_GYRO = OFF",
                defaultText: "OFF",
                chordable: false);
            t.Ignored("RESTART_GYRO_CALIBRATION", "A config file must not trigger calibration when applied; calibration is started from the UI (UniversalMapper.RequestGyroCalibration).", kind: JsmCommandKind.Macro,
                category: "App",
                help: "Start calibrating the gyro in all controllers.",
                example: "RESTART_GYRO_CALIBRATION");
            t.Ignored("FINISH_GYRO_CALIBRATION", "A config file must not trigger calibration when applied; calibration is started from the UI (UniversalMapper.RequestGyroCalibration).", kind: JsmCommandKind.Macro,
                category: "App",
                help: "Finish calibrating the gyro in all controllers.",
                example: "FINISH_GYRO_CALIBRATION");
            t.Ignored("JOYCON_GYRO_MASK", "Owned by the controller layer (which Joy-Con supplies motion).", valueKind: JsmValueKind.Enum,
                category: "App",
                help: "When using two Joycons, select which one will be used for gyro. Valid values are the following: USE_BOTH, IGNORE_LEFT, IGNORE_RIGHT, IGNORE_BOTH",
                syntax: "IGNORE_BOTH | IGNORE_LEFT | IGNORE_RIGHT | USE_BOTH",
                example: "JOYCON_GYRO_MASK = IGNORE_LEFT",
                defaultText: "IGNORE_LEFT",
                enumValues: new[] { "IGNORE_BOTH", "IGNORE_LEFT", "IGNORE_RIGHT", "USE_BOTH" });
            t.Ignored("JOYCON_MOTION_MASK", "Owned by the controller layer (which Joy-Con supplies motion).", valueKind: JsmValueKind.Enum,
                category: "App",
                help: "When using two Joycons, select which one will be used for non-gyro motion. Valid values are the following: USE_BOTH, IGNORE_LEFT, IGNORE_RIGHT, IGNORE_BOTH",
                syntax: "IGNORE_BOTH | IGNORE_LEFT | IGNORE_RIGHT | USE_BOTH",
                example: "JOYCON_MOTION_MASK = IGNORE_RIGHT",
                defaultText: "IGNORE_RIGHT",
                enumValues: new[] { "IGNORE_BOTH", "IGNORE_LEFT", "IGNORE_RIGHT", "USE_BOTH" });
        }
    }
}

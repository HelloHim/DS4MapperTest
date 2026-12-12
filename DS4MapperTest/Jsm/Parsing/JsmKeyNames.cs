using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Parsing
{
    public enum JsmKeyKind
    {
        Unknown,
        Key,            // keyboard, mouse, media: anything nameToKey maps to a virtual key
        None,           // NONE
        Calibrate,      // CALIBRATE
        GyroAction,     // GYRO_ON, GYRO_OFF, GYRO_INVERT, GYRO_INV_X, ...
        Gamepad,        // X_* and PS_*
        Rumble,         // R followed by four hex digits
        Command,        // "any console command"
        DocumentedOnly, // in the README but not in the 3.6.2 source, see JsmKeyNames.DocumentedOnlyNames
    }

    // The names JSM accepts as the right hand side of a button assignment (keys)
    // and as button names (the left hand side, chords, GYRO_ON/GYRO_OFF values).
    //
    // Sources, all JoyShockMapper at commit bb69784 (the unreleased "3.6.2"
    // master; there is no v3.6.2 tag):
    //   keys     JoyShockMapper/src/win32/PlatformDefinitions.cpp, nameToKey()
    //   buttons  JoyShockMapper/include/JoyShockMapper.h, enum class ButtonID
    //   README   "1. Digital Inputs" lists
    // Translation to app outputs is a later step; this file only says what is valid.
    public static class JsmKeyNames
    {
        // Single characters nameToKey accepts besides 0-9 and A-Z.
        public const string PunctuationKeys = "+-,.;/`[\\]'";

        // The names compared with name.compare("...") in nameToKey, minus NONE,
        // CALIBRATE, the GYRO_* actions and the gamepad names, which have their
        // own sets below.
        private static readonly string[] namedKeys =
        {
            "LEFT", "RIGHT", "UP", "DOWN", "SPACE",
            "CONTROL", "LCONTROL", "RCONTROL", "SHIFT", "LSHIFT", "RSHIFT",
            "ALT", "LALT", "RALT", "LWINDOWS", "RWINDOWS", "CONTEXT",
            "TAB", "ENTER", "ESC", "PAGEUP", "PAGEDOWN", "HOME", "END", "INSERT", "DELETE",
            "LMOUSE", "RMOUSE", "MMOUSE", "BMOUSE", "FMOUSE", "SCROLLDOWN", "SCROLLUP",
            "BACKSPACE", "MULTIPLY", "ADD", "SUBSTRACT", "SUBTRACT", "DIVIDE", "DECIMAL",
            "CAPS_LOCK", "SCREENSHOT", "SCROLL_LOCK", "NUM_LOCK",
            "MUTE", "VOLUME_DOWN", "VOLUME_UP",
            "NEXT_TRACK", "PREV_TRACK", "STOP_TRACK", "PLAY_PAUSE",
        };

        // nameToKey also accepts the two byte string "KO" (NONAME = {0x4B, 0x4F})
        // and maps it to VK_NONAME. Not in the README. Kept because it is real
        // 3.6.2 behaviour; it is listed separately so it is easy to drop.
        public static readonly IReadOnlyList<string> UndocumentedNames = new[] { "KO" };

        // Documented in the README ("NONE, DEFAULT" and "SMALL_RUMBLE, BIG_RUMBLE,
        // Rhhhh") but with no match in nameToKey at this commit. DEFAULT only
        // works as a whole assignment value (X = DEFAULT resets the variable).
        // Accepted here because the README documents them; JSM itself would
        // report them as unknown keys.
        public static readonly IReadOnlyList<string> DocumentedOnlyNames =
            new[] { "SMALL_RUMBLE", "BIG_RUMBLE", "DEFAULT" };

        public static readonly IReadOnlyList<string> GyroActionNames = new[]
        {
            "GYRO_ON", "GYRO_OFF", "GYRO_INVERT", "GYRO_INV_X", "GYRO_INV_Y",
            "GYRO_TRACKBALL", "GYRO_TRACK_X", "GYRO_TRACK_Y",
        };

        public static readonly IReadOnlyList<string> GamepadNames = new[]
        {
            "X_UP", "X_DOWN", "X_LEFT", "X_RIGHT", "X_LB", "X_RB", "X_X", "X_A", "X_Y", "X_B",
            "X_LS", "X_RS", "X_BACK", "X_START", "X_GUIDE", "X_LT", "X_RT",
            "PS_UP", "PS_DOWN", "PS_LEFT", "PS_RIGHT", "PS_L1", "PS_R1", "PS_SQUARE", "PS_CROSS",
            "PS_TRIANGLE", "PS_CIRCLE", "PS_L3", "PS_R3", "PS_SHARE", "PS_OPTIONS", "PS_HOME",
            "PS_PAD_CLICK", "PS_L2", "PS_R2",
        };

        // ButtonID enum names in declaration order, up to TRING, with JSM_custom_curve's LTOUCH to MISC6 after TOUCH.
        // These are what magic_enum sees, so MINUS and PLUS appear by name.
        private static readonly string[] buttonEnumNames =
        {
            "UP", "DOWN", "LEFT", "RIGHT", "L", "ZL", "MINUS", "E", "S", "N", "W", "R", "ZR", "PLUS",
            "HOME", "LSL", "LSR", "RSL", "RSR", "L3", "R3", "LEAN_LEFT", "LEAN_RIGHT", "MIC",
            "LUP", "LDOWN", "LLEFT", "LRIGHT", "LRING",
            "RUP", "RDOWN", "RLEFT", "RRIGHT", "RRING",
            "MUP", "MDOWN", "MLEFT", "MRIGHT", "MRING",
            "TOUCH", "LTOUCH", "RTOUCH", "LMINI", "RMINI", "MISC1", "MISC2", "MISC3", "MISC4", "MISC5", "MISC6",
            "ZLF", "CAPTURE", "ZRF",
            "TUP", "TDOWN", "TLEFT", "TRIGHT", "TRING",
        };

        public const int MaxTouchButtons = 25;

        // The commands JSM registers as JSMMacro: they run a function and take
        // their arguments without an '='. From main.cpp (commandRegistry.add of
        // each JSMMacro and HelpCmd), plus JSM_custom_curve's ONE_EURO_FILTER.
        // This is only the shape of the line; the full command table is a later step.
        public static readonly IReadOnlyList<string> MacroCommandNames = new[]
        {
            "RESET_MAPPINGS", "NO_GYRO_BUTTON", "RECONNECT_CONTROLLERS", "COUNTER_OS_MOUSE_SPEED",
            "IGNORE_OS_MOUSE_SPEED", "CALCULATE_REAL_WORLD_CALIBRATION", "SLEEP",
            "FINISH_GYRO_CALIBRATION", "RESTART_GYRO_CALIBRATION", "SET_MOTION_STICK_NEUTRAL",
            "README", "WHITELIST_SHOW", "WHITELIST_ADD", "WHITELIST_REMOVE", "HELP", "CLEAR",
            "CALIBRATE_TRIGGERS", "QUIT", "ONE_EURO_FILTER",
        };

        private static readonly HashSet<string> macroSet = new HashSet<string>(MacroCommandNames, StringComparer.Ordinal);

        public static bool IsMacroCommandName(string name)
        {
            return name != null && macroSet.Contains(name);
        }

        private static readonly HashSet<string> keySet;
        private static readonly HashSet<string> gyroActionSet = new HashSet<string>(GyroActionNames, StringComparer.Ordinal);
        private static readonly HashSet<string> gamepadSet = new HashSet<string>(GamepadNames, StringComparer.Ordinal);
        private static readonly HashSet<string> documentedOnlySet = new HashSet<string>(DocumentedOnlyNames, StringComparer.Ordinal);
        private static readonly HashSet<string> buttonCommandSet;
        private static readonly HashSet<string> buttonEnumSet;
        private static readonly string[] allKeyNames;

        // Every named key and button name, for "did you mean" suggestions.
        public static IReadOnlyList<string> AllKeyNames => allKeyNames;

        // The names that are commands taking a binding value: ButtonID names
        // with MINUS and PLUS written as "-" and "+" (operator<<(ButtonID)),
        // the SL and SR shorthands, and the touch grid buttons T1 to T25.
        public static IReadOnlyCollection<string> ButtonCommandNames => buttonCommandSet;

        // The ButtonID enum names (T1 to T25 included), as magic_enum::enum_cast
        // sees them. Used for GYRO_ON/GYRO_OFF values.
        public static IReadOnlyCollection<string> ButtonEnumNames => buttonEnumSet;

        static JsmKeyNames()
        {
            List<string> keys = new List<string>(namedKeys);
            keys.AddRange(UndocumentedNames);
            keySet = new HashSet<string>(keys, StringComparer.Ordinal);

            buttonCommandSet = new HashSet<string>(StringComparer.Ordinal);
            buttonEnumSet = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in buttonEnumNames)
            {
                buttonEnumSet.Add(name);
                buttonCommandSet.Add(name == "MINUS" ? "-" : name == "PLUS" ? "+" : name);
            }

            buttonCommandSet.Add("SL");
            buttonCommandSet.Add("SR");
            for (int i = 1; i <= MaxTouchButtons; i++)
            {
                buttonEnumSet.Add("T" + i);
                buttonCommandSet.Add("T" + i);
            }

            List<string> all = new List<string>(keys);
            all.AddRange(GyroActionNames);
            all.AddRange(GamepadNames);
            all.AddRange(DocumentedOnlyNames);
            all.Add("NONE");
            all.Add("CALIBRATE");
            for (int i = 1; i <= 9; i++) all.Add("F" + i);
            for (int i = 10; i <= 29; i++) all.Add("F" + i);
            for (int i = 0; i <= 9; i++) all.Add("N" + i);
            allKeyNames = all.Distinct(StringComparer.Ordinal).ToArray();
        }

        // Classifies the text of one key as the Mapping grammar reads it (the
        // quotes of a console command included). Pure and case sensitive.
        public static JsmKeyKind Classify(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return JsmKeyKind.Unknown;
            }

            if (key.Length == 1)
            {
                char c = key[0];
                if ((c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || PunctuationKeys.IndexOf(c) >= 0)
                {
                    return JsmKeyKind.Key;
                }

                return JsmKeyKind.Unknown;
            }

            if (key.Length == 2 && key[0] == 'F' && key[1] >= '1' && key[1] <= '9')
            {
                return JsmKeyKind.Key;
            }

            if (key.Length == 2 && key[0] == 'N' && key[1] >= '0' && key[1] <= '9')
            {
                return JsmKeyKind.Key;
            }

            if (key.Length == 3 && key[0] == 'F' && key[1] >= '1' && key[1] <= '2' && key[2] >= '0' && key[2] <= '9')
            {
                // F10 to F29 (the README range). nameToKey also maps a few
                // odd spellings such as F00; those are not accepted here.
                return JsmKeyKind.Key;
            }

            if (IsRumbleCode(key))
            {
                return JsmKeyKind.Rumble;
            }

            if (key.Length > 2 && key[0] == '"' && key[key.Length - 1] == '"')
            {
                return JsmKeyKind.Command;
            }

            if (keySet.Contains(key)) return JsmKeyKind.Key;
            if (key == "NONE") return JsmKeyKind.None;
            if (key == "CALIBRATE") return JsmKeyKind.Calibrate;
            if (gyroActionSet.Contains(key)) return JsmKeyKind.GyroAction;
            if (gamepadSet.Contains(key)) return JsmKeyKind.Gamepad;
            if (documentedOnlySet.Contains(key)) return JsmKeyKind.DocumentedOnly;
            return JsmKeyKind.Unknown;
        }

        // nameToKey: length 5, 'R', then four characters in '0'..'F' that are
        // not between '9' and 'A' (uppercase hexadecimal).
        public static bool IsRumbleCode(string key)
        {
            if (key == null || key.Length != 5 || key[0] != 'R')
            {
                return false;
            }

            for (int i = 1; i < 5; i++)
            {
                char c = key[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }

            return true;
        }

        // R plus four letters or digits that is not a valid rumble code and not
        // a known name: almost certainly a mistyped rumble code.
        public static bool LooksLikeRumbleCode(string key)
        {
            if (key == null || key.Length != 5 || key[0] != 'R' || IsRumbleCode(key))
            {
                return false;
            }

            for (int i = 1; i < 5; i++)
            {
                char c = key[i];
                bool alnum = (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
                if (!alnum) return false;
            }

            return Classify(key) == JsmKeyKind.Unknown;
        }

        public static bool IsButtonCommandName(string name)
        {
            return name != null && buttonCommandSet.Contains(name);
        }

        public static bool IsButtonEnumName(string name)
        {
            return name != null && buttonEnumSet.Contains(name);
        }

        // operator>>(istream, ButtonID): "-" and "+" are mapped to MINUS and
        // PLUS, then the enum names. NONE, SIZE and INVALID are not buttons you
        // can chord with.
        public static bool IsChordButtonName(string name)
        {
            return name == "-" || name == "+" || IsButtonEnumName(name);
        }

        // Closest names by edit distance, ignoring case, best first. A name
        // that differs only in case comes first.
        public static IReadOnlyList<string> Suggest(string unknown, int max = 5)
        {
            return SuggestFrom(unknown, allKeyNames, max);
        }

        public static IReadOnlyList<string> SuggestFrom(string unknown, IEnumerable<string> candidates, int max)
        {
            if (string.IsNullOrEmpty(unknown) || max <= 0)
            {
                return Array.Empty<string>();
            }

            int limit = Math.Max(2, unknown.Length / 3);
            return candidates
                .Select(name => new { name, distance = EditDistance(unknown, name) })
                .Where(item => item.distance <= limit)
                .OrderBy(item => item.distance)
                .ThenBy(item => item.name, StringComparer.Ordinal)
                .Take(max)
                .Select(item => item.name)
                .ToArray();
        }

        // Levenshtein distance, case insensitive.
        public static int EditDistance(string a, string b)
        {
            a = a.ToUpperInvariant();
            b = b.ToUpperInvariant();
            int[] previous = new int[b.Length + 1];
            int[] current = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) previous[j] = j;

            for (int i = 1; i <= a.Length; i++)
            {
                current[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
                }

                int[] swap = previous;
                previous = current;
                current = swap;
            }

            return previous[b.Length];
        }
    }
}

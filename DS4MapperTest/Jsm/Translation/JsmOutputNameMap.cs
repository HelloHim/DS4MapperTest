using DS4MapperTest.MapperUtil;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Translation
{
    // The output action types a JSM key name can stand for.
    public enum JsmOutputKind
    {
        Keyboard,
        MouseButton,
        MouseWheel,
        Gamepad,
        GyroControl,
    }

    // One JSM key name and the app output it is.
    public sealed class JsmOutputName
    {
        public string Name { get; }
        public JsmOutputKind Kind { get; }

        // The virtual key, mouse button code, wheel code or JoypadActionCodes value.
        public uint Code { get; }

        // The "Code" (or "PadOutput") text written into a new output fragment.
        public string CodeText { get; }

        // False for a second name of the same output (SUBSTRACT, PS_CROSS, ...):
        // reading the output gives the preferred name.
        public bool IsPreferred { get; }

        internal JsmOutputName(string name, JsmOutputKind kind, uint code, string codeText, bool isPreferred)
        {
            Name = name;
            Kind = kind;
            Code = code;
            CodeText = codeText;
            IsPreferred = isPreferred;
        }

        public JObject CreateFragment()
        {
            switch (Kind)
            {
                case JsmOutputKind.Keyboard:
                    return new JObject { ["Type"] = "Keyboard", ["Code"] = CodeText };
                case JsmOutputKind.MouseButton:
                    return new JObject { ["Type"] = "MouseButton", ["Code"] = CodeText };
                case JsmOutputKind.MouseWheel:
                    return new JObject { ["Type"] = "MouseWheel", ["Code"] = CodeText };
                case JsmOutputKind.GyroControl:
                    return new JObject { ["Type"] = "GyroControl", ["Code"] = CodeText };
                default:
                    return new JObject { ["Type"] = "GamepadControl", ["PadOutput"] = CodeText };
            }
        }

        public override string ToString()
        {
            return Name;
        }
    }

    // What one OutputActions entry is, read the way the app's loader reads it
    // (OutputActionDataTypeConverter.ReadJson).
    public sealed class JsmOutputIdentity
    {
        // Null for an output type JSM has no key for (Wait, CameraTurn, layer
        // and set changes, relative mouse, ...) and for Empty.
        public JsmOutputKind? Kind { get; }

        // The code the loader resolves; 0 when it resolves to nothing.
        public uint Code { get; }

        // "Keyboard:65", "Gamepad:3": equal outputs have equal keys, whatever
        // spelling the profile used ("Enter" and "Return" are one key).
        public string Key { get; }

        // The JSM name, or null when the output has none.
        public string JsmName { get; }

        // Keys of the fragment other than Type and Code/PadOutput (an output
        // setting such as a wheel TickTime). JSM has none of these.
        public IReadOnlyList<string> ExtraKeys { get; }

        // True for {"Type":"Empty"}: an unbound slot. It sends nothing.
        public bool IsEmpty { get; }

        public string TypeName { get; }

        internal JsmOutputIdentity(string typeName, JsmOutputKind? kind, uint code, string key, string jsmName,
            IReadOnlyList<string> extraKeys, bool isEmpty)
        {
            TypeName = typeName;
            Kind = kind;
            Code = code;
            Key = key;
            JsmName = jsmName;
            ExtraKeys = extraKeys;
            IsEmpty = isEmpty;
        }
    }

    // JSM key name <-> OutputActionData JSON fragment.
    //
    // Source of the names and their virtual keys: JoyShockMapper
    // src/win32/PlatformDefinitions.cpp nameToKey() at commit bb69784.
    //
    // Which "Code" text is written. The app's loader understands a fixed list of
    // key names (OutputActionDataSerializer.ParseKeyboardCodeString) and any
    // decimal virtual key number. A key whose app name (OutputDataAliasUtil)
    // loads as that same key is written by name, so it reads like a key picked
    // in the UI; every other key (CONTROL, ADD, F13, ...) is written as its
    // virtual key number. Reading goes through the same loader rules, so a key
    // the loader drops is never given a JSM name. JsmOutputNameMapTests pins
    // all of this.
    public static class JsmOutputNameMap
    {
        private static readonly List<JsmOutputName> entries = new List<JsmOutputName>();
        private static readonly Dictionary<string, JsmOutputName> byName = new Dictionary<string, JsmOutputName>(StringComparer.Ordinal);
        private static readonly Dictionary<string, JsmOutputName> byKey = new Dictionary<string, JsmOutputName>(StringComparer.Ordinal);

        // JSM names nameToKey accepts that have no app output: F25 to F29 send
        // virtual keys 0x88 to 0x8C, which VirtualKeys does not define.
        public static readonly IReadOnlyList<string> NotWritable = new[] { "F25", "F26", "F27", "F28", "F29" };

        static JsmOutputNameMap()
        {
            for (char c = '0'; c <= '9'; c++)
            {
                Key(c.ToString(), (VirtualKeys)((int)VirtualKeys.N0 + (c - '0')));
            }

            for (char c = 'A'; c <= 'Z'; c++)
            {
                Key(c.ToString(), (VirtualKeys)((int)VirtualKeys.A + (c - 'A')));
            }

            for (int i = 0; i <= 9; i++)
            {
                Key("N" + i, (VirtualKeys)((int)VirtualKeys.Numpad0 + i));
            }

            for (int i = 1; i <= 24; i++)
            {
                Key("F" + i, (VirtualKeys)((int)VirtualKeys.F1 + (i - 1)));
            }

            Key("+", VirtualKeys.OEMPlus);
            Key("-", VirtualKeys.OEMMinus);
            Key(",", VirtualKeys.OEMComma);
            Key(".", VirtualKeys.OEMPeriod);
            Key(";", VirtualKeys.OEM1);
            Key("/", VirtualKeys.OEM2);
            Key("`", VirtualKeys.OEM3);
            Key("[", VirtualKeys.OEM4);
            Key("\\", VirtualKeys.OEM5);
            Key("]", VirtualKeys.OEM6);
            Key("'", VirtualKeys.OEM7);

            Key("LEFT", VirtualKeys.Left);
            Key("RIGHT", VirtualKeys.Right);
            Key("UP", VirtualKeys.Up);
            Key("DOWN", VirtualKeys.Down);
            Key("SPACE", VirtualKeys.Space);
            Key("CONTROL", VirtualKeys.Control);
            Key("LCONTROL", VirtualKeys.LeftControl);
            Key("RCONTROL", VirtualKeys.RightControl);
            Key("SHIFT", VirtualKeys.Shift);
            Key("LSHIFT", VirtualKeys.LeftShift);
            Key("RSHIFT", VirtualKeys.RightShift);
            Key("ALT", VirtualKeys.Menu);
            Key("LALT", VirtualKeys.LeftMenu);
            Key("RALT", VirtualKeys.RightMenu);
            Key("LWINDOWS", VirtualKeys.LeftWindows);
            Key("RWINDOWS", VirtualKeys.RightWindows);
            Key("CONTEXT", VirtualKeys.Application);
            Key("TAB", VirtualKeys.Tab);
            Key("ENTER", VirtualKeys.Return);
            Key("ESC", VirtualKeys.Escape);
            Key("PAGEUP", VirtualKeys.Prior);
            Key("PAGEDOWN", VirtualKeys.Next);
            Key("HOME", VirtualKeys.Home);
            Key("END", VirtualKeys.End);
            Key("INSERT", VirtualKeys.Insert);
            Key("DELETE", VirtualKeys.Delete);
            Key("BACKSPACE", VirtualKeys.Back);
            Key("MULTIPLY", VirtualKeys.Multiply);
            Key("ADD", VirtualKeys.Add);
            Key("SUBTRACT", VirtualKeys.Subtract);
            Key("SUBSTRACT", VirtualKeys.Subtract);
            Key("DIVIDE", VirtualKeys.Divide);
            Key("DECIMAL", VirtualKeys.Decimal);
            Key("CAPS_LOCK", VirtualKeys.CapsLock);
            Key("SCREENSHOT", VirtualKeys.Snapshot);
            Key("SCROLL_LOCK", VirtualKeys.ScrollLock);
            Key("NUM_LOCK", VirtualKeys.NumLock);
            Key("MUTE", VirtualKeys.VolumeMute);
            Key("VOLUME_DOWN", VirtualKeys.VolumeDown);
            Key("VOLUME_UP", VirtualKeys.VolumeUp);
            Key("NEXT_TRACK", VirtualKeys.MediaNextTrack);
            Key("PREV_TRACK", VirtualKeys.MediaPrevTrack);
            Key("STOP_TRACK", VirtualKeys.MediaStop);
            Key("PLAY_PAUSE", VirtualKeys.MediaPlayPause);

            Mouse("LMOUSE", OutputActionDataSerializer.MouseButtonOutputAliases.LeftButton);
            Mouse("RMOUSE", OutputActionDataSerializer.MouseButtonOutputAliases.RightButton);
            Mouse("MMOUSE", OutputActionDataSerializer.MouseButtonOutputAliases.MiddleButton);
            Mouse("BMOUSE", OutputActionDataSerializer.MouseButtonOutputAliases.XButton1);
            Mouse("FMOUSE", OutputActionDataSerializer.MouseButtonOutputAliases.XButton2);

            Wheel("SCROLLUP", OutputActionDataSerializer.MouseWheelAliases.WheelUp);
            Wheel("SCROLLDOWN", OutputActionDataSerializer.MouseWheelAliases.WheelDown);

            Pad("X_UP", "PS_UP", JoypadActionCodes.X360_DPAD_UP);
            Pad("X_DOWN", "PS_DOWN", JoypadActionCodes.X360_DPAD_DOWN);
            Pad("X_LEFT", "PS_LEFT", JoypadActionCodes.X360_DPAD_LEFT);
            Pad("X_RIGHT", "PS_RIGHT", JoypadActionCodes.X360_DPAD_RIGHT);
            Pad("X_LB", "PS_L1", JoypadActionCodes.X360_LB);
            Pad("X_RB", "PS_R1", JoypadActionCodes.X360_RB);
            Pad("X_X", "PS_SQUARE", JoypadActionCodes.X360_X);
            Pad("X_A", "PS_CROSS", JoypadActionCodes.X360_A);
            Pad("X_Y", "PS_TRIANGLE", JoypadActionCodes.X360_Y);
            Pad("X_B", "PS_CIRCLE", JoypadActionCodes.X360_B);
            Pad("X_LS", "PS_L3", JoypadActionCodes.X360_ThumbL);
            Pad("X_RS", "PS_R3", JoypadActionCodes.X360_ThumbR);
            Pad("X_BACK", "PS_SHARE", JoypadActionCodes.X360_Back);
            Pad("X_START", "PS_OPTIONS", JoypadActionCodes.X360_Start);
            Pad("X_GUIDE", "PS_HOME", JoypadActionCodes.X360_Guide);
            Pad("X_LT", "PS_L2", JoypadActionCodes.X360_LT);
            Pad("X_RT", "PS_R2", JoypadActionCodes.X360_RT);
            Pad("PS_PAD_CLICK", null, JoypadActionCodes.DS4_TOUCH_CLICK);

            GyroControl("GYRO_TRACKBALL", OutputActionData.GyroControlCode.Trackball);
            GyroControl("GYRO_TRACK_X", OutputActionData.GyroControlCode.TrackX);
            GyroControl("GYRO_TRACK_Y", OutputActionData.GyroControlCode.TrackY);
            GyroControl("GYRO_INV_X", OutputActionData.GyroControlCode.InvertX);
            GyroControl("GYRO_INV_Y", OutputActionData.GyroControlCode.InvertY);
            GyroControl("GYRO_INVERT", OutputActionData.GyroControlCode.Invert);
            GyroControl("GYRO_ON", OutputActionData.GyroControlCode.On);
            GyroControl("GYRO_OFF", OutputActionData.GyroControlCode.Off);
        }

        public static IReadOnlyList<JsmOutputName> Entries => entries;

        public static IEnumerable<string> Names => entries.Select(entry => entry.Name);

        public static bool TryGet(string jsmName, out JsmOutputName name)
        {
            if (jsmName != null && byName.TryGetValue(jsmName, out name))
            {
                return true;
            }

            name = null;
            return false;
        }

        // The fragment a JSM key name is written as. False for names with no
        // app output (NONE, CALIBRATE, the other GYRO_* actions, rumble, commands, F25 to F29).
        public static bool TryCreateFragment(string jsmName, out JObject fragment)
        {
            if (TryGet(jsmName, out JsmOutputName name))
            {
                fragment = name.CreateFragment();
                return true;
            }

            fragment = null;
            return false;
        }

        // The preferred JSM name of an output identity key, or null.
        public static string NameForKey(string key)
        {
            return key != null && byKey.TryGetValue(key, out JsmOutputName name) ? name.Name : null;
        }

        public static string KeyOf(JsmOutputKind kind, uint code)
        {
            return kind + ":" + code.ToString(CultureInfo.InvariantCulture);
        }

        // Reads an OutputActions entry the way the app's loader does.
        public static JsmOutputIdentity Identify(JObject fragment)
        {
            string typeName = fragment?["Type"]?.ToString();
            OutputActionData.ActionType actionType = OutputActionData.ActionType.Empty;
            bool known = typeName != null && Enum.TryParse(typeName, out actionType);

            switch (known ? actionType : (OutputActionData.ActionType?)null)
            {
                case OutputActionData.ActionType.Keyboard:
                    return Make(typeName, JsmOutputKind.Keyboard, ResolveKeyboard(fragment["Code"]), fragment, "Code");
                case OutputActionData.ActionType.MouseButton:
                    return Make(typeName, JsmOutputKind.MouseButton, ResolveMouseButton(fragment["Code"]), fragment, "Code");
                case OutputActionData.ActionType.MouseWheel:
                    return Make(typeName, JsmOutputKind.MouseWheel, ResolveWheel(fragment["Code"]), fragment, "Code");
                case OutputActionData.ActionType.GamepadControl:
                    return Make(typeName, JsmOutputKind.Gamepad, ResolvePad(fragment["PadOutput"]), fragment, "PadOutput");
                case OutputActionData.ActionType.GyroControl:
                    return Make(typeName, JsmOutputKind.GyroControl, ResolveGyroControl(fragment["Code"]), fragment, "Code");
                case OutputActionData.ActionType.Empty:
                    return new JsmOutputIdentity(typeName, null, 0, "Empty", null, Array.Empty<string>(), true);
                default:
                    // Types JSM has no key for. The loader turns an unknown type
                    // name into nothing at all (ReadJson returns null).
                    return new JsmOutputIdentity(typeName, null, 0, "Other:" + (typeName ?? string.Empty), null, Array.Empty<string>(), false);
            }
        }

        // OutputActionDataTypeConverter.ReadJson, Keyboard case.
        public static uint ResolveKeyboard(JToken code)
        {
            string text = code?.ToString() ?? string.Empty;
            if (uint.TryParse(text, out uint number))
            {
                return number;
            }

            if (text.StartsWith("0x", StringComparison.Ordinal) &&
                uint.TryParse(text.Substring(2), NumberStyles.HexNumber, null, out number))
            {
                return number;
            }

            return text.Length == 0 ? 0 : OutputActionDataSerializer.ParseKeyboardCodeString(text);
        }

        // MouseButton case: a number, or a MouseButtonAliases name.
        public static uint ResolveMouseButton(JToken code)
        {
            string text = code?.ToString() ?? string.Empty;
            if (int.TryParse(text, out int number))
            {
                return number < 0 ? 0 : (uint)number;
            }

            return Enum.TryParse(text, out OutputActionDataSerializer.MouseButtonAliases alias) && (int)alias > 0 ? (uint)alias : 0;
        }

        // MouseWheel case: a number, or a MouseWheelAliases name.
        public static uint ResolveWheel(JToken code)
        {
            string text = code?.ToString() ?? string.Empty;
            if (int.TryParse(text, out int number))
            {
                return number < 0 ? 0 : (uint)number;
            }

            return Enum.TryParse(text, out OutputActionDataSerializer.MouseWheelAliases alias) ? (uint)alias : 0;
        }

        // GyroControl case: a gyro control name (Trackball, TrackX, TrackY).
        public static uint ResolveGyroControl(JToken code)
        {
            return Enum.TryParse(code?.ToString() ?? string.Empty, true, out OutputActionData.GyroControlCode control) &&
                Enum.IsDefined(typeof(OutputActionData.GyroControlCode), control) ? (uint)control : 0;
        }

        // GamepadControl case: a JoypadActionCodes name.
        public static uint ResolvePad(JToken padOutput)
        {
            return Enum.TryParse(padOutput?.ToString() ?? string.Empty, out JoypadActionCodes code) ? (uint)code : 0;
        }

        private static JsmOutputIdentity Make(string typeName, JsmOutputKind kind, uint code, JObject fragment, string codeProperty)
        {
            // Codes the loader resolves to nothing stay apart by their text, so
            // two different unknown names are never taken for one another.
            string key = code == 0 ? KeyOf(kind, 0) + ":" + (fragment[codeProperty]?.ToString() ?? string.Empty) : KeyOf(kind, code);
            List<string> extras = fragment.Properties()
                .Select(property => property.Name)
                .Where(name => name != "Type" && name != codeProperty)
                .ToList();
            string jsmName = code == 0 ? null : NameForKey(key);
            return new JsmOutputIdentity(typeName, kind, code, key, jsmName, extras, false);
        }

        private static void Key(string name, VirtualKeys key)
        {
            uint code = (uint)key;
            string codeText = code.ToString(CultureInfo.InvariantCulture);
            if (OutputDataAliasUtil.KeyboardStringAliasDict.TryGetValue(key, out string alias) &&
                OutputActionDataSerializer.ParseKeyboardCodeString(alias) == code)
            {
                codeText = alias;
            }

            Add(new JsmOutputName(name, JsmOutputKind.Keyboard, code, codeText, !byKey.ContainsKey(KeyOf(JsmOutputKind.Keyboard, code))));
        }

        private static void Mouse(string name, OutputActionDataSerializer.MouseButtonOutputAliases button)
        {
            Add(new JsmOutputName(name, JsmOutputKind.MouseButton, (uint)button, button.ToString(), true));
        }

        private static void Wheel(string name, OutputActionDataSerializer.MouseWheelAliases wheel)
        {
            Add(new JsmOutputName(name, JsmOutputKind.MouseWheel, (uint)wheel, wheel.ToString(), true));
        }

        private static void Pad(string name, string playStationName, JoypadActionCodes code)
        {
            string codeText = OutputJoypadActionCodeHelper.OutJoyMappings[code];
            Add(new JsmOutputName(name, JsmOutputKind.Gamepad, (uint)code, codeText, true));
            if (playStationName != null)
            {
                Add(new JsmOutputName(playStationName, JsmOutputKind.Gamepad, (uint)code, codeText, false));
            }
        }

        private static void GyroControl(string name, OutputActionData.GyroControlCode code)
        {
            Add(new JsmOutputName(name, JsmOutputKind.GyroControl, (uint)code, code.ToString(), true));
        }

        private static void Add(JsmOutputName name)
        {
            entries.Add(name);
            byName.Add(name.Name, name);
            string key = KeyOf(name.Kind, name.Code);
            if (name.IsPreferred)
            {
                byKey.Add(key, name);
            }
        }
    }
}

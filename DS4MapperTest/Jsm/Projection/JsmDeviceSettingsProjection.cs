using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // How a simple setting is stored in ProfileSettings.
    internal enum JsmDeviceSettingKind
    {
        // One of a few names, stored as the app's name for it.
        Enum,

        // A number.
        Float,

        // Two numbers, stored as Key + "X" and Key + "Y". One number in the text sets both.
        FloatXY,

        // STANDARD or INVERTED for each axis, stored as Key + "InvertX" and Key + "InvertY".
        AxisPair,

        // A DualSense trigger effect (LEFT_TRIGGER_EFFECT), stored as its JoyShockMapper text (TriggerActions.AdaptiveTriggerSetting).
        TriggerEffect,
    }

    // One JoyShockMapper setting that is a single profile wide value of the app (no action holds it): the stick
    // ring modes, the touch grid and touch stick settings, the motion stick and lean settings, the adaptive triggers.
    // A value equal to JoyShockMapper's default is not stored and writes no line.
    internal sealed class JsmDeviceSetting
    {
        public string Command { get; }
        public string Key { get; }
        public JsmDeviceSettingKind Kind { get; }
        public JsmProjectionSection Section { get; }

        // Enum: the text name and the stored name of each value; the first is the default.
        public IReadOnlyList<(string Text, string Stored)> Names { get; }

        // Float and FloatXY: the default and the range JoyShockMapper accepts.
        public double DefaultX { get; }
        public double DefaultY { get; }
        public double Min { get; }
        public double Max { get; }

        // Enum: JoyShockMapper's default when it is not the app's (Names[0], what an unset key means). A profile that does not
        // store the setting then writes its Names[0] line, and a line that is gone goes back to this.
        public string JsmDefault { get; }

        public JsmDeviceSetting(string command, string key, JsmDeviceSettingKind kind, JsmProjectionSection section,
            IReadOnlyList<(string, string)> names = null, double defaultX = 0.0, double defaultY = double.NaN,
            double min = double.NegativeInfinity, double max = double.PositiveInfinity, string jsmDefault = null)
        {
            JsmDefault = jsmDefault;
            Command = command;
            Key = key;
            Kind = kind;
            Section = section;
            Names = names ?? Array.Empty<(string, string)>();
            DefaultX = defaultX;
            DefaultY = double.IsNaN(defaultY) ? defaultX : defaultY;
            Min = min;
            Max = max;
        }

        // The ProfileSettings keys this setting owns.
        public IEnumerable<string> StoredKeys
        {
            get
            {
                switch (Kind)
                {
                    case JsmDeviceSettingKind.FloatXY: return new[] { Key + "X", Key + "Y" };
                    case JsmDeviceSettingKind.AxisPair: return new[] { Key + "InvertX", Key + "InvertY" };
                    default: return new[] { Key };
                }
            }
        }

        public string DefaultText
        {
            get
            {
                switch (Kind)
                {
                    case JsmDeviceSettingKind.Enum: return JsmDefault ?? Names[0].Text;
                    case JsmDeviceSettingKind.TriggerEffect: return "ON";
                    case JsmDeviceSettingKind.FloatXY: return JsmFormat.Number(DefaultX) + (DefaultX == DefaultY ? string.Empty : " " + JsmFormat.Number(DefaultY));
                    case JsmDeviceSettingKind.AxisPair: return "STANDARD STANDARD";
                    default: return JsmFormat.Number(DefaultX);
                }
            }
        }
    }

    // The profile wide JoyShockMapper settings of JsmDeviceSetting, one projection each (the projection name is the
    // command). Merge writes the text's value, or JoyShockMapper's default when the line is gone; Read writes a line
    // for a value that is not the default. Mode shifts of these settings are reported by the merge compiler.
    internal static class JsmDeviceSettingsProjection
    {
        private static readonly (string, string)[] RingNames = { ("OUTER", "Outer"), ("INNER", "Inner") };

        internal static readonly JsmDeviceSetting[] All =
        {
            // The stick rings (JoyShock::processStick): where LRING and RRING are pressed.
            new JsmDeviceSetting("LEFT_RING_MODE", "LeftStickRingMode", JsmDeviceSettingKind.Enum, JsmProjectionSection.Sticks, RingNames),
            new JsmDeviceSetting("RIGHT_RING_MODE", "RightStickRingMode", JsmDeviceSettingKind.Enum, JsmProjectionSection.Sticks, RingNames),

            // The touchpad with no action of the app's own (TouchpadActions.JsmTouchpad): the grid, the touchpad mouse and the touch stick.
            new JsmDeviceSetting("GRID_SIZE", "TouchGridSize", JsmDeviceSettingKind.FloatXY, JsmProjectionSection.Output, defaultX: 2.0, defaultY: 1.0, min: 1.0, max: 25.0),
            new JsmDeviceSetting("TOUCHPAD_SENS", "TouchpadSens", JsmDeviceSettingKind.FloatXY, JsmProjectionSection.Output, defaultX: 1.0),
            new JsmDeviceSetting("TOUCH_STICK_MODE", "TouchStickMode", JsmDeviceSettingKind.Enum, JsmProjectionSection.Output,
                new[] { ("NO_MOUSE", "NoMouse"), ("INNER_RING", "InnerRing"), ("OUTER_RING", "OuterRing"),
                    ("LEFT_STICK", "LeftStick"), ("RIGHT_STICK", "RightStick"),
                    ("LEFT_ANGLE_TO_X", "LeftAngleToX"), ("LEFT_ANGLE_TO_Y", "LeftAngleToY"), ("RIGHT_ANGLE_TO_X", "RightAngleToX"), ("RIGHT_ANGLE_TO_Y", "RightAngleToY"),
                    ("LEFT_WIND_X", "LeftWindX"), ("RIGHT_WIND_X", "RightWindX"), ("AIM", "Aim"), ("FLICK", "Flick"), ("FLICK_ONLY", "FlickOnly"), ("ROTATE_ONLY", "RotateOnly"), ("MOUSE_RING", "MouseRing"), ("MOUSE_AREA", "MouseArea"), ("HYBRID_AIM", "HybridAim"), ("SCROLL_WHEEL", "ScrollWheel") }),
            new JsmDeviceSetting("TOUCH_RING_MODE", "TouchRingMode", JsmDeviceSettingKind.Enum, JsmProjectionSection.Output, RingNames),
            new JsmDeviceSetting("TOUCH_STICK_AXIS", "TouchStick", JsmDeviceSettingKind.AxisPair, JsmProjectionSection.Output),
            new JsmDeviceSetting("TOUCH_STICK_RADIUS", "TouchStickRadius", JsmDeviceSettingKind.Float, JsmProjectionSection.Output, defaultX: 300.0, min: 1.0),
            new JsmDeviceSetting("TOUCH_DEADZONE_INNER", "TouchDeadZoneInner", JsmDeviceSettingKind.Float, JsmProjectionSection.Output, defaultX: 0.3, min: 0.0),
            // The _ANGLE_TO and _WIND_X stick modes (StickActions.JsmStickShapes).
            new JsmDeviceSetting("ANGLE_TO_AXIS_DEADZONE_INNER", "AngleToAxisDeadZoneInner", JsmDeviceSettingKind.Float, JsmProjectionSection.Sticks, defaultX: 0.0, min: 0.0, max: 90.0),
            new JsmDeviceSetting("ANGLE_TO_AXIS_DEADZONE_OUTER", "AngleToAxisDeadZoneOuter", JsmDeviceSettingKind.Float, JsmProjectionSection.Sticks, defaultX: 10.0, min: 0.0, max: 90.0),
            new JsmDeviceSetting("WIND_STICK_RANGE", "WindStickRange", JsmDeviceSettingKind.Float, JsmProjectionSection.Sticks, defaultX: 900.0, min: 1.0),
            new JsmDeviceSetting("WIND_STICK_POWER", "WindStickPower", JsmDeviceSettingKind.Float, JsmProjectionSection.Sticks, defaultX: 1.0),
            new JsmDeviceSetting("UNWIND_RATE", "UnwindRate", JsmDeviceSettingKind.Float, JsmProjectionSection.Sticks, defaultX: 1800.0),
            new JsmDeviceSetting("TOUCHPAD_DUAL_STAGE_MODE", "TouchpadDualStageMode", JsmDeviceSettingKind.Enum, JsmProjectionSection.Output,
                new[] { ("NO_SKIP", "NoSkip"), ("NO_FULL", "NoFull"), ("NO_SKIP_EXCLUSIVE", "NoSkipExclusive"), ("MAY_SKIP", "MaySkip"), ("MUST_SKIP", "MustSkip"), ("MAY_SKIP_R", "MaySkipR"), ("MUST_SKIP_R", "MustSkipR") }),

            // The motion stick and leaning (GyroActions.JsmMotionStick), from the gravity direction.
            new JsmDeviceSetting("MOTION_STICK_MODE", "MotionStickMode", JsmDeviceSettingKind.Enum, JsmProjectionSection.Gyro,
                new[] { ("NO_MOUSE", "NoMouse"), ("INNER_RING", "InnerRing"), ("OUTER_RING", "OuterRing"),
                    ("LEFT_STICK", "LeftStick"), ("RIGHT_STICK", "RightStick"),
                    ("LEFT_ANGLE_TO_X", "LeftAngleToX"), ("LEFT_ANGLE_TO_Y", "LeftAngleToY"), ("RIGHT_ANGLE_TO_X", "RightAngleToX"), ("RIGHT_ANGLE_TO_Y", "RightAngleToY"),
                    ("LEFT_WIND_X", "LeftWindX"), ("RIGHT_WIND_X", "RightWindX"), ("LEFT_STEER_X", "LeftSteerX"), ("RIGHT_STEER_X", "RightSteerX"), ("AIM", "Aim"), ("FLICK", "Flick"), ("FLICK_ONLY", "FlickOnly"), ("ROTATE_ONLY", "RotateOnly"), ("MOUSE_RING", "MouseRing"), ("MOUSE_AREA", "MouseArea"), ("HYBRID_AIM", "HybridAim"), ("SCROLL_WHEEL", "ScrollWheel") }),
            new JsmDeviceSetting("MOTION_RING_MODE", "MotionRingMode", JsmDeviceSettingKind.Enum, JsmProjectionSection.Gyro, RingNames),
            new JsmDeviceSetting("MOTION_STICK_AXIS", "MotionStick", JsmDeviceSettingKind.AxisPair, JsmProjectionSection.Gyro),
            new JsmDeviceSetting("MOTION_DEADZONE_INNER", "MotionDeadZoneInner", JsmDeviceSettingKind.Float, JsmProjectionSection.Gyro, defaultX: 15.0, min: 0.0),
            new JsmDeviceSetting("MOTION_DEADZONE_OUTER", "MotionDeadZoneOuter", JsmDeviceSettingKind.Float, JsmProjectionSection.Gyro, defaultX: 135.0, min: 0.0),
            new JsmDeviceSetting("LEAN_THRESHOLD", "LeanThreshold", JsmDeviceSettingKind.Float, JsmProjectionSection.Gyro, defaultX: 15.0, min: 0.0),

            // The DualSense adaptive triggers (TriggerActions.JsmAdaptiveTrigger). JoyShockMapper's ADAPTIVE_TRIGGER is ON; a
            // profile of the app's own has them off, which its text says.
            new JsmDeviceSetting("ADAPTIVE_TRIGGER", "AdaptiveTrigger", JsmDeviceSettingKind.Enum, JsmProjectionSection.Triggers,
                new[] { ("OFF", "Off"), ("ON", "On") }, jsmDefault: "ON"),
            new JsmDeviceSetting("LEFT_TRIGGER_EFFECT", "LeftTriggerEffect", JsmDeviceSettingKind.TriggerEffect, JsmProjectionSection.Triggers),
            new JsmDeviceSetting("RIGHT_TRIGGER_EFFECT", "RightTriggerEffect", JsmDeviceSettingKind.TriggerEffect, JsmProjectionSection.Triggers),
            new JsmDeviceSetting("LEFT_TRIGGER_OFFSET", "LeftTriggerOffset", JsmDeviceSettingKind.Float, JsmProjectionSection.Triggers, defaultX: 25.0, min: 0.0, max: 255.0),
            new JsmDeviceSetting("LEFT_TRIGGER_RANGE", "LeftTriggerRange", JsmDeviceSettingKind.Float, JsmProjectionSection.Triggers, defaultX: 150.0, min: 0.0, max: 255.0),
            new JsmDeviceSetting("RIGHT_TRIGGER_OFFSET", "RightTriggerOffset", JsmDeviceSettingKind.Float, JsmProjectionSection.Triggers, defaultX: 25.0, min: 0.0, max: 255.0),
            new JsmDeviceSetting("RIGHT_TRIGGER_RANGE", "RightTriggerRange", JsmDeviceSettingKind.Float, JsmProjectionSection.Triggers, defaultX: 150.0, min: 0.0, max: 255.0),
        };

        internal static readonly string[] ImplementedCommands = All.Select(setting => setting.Command).ToArray();

        internal static JsmDeviceSetting Find(string command) => All.FirstOrDefault(setting => setting.Command == command);

        public static void Merge(UniversalProfile model, JsmScriptState state, JsmMergeReport report)
        {
            foreach (JsmDeviceSetting setting in All)
            {
                MergeOne(model, state, report, setting);
            }

        }

        internal static JsmSettingRead Read(UniversalProfile model, JsmDeviceSetting setting)
        {
            JObject settings = model.ProfileSettings ?? new JObject();
            try
            {
                return ReadOne(settings, setting);
            }
            catch (Exception exception) when (exception is FormatException || exception is InvalidCastException ||
                exception is OverflowException || exception is ArgumentException || exception is InvalidOperationException)
            {
                return JsmSettingRead.UiOnly("the stored value cannot be read: " + exception.Message, false);
            }
        }

        // The part of ProfileSettings the setting owns, for the generator's self check.
        internal static JToken Region(UniversalProfile model, JsmDeviceSetting setting)
        {
            JObject settings = model.ProfileSettings ?? new JObject();
            JObject region = new JObject();
            foreach (string key in setting.StoredKeys)
            {
                region[key] = settings[key]?.DeepClone() ?? JValue.CreateNull();
            }

            return region;
        }

        private static JsmSettingRead ReadOne(JObject settings, JsmDeviceSetting setting)
        {
            switch (setting.Kind)
            {
                case JsmDeviceSettingKind.Enum:
                {
                    JToken token = settings[setting.Key];
                    string stored;
                    if (token == null || token.Type == JTokenType.Null) stored = setting.Names[0].Stored;
                    else if (token.Type != JTokenType.String) return Unreadable(setting.Key);
                    else stored = token.Value<string>();
                    (string Text, string Stored) known = setting.Names.FirstOrDefault(pair => string.Equals(pair.Stored, stored, StringComparison.OrdinalIgnoreCase));
                    if (known.Text == null) return Unreadable(setting.Key);
                    return known.Text == (setting.JsmDefault ?? setting.Names[0].Text) ? JsmSettingRead.Default : JsmSettingRead.Exact(new JsmSettingLine(setting.Command, known.Text));
                }

                case JsmDeviceSettingKind.Float:
                {
                    if (!TryNumber(settings, setting.Key, setting.DefaultX, out double value)) return Unreadable(setting.Key);
                    if (value == setting.DefaultX) return JsmSettingRead.Default;
                    return Exact(value, out string text) && value >= setting.Min && value <= setting.Max
                        ? JsmSettingRead.Exact(new JsmSettingLine(setting.Command, text))
                        : JsmSettingRead.UiOnly(setting.Command + " " + Show(value) + " is not a number JoyShockMapper can store exactly", true);
                }

                case JsmDeviceSettingKind.TriggerEffect:
                {
                    JToken token = settings[setting.Key];
                    if (token == null || token.Type == JTokenType.Null) return JsmSettingRead.Default;
                    if (token.Type != JTokenType.String || !TriggerActions.AdaptiveTriggerSetting.TryParse(token.Value<string>(), out TriggerActions.AdaptiveTriggerSetting effect))
                    {
                        return Unreadable(setting.Key);
                    }

                    return effect.Mode == TriggerActions.AdaptiveTriggerMode.On ? JsmSettingRead.Default : JsmSettingRead.Exact(new JsmSettingLine(setting.Command, effect.Format()));
                }

                case JsmDeviceSettingKind.FloatXY:
                {
                    if (!TryNumber(settings, setting.Key + "X", setting.DefaultX, out double x)) return Unreadable(setting.Key + "X");
                    if (!TryNumber(settings, setting.Key + "Y", setting.DefaultY, out double y)) return Unreadable(setting.Key + "Y");
                    if (x == setting.DefaultX && y == setting.DefaultY) return JsmSettingRead.Default;
                    if (!Exact(x, out string xText) || !Exact(y, out string yText) || x < setting.Min || x > setting.Max || y < setting.Min || y > setting.Max)
                    {
                        return JsmSettingRead.UiOnly(setting.Command + " " + Show(x) + " " + Show(y) + " is not a pair JoyShockMapper can store exactly", true);
                    }

                    return JsmSettingRead.Exact(new JsmSettingLine(setting.Command, x == y ? xText : xText + " " + yText));
                }

                default:
                {
                    if (!TryBool(settings, setting.Key + "InvertX", out bool invertX)) return Unreadable(setting.Key + "InvertX");
                    if (!TryBool(settings, setting.Key + "InvertY", out bool invertY)) return Unreadable(setting.Key + "InvertY");
                    if (!invertX && !invertY) return JsmSettingRead.Default;
                    return JsmSettingRead.Exact(new JsmSettingLine(setting.Command, AxisWord(invertX) + " " + AxisWord(invertY)));
                }
            }
        }

        // Writes the value the text gives (null: JoyShockMapper's default). True when something changed.
        private static bool Write(JObject settings, JsmDeviceSetting setting, JsmValue value)
        {
            switch (setting.Kind)
            {
                case JsmDeviceSettingKind.Enum:
                {
                    string name = NameOf(value) ?? setting.JsmDefault ?? setting.Names[0].Text;
                    (string Text, string Stored) known = setting.Names.FirstOrDefault(pair => pair.Text == name);
                    return known.Text == null || known.Text == setting.Names[0].Text
                        ? Remove(settings, setting.Key)
                        : Set(settings, setting.Key, known.Stored);
                }

                case JsmDeviceSettingKind.TriggerEffect:
                {
                    if (value == null || !TriggerActions.AdaptiveTriggerSetting.TryParse(value.Text, out TriggerActions.AdaptiveTriggerSetting effect) ||
                        effect.Mode == TriggerActions.AdaptiveTriggerMode.On)
                    {
                        return Remove(settings, setting.Key);
                    }

                    return Set(settings, setting.Key, effect.Format());
                }

                case JsmDeviceSettingKind.Float:
                    return WriteNumber(settings, setting.Key, value == null ? setting.DefaultX : JsmNumber.ToModelValue(value.X), setting.DefaultX);

                case JsmDeviceSettingKind.FloatXY:
                {
                    double x = value == null ? setting.DefaultX : JsmNumber.ToModelValue(value.X);
                    double y = value == null ? setting.DefaultY : JsmNumber.ToModelValue(value.Kind == JsmValueKind.FloatXY ? value.Y : value.X);
                    bool changed = WriteNumber(settings, setting.Key + "X", x, setting.DefaultX);
                    changed |= WriteNumber(settings, setting.Key + "Y", y, setting.DefaultY);
                    return changed;
                }

                default:
                {
                    bool invertX = value != null && value.Axis.First < 0;
                    bool invertY = value != null && value.Axis.Second < 0;
                    bool changed = invertX ? Set(settings, setting.Key + "InvertX", true) : Remove(settings, setting.Key + "InvertX");
                    changed |= invertY ? Set(settings, setting.Key + "InvertY", true) : Remove(settings, setting.Key + "InvertY");
                    return changed;
                }
            }
        }

        private static void MergeOne(UniversalProfile model, JsmScriptState state, JsmMergeReport report, JsmDeviceSetting setting)
        {
            if (!state.Settings.TryGetExplicit(setting.Command, JsmButton.NONE, out _))
            {
                // A value the text no longer states goes back to JoyShockMapper's default, if the text had said it.
                if (Read(model, setting).Kind != JsmReadKind.Exact) return;
                if (Write(Settings(model), setting, null))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Reset, setting.Command, null,
                        "its line is gone: back to JoyShockMapper's default (" + setting.Command + " = " + setting.DefaultText + ")"));
                }

                return;
            }

            // The variable's value after the whole text (a stick mode INNER_RING also sets the ring mode, the interpreter does that).
            JsmValue value = state.Settings.Get(setting.Command);
            if (setting.Kind == JsmDeviceSettingKind.Enum && value != null && !setting.Names.Any(pair => pair.Text == NameOf(value)))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, setting.Command, null,
                    NameOf(value) + ": this value is not supported in the app yet, so this line has no effect.", 0, LineOf(state, setting.Command)));
                return;
            }

            if (setting.Kind == JsmDeviceSettingKind.TriggerEffect && value != null && !TriggerActions.AdaptiveTriggerSetting.TryParse(value.Text, out _))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, setting.Command, null,
                    value.Text + ": this effect is not one the app can read, so this line has no effect.", 0, LineOf(state, setting.Command)));
                return;
            }

            if (Write(Settings(model), setting, value))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, setting.Command, null, value?.Format() ?? setting.DefaultText, 0, LineOf(state, setting.Command)));
            }
        }

        // An enum value's name; ON or OFF for a switch.
        private static string NameOf(JsmValue value)
        {
            if (value == null) return null;
            return value.Kind == JsmValueKind.Switch ? (value.IsOn ? "ON" : "OFF") : value.Name;
        }

        private static bool WriteNumber(JObject settings, string key, double value, double fallback)
        {
            return value == fallback ? Remove(settings, key) : Set(settings, key, value);
        }

        private static JsmSettingRead Unreadable(string key)
        {
            return JsmSettingRead.UiOnly(key + " is stored in a form the text cannot describe", false);
        }

        private static string AxisWord(bool inverted) => inverted ? "INVERTED" : "STANDARD";

        private static string Show(double value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static bool Exact(double value, out string text)
        {
            text = null;
            if (!double.IsFinite(value) || !JsmNumber.IsExactModelValue(value)) return false;
            text = JsmFormat.Number(value);
            return text != null;
        }

        private static JObject Settings(UniversalProfile model)
        {
            if (model.ProfileSettings == null)
            {
                model.ProfileSettings = new JObject();
            }

            return model.ProfileSettings;
        }

        private static bool TryNumber(JObject obj, string key, double fallback, out double value)
        {
            JToken token = obj[key];
            value = fallback;
            if (token == null || token.Type == JTokenType.Null) return true;
            if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float) return false;
            value = token.Value<double>();
            return true;
        }

        private static bool TryBool(JObject obj, string key, out bool value)
        {
            JToken token = obj[key];
            value = false;
            if (token == null || token.Type == JTokenType.Null) return true;
            if (token.Type != JTokenType.Boolean) return false;
            value = token.Value<bool>();
            return true;
        }

        private static bool Set(JObject obj, string key, JToken value)
        {
            if (JToken.DeepEquals(obj[key], value)) return false;
            obj[key] = value;
            return true;
        }

        private static bool Remove(JObject obj, string key)
        {
            return obj[key] != null && obj.Remove(key);
        }

        private static int LineOf(JsmScriptState state, string key)
        {
            return state.Origins.TryGetSetting(key, JsmButton.NONE, out JsmOrigin origin) ? origin.Line : 0;
        }
    }
}

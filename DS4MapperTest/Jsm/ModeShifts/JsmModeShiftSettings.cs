using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.StickActions;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace DS4MapperTest.Jsm.ModeShifts
{
    // The kinds of editor a mode shifted setting has.
    public enum JsmModeShiftKind
    {
        Number,
        NumberPair,
        Choice,
        AxisPair,
    }

    // One setting a mode shift can change: what the editor shows and how it is written in the text.
    public sealed class JsmModeShiftSetting
    {
        public string Command { get; }
        public string Title { get; }
        public string Group { get; }
        public JsmModeShiftKind Kind { get; }
        public IReadOnlyList<string> Choices { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double Step { get; }
        public string DefaultText { get; }

        internal JsmModeShiftSetting(string command, string title, string group, JsmModeShiftKind kind, IReadOnlyList<string> choices,
            double min, double max, double step, string defaultText)
        {
            Command = command;
            Title = title;
            Group = group;
            Kind = kind;
            Choices = choices ?? Array.Empty<string>();
            Minimum = min;
            Maximum = max;
            Step = step;
            DefaultText = defaultText;
        }

        public override string ToString() => Title;
    }

    // JoyShockMapper's "BUTTON,SETTING = value" for the settings the app can change while a button is held: the profile wide settings
    // (JsmDeviceSettingsProjection) and the numbers the sticks share (STICK_SENS and the rest). Values are applied to the live profile
    // and its stick actions when the button goes down and put back when it comes up.
    public static class JsmModeShiftSettings
    {
        // JoyShockMapper's own exception (JSM-docs, "Modeshifts"), and the two stick modes that set up a stick action of their own.
        private static readonly HashSet<string> Excluded = new HashSet<string>(StringComparer.Ordinal) { "GRID_SIZE", "MOTION_STICK_MODE", "TOUCH_STICK_MODE" };

        private sealed class StickGlobal
        {
            public string Command, Title;
            public JsmModeShiftKind Kind;
            public double Min, Max, Step;
            public string Default;
            public Action<StickMapAction, JsmValue> Set;
            public Func<StickMapAction, bool> Applies;
        }

        private static readonly StickGlobal[] stickGlobals =
        {
            new StickGlobal
            {
                Command = "STICK_SENS", Title = "Stick speed", Kind = JsmModeShiftKind.NumberPair, Min = 0, Max = 7200, Step = 10, Default = "360",
                Applies = action => action is StickMouse || action is StickHybridAim,
                Set = (action, value) =>
                {
                    double degrees = value.X;
                    double scale = degrees > 0.0 ? value.Y / degrees : 1.0;
                    if (action is StickMouse mouse) { mouse.DegreesPerSecond = degrees; mouse.VerticalScale = scale; }
                    else if (action is StickHybridAim hybrid) { hybrid.DegreesPerSecond = degrees; hybrid.VerticalScale = scale; }
                },
            },
            new StickGlobal
            {
                Command = "STICK_POWER", Title = "Stick power", Kind = JsmModeShiftKind.Number, Min = 0, Max = 20, Step = 0.1, Default = "1",
                Applies = action => action is StickMouse || action is StickHybridAim,
                Set = (action, value) =>
                {
                    if (action is StickMouse mouse) mouse.StickPower = value.X;
                    else if (action is StickHybridAim hybrid) hybrid.StickPower = value.X;
                },
            },
            new StickGlobal
            {
                Command = "FLICK_TIME", Title = "Flick time", Kind = JsmModeShiftKind.Number, Min = 0, Max = 5, Step = 0.01, Default = "0.1",
                Applies = action => action is StickFlickStick,
                Set = (action, value) => ((StickFlickStick)action).FlickTime = value.X,
            },
            new StickGlobal
            {
                Command = "FLICK_TIME_EXPONENT", Title = "Flick time exponent", Kind = JsmModeShiftKind.Number, Min = 0, Max = 10, Step = 0.1, Default = "0",
                Applies = action => action is StickFlickStick,
                Set = (action, value) => ((StickFlickStick)action).FlickTimeExponent = value.X,
            },
            new StickGlobal
            {
                Command = "SCROLL_SENS", Title = "Scroll wheel degrees per pulse", Kind = JsmModeShiftKind.Number, Min = 1, Max = 3600, Step = 1,
                Default = "30",
                Applies = action => action is StickCircular,
                Set = (action, value) => ((StickCircular)action).DegreesPerPulse = value.X,
            },
            new StickGlobal
            {
                Command = "MOUSE_RING_RADIUS", Title = "Mouse ring and area radius", Kind = JsmModeShiftKind.Number, Min = 1, Max = 10000, Step = 10,
                Default = "128",
                Applies = action => action is StickMouseRing || action is StickMouseArea,
                Set = (action, value) =>
                {
                    if (action is StickMouseRing ring) ring.RadiusPixels = value.X;
                    else if (action is StickMouseArea area) area.RadiusPixels = value.X;
                },
            },
        };

        private static readonly List<JsmModeShiftSetting> all = Build();

        public static IReadOnlyList<JsmModeShiftSetting> All => all;

        public static JsmModeShiftSetting Find(string command) => all.FirstOrDefault(setting => setting.Command == command);

        public static bool IsSupported(string command) => Find(command) != null;

        private static List<JsmModeShiftSetting> Build()
        {
            List<JsmModeShiftSetting> list = new List<JsmModeShiftSetting>();
            foreach (StickGlobal global in stickGlobals)
            {
                list.Add(new JsmModeShiftSetting(global.Command, global.Title, "Stick speed and shape", global.Kind, null, global.Min, global.Max, global.Step, global.Default));
            }

            foreach (JsmDeviceSetting setting in JsmDeviceSettingsProjection.All)
            {
                if (Excluded.Contains(setting.Command) || setting.Kind == JsmDeviceSettingKind.TriggerEffect) continue;
                JsmModeShiftKind kind;
                switch (setting.Kind)
                {
                    case JsmDeviceSettingKind.Enum: kind = JsmModeShiftKind.Choice; break;
                    case JsmDeviceSettingKind.Float: kind = JsmModeShiftKind.Number; break;
                    case JsmDeviceSettingKind.FloatXY: kind = JsmModeShiftKind.NumberPair; break;
                    default: kind = JsmModeShiftKind.AxisPair; break;
                }

                string group = setting.Section == JsmProjectionSection.Gyro ? "Motion stick"
                    : setting.Section == JsmProjectionSection.Triggers ? "Triggers"
                    : setting.Section == JsmProjectionSection.Output ? "Touchpad"
                    : "Sticks";
                double min = double.IsNegativeInfinity(setting.Min) ? 0 : setting.Min;
                double max = double.IsPositiveInfinity(setting.Max) ? 100000 : setting.Max;
                double step = max - min <= 2 ? 0.05 : max - min <= 300 ? 1 : 10;
                list.Add(new JsmModeShiftSetting(setting.Command, Titled(setting.Command), group, kind, setting.Names.Select(pair => pair.Text).ToArray(), min, max, step,
                    setting.DefaultText));
            }

            return list;
        }

        private static string Titled(string command)
        {
            string lower = command.Replace('_', ' ').ToLowerInvariant();
            return char.ToUpperInvariant(lower[0]) + lower.Substring(1);
        }

        // The value a line gives, as the JoyShockMapper interpreter reads it ("500 400" for STICK_SENS): null for text it rejects.
        public static JsmValue Parse(string command, string text)
        {
            if (!IsSupported(command) || string.IsNullOrWhiteSpace(text)) return null;
            try
            {
                JsmInterpretResult result = JsmInterpreter.Run(JsmDocument.Parse(command + " = " + text, JsmCommandTable.Default));
                return result.State.Settings.TryGetExplicit(command, JsmButton.NONE, out JsmValue value) ? value : null;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException || exception is FormatException)
            {
                return null;
            }
        }

        // Applies the value to the profile and its stick actions; the returned action puts back what it replaced. Null when the setting or
        // the value cannot be applied.
        public static Action Apply(Profile profile, ActionLayer layer, string command, string text)
        {
            JsmValue value = Parse(command, text);
            if (value == null) return null;
            StickGlobal global = stickGlobals.FirstOrDefault(item => item.Command == command);
            if (global != null) return ApplyStick(layer, global, value);
            JsmDeviceSetting setting = JsmDeviceSettingsProjection.Find(command);
            return setting == null ? null : ApplyDevice(profile, setting, value);
        }

        private static Action ApplyStick(ActionLayer layer, StickGlobal global, JsmValue value)
        {
            if (layer == null) return null;
            List<Action> restores = new List<Action>();
            foreach (StickMapAction action in layer.stickActionDict.Values.Where(global.Applies).ToList())
            {
                StickMapAction target = action;
                JsmValue before = Snapshot(global, target);
                global.Set(target, value);
                restores.Add(() => { if (before != null) global.Set(target, before); });
            }

            return () => { foreach (Action restore in restores) restore(); };
        }

        // The numbers the action holds now, in the shape the setter takes.
        private static JsmValue Snapshot(StickGlobal global, StickMapAction action)
        {
            switch (action)
            {
                case StickMouse mouse when global.Command == "STICK_SENS":
                    return JsmValue.FromFloatXY(string.Empty, mouse.DegreesPerSecond, mouse.DegreesPerSecond * mouse.VerticalScale);
                case StickHybridAim hybrid when global.Command == "STICK_SENS":
                    return JsmValue.FromFloatXY(string.Empty, hybrid.DegreesPerSecond, hybrid.DegreesPerSecond * hybrid.VerticalScale);
                case StickMouse mouse when global.Command == "STICK_POWER": return JsmValue.FromFloat(string.Empty, mouse.StickPower);
                case StickHybridAim hybrid when global.Command == "STICK_POWER": return JsmValue.FromFloat(string.Empty, hybrid.StickPower);
                case StickFlickStick flick when global.Command == "FLICK_TIME": return JsmValue.FromFloat(string.Empty, flick.FlickTime);
                case StickFlickStick flick when global.Command == "FLICK_TIME_EXPONENT": return JsmValue.FromFloat(string.Empty, flick.FlickTimeExponent);
                case StickCircular circular when global.Command == "SCROLL_SENS": return JsmValue.FromFloat(string.Empty, circular.DegreesPerPulse);
                case StickMouseRing ring when global.Command == "MOUSE_RING_RADIUS": return JsmValue.FromFloat(string.Empty, ring.RadiusPixels);
                case StickMouseArea area when global.Command == "MOUSE_RING_RADIUS": return JsmValue.FromFloat(string.Empty, area.RadiusPixels);
                default: return null;
            }
        }

        private static PropertyInfo Property(string name) => typeof(Profile).GetProperty(name);

        private static Action ApplyDevice(Profile profile, JsmDeviceSetting setting, JsmValue value)
        {
            List<(PropertyInfo Property, object Before)> saved = new List<(PropertyInfo, object)>();
            void Set(string key, object newValue)
            {
                PropertyInfo property = Property(key);
                if (property == null) return;
                saved.Add((property, property.GetValue(profile)));
                property.SetValue(profile, newValue);
            }

            switch (setting.Kind)
            {
                case JsmDeviceSettingKind.Enum:
                {
                    string name = value.Kind == JsmValueKind.Switch ? (value.IsOn ? "ON" : "OFF") : value.Name;
                    (string Text, string Stored) known = setting.Names.FirstOrDefault(pair => pair.Text == name);
                    if (known.Text == null) return null;
                    PropertyInfo property = Property(setting.Key);
                    if (property == null) return null;
                    object parsed = property.PropertyType == typeof(bool) ? (object)(known.Stored == "On" || known.Stored == "True")
                        : Enum.Parse(property.PropertyType, known.Stored, true);
                    Set(setting.Key, parsed);
                    break;
                }

                case JsmDeviceSettingKind.Float:
                    Set(setting.Key, Math.Clamp(value.X, setting.Min, setting.Max));
                    break;
                case JsmDeviceSettingKind.FloatXY:
                    Set(setting.Key + "X", Math.Clamp(value.X, setting.Min, setting.Max));
                    Set(setting.Key + "Y", Math.Clamp(value.Kind == JsmValueKind.FloatXY ? value.Y : value.X, setting.Min, setting.Max));
                    break;
                case JsmDeviceSettingKind.AxisPair:
                    Set(setting.Key + "InvertX", value.Axis.First < 0);
                    Set(setting.Key + "InvertY", value.Axis.Second < 0);
                    break;
                default:
                    return null;
            }

            return () => { foreach ((PropertyInfo property, object before) in saved) property.SetValue(profile, before); };
        }

        public static string Format(double number) => number.ToString("0.####", CultureInfo.InvariantCulture);
    }
}

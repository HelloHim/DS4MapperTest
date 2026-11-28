using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Projection;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.ModeShifts
{
    // The kinds of editor a mode shifted setting has.
    public enum JsmModeShiftKind
    {
        Number,
        NumberPair,
        Choice,
        AxisPair,

        // A value written as text: a gyro button, a trigger effect, a colour.
        Text,
    }

    // One setting a mode shift can change: what the editor shows and how it is written in the text.
    public sealed class JsmModeShiftSetting
    {
        public string Command { get; }
        public string Title { get; }
        public string Group { get; }
        public string Help { get; }
        public JsmModeShiftKind Kind { get; }
        public IReadOnlyList<string> Choices { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double Step { get; }
        public string DefaultText { get; }

        internal JsmModeShiftSetting(string command, string title, string group, string help, JsmModeShiftKind kind, IReadOnlyList<string> choices,
            double min, double max, double step, string defaultText)
        {
            Command = command;
            Title = title;
            Group = group;
            Help = help;
            Kind = kind;
            Choices = choices ?? Array.Empty<string>();
            Minimum = min;
            Maximum = max;
            Step = step;
            DefaultText = defaultText;
        }

        public override string ToString() => Title;
    }

    // JoyShockMapper's "BUTTON,SETTING = value": every setting JoyShockMapper lets a held button change that the app has (JSM-docs,
    // "Modeshifts" lists the few it does not). Which of them have an editor on the Mode Shifts page and are written in the text is this
    // list; what each one does while the button is held is JsmModeShiftEngine's.
    public static class JsmModeShiftSettings
    {
        // Settings a mode shift cannot change in the app: the gyro sensitivity ones are the gyro's own held-button override, and the rest
        // are JoyShockMapper's own exceptions.
        private static readonly HashSet<string> Excluded = new HashSet<string>(StringComparer.Ordinal)
        {
            "GYRO_SENS", "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD",
            "GRID_SIZE", "VIRTUAL_CONTROLLER", "AUTOLOAD", "JSM_DIRECTORY", "SIM_PRESS_WINDOW", "TICK_TIME", "HIDE_MINIMIZED",
        };

        // The timing settings belong to the buttons' own funcs, and the app settings are not the profile's to shift.
        private static readonly HashSet<string> Categories = new HashSet<string>(StringComparer.Ordinal)
        {
            "Gyro", "Sticks", "Triggers", "Touchpad", "Output", "Calibration", "JSM-CC",
        };

        // Friendlier names for the settings people reach for most; the rest are their command written as words.
        private static readonly Dictionary<string, string> Titles = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["STICK_SENS"] = "Stick speed",
            ["STICK_POWER"] = "Stick power",
            ["STICK_DEADZONE_INNER"] = "Stick inner dead zone",
            ["STICK_DEADZONE_OUTER"] = "Stick outer dead zone",
            ["LEFT_STICK_MODE"] = "Left stick mode",
            ["RIGHT_STICK_MODE"] = "Right stick mode",
            ["MOTION_STICK_MODE"] = "Motion stick mode",
            ["TOUCH_STICK_MODE"] = "Touch stick mode",
            ["FLICK_TIME"] = "Flick time",
            ["SCROLL_SENS"] = "Scroll wheel degrees per pulse",
            ["MOUSE_RING_RADIUS"] = "Mouse ring and area radius",
            ["ZL_MODE"] = "Left trigger mode",
            ["ZR_MODE"] = "Right trigger mode",
            ["GYRO_ON"] = "Gyro on button",
            ["GYRO_OFF"] = "Gyro off button",
            ["GYRO_SPACE"] = "Gyro space",
        };

        private static readonly List<JsmModeShiftSetting> all = Build();

        public static IReadOnlyList<JsmModeShiftSetting> All => all;

        public static JsmModeShiftSetting Find(string command) => command == null ? null : all.FirstOrDefault(setting => setting.Command == command);

        public static bool IsSupported(string command) => Find(command) != null;

        private static List<JsmModeShiftSetting> Build()
        {
            List<JsmModeShiftSetting> list = new List<JsmModeShiftSetting>();
            foreach (JsmCommand command in JsmCommandTable.Default.All.OrderBy(item => item.Info.Category).ThenBy(item => item.Info.Name, StringComparer.Ordinal))
            {
                JsmCommandInfo info = command.Info;
                if (info.Kind != JsmCommandKind.Setting || !info.Chordable || info.IsLegacy || info.Support != JsmSupport.Implemented) continue;
                if (Excluded.Contains(info.Name) || !Categories.Contains(info.Category)) continue;

                JsmModeShiftKind kind;
                IReadOnlyList<string> choices = null;
                switch (info.ValueKind)
                {
                    case JsmValueKind.Float: kind = JsmModeShiftKind.Number; break;
                    case JsmValueKind.FloatXY: kind = JsmModeShiftKind.NumberPair; break;
                    case JsmValueKind.AxisSignPair: kind = JsmModeShiftKind.AxisPair; break;
                    case JsmValueKind.Switch: kind = JsmModeShiftKind.Choice; choices = new[] { "ON", "OFF" }; break;
                    case JsmValueKind.Enum:
                    case JsmValueKind.TriggerMode:
                    case JsmValueKind.FlickSnap:
                        choices = ChoicesOf(info);
                        kind = choices.Count > 0 ? JsmModeShiftKind.Choice : JsmModeShiftKind.Text;
                        break;
                    default: kind = JsmModeShiftKind.Text; break;
                }

                double step = 1;
                double.TryParse(info.DefaultText.Split(' ')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double sample);
                if (kind == JsmModeShiftKind.Number || kind == JsmModeShiftKind.NumberPair) step = Math.Abs(sample) >= 10 ? 1 : Math.Abs(sample) >= 1 ? 0.1 : 0.01;
                string group = info.Category == "JSM-CC" ? "Gyro curves and JSM-CC" : info.Category;
                string title = Titles.TryGetValue(info.Name, out string friendly) ? friendly : Titled(info.Name);
                list.Add(new JsmModeShiftSetting(info.Name, title, group, info.Help, kind, choices, -100000, 100000, step, DefaultOf(info, choices)));
            }

            return list;
        }

        private static IReadOnlyList<string> ChoicesOf(JsmCommandInfo info)
        {
            if (info.EnumValues.Count > 0) return info.EnumValues.ToArray();
            JsmDeviceSetting device = JsmDeviceSettingsProjection.Find(info.Name);
            return device != null && device.Names.Count > 0 ? device.Names.Select(pair => pair.Text).ToArray() : (IReadOnlyList<string>)Array.Empty<string>();
        }

        private static string DefaultOf(JsmCommandInfo info, IReadOnlyList<string> choices)
        {
            // The default as written, or (a gyro button needs its backslash after NONE) the first thing the interpreter accepts.
            List<string> candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(info.DefaultText)) { candidates.Add(info.DefaultText); candidates.Add(info.DefaultText + "\\"); }
            int equals = info.Example.IndexOf('=');
            if (equals >= 0) candidates.Add(info.Example.Substring(equals + 1).Trim());
            if (choices != null && choices.Count > 0) candidates.Add(choices[0]);
            candidates.Add("0");
            return candidates.FirstOrDefault(candidate => ParseCore(info.Name, candidate) != null) ?? candidates[0];
        }

        private static string Titled(string command)
        {
            string lower = command.Replace('_', ' ').ToLowerInvariant();
            return char.ToUpperInvariant(lower[0]) + lower.Substring(1);
        }

        // The value a line gives, as the JoyShockMapper interpreter reads it ("500 400" for STICK_SENS): null for text it rejects.
        public static JsmValue Parse(string command, string text) => IsSupported(command) ? ParseCore(command, text) : null;

        private static JsmValue ParseCore(string command, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            try
            {
                JsmInterpretResult result = JsmInterpreter.Run(JsmDocument.Parse(command + " = " + text, JsmCommandTable.Default));
                if (result.Diagnostics.Any(diagnostic => diagnostic.Severity == JsmSeverity.Error)) return null;
                return result.State.Settings.TryGetExplicit(JsmSettingKeys.KeysWrittenBy(command)[0], JsmButton.NONE, out JsmValue value) ? value : null;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException || exception is FormatException)
            {
                return null;
            }
        }

        public static string Format(double number) => number.ToString("0.####", CultureInfo.InvariantCulture);
    }
}

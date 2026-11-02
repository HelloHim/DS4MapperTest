using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // JoyShockMapper's virtual stick settings: VIRTUAL_STICK_CALIBRATION and, per output stick,
    // _UNDEADZONE_INNER, _UNDEADZONE_OUTER, _UNPOWER and _VIRTUAL_SCALE. They live in
    // ProfileSettings.OutputGamepadSettings.VirtualSticks (EmulatedControllerSettings.VirtualSticks) and shape
    // every output that uses JoyShockMapper's virtual stick: the LEFT_STICK and RIGHT_STICK stick modes and
    // GYRO_OUTPUT = LEFT_STICK or RIGHT_STICK (MapperUtil.JsmVirtualStickMixer). One projection per command;
    // each is a plain number, read Exact when the stored value is a JoyShockMapper (single precision) number.
    internal static class JsmVirtualStickProjection
    {
        internal const string Calibration = "VIRTUAL_STICK_CALIBRATION";

        private sealed class Setting
        {
            public string Command;
            public string Stick;   // "Left", "Right" or null for the calibration
            public string Key;     // the key in the stick's object, or "Calibration"
            public double Default;
        }

        private static readonly Setting[] settings = BuildSettings();

        internal static readonly string[] ImplementedCommands = settings.Select(setting => setting.Command).ToArray();

        private static Setting[] BuildSettings()
        {
            List<Setting> list = new List<Setting>
            {
                new Setting { Command = Calibration, Stick = null, Key = "Calibration", Default = JsmVirtualStickSettings.CalibrationDefault },
            };

            foreach (string stick in new[] { "Left", "Right" })
            {
                string prefix = stick.ToUpperInvariant() + "_STICK_";
                list.Add(new Setting { Command = prefix + "UNDEADZONE_INNER", Stick = stick, Key = "UndeadzoneInner", Default = JsmVirtualStickShaping.UndeadzoneInnerDefault });
                list.Add(new Setting { Command = prefix + "UNDEADZONE_OUTER", Stick = stick, Key = "UndeadzoneOuter", Default = JsmVirtualStickShaping.UndeadzoneOuterDefault });
                list.Add(new Setting { Command = prefix + "UNPOWER", Stick = stick, Key = "Unpower", Default = JsmVirtualStickShaping.UnpowerDefault });
                list.Add(new Setting { Command = prefix + "VIRTUAL_SCALE", Stick = stick, Key = "VirtualScale", Default = JsmVirtualStickShaping.VirtualScaleDefault });
            }

            return list.ToArray();
        }

        internal static IEnumerable<JsmProjectionEntry> Entries()
        {
            foreach (Setting item in settings)
            {
                Setting setting = item;
                yield return new JsmProjectionEntry(setting.Command, setting.Command,
                    "ProfileSettings.OutputGamepadSettings.VirtualSticks." + (setting.Stick == null ? setting.Key : setting.Stick + "." + setting.Key),
                    JsmProjectionSection.Sticks, new[] { new JsmEntryKey(setting.Command) },
                    (model, context) => JsmProjectionRead.From(Read(model, setting)),
                    model => Region(model, setting));
            }
        }

        public static void Merge(UniversalProfile model, JsmScriptState state, JsmMergeReport report)
        {
            foreach (Setting setting in settings)
            {
                if (state.Settings.TryGetExplicit(setting.Command, JsmButton.NONE, out JsmValue value) && value != null)
                {
                    double number = JsmNumber.ToModelValue(value.X);
                    if (Write(model, setting, number))
                    {
                        report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, setting.Command, null,
                            "now " + JsmFormat.Number(number), 0, LineOf(state, setting.Command)));
                    }

                    continue;
                }

                // No line: an exact value goes back to JoyShockMapper's default (JSM_PLAN.md 8.6(c)).
                if (Read(model, setting).Kind == JsmReadKind.Exact && Write(model, setting, setting.Default))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Reset, setting.Command, null,
                        "its line is gone: back to JoyShockMapper's default (" + setting.Command + " = " + JsmFormat.Number(setting.Default) + ")"));
                }
            }
        }

        private static JsmSettingRead Read(UniversalProfile model, Setting setting)
        {
            JToken token = Container(model?.ProfileSettings, setting, create: false)?[setting.Key];
            if (token == null || token.Type == JTokenType.Null) return JsmSettingRead.Default;
            if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float)
            {
                return JsmSettingRead.UiOnly(setting.Command + " is stored in a form the text cannot describe", false);
            }

            double number = token.Value<double>();
            if (number == setting.Default) return JsmSettingRead.Default;
            if (!double.IsFinite(number) || !JsmNumber.IsExactModelValue(number))
            {
                return JsmSettingRead.UiOnly(setting.Command + " " + number.ToString("R", CultureInfo.InvariantCulture) +
                    " is not a JoyShockMapper (single precision) number", true);
            }

            string text = JsmFormat.Number(number);
            return text == null
                ? JsmSettingRead.UiOnly(setting.Command + " cannot be written exactly", true)
                : JsmSettingRead.Exact(new JsmSettingLine(setting.Command, text));
        }

        private static JToken Region(UniversalProfile model, Setting setting)
        {
            JToken token = Container(model?.ProfileSettings, setting, create: false)?[setting.Key];
            return token == null || token.Type == JTokenType.Null ? new JValue(setting.Default) : token.DeepClone();
        }

        // Writes the value; a default value removes the key (the app does not save defaults). True when the
        // stored setting changed.
        private static bool Write(UniversalProfile model, Setting setting, double value)
        {
            if (model.ProfileSettings == null) model.ProfileSettings = new JObject();
            JObject container = Container(model.ProfileSettings, setting, create: value != setting.Default);
            if (container == null) return false;

            JToken current = container[setting.Key];
            double stored = current != null && (current.Type == JTokenType.Integer || current.Type == JTokenType.Float)
                ? current.Value<double>() : setting.Default;
            bool wellFormed = current == null || current.Type == JTokenType.Integer || current.Type == JTokenType.Float;
            if (wellFormed && stored == value && (value != setting.Default || current == null)) return false;

            if (value == setting.Default)
            {
                container.Remove(setting.Key);
                Prune(model.ProfileSettings, setting);
            }
            else
            {
                container[setting.Key] = value;
            }

            return true;
        }

        private static JObject Container(JObject profileSettings, Setting setting, bool create)
        {
            if (profileSettings == null) return null;
            JObject output = profileSettings["OutputGamepadSettings"] as JObject;
            if (output == null)
            {
                if (!create) return null;
                // The text reads a profile with no output settings as VIRTUAL_CONTROLLER = NONE (as the projection
                // of VIRTUAL_CONTROLLER does); say so, so that reading it back does not change.
                output = new JObject { ["Enabled"] = false };
                profileSettings["OutputGamepadSettings"] = output;
            }

            JObject sticks = output["VirtualSticks"] as JObject;
            if (sticks == null)
            {
                if (!create) return null;
                sticks = new JObject();
                output["VirtualSticks"] = sticks;
            }

            if (setting.Stick == null) return sticks;
            JObject stick = sticks[setting.Stick] as JObject;
            if (stick == null)
            {
                if (!create) return null;
                stick = new JObject();
                sticks[setting.Stick] = stick;
            }

            return stick;
        }

        // Empty objects left by a reset are removed, so a profile back at the defaults saves as it did before.
        private static void Prune(JObject profileSettings, Setting setting)
        {
            JObject output = profileSettings["OutputGamepadSettings"] as JObject;
            JObject sticks = output?["VirtualSticks"] as JObject;
            if (sticks == null) return;
            if (setting.Stick != null && sticks[setting.Stick] is JObject stick && !stick.HasValues) sticks.Remove(setting.Stick);
            if (!sticks.HasValues) output.Remove("VirtualSticks");
        }

        private static int LineOf(JsmScriptState state, string key)
        {
            return state.Origins.TryGetSetting(key, JsmButton.NONE, out JsmOrigin origin) ? origin.Line : 0;
        }
    }
}

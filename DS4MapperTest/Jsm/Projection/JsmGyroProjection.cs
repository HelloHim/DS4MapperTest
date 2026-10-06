using DS4MapperTest.GyroActions;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    internal static class JsmGyroProjection
    {
        // The one limit every gyro sensitivity value in the app shares.
        private const double AppSensitivityMaximum = 100.0;

        // The Implemented commands this projection applies (each Implemented command has one consumer).
        internal static readonly string[] ImplementedCommands =
        {
            "GYRO_SENS", "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD",
            "GYRO_SPACE", "GYRO_AXIS_X", "GYRO_AXIS_Y", "GYRO_ON", "GYRO_OFF", "NO_GYRO_BUTTON",
            "MOUSE_X_FROM_GYRO_AXIS", "MOUSE_Y_FROM_GYRO_AXIS",
        };

        private const string NoGyroButton = "NO_GYRO_BUTTON";

        // A JSM-CC value of GYRO_SPACE: the app expresses it as a horizontal YawPlusRoll source,
        // which needs ROLL_CONTRIBUTION (Step 14).
        private const string YawPlusRoll = "YAW_PLUS_ROLL";

        private static readonly string[] Keys =
        {
            "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD",
            "GYRO_SPACE", "MOUSE_X_FROM_GYRO_AXIS", "MOUSE_Y_FROM_GYRO_AXIS",
            "GYRO_AXIS_X", "GYRO_AXIS_Y", JsmSettingKeys.GyroButton,
        };

        public static void Merge(UniversalProfile model, JsmScriptState state, JsmMergeReport report,
            List<JsmDiagnostic> diagnostics)
        {
            bool hasNonDefault = HasNonDefaultGyroValue(state);
            Layer layer = Layer.Open(model, create: hasNonDefault);
            JObject action = layer == null ? null : layer.GyroAction();
            string mode = action == null ? null : Layer.ModeOf(action);

            if (mode != null && mode != "GyroMouseAction" && mode != "GyroNoAction")
            {
                // Every gyro line gets its own note, so none of them is silently left out.
                foreach (int line in GyroLines(state))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, "Gyroscope", UniversalInputId.Gyroscope.ToString(),
                        "Gyroscope holds a " + mode + "; gyro settings for other gyro action types arrive later", 14,
                        line));
                }

                return;
            }

            if (action == null && !hasNonDefault)
            {
                ReportNonMergingExplicitGyroValues(state, report, diagnostics);
                return;
            }

            if (action == null || mode == "GyroNoAction")
            {
                action = layer.ReplaceOrCreateGyroAction(CreateBaselineGyroPayload());
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Created, "Gyroscope", UniversalInputId.Gyroscope.ToString(),
                    "a JSM-faithful GyroMouseAction", 0, FirstLine(state)));
            }

            JObject payload = Layer.Payload(action);
            JObject settings = Settings(payload);
            ApplySensitivity(state, settings, report, diagnostics);
            ApplySpaceAndAxes(state, settings, report);
            ApplyGyroButton(state, settings, report, diagnostics);
        }

        public static JObject CreateBaselineGyroPayload()
        {
            return new JObject
            {
                ["Id"] = 0,
                ["ActionMode"] = "GyroMouseAction",
                ["Settings"] = new JObject
                {
                    ["DeadZone"] = 0.0,
                    ["VerticalDeadZone"] = 0.0,
                    ["JitterCompensation"] = false,
                    ["SmoothingEnabled"] = false,
                    ["MinThreshold"] = 1.0,
                    ["GyroAngleSnapDegrees"] = 0.0,
                    ["GyroSmoothAngleSnap"] = false,
                    ["AccelCurve"] = "None",
                    ["Sensitivity"] = 0.0,
                    ["VerticalSensitivity"] = 0.0,
                    ["MinAccelXSens"] = 0.0,
                    ["MinAccelYSens"] = 0.0,
                    ["MaxAccelXSens"] = 0.0,
                    ["MaxAccelYSens"] = 0.0,
                    ["MinGyroThreshold"] = 0.0,
                    ["MaxGyroThreshold"] = 0.0,
                    ["MultiplierCompensation"] = false,
                    ["AccelerationMultiplier"] = 1.0,
                    ["VerticalAccelerationScaleMode"] = false,
                    ["Toggle"] = false,
                    ["InvertGyroEnabled"] = false,
                    ["TriggerButtons"] = "AlwaysOn",
                    ["TriggerActivates"] = true,
                    ["EvalCond"] = "Or",
                    ["GyroSpace"] = "LocalSpace",
                    ["HorizontalControl"] = "Yaw",
                    ["VerticalControl"] = "Pitch",
                    ["HorizontalInvert"] = false,
                    ["VerticalInvert"] = false,
                    ["GyroSpaceInvertX"] = false,
                    ["GyroSpaceInvertY"] = false,
                },
            };
        }

        private static void ApplySensitivity(JsmScriptState state, JObject settings, JsmMergeReport report,
            List<JsmDiagnostic> diagnostics)
        {
            JsmValue min = state.Settings.Get("MIN_GYRO_SENS");
            JsmValue max = state.Settings.Get("MAX_GYRO_SENS");
            JsmValue minThreshold = state.Settings.Get("MIN_GYRO_THRESHOLD");
            JsmValue maxThreshold = state.Settings.Get("MAX_GYRO_THRESHOLD");
            WarnClampedSensitivity(state, diagnostics);

            double minX = ClampSensitivity(min.X);
            double minY = ClampSensitivity(min.Y);
            double maxX = ClampSensitivity(max.X);
            double maxY = ClampSensitivity(max.Y);

            bool changed = false;
            changed |= Set(settings, "Sensitivity", maxX);
            changed |= Set(settings, "VerticalSensitivity", maxY);
            changed |= Set(settings, "MinAccelXSens", minX);
            changed |= Set(settings, "MinAccelYSens", minY);
            changed |= Set(settings, "MaxAccelXSens", maxX);
            changed |= Set(settings, "MaxAccelYSens", maxY);
            changed |= Set(settings, "MinGyroThreshold", minThreshold.X);
            changed |= Set(settings, "MaxGyroThreshold", maxThreshold.X);
            changed |= Set(settings, "VerticalAccelerationScaleMode", false);
            changed |= Set(settings, "AccelCurve", Same(minX, maxX) && Same(minY, maxY) &&
                Same(minThreshold.X, 0.0) && Same(maxThreshold.X, 0.0) ? "None" : "Linear");

            if (changed && HasAnyExplicit(state, "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD"))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "GYRO_SENS", UniversalInputId.Gyroscope.ToString(),
                    "updated sensitivity, acceleration range and thresholds", 0, FirstLine(state)));
            }
        }

        private static void WarnClampedSensitivity(JsmScriptState state, List<JsmDiagnostic> diagnostics)
        {
            HashSet<int> warnedLines = new HashSet<int>();
            WarnClampedSensitivity(state, diagnostics, warnedLines, "MIN_GYRO_SENS");
            WarnClampedSensitivity(state, diagnostics, warnedLines, "MAX_GYRO_SENS");
        }

        private static void WarnClampedSensitivity(JsmScriptState state, List<JsmDiagnostic> diagnostics,
            HashSet<int> warnedLines, string key)
        {
            if (!state.Settings.TryGetExplicit(key, JsmButton.NONE, out JsmValue value) ||
                (value.X <= AppSensitivityMaximum && value.Y <= AppSensitivityMaximum))
            {
                return;
            }

            int line = LineOf(state, key);
            if (!warnedLines.Add(line))
            {
                return;
            }

            diagnostics.Add(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.OutOfRange,
                SpanOf(state, key), "applied as " + MaximumText + ": this app's maximum is " + MaximumText)
                .WithLine(line));
        }

        private static string MaximumText => AppSensitivityMaximum.ToString(CultureInfo.InvariantCulture);

        private static double ClampSensitivity(double value)
        {
            return value > AppSensitivityMaximum ? AppSensitivityMaximum : value;
        }

        private static void ApplySpaceAndAxes(JsmScriptState state, JObject settings, JsmMergeReport report)
        {
            bool changed = false;
            changed |= ApplySpace(state, settings, report);
            changed |= ApplyAxisSource(state, settings, "MOUSE_X_FROM_GYRO_AXIS", "HorizontalControl");
            changed |= ApplyAxisSource(state, settings, "MOUSE_Y_FROM_GYRO_AXIS", "VerticalControl");
            changed |= Set(settings, "HorizontalInvert", AxisInverted(state.Settings.Get("GYRO_AXIS_X")));
            changed |= Set(settings, "VerticalInvert", AxisInverted(state.Settings.Get("GYRO_AXIS_Y")));
            changed |= Set(settings, "GyroSpaceInvertX", AxisInverted(state.Settings.Get("GYRO_AXIS_X")));
            changed |= Set(settings, "GyroSpaceInvertY", AxisInverted(state.Settings.Get("GYRO_AXIS_Y")));

            if (changed && HasAnyExplicit(state, "GYRO_SPACE", "MOUSE_X_FROM_GYRO_AXIS", "MOUSE_Y_FROM_GYRO_AXIS", "GYRO_AXIS_X", "GYRO_AXIS_Y"))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "Gyro axes", UniversalInputId.Gyroscope.ToString(),
                    "updated gyro space and axis mapping", 0, FirstLine(state)));
            }
        }

        private static bool ApplySpace(JsmScriptState state, JObject settings, JsmMergeReport report)
        {
            string name = state.Settings.Get("GYRO_SPACE")?.Name;
            if (name == YawPlusRoll)
            {
                // The model's gyro space is left as it is rather than read as LOCAL.
                ReportYawPlusRoll(state, report);
                return false;
            }

            return Set(settings, "GyroSpace", Space(name));
        }

        private static void ReportYawPlusRoll(JsmScriptState state, JsmMergeReport report)
        {
            if (state.Settings.TryGetExplicit("GYRO_SPACE", JsmButton.NONE, out JsmValue value) && value.Name == YawPlusRoll)
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, "GYRO_SPACE", UniversalInputId.Gyroscope.ToString(),
                    "YAW_PLUS_ROLL (JSM-CC) is a horizontal YawPlusRoll source in the app and needs ROLL_CONTRIBUTION", 14,
                    LineOf(state, "GYRO_SPACE")));
            }
        }

        // Model to text for MOUSE_X_FROM_GYRO_AXIS and MOUSE_Y_FROM_GYRO_AXIS (JSM_PLAN.md 2.12): exact for
        // the base GyroMouseAction in LocalSpace whose source is Yaw, Pitch, Roll or None. JSM's own default
        // (Y for the X axis, X for the Y axis) reads as Default.
        internal static JsmReadResult ReadAxisSource(UniversalProfile model, string key)
        {
            bool horizontal = key == "MOUSE_X_FROM_GYRO_AXIS";
            if (!horizontal && key != "MOUSE_Y_FROM_GYRO_AXIS")
            {
                throw new ArgumentException("not a gyro axis source command: " + key, nameof(key));
            }

            Layer layer = Layer.Open(model, create: false);
            JObject action = layer == null ? null : layer.GyroAction();
            string mode = action == null ? null : Layer.ModeOf(action);
            if (action == null || mode == "GyroNoAction")
            {
                return JsmReadResult.Default;
            }

            if (mode != "GyroMouseAction")
            {
                return JsmReadResult.UiOnly("Gyroscope holds a " + mode, true);
            }

            JObject settings = Layer.Payload(action)?["Settings"] as JObject ?? new JObject();
            string space = settings["GyroSpace"]?.ToString() ?? "LocalSpace";
            if (space != "LocalSpace")
            {
                return JsmReadResult.UiOnly("the axis source applies only in LocalSpace", false);
            }

            string source = settings[horizontal ? "HorizontalControl" : "VerticalControl"]?.ToString() ??
                (horizontal ? (settings["UseForXAxis"]?.ToString() == "Roll" ? "Roll" : "Yaw") : "Pitch");
            string name;
            switch (source)
            {
                case "Yaw": name = "Y"; break;
                case "Pitch": name = "X"; break;
                case "Roll": name = "Z"; break;
                case "None": name = "NONE"; break;
                default: return JsmReadResult.UiOnly(source + " has no JSM name", true);
            }

            if (name == (horizontal ? "Y" : "X"))
            {
                return JsmReadResult.Default;
            }

            return JsmReadResult.Exact(JsmValue.FromName(JsmValueKind.Enum, name, name));
        }

        private static bool ApplyAxisSource(JsmScriptState state, JObject settings, string key, string property)
        {
            return Set(settings, property, AxisSource(state.Settings.Get(key)?.Name));
        }

        private static void ApplyGyroButton(JsmScriptState state, JObject settings, JsmMergeReport report,
            List<JsmDiagnostic> diagnostics)
        {
            JsmValue value = state.Settings.Get(JsmSettingKeys.GyroButton);
            if (value == null || value.GyroButton == null)
            {
                return;
            }

            if (value.GyroButton.Kind == JsmGyroButtonKind.LeftStick ||
                value.GyroButton.Kind == JsmGyroButtonKind.RightStick)
            {
                if (state.Settings.TryGetExplicit(JsmSettingKeys.GyroButton, JsmButton.NONE, out _))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, value.Name, UniversalInputId.Gyroscope.ToString(),
                        "LEFT_STICK and RIGHT_STICK gyro gates need a new model field", 14, LineOf(state, JsmSettingKeys.GyroButton)));
                }

                return;
            }

            string buttonName = value.GyroButton.Button;
            if (buttonName == "NONE")
            {
                // No gyro button means the gyro is always on, as in JSM. An empty trigger list
                // would never be active, so the app's own "always on" is written instead.
                bool changedNone = Set(settings, "TriggerButtons", OutputJoypadActionCodeHelper.ALWAYS_ON_TEXT) |
                    Set(settings, "TriggerActivates", true) |
                    Set(settings, "EvalCond", "Or");
                // "GYRO_ON = NONE\" leaves an explicit value; the NO_GYRO_BUTTON macro only its line.
                int noneLine = state.Settings.TryGetExplicit(JsmSettingKeys.GyroButton, JsmButton.NONE, out _)
                    ? LineOf(state, JsmSettingKeys.GyroButton)
                    : NoGyroButtonLine(state);
                if (changedNone && noneLine > 0)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "NO_GYRO_BUTTON", UniversalInputId.Gyroscope.ToString(),
                        "removed gyro trigger button", 0, noneLine));
                }

                return;
            }

            if (!JsmButtons.TryParse(buttonName, out JsmButton button) ||
                !JsmButtonMap.TryGet(button, out JsmButtonTarget target) ||
                target.ActivationCode == null)
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, value.Name ?? "GYRO_ON", UniversalInputId.Gyroscope.ToString(),
                    buttonName + " is not a gyro activation candidate", 0, LineOf(state, JsmSettingKeys.GyroButton)));
                diagnostics.Add(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.NotAGyroTrigger,
                    SpanOf(state, JsmSettingKeys.GyroButton), buttonName + " cannot be used as a gyro trigger in the app.")
                    .WithLine(LineOf(state, JsmSettingKeys.GyroButton)));
                return;
            }

            bool changed = Set(settings, "TriggerButtons", OutputJoypadActionCodeHelper.Convert(target.ActivationCode.Value)) |
                Set(settings, "TriggerActivates", value.Name != "GYRO_OFF") |
                Set(settings, "EvalCond", "Or");
            if (changed && state.Settings.TryGetExplicit(JsmSettingKeys.GyroButton, JsmButton.NONE, out _))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, value.Name ?? "GYRO_ON", UniversalInputId.Gyroscope.ToString(),
                    buttonName, 0, LineOf(state, JsmSettingKeys.GyroButton)));
            }
        }

        // The lines of every base gyro value the script wrote, and of NO_GYRO_BUTTON, in order.
        private static IEnumerable<int> GyroLines(JsmScriptState state)
        {
            List<int> lines = Keys.Where(key => state.Settings.TryGetExplicit(key, JsmButton.NONE, out _))
                .Select(key => LineOf(state, key)).ToList();
            lines.Add(NoGyroButtonLine(state));
            return lines.Where(line => line > 0).Distinct().OrderBy(line => line);
        }

        private static int NoGyroButtonLine(JsmScriptState state)
        {
            return state.Origins.TryGetMacro(NoGyroButton, out JsmOrigin origin) ? origin.Line : 0;
        }

        private static bool HasNonDefaultGyroValue(JsmScriptState state)
        {
            foreach (string key in Keys)
            {
                if (!state.Settings.TryGetExplicit(key, JsmButton.NONE, out JsmValue value))
                {
                    continue;
                }

                if (key == JsmSettingKeys.GyroButton)
                {
                    return IsMergeableNonDefaultGyroButton(value);
                }

                if (key == "GYRO_SPACE" && value.Name == YawPlusRoll)
                {
                    continue;
                }

                JsmValue def = state.Defaults.TryGet(key, out JsmValue defaultValue) ? defaultValue : null;
                if (!value.SameAs(def))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsMergeableNonDefaultGyroButton(JsmValue value)
        {
            if (value?.GyroButton == null || value.GyroButton.Button == "NONE")
            {
                return false;
            }

            if (value.GyroButton.Kind == JsmGyroButtonKind.LeftStick ||
                value.GyroButton.Kind == JsmGyroButtonKind.RightStick)
            {
                return false;
            }

            return JsmButtons.TryParse(value.GyroButton.Button, out JsmButton button) &&
                JsmButtonMap.TryGet(button, out JsmButtonTarget target) &&
                target.ActivationCode != null;
        }

        private static void ReportNonMergingExplicitGyroValues(JsmScriptState state, JsmMergeReport report,
            List<JsmDiagnostic> diagnostics)
        {
            ReportYawPlusRoll(state, report);
            ReportExplicitInvalidGyroButton(state, report, diagnostics);
            ReportNoGyroButtonWithoutAction(state, report);
        }

        // Without a gyro action there is no trigger to remove, which is what JSM's NO_GYRO_BUTTON
        // leaves too; the line still gets a note so it is never silently skipped.
        private static void ReportNoGyroButtonWithoutAction(JsmScriptState state, JsmMergeReport report)
        {
            int line = NoGyroButtonLine(state);
            if (line > 0 && !state.Settings.TryGetExplicit(JsmSettingKeys.GyroButton, JsmButton.NONE, out _))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Note, NoGyroButton, UniversalInputId.Gyroscope.ToString(),
                    "no gyro action to change; NO_GYRO_BUTTON never creates one", 0, line));
            }
        }

        private static void ReportExplicitInvalidGyroButton(JsmScriptState state, JsmMergeReport report,
            List<JsmDiagnostic> diagnostics)
        {
            if (!state.Settings.TryGetExplicit(JsmSettingKeys.GyroButton, JsmButton.NONE, out JsmValue value) ||
                value.GyroButton == null || value.GyroButton.Button == "NONE")
            {
                return;
            }

            if (value.GyroButton.Kind == JsmGyroButtonKind.LeftStick ||
                value.GyroButton.Kind == JsmGyroButtonKind.RightStick)
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, value.Name, UniversalInputId.Gyroscope.ToString(),
                    "LEFT_STICK and RIGHT_STICK gyro gates need a new model field", 14, LineOf(state, JsmSettingKeys.GyroButton)));
                return;
            }

            string buttonName = value.GyroButton.Button;
            if (!JsmButtons.TryParse(buttonName, out JsmButton button) ||
                !JsmButtonMap.TryGet(button, out JsmButtonTarget target) ||
                target.ActivationCode == null)
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, value.Name ?? "GYRO_ON", UniversalInputId.Gyroscope.ToString(),
                    buttonName + " is not a gyro activation candidate", 0, LineOf(state, JsmSettingKeys.GyroButton)));
                diagnostics.Add(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.NotAGyroTrigger,
                    SpanOf(state, JsmSettingKeys.GyroButton), buttonName + " cannot be used as a gyro trigger in the app.")
                    .WithLine(LineOf(state, JsmSettingKeys.GyroButton)));
            }
        }

        private static bool HasAnyExplicit(JsmScriptState state, params string[] keys)
        {
            return keys.Any(key => state.Settings.TryGetExplicit(key, JsmButton.NONE, out _));
        }

        private static JObject Settings(JObject payload)
        {
            JObject settings = payload["Settings"] as JObject;
            if (settings == null)
            {
                settings = new JObject();
                payload["Settings"] = settings;
            }

            return settings;
        }

        private static bool Set(JObject obj, string key, JToken value)
        {
            if (JToken.DeepEquals(obj[key], value))
            {
                return false;
            }

            obj[key] = value;
            return true;
        }

        // The parser only accepts the command's enum values, so any other name is a bug and never
        // falls back to a default.
        private static string Space(string name)
        {
            switch (name)
            {
                case "LOCAL": return "LocalSpace";
                case "PLAYER_TURN": return "PlayerTurn";
                case "PLAYER_LEAN": return "PlayerLean";
                case "WORLD_TURN": return "WorldTurn";
                case "WORLD_LEAN": return "WorldLean";
                default: throw new InvalidOperationException("GYRO_SPACE value the parser should have rejected: " + name);
            }
        }

        private static string AxisSource(string name)
        {
            switch (name)
            {
                case "X": return "Pitch";
                case "Y": return "Yaw";
                case "Z": return "Roll";
                case "NONE": return "None";
                default: throw new InvalidOperationException("gyro axis the parser should have rejected: " + name);
            }
        }

        private static bool AxisInverted(JsmValue value)
        {
            return value != null && (value.Name == "INVERTED" || value.Name == "-1" || value.Axis.First < 0);
        }

        private static bool Same(double left, double right)
        {
            return Math.Abs(left - right) <= 1e-9;
        }

        private static int FirstLine(JsmScriptState state)
        {
            foreach (string key in Keys)
            {
                int line = LineOf(state, key);
                if (line > 0) return line;
            }

            return 0;
        }

        private static int LineOf(JsmScriptState state, string key)
        {
            return state.Origins.TryGetSetting(key, JsmButton.NONE, out JsmOrigin origin) ? origin.Line : 0;
        }

        private static JsmSpan SpanOf(JsmScriptState state, string key)
        {
            return state.Origins.TryGetSetting(key, JsmButton.NONE, out JsmOrigin origin) ? origin.Span : default(JsmSpan);
        }

        private sealed class Layer
        {
            private const int BaseSet = 0;
            private const int BaseLayer = 0;

            private readonly UniversalProfile model;
            private readonly UniversalProfileActionLayer layer;

            private Layer(UniversalProfile model, UniversalProfileActionLayer layer)
            {
                this.model = model;
                this.layer = layer;
            }

            public static Layer Open(UniversalProfile model, bool create)
            {
                UniversalProfileActionSet set = model.ActionSets.FirstOrDefault(item => item.Index == BaseSet);
                if (set == null)
                {
                    if (!create) return null;
                    set = new UniversalProfileActionSet { Index = BaseSet, Name = "Set 1" };
                    model.ActionSets.Insert(0, set);
                }

                UniversalProfileActionLayer layer = set.Layers.FirstOrDefault(item => item.Index == BaseLayer);
                if (layer == null)
                {
                    if (!create) return null;
                    layer = new UniversalProfileActionLayer { Index = BaseLayer, Name = "Default" };
                    set.Layers.Insert(0, layer);
                }

                return new Layer(model, layer);
            }

            public JObject GyroAction()
            {
                UniversalProfileBinding binding = GyroBinding();
                return binding == null ? null : layer.Actions.FirstOrDefault(action => ActionId(action) == binding.Action);
            }

            public JObject ReplaceOrCreateGyroAction(JObject payload)
            {
                UniversalProfileBinding binding = GyroBinding();
                JObject action = binding == null ? null : layer.Actions.FirstOrDefault(item => ActionId(item) == binding.Action);
                if (action == null)
                {
                    int id = NewId();
                    payload["Id"] = id;
                    action = new JObject
                    {
                        ["id"] = id,
                        ["type"] = "GyroMouseAction",
                        ["payload"] = payload,
                    };
                    layer.Actions.Add(action);
                    Bind(id);
                    return action;
                }

                payload["Id"] = ActionId(action);
                action["type"] = "GyroMouseAction";
                action["payload"] = payload;
                return action;
            }

            private UniversalProfileBinding GyroBinding()
            {
                return model.Bindings.FirstOrDefault(binding => binding.ActionSet == BaseSet &&
                    binding.ActionLayer == BaseLayer && binding.Input == UniversalInputId.Gyroscope);
            }

            private void Bind(int id)
            {
                UniversalProfileBinding binding = GyroBinding();
                if (binding == null)
                {
                    model.Bindings.Add(new UniversalProfileBinding
                    {
                        ActionSet = BaseSet,
                        ActionLayer = BaseLayer,
                        Input = UniversalInputId.Gyroscope,
                        ValueKind = UniversalInputCatalog.GetMetadata(UniversalInputId.Gyroscope).ValueKind,
                        Action = id,
                        LegacyInput = "Gyroscope",
                    });
                }
                else
                {
                    binding.Action = id;
                }
            }

            private int NewId()
            {
                return layer.Actions.Count == 0 ? 0 : layer.Actions.Max(ActionId) + 1;
            }

            public static int ActionId(JObject action)
            {
                return (action["id"] ?? action["Id"])?.Value<int?>() ?? -1;
            }

            public static JObject Payload(JObject action)
            {
                return action["payload"] as JObject;
            }

            public static string ModeOf(JObject action)
            {
                return Payload(action)?["ActionMode"]?.ToString() ?? action["type"]?.ToString() ?? string.Empty;
            }
        }
    }
}

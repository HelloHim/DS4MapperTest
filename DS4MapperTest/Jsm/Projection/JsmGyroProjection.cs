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
    // The gyro modeshifts ("ZLF,GYRO_SENS = ...") are in JsmGyroModeshifts.cs.
    internal static partial class JsmGyroProjection
    {
        // The one limit every gyro sensitivity value in the app shares.
        private const double AppSensitivityMaximum = 100.0;

        // The Implemented commands this projection applies (each Implemented command has one consumer).
        internal static readonly string[] ImplementedCommands =
        {
            "GYRO_SENS", "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD",
            "GYRO_SPACE", "GYRO_AXIS_X", "GYRO_AXIS_Y", "GYRO_ON", "GYRO_OFF", "NO_GYRO_BUTTON",
            "MOUSE_X_FROM_GYRO_AXIS", "MOUSE_Y_FROM_GYRO_AXIS", "GYRO_OUTPUT",
            "GYRO_SMOOTH_TIME", "GYRO_SMOOTH_THRESHOLD", "GYRO_CUTOFF_SPEED", "GYRO_CUTOFF_RECOVERY",
            "ACCEL_CURVE", "ACCEL_NATURAL_VHALF", "ACCEL_POWER_VREF", "ACCEL_POWER_EXPONENT", "ACCEL_SIGMOID_MID",
            "ACCEL_SIGMOID_WIDTH", "ACCEL_JUMP_TAU", "ONE_EURO_FILTER", "ONE_EURO_MIN_CUTOFF", "ONE_EURO_SPEED_COEFF",
            "GYRO_ANGLE_SNAP", "GYRO_ANGLE_SNAP_EASE", "ROLL_CONTRIBUTION", "GYRO_SMOOTHING_DECAY",
            "DECEL_BRAKE_STRENGTH", "DECEL_BRAKE_THRESHOLD",
            "TRACKBALL_DECAY",
        };

        private const string NoGyroButton = "NO_GYRO_BUTTON";

        // A JSM-CC value of GYRO_SPACE: the app expresses it as a horizontal YawPlusRoll source (the whole yaw and
        // ROLL_CONTRIBUTION percent of the roll) with the vertical axis on pitch.
        private const string YawPlusRoll = "YAW_PLUS_ROLL";

        private static readonly string[] Keys =
        {
            "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD",
            "GYRO_SPACE", "MOUSE_X_FROM_GYRO_AXIS", "MOUSE_Y_FROM_GYRO_AXIS",
            "GYRO_AXIS_X", "GYRO_AXIS_Y", JsmSettingKeys.GyroButton, "GYRO_OUTPUT",
            "GYRO_SMOOTH_TIME", "GYRO_SMOOTH_THRESHOLD", "GYRO_CUTOFF_SPEED", "GYRO_CUTOFF_RECOVERY",
            "ACCEL_CURVE", "ACCEL_NATURAL_VHALF", "ACCEL_POWER_VREF", "ACCEL_POWER_EXPONENT", "ACCEL_SIGMOID_MID",
            "ACCEL_SIGMOID_WIDTH", "ACCEL_JUMP_TAU", "ONE_EURO_MIN_CUTOFF", "ONE_EURO_SPEED_COEFF",
            "GYRO_ANGLE_SNAP", "GYRO_ANGLE_SNAP_EASE", "ROLL_CONTRIBUTION", "GYRO_SMOOTHING_DECAY",
            "DECEL_BRAKE_STRENGTH", "DECEL_BRAKE_THRESHOLD",
            "TRACKBALL_DECAY",
        };

        // ONE_EURO_FILTER is a macro, so it is not one of the keys above.
        private const string OneEuroMacro = "ONE_EURO_FILTER";

        public static void Merge(UniversalProfile model, JsmScriptState state, JsmMergeReport report,
            List<JsmDiagnostic> diagnostics)
        {
            bool hasNonDefault = HasNonDefaultGyroValue(state);
            Layer layer = Layer.Open(model, create: hasNonDefault);
            JObject action = layer == null ? null : layer.GyroAction();
            string mode = action == null ? null : Layer.ModeOf(action);

            bool replacesPassthru = false;
            if (mode == PassthruType)
            {
                // The app's motion passthrough is JoyShockMapper's GYRO_OUTPUT = PS_MOTION (ReadPassthru). Text that
                // says PS_MOTION and nothing else about the gyro leaves it alone; text that says another output (or,
                // when it read as PS_MOTION, no longer says one) or other gyro settings needs the gyro mouse, which
                // replaces it, PS_MOTION being the gyro mouse's PsMotion output.
                JsmSettingRead passthru = ReadPassthru(Layer.Payload(action), model.ProfileSettings)
                    .Single(read => read.Group == OutputGroup).Read;
                bool hasOutputLine = HasLine(state, OutputGroup);
                string textOutput = state.Settings.Get("GYRO_OUTPUT")?.Name ?? "MOUSE";
                bool otherSettings = HasNonDefaultGyroValue(state, except: "GYRO_OUTPUT");
                if (!otherSettings && (textOutput == "PS_MOTION" || (!hasOutputLine && passthru.Kind != JsmReadKind.Exact)))
                {
                    if (passthru.Kind != JsmReadKind.Exact && hasOutputLine)
                    {
                        report.Add(new JsmMergeEntry(JsmMergeEntryKind.KeptUiOnly, "GYRO_OUTPUT", UniversalInputId.Gyroscope.ToString(),
                            "the motion passthrough is kept as it is set up in the app: " + passthru.Reason, 0, LineOf(state, "GYRO_OUTPUT")));
                    }

                    return;
                }

                if (passthru.Kind != JsmReadKind.Exact)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.ReplacedUiOnly, "Gyroscope", UniversalInputId.Gyroscope.ToString(),
                        "The gyroscope is a motion passthrough with settings JoyShockMapper cannot describe (its gyro buttons). " +
                        "Changing it to JoyShockMapper's gyro (GYRO_OUTPUT = " + textOutput + ") replaces those settings.", 0, LineOf(state, "GYRO_OUTPUT")));
                }

                replacesPassthru = true;
            }

            if (mode == JoystickType && HasNonDefaultGyroValue(state))
            {
                // The app's gyro Joystick cannot hold JoyShockMapper's gyro settings (JoystickReason): text that states
                // them replaces it with JoyShockMapper's gyro, after asking (it holds settings the text cannot describe).
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.ReplacedUiOnly, "Gyroscope", UniversalInputId.Gyroscope.ToString(),
                    "The gyroscope is the app's gyro Joystick, with settings JoyShockMapper cannot describe (" + JoystickReason(Layer.Payload(action)) +
                    "). Using the text's gyro settings replaces it with JoyShockMapper's gyro" +
                    (HasLine(state, OutputGroup) ? " (GYRO_OUTPUT = " + (state.Settings.Get("GYRO_OUTPUT")?.Name ?? "MOUSE") + ")" : "") + ".", 0, FirstLine(state)));
                replacesPassthru = true;
            }

            if (mode != null && mode != "GyroMouseAction" && mode != "GyroNoAction" && !replacesPassthru)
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

            // An existing action is read before anything is written: a group that reads UiOnly and
            // has no line is left exactly as it is. A created action has
            // nothing of the user's, so every group is written.
            bool created = false;
            Dictionary<string, JsmSettingRead> before = null;
            if (action == null || mode == "GyroNoAction" || replacesPassthru)
            {
                action = layer.ReplaceOrCreateGyroAction(CreateBaselineGyroPayload());
                created = true;
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Created, "Gyroscope", UniversalInputId.Gyroscope.ToString(),
                    "a JSM-faithful GyroMouseAction", 0, FirstLine(state)));
                if (replacesPassthru && !HasLine(state, OutputGroup))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Reset, OutputGroup, UniversalInputId.Gyroscope.ToString(),
                        "its line is gone: back to JoyShockMapper's default (GYRO_OUTPUT = MOUSE); the motion passthrough is replaced by the gyro mouse"));
                }
            }
            else
            {
                before = ReadGroups(Layer.Payload(action), model.ProfileSettings);
            }

            bool Writes(string group) => created || HasLine(state, group) || before[group].Kind != JsmReadKind.UiOnly;

            JObject payload = Layer.Payload(action);
            WarnClampedSensitivity(state, diagnostics);
            if (!Groups.Any(Writes))
            {
                return;
            }

            // A group of an existing action that read Exact and has no line went back to JSM's default
            // because its line is gone: reported as a Reset. A group that read
            // Default is written too, but that only fills in keys with the values the loader already
            // uses (equivalent), so it is not a reset.
            void ResetIfLineGone(string group, bool changed)
            {
                if (changed && !created && before[group].Kind == JsmReadKind.Exact && !HasLine(state, group))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Reset, group, UniversalInputId.Gyroscope.ToString(),
                        "its line is gone: back to JoyShockMapper's default (" + DefaultText(state, group) + ")"));
                }
            }

            JObject settings = Settings(payload);
            if (Writes(SensitivityGroup))
            {
                ResetIfLineGone(SensitivityGroup, ApplySensitivity(state, settings, report, created));
            }

            ApplySpaceAndAxes(state, settings, report, Writes, ResetIfLineGone);
            ResetIfLineGone(ButtonGroup, ApplyGyroButton(state, settings, report, diagnostics, Writes(ButtonGroup)));
            if (Writes(OutputGroup))
            {
                string output = state.Settings.Get("GYRO_OUTPUT")?.Name ?? "MOUSE";
                bool outputChanged = WriteOutput(settings, output);
                ResetIfLineGone(OutputGroup, outputChanged);
                if (outputChanged && HasLine(state, OutputGroup))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "GYRO_OUTPUT", UniversalInputId.Gyroscope.ToString(),
                        "the gyro now drives " + (output == "LEFT_STICK" ? "the virtual left stick" : output == "RIGHT_STICK" ? "the virtual right stick"
                            : output == "PS_MOTION" ? "the virtual controller's motion sensors (passthrough)" : "the mouse"), 0, LineOf(state, "GYRO_OUTPUT")));
                }
            }

            if (Writes(SmoothGroup))
            {
                ResetIfLineGone(SmoothGroup, ApplyFilter(state, settings, report, SmoothGroup, "updated gyro smoothing"));
            }

            if (Writes(CutoffGroup))
            {
                ResetIfLineGone(CutoffGroup, ApplyFilter(state, settings, report, CutoffGroup, "updated gyro cutoff"));
            }

            if (Writes(DecayGroup))
            {
                ResetIfLineGone(DecayGroup, ApplySwitch(state, settings, report, "GYRO_SMOOTHING_DECAY", "GyroSmoothingDecay", "speed dependent gyro smoothing"));
            }

            if (Writes(EuroGroup))
            {
                ResetIfLineGone(EuroGroup, ApplyOneEuroMacro(state, settings, report));
            }

            if (Writes(EuroValuesGroup))
            {
                ResetIfLineGone(EuroValuesGroup, ApplyFilter(state, settings, report, EuroValuesGroup, "updated the gyro One Euro filter"));
            }

            if (Writes(SnapGroup))
            {
                ResetIfLineGone(SnapGroup, ApplySnap(state, settings, report));
            }

            if (Writes(BrakeGroup))
            {
                ResetIfLineGone(BrakeGroup, ApplyFilter(state, settings, report, BrakeGroup, "updated the gyro deceleration brake"));
            }

            if (Writes(TrackballGroup))
            {
                ResetIfLineGone(TrackballGroup, ApplyTrackball(state, settings, report));
            }
        }

        private static string DefaultText(JsmScriptState state, string group)
        {
            if (group == SensitivityGroup) return "GYRO_SENS = 0";
            if (group == ButtonGroup) return "no gyro button, always on";
            if (group == EuroGroup) return "the One Euro filter off";
            string key = groupKeys[group][0];
            return key + " = " + (state.Defaults.TryGet(key, out JsmValue value) ? value.Format() : "default");
        }

        // ---- the projections ----------------------------------------------------------------------

        // The gyro projections, in the order the generator writes them. Each
        // is merged, read and reported on its own: the sensitivity group owns GYRO_SENS, MIN/MAX_GYRO_SENS
        // and both thresholds; GYRO_ON owns GYRO_ON, GYRO_OFF and NO_GYRO_BUTTON.
        internal const string SensitivityGroup = "GYRO_SENS";
        internal const string SpaceGroup = "GYRO_SPACE";
        internal const string HorizontalSourceGroup = "MOUSE_X_FROM_GYRO_AXIS";
        internal const string VerticalSourceGroup = "MOUSE_Y_FROM_GYRO_AXIS";
        internal const string HorizontalAxisGroup = "GYRO_AXIS_X";
        internal const string VerticalAxisGroup = "GYRO_AXIS_Y";
        internal const string ButtonGroup = "GYRO_ON";

        // GYRO_SMOOTH_TIME with GYRO_SMOOTH_THRESHOLD, and GYRO_CUTOFF_SPEED with GYRO_CUTOFF_RECOVERY: the gyro mouse's
        // JoyShockMapper smoothing window and cutoff (GyroActions/JsmGyroFilter.cs).
        internal const string SmoothGroup = "GYRO_SMOOTH_THRESHOLD";
        internal const string CutoffGroup = "GYRO_CUTOFF_SPEED";

        // The JoyShockMapper custom curve gyro settings (GyroActions/JsmccGyro.cs): GYRO_SMOOTHING_DECAY; ONE_EURO_FILTER
        // (the macro) and its two numbers; GYRO_ANGLE_SNAP with its ease; DECEL_BRAKE_STRENGTH with its threshold. The
        // curve settings (ACCEL_*) are part of the sensitivity group, and ROLL_CONTRIBUTION of the space group.
        internal const string DecayGroup = "GYRO_SMOOTHING_DECAY";
        internal const string EuroGroup = "ONE_EURO_FILTER";

        // TRACKBALL_DECAY: how fast a held gyro trackball slows down (GYRO_TRACKBALL, GYRO_TRACK_X and GYRO_TRACK_Y buttons).
        internal const string TrackballGroup = "TRACKBALL_DECAY";
        internal const string EuroValuesGroup = "ONE_EURO_MIN_CUTOFF";
        internal const string SnapGroup = "GYRO_ANGLE_SNAP";
        internal const string BrakeGroup = "DECEL_BRAKE_STRENGTH";

        // GYRO_OUTPUT: the gyro mouse's OutputMode (MOUSE, LEFT_STICK, RIGHT_STICK, PS_MOTION). A GyroPassthruAction
        // with no gyro buttons also reads as PS_MOTION.
        internal const string OutputGroup = "GYRO_OUTPUT";
        internal const string PassthruType = "GyroPassthruAction";
        internal const string JoystickType = "GyroMouseJoystickAction";

        // Why the app's gyro Joystick is not JoyShockMapper's gyro to stick, with its own numbers. It turns each axis
        // into the stick on its own (a dead zone and a full output speed in degrees a second per axis, an anti dead
        // zone scaled by the angle, One Euro smoothing), where JoyShockMapper's processGyroStick (JoyShock.cpp
        // 1512-1599) scales the whole velocity by GYRO_SENS against VIRTUAL_STICK_CALIBRATION, saturates it as a circle
        // and sends nothing below 1 % of full speed; no setting of the Joystick gives the same stick on a diagonal.
        internal static string JoystickReason(JObject payload)
        {
            JObject settings = payload?["Settings"] as JObject ?? new JObject();
            TryNumber(settings, "DeadZone", 1.5, out double deadZone);
            TryNumber(settings, "MaxZone", 37.5, out double maxZone);
            TryNumber(settings, "AntiDeadZoneX", 0.45, out double antiX);
            TryBool(settings, "SmoothingEnabled", true, out bool smoothing);
            return "it shapes each axis on its own (dead zone " + deadZone.ToString("0.###", CultureInfo.InvariantCulture) +
                " deg/s, full output at " + maxZone.ToString("0.###", CultureInfo.InvariantCulture) + " deg/s, anti dead zone " +
                antiX.ToString("0.###", CultureInfo.InvariantCulture) + ", smoothing " + (smoothing ? "on" : "off") +
                "), and JoyShockMapper's gyro to stick is the gyro mouse with Gyro Output set to a virtual stick (GYRO_OUTPUT)";
        }

        internal static readonly string[] Groups =
        {
            SensitivityGroup, SpaceGroup, HorizontalSourceGroup, VerticalSourceGroup, HorizontalAxisGroup, VerticalAxisGroup, ButtonGroup, OutputGroup, SmoothGroup, CutoffGroup,
            DecayGroup, EuroGroup, EuroValuesGroup, SnapGroup, BrakeGroup, TrackballGroup,
        };

        // The script variables of each group.
        private static readonly Dictionary<string, string[]> groupKeys = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [SensitivityGroup] = new[]
            {
                "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD", "ACCEL_CURVE", "ACCEL_NATURAL_VHALF",
                "ACCEL_POWER_VREF", "ACCEL_POWER_EXPONENT", "ACCEL_SIGMOID_MID", "ACCEL_SIGMOID_WIDTH", "ACCEL_JUMP_TAU",
            },
            [SpaceGroup] = new[] { "GYRO_SPACE", "ROLL_CONTRIBUTION" },
            [HorizontalSourceGroup] = new[] { "MOUSE_X_FROM_GYRO_AXIS" },
            [VerticalSourceGroup] = new[] { "MOUSE_Y_FROM_GYRO_AXIS" },
            [HorizontalAxisGroup] = new[] { "GYRO_AXIS_X" },
            [VerticalAxisGroup] = new[] { "GYRO_AXIS_Y" },
            [ButtonGroup] = new[] { JsmSettingKeys.GyroButton },
            [OutputGroup] = new[] { "GYRO_OUTPUT" },
            [SmoothGroup] = new[] { "GYRO_SMOOTH_TIME", "GYRO_SMOOTH_THRESHOLD" },
            [CutoffGroup] = new[] { "GYRO_CUTOFF_SPEED", "GYRO_CUTOFF_RECOVERY" },
            [DecayGroup] = new[] { "GYRO_SMOOTHING_DECAY" },
            [EuroGroup] = new[] { OneEuroMacro },
            [EuroValuesGroup] = new[] { "ONE_EURO_MIN_CUTOFF", "ONE_EURO_SPEED_COEFF" },
            [SnapGroup] = new[] { "GYRO_ANGLE_SNAP", "GYRO_ANGLE_SNAP_EASE" },
            [BrakeGroup] = new[] { "DECEL_BRAKE_STRENGTH", "DECEL_BRAKE_THRESHOLD" },
            [TrackballGroup] = new[] { "TRACKBALL_DECAY" },
        };

        // The commands whose lines a group writes, in the order it writes them.
        internal static IReadOnlyList<string> GroupCommands(string group)
        {
            switch (group)
            {
                case SensitivityGroup: return new[] { "GYRO_SENS" }.Concat(groupKeys[SensitivityGroup]).ToArray();
                case ButtonGroup: return new[] { "GYRO_ON", "GYRO_OFF" };
                default: return groupKeys[group];
            }
        }

        // The GyroMouseAction settings keys each group writes. Everything else in the action is residue.
        internal static readonly IReadOnlyDictionary<string, string[]> OwnedKeys = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [SensitivityGroup] = new[]
            {
                "AccelCurve", "Sensitivity", "VerticalSensitivity", "MinAccelXSens", "MinAccelYSens", "MaxAccelXSens", "MaxAccelYSens",
                "MinGyroThreshold", "MaxGyroThreshold", "NaturalVHalf", "PowerVRef", "PowerExponent", "SigmoidMid", "SigmoidWidth", "JumpTau",
            },
            [SpaceGroup] = new[] { "GyroSpace", "HorizontalControl", "VerticalControl", "HorizontalYawContribution", "HorizontalRollContribution" },
            [HorizontalSourceGroup] = new[] { "HorizontalControl", "HorizontalInvert" },
            [VerticalSourceGroup] = new[] { "VerticalControl", "VerticalInvert" },
            [HorizontalAxisGroup] = new[] { "HorizontalControl", "HorizontalInvert", "GyroSpaceInvertX" },
            [VerticalAxisGroup] = new[] { "VerticalControl", "VerticalInvert", "GyroSpaceInvertY" },
            [ButtonGroup] = new[] { "TriggerButtons", "TriggerActivates", "EvalCond" },
            [OutputGroup] = new[] { "OutputMode" },
            [SmoothGroup] = new[] { "GyroSmoothTime", "GyroSmoothThreshold" },
            [CutoffGroup] = new[] { "GyroCutoffSpeed", "GyroCutoffRecovery" },
            [DecayGroup] = new[] { "GyroSmoothingDecay" },
            [EuroGroup] = new[] { "GyroOneEuro" },
            [EuroValuesGroup] = new[] { "GyroOneEuroMinCutoff", "GyroOneEuroSpeedCoeff" },
            [SnapGroup] = new[] { "GyroAngleSnapDegrees", "GyroSmoothAngleSnap" },
            [BrakeGroup] = new[] { "DecelBrakeStrength", "DecelBrakeThreshold" },
            [TrackballGroup] = new[] { "GyroTrackballDecay" },
        };

        private static bool HasLine(JsmScriptState state, string group)
        {
            return groupKeys[group].Any(key => state.Settings.TryGetExplicit(key, JsmButton.NONE, out _)) ||
                (group == ButtonGroup && NoGyroButtonLine(state) > 0) ||
                (group == EuroGroup && state.Origins.TryGetMacro(OneEuroMacro, out _));
        }

        // What the base layer's gyro action is, and how each projection reads it.
        internal sealed class GyroRead
        {
            // The action type bound to the gyroscope, or null when there is none (or a GyroNoAction).
            public string Mode { get; }

            // The action's Settings; null unless Mode is GyroMouseAction.
            public JObject Settings { get; }

            // Every group, in Groups order.
            public IReadOnlyList<(string Group, JsmSettingRead Read)> Reads { get; }

            public GyroRead(string mode, JObject settings, IReadOnlyList<(string, JsmSettingRead)> reads)
            {
                Mode = mode;
                Settings = settings;
                Reads = reads;
            }
        }

        // Model to text for every gyro projection. Exact means writing the lines
        // back changes nothing in the action: each read runs the merge's own write on a copy.
        internal static GyroRead Read(UniversalProfile model)
        {
            Layer layer = Layer.Open(model, create: false);
            JObject action = layer == null ? null : layer.GyroAction();
            string mode = action == null ? null : Layer.ModeOf(action);
            if (action == null || mode == "GyroNoAction")
            {
                return new GyroRead(null, null, Groups.Select(group => (group, JsmSettingRead.Default)).ToList());
            }

            if (mode == PassthruType)
            {
                return new GyroRead(mode, null, ReadPassthru(Layer.Payload(action), model.ProfileSettings));
            }

            if (mode != "GyroMouseAction")
            {
                JsmSettingRead other = JsmSettingRead.UiOnly(mode == JoystickType
                    ? "the gyroscope is the app's gyro Joystick: " + JoystickReason(Layer.Payload(action))
                    : "the gyroscope holds a " + mode, true);
                return new GyroRead(mode, null, Groups.Select(group => (group, other)).ToList());
            }

            Dictionary<string, JsmSettingRead> reads = ReadGroups(Layer.Payload(action), model.ProfileSettings);
            return new GyroRead(mode, Layer.Payload(action)?["Settings"] as JObject, Groups.Select(group => (group, reads[group])).ToList());
        }

        // The settings keys a group owns, as stored (null for a missing key), for the generator's self
        // check: a group whose part of the model changed is the one to blame.
        internal static JToken Region(UniversalProfile model, string group)
        {
            Layer layer = Layer.Open(model, create: false);
            JObject action = layer == null ? null : layer.GyroAction();
            if (action == null)
            {
                return JValue.CreateNull();
            }

            // Normalised as JsmModelEquivalence rule 8 does: a missing key is the value the loader uses
            // (the legacy axis keys included), so a merge that writes it out explicitly is no change.
            JObject settings = (Layer.Payload(action)?["Settings"] as JObject)?.DeepClone() as JObject;
            if (settings != null && Layer.ModeOf(action) == "GyroMouseAction")
            {
                NormaliseSettings(settings);
            }

            JObject region = new JObject { ["ActionMode"] = Layer.ModeOf(action) };
            foreach (string key in OwnedKeys[group])
            {
                region[key] = settings?[key]?.DeepClone() ?? JValue.CreateNull();
            }

            return region;
        }

        private static Dictionary<string, JsmSettingRead> ReadGroups(JObject payload, JObject profileSettings)
        {
            Dictionary<string, JsmSettingRead> reads = new Dictionary<string, JsmSettingRead>(StringComparer.Ordinal);
            if (!(payload?["Settings"] is JObject settings))
            {
                JsmSettingRead none = JsmSettingRead.UiOnly("the gyro action stores no settings", false);
                foreach (string group in Groups) reads[group] = none;
                return reads;
            }

            reads[SensitivityGroup] = Guarded(() => ReadSensitivity(settings));
            reads[SpaceGroup] = Guarded(() => ReadSpace(settings));
            reads[HorizontalSourceGroup] = Guarded(() => ReadAxisSource(settings, horizontal: true));
            reads[VerticalSourceGroup] = Guarded(() => ReadAxisSource(settings, horizontal: false));
            reads[HorizontalAxisGroup] = Guarded(() => ReadAxisInvert(settings, horizontal: true));
            reads[VerticalAxisGroup] = Guarded(() => ReadAxisInvert(settings, horizontal: false));
            reads[ButtonGroup] = Guarded(() => ReadGyroButton(settings));
            reads[OutputGroup] = Guarded(() => ReadOutput(settings, profileSettings));
            reads[SmoothGroup] = Guarded(() => ReadFilter(settings, SmoothGroup));
            reads[CutoffGroup] = Guarded(() => ReadFilter(settings, CutoffGroup));
            reads[DecayGroup] = Guarded(() => ReadSwitch(settings, "GYRO_SMOOTHING_DECAY", "GyroSmoothingDecay"));
            reads[EuroGroup] = Guarded(() => ReadOneEuroMacro(settings));
            reads[EuroValuesGroup] = Guarded(() => ReadFilter(settings, EuroValuesGroup));
            reads[SnapGroup] = Guarded(() => ReadSnap(settings));
            reads[BrakeGroup] = Guarded(() => ReadFilter(settings, BrakeGroup));
            reads[TrackballGroup] = Guarded(() => ReadTrackball(settings));
            return reads;
        }

        // ---- GYRO_SMOOTH_TIME, GYRO_SMOOTH_THRESHOLD, GYRO_CUTOFF_SPEED, GYRO_CUTOFF_RECOVERY -----------------

        // The smoothing group is the window time and the threshold; the cutoff group is the speed and the recovery.
        // Each pair is a number in the model, so a group is exact when both numbers are JoyShockMapper (single
        // precision) numbers inside what JoyShockMapper accepts.
        private static (string FirstText, string FirstKey, double FirstDefault, string SecondText, string SecondKey, double SecondDefault) FilterKeys(string group)
        {
            switch (group)
            {
                case SmoothGroup: return ("GYRO_SMOOTH_TIME", "GyroSmoothTime", DefaultSmoothTime, "GYRO_SMOOTH_THRESHOLD", "GyroSmoothThreshold", 0.0);
                case EuroValuesGroup: return ("ONE_EURO_MIN_CUTOFF", "GyroOneEuroMinCutoff", 6.0, "ONE_EURO_SPEED_COEFF", "GyroOneEuroSpeedCoeff", 0.3);
                case BrakeGroup: return ("DECEL_BRAKE_STRENGTH", "DecelBrakeStrength", 0.0, "DECEL_BRAKE_THRESHOLD", "DecelBrakeThreshold", 25.0);
                default: return ("GYRO_CUTOFF_SPEED", "GyroCutoffSpeed", 0.0, "GYRO_CUTOFF_RECOVERY", "GyroCutoffRecovery", 0.0);
            }
        }

        private static JsmSettingRead ReadFilter(JObject settings, string group)
        {
            var keys = FilterKeys(group);
            if (!TryNumber(settings, keys.FirstKey, keys.FirstDefault, out double first)) return Unreadable(keys.FirstKey);
            if (!TryNumber(settings, keys.SecondKey, keys.SecondDefault, out double second)) return Unreadable(keys.SecondKey);

            string why = ThresholdProblem(keys.FirstKey, first) ?? ThresholdProblem(keys.SecondKey, second);
            if (why == null && group == SmoothGroup && first < MinimumSmoothTime)
            {
                why = keys.FirstKey + " is below JoyShockMapper's minimum of " + MinimumSmoothTime.ToString(CultureInfo.InvariantCulture);
            }

            if (why == null && group == BrakeGroup && first > 1.0)
            {
                why = keys.FirstKey + " is above JSM-CC's maximum of 1";
            }

            if (why != null)
            {
                return JsmSettingRead.UiOnly(why, true);
            }

            List<JsmSettingLine> lines = new List<JsmSettingLine>();
            if (first != keys.FirstDefault) lines.Add(new JsmSettingLine(keys.FirstText, Sync.JsmFormat.Number(first)));
            if (second != keys.SecondDefault) lines.Add(new JsmSettingLine(keys.SecondText, Sync.JsmFormat.Number(second)));
            if (lines.Count == 0)
            {
                return JsmSettingRead.Default;
            }

            why = Trial(settings, copy => WriteFilter(copy, group, first, second));
            return why != null ? JsmSettingRead.UiOnly(why, true) : JsmSettingRead.Exact(lines);
        }

        // The smallest GYRO_SMOOTH_TIME JoyShockMapper keeps (its setting filter is fmaxf(0.0001, value)).
        private const double MinimumSmoothTime = 0.0001;

        // A value the model does not store is the app's own default, which is JoyShockMapper's, so the default is
        // never written out on its own.
        private static bool WriteFilter(JObject settings, string group, double first, double second)
        {
            var keys = FilterKeys(group);
            bool changed = SetOrKeepDefault(settings, keys.FirstKey, first, keys.FirstDefault);
            changed |= SetOrKeepDefault(settings, keys.SecondKey, second, keys.SecondDefault);
            return changed;
        }

        private static bool SetOrKeepDefault(JObject settings, string key, double value, double fallback)
        {
            if ((settings[key] == null || settings[key].Type == JTokenType.Null) && value == fallback)
            {
                return false;
            }

            return Set(settings, key, value);
        }

        private static bool ApplyFilter(JsmScriptState state, JObject settings, JsmMergeReport report, string group, string what)
        {
            var keys = FilterKeys(group);
            double first = JsmNumber.ToModelValue(state.Settings.Get(keys.FirstText).X);
            double second = JsmNumber.ToModelValue(state.Settings.Get(keys.SecondText).X);
            bool changed = WriteFilter(settings, group, first, second);
            if (changed && HasAnyExplicit(state, keys.FirstText, keys.SecondText))
            {
                string key = state.Settings.TryGetExplicit(keys.FirstText, JsmButton.NONE, out _) ? keys.FirstText : keys.SecondText;
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, key, UniversalInputId.Gyroscope.ToString(), what, 0, LineOf(state, key)));
            }

            return changed;
        }


        // ---- TRACKBALL_DECAY -------------------------------------------------------------------------------

        private const double DefaultTrackballDecay = 1.0;

        private static JsmSettingRead ReadTrackball(JObject settings)
        {
            if (!TryNumber(settings, "GyroTrackballDecay", DefaultTrackballDecay, out double decay)) return Unreadable("GyroTrackballDecay");
            string why = ThresholdProblem("GyroTrackballDecay", decay);
            if (why != null) return JsmSettingRead.UiOnly(why, true);
            if (decay == DefaultTrackballDecay) return JsmSettingRead.Default;

            JsmSettingLine line = new JsmSettingLine("TRACKBALL_DECAY", Sync.JsmFormat.Number(decay));
            why = Trial(settings, copy => SetOrKeepDefault(copy, "GyroTrackballDecay", decay, DefaultTrackballDecay));
            return why != null ? JsmSettingRead.UiOnly(why, true) : JsmSettingRead.Exact(line);
        }

        private static bool ApplyTrackball(JsmScriptState state, JObject settings, JsmMergeReport report)
        {
            double decay = JsmNumber.ToModelValue(state.Settings.Get("TRACKBALL_DECAY").X);
            bool changed = SetOrKeepDefault(settings, "GyroTrackballDecay", decay, DefaultTrackballDecay);
            if (changed && HasAnyExplicit(state, "TRACKBALL_DECAY"))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "TRACKBALL_DECAY", UniversalInputId.Gyroscope.ToString(),
                    "updated the gyro trackball decay", 0, LineOf(state, "TRACKBALL_DECAY")));
            }

            return changed;
        }

        // ---- GYRO_SMOOTHING_DECAY, ONE_EURO_FILTER, GYRO_ANGLE_SNAP --------------------------------

        private static JsmSettingRead ReadSwitch(JObject settings, string command, string key)
        {
            if (!TryBool(settings, key, false, out bool on)) return Unreadable(key);
            return on ? JsmSettingRead.Exact(new JsmSettingLine(command, "ON")) : JsmSettingRead.Default;
        }

        // The app does not save the default (off).
        private static bool SetBoolOrKeepDefault(JObject settings, string key, bool value)
        {
            if ((settings[key] == null || settings[key].Type == JTokenType.Null) && !value)
            {
                return false;
            }

            return Set(settings, key, value);
        }

        private static bool ApplySwitch(JsmScriptState state, JObject settings, JsmMergeReport report, string command, string key, string what)
        {
            bool on = state.Settings.Get(command)?.IsOn ?? false;
            bool changed = SetBoolOrKeepDefault(settings, key, on);
            if (changed && HasAnyExplicit(state, command))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, command, UniversalInputId.Gyroscope.ToString(),
                    what + (on ? " on" : " off"), 0, LineOf(state, command)));
            }

            return changed;
        }

        // ONE_EURO_FILTER is a macro: the gyro goes through the filter once a line has said so, until the lines go.
        private static JsmSettingRead ReadOneEuroMacro(JObject settings)
        {
            if (!TryBool(settings, "GyroOneEuro", false, out bool on)) return Unreadable("GyroOneEuro");
            return on ? JsmSettingRead.Exact(new JsmSettingLine(OneEuroMacro, string.Empty)) : JsmSettingRead.Default;
        }

        private static bool ApplyOneEuroMacro(JsmScriptState state, JObject settings, JsmMergeReport report)
        {
            bool on = state.Origins.TryGetMacro(OneEuroMacro, out JsmOrigin origin);
            bool changed = SetBoolOrKeepDefault(settings, "GyroOneEuro", on);
            if (changed && on)
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, OneEuroMacro, UniversalInputId.Gyroscope.ToString(),
                    "the gyro goes through the One Euro filter", 0, origin.Line));
            }

            return changed;
        }

        // GYRO_ANGLE_SNAP is a number of degrees from 0 to 45; GYRO_ANGLE_SNAP_EASE is a switch.
        private static JsmSettingRead ReadSnap(JObject settings)
        {
            if (!TryNumber(settings, "GyroAngleSnapDegrees", 0.0, out double degrees)) return Unreadable("GyroAngleSnapDegrees");
            if (!TryBool(settings, "GyroSmoothAngleSnap", false, out bool ease)) return Unreadable("GyroSmoothAngleSnap");
            string why = ThresholdProblem("GyroAngleSnapDegrees", degrees);
            if (why == null && degrees > 45.0) why = "GyroAngleSnapDegrees is above JSM-CC's maximum of 45";
            if (why != null) return JsmSettingRead.UiOnly(why, true);

            List<JsmSettingLine> lines = new List<JsmSettingLine>();
            if (degrees != 0.0) lines.Add(new JsmSettingLine("GYRO_ANGLE_SNAP", Sync.JsmFormat.Number(degrees)));
            if (ease) lines.Add(new JsmSettingLine("GYRO_ANGLE_SNAP_EASE", "ON"));
            if (lines.Count == 0) return JsmSettingRead.Default;

            why = Trial(settings, copy => WriteSnap(copy, degrees, ease));
            return why != null ? JsmSettingRead.UiOnly(why, true) : JsmSettingRead.Exact(lines);
        }

        private static bool WriteSnap(JObject settings, double degrees, bool ease)
        {
            bool changed = SetOrKeepDefault(settings, "GyroAngleSnapDegrees", degrees, 0.0);
            changed |= SetBoolOrKeepDefault(settings, "GyroSmoothAngleSnap", ease);
            return changed;
        }

        private static bool ApplySnap(JsmScriptState state, JObject settings, JsmMergeReport report)
        {
            double degrees = JsmNumber.ToModelValue(state.Settings.Get("GYRO_ANGLE_SNAP").X);
            bool ease = state.Settings.Get("GYRO_ANGLE_SNAP_EASE")?.IsOn ?? false;
            bool changed = WriteSnap(settings, degrees, ease);
            if (changed && HasAnyExplicit(state, "GYRO_ANGLE_SNAP", "GYRO_ANGLE_SNAP_EASE"))
            {
                string key = state.Settings.TryGetExplicit("GYRO_ANGLE_SNAP", JsmButton.NONE, out _) ? "GYRO_ANGLE_SNAP" : "GYRO_ANGLE_SNAP_EASE";
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, key, UniversalInputId.Gyroscope.ToString(), "updated gyro angle snapping", 0, LineOf(state, key)));
            }

            return changed;
        }

        // ---- ACCEL_CURVE and its numbers ------------------------------------------------------------

        // JSM-CC curve name -> the app curve. The app's Linear and None are LINEAR (see WriteSensitivity); its Cubic has no
        // JSM-CC name.
        private static readonly Dictionary<string, string> curveModelNames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["NATURAL"] = "Natural", ["POWER"] = "Power", ["QUADRATIC"] = "Quadratic", ["SIGMOID"] = "Sigmoid", ["JUMP"] = "Jump",
        };

        // The numbers of the curves: the command, the key the app stores it under, JSM-CC's default and the app's own
        // default (what a missing key means).
        private static readonly (string Text, string Key, double JsmDefault, double AppDefault)[] curveNumbers =
        {
            ("ACCEL_NATURAL_VHALF", "NaturalVHalf", 200.0, 20.0),
            ("ACCEL_POWER_VREF", "PowerVRef", 0.01, 1.0),
            ("ACCEL_POWER_EXPONENT", "PowerExponent", 0.5, 1.0),
            ("ACCEL_SIGMOID_MID", "SigmoidMid", 20.0, 20.0),
            ("ACCEL_SIGMOID_WIDTH", "SigmoidWidth", 8.0, 8.0),
            ("ACCEL_JUMP_TAU", "JumpTau", 1.5, 1.5),
        };

        private static IEnumerable<(string Text, string Key, double JsmDefault, double AppDefault)> NumbersOf(string curve)
        {
            switch (curve)
            {
                case "NATURAL": return curveNumbers.Where(number => number.Key == "NaturalVHalf");
                case "POWER": return curveNumbers.Where(number => number.Key == "PowerVRef" || number.Key == "PowerExponent");
                case "SIGMOID": return curveNumbers.Where(number => number.Key == "SigmoidMid" || number.Key == "SigmoidWidth");
                case "JUMP": return curveNumbers.Where(number => number.Key == "JumpTau");
                default: return Enumerable.Empty<(string, string, double, double)>();
            }
        }

        // JSM-CC reaches the top of QUADRATIC and JUMP MAX_GYRO_THRESHOLD past MIN_GYRO_THRESHOLD; the app's thresholds are
        // speeds, so its MaxGyroThreshold is the two added.
        private static bool SpansThreshold(string curve) => curve == "QUADRATIC" || curve == "JUMP";

        private static double AppMaxThreshold(string curve, double minThreshold, double textMax)
        {
            return SpansThreshold(curve) ? JsmNumber.ToModelValue((double)(float)(minThreshold + textMax)) : textMax;
        }

        private static JsmSettingRead ReadCurveSensitivity(JObject settings, string curve, double minX, double minY, double maxX, double maxY,
            double minThreshold, double maxThreshold)
        {
            string jsmCurve = curveModelNames.First(pair => pair.Value == curve).Key;
            string why = SensitivityProblem("MinAccelXSens", minX) ?? SensitivityProblem("MinAccelYSens", minY) ??
                SensitivityProblem("MaxAccelXSens", maxX) ?? SensitivityProblem("MaxAccelYSens", maxY) ??
                ThresholdProblem("MinGyroThreshold", minThreshold) ?? ThresholdProblem("MaxGyroThreshold", maxThreshold);
            if (why != null) return JsmSettingRead.UiOnly(why, true);
            if (minThreshold > maxThreshold)
            {
                return JsmSettingRead.UiOnly("MinGyroThreshold is above MaxGyroThreshold; JoyShockMapper does not swap them", true);
            }

            double textMax = SpansThreshold(jsmCurve) ? JsmNumber.ToModelValue((double)(float)(maxThreshold - minThreshold)) : maxThreshold;
            if ((why = ThresholdProblem("MaxGyroThreshold", textMax)) != null) return JsmSettingRead.UiOnly(why, true);

            Dictionary<string, double> values = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var number in curveNumbers)
            {
                if (!TryNumber(settings, number.Key, number.AppDefault, out double value)) return Unreadable(number.Key);
                values[number.Key] = value;
            }

            foreach (var number in NumbersOf(jsmCurve))
            {
                if ((why = ThresholdProblem(number.Key, values[number.Key])) != null) return JsmSettingRead.UiOnly(why, true);
            }

            List<JsmSettingLine> lines = new List<JsmSettingLine>();
            if (minX != 0.0 || minY != 0.0) lines.Add(new JsmSettingLine("MIN_GYRO_SENS", Sync.JsmFormat.Pair(minX, minY)));
            if (maxX != 0.0 || maxY != 0.0) lines.Add(new JsmSettingLine("MAX_GYRO_SENS", Sync.JsmFormat.Pair(maxX, maxY)));
            if (minThreshold != 0.0) lines.Add(new JsmSettingLine("MIN_GYRO_THRESHOLD", Sync.JsmFormat.Number(minThreshold)));
            if (textMax != 0.0) lines.Add(new JsmSettingLine("MAX_GYRO_THRESHOLD", Sync.JsmFormat.Number(textMax)));
            lines.Add(new JsmSettingLine("ACCEL_CURVE", jsmCurve));
            foreach (var number in NumbersOf(jsmCurve))
            {
                if (values[number.Key] != number.JsmDefault) lines.Add(new JsmSettingLine(number.Text, Sync.JsmFormat.Number(values[number.Key])));
            }

            why = Trial(settings, copy => WriteCurveSensitivity(copy, jsmCurve, minX, minY, maxX, maxY, minThreshold, textMax, values, created: false));
            return why != null ? JsmSettingRead.UiOnly(why, true) : JsmSettingRead.Exact(lines);
        }

        // A curve uses the acceleration values and thresholds, and only its own numbers; the others stay as the UI left
        // them. A created action gets all of them.
        private static bool WriteCurveSensitivity(JObject settings, string jsmCurve, double minX, double minY, double maxX, double maxY,
            double minThreshold, double textMaxThreshold, IReadOnlyDictionary<string, double> values, bool created)
        {
            bool changed = Set(settings, "AccelCurve", curveModelNames[jsmCurve]);
            if (created)
            {
                changed |= Set(settings, "Sensitivity", maxX);
                changed |= Set(settings, "VerticalSensitivity", maxY);
            }

            changed |= Set(settings, "MinAccelXSens", minX);
            changed |= Set(settings, "MinAccelYSens", minY);
            changed |= Set(settings, "MaxAccelXSens", maxX);
            changed |= Set(settings, "MaxAccelYSens", maxY);
            changed |= Set(settings, "MinGyroThreshold", minThreshold);
            changed |= Set(settings, "MaxGyroThreshold", AppMaxThreshold(jsmCurve, minThreshold, textMaxThreshold));
            foreach (var number in created ? curveNumbers : NumbersOf(jsmCurve))
            {
                changed |= Set(settings, number.Key, values[number.Key]);
            }

            return changed;
        }

        // ---- YAW_PLUS_ROLL and ROLL_CONTRIBUTION -----------------------------------------------------

        // The app's horizontal YawPlusRoll source in LocalSpace, with its two shares.
        private static bool TryYawPlusRoll(JObject settings, out double yawShare, out double rollShare)
        {
            yawShare = rollShare = 0.0;
            if (!TryText(settings, "GyroSpace", "LocalSpace", out string space) || space != "LocalSpace") return false;
            if (!TryAxis(settings, true, out string source, out _) || source != "YawPlusRoll") return false;
            return TryNumber(settings, "HorizontalYawContribution", 100.0, out yawShare) &&
                TryNumber(settings, "HorizontalRollContribution", 100.0, out rollShare);
        }

        // ROLL_CONTRIBUTION as the text says it: the roll share, turned round when the yaw share is.
        private static double RollContributionOf(double yawShare, double rollShare)
        {
            double value = yawShare < 0.0 ? -rollShare : rollShare;
            return value == 0.0 ? 0.0 : value;
        }

        // Why a YawPlusRoll source is not JSM-CC's YAW_PLUS_ROLL, or null: that takes all of the yaw, the roll as a percentage
        // (-100 to 100) and pitch for the vertical axis.
        private static string YawPlusRollProblem(JObject settings, double yawShare, double rollShare)
        {
            if (Math.Abs(Math.Abs(yawShare) - 100.0) > 1e-9)
            {
                return "the YawPlusRoll yaw share is " + yawShare.ToString("0.###", CultureInfo.InvariantCulture) +
                    " percent; YAW_PLUS_ROLL always takes all of the yaw";
            }

            if (!TryAxis(settings, false, out string vertical, out _) || vertical != "Pitch")
            {
                return "YAW_PLUS_ROLL always takes pitch for the vertical axis, and the vertical source is " + vertical;
            }

            double rollContribution = RollContributionOf(yawShare, rollShare);
            if (rollContribution < -100.0 || rollContribution > 100.0 || !JsmNumber.IsExactModelValue(rollContribution))
            {
                return "HorizontalRollContribution " + rollShare.ToString("R", CultureInfo.InvariantCulture) + " is not a JoyShockMapper ROLL_CONTRIBUTION";
            }

            return null;
        }

        private static JsmSettingRead ReadYawPlusRoll(JObject settings, double yawShare, double rollShare)
        {
            string why = YawPlusRollProblem(settings, yawShare, rollShare);
            if (why != null) return JsmSettingRead.UiOnly(why, true);

            double rollContribution = RollContributionOf(yawShare, rollShare);
            List<JsmSettingLine> lines = new List<JsmSettingLine> { new JsmSettingLine("GYRO_SPACE", YawPlusRoll) };
            if (rollContribution != 0.0) lines.Add(new JsmSettingLine("ROLL_CONTRIBUTION", Sync.JsmFormat.Number(rollContribution)));
            why = Trial(settings, copy => WriteYawPlusRoll(copy, rollContribution, yawShare < 0.0));
            return why != null ? JsmSettingRead.UiOnly(why, true) : JsmSettingRead.Exact(lines);
        }

        // The horizontal gyro is yaw plus the roll share; GYRO_AXIS_X INVERTED turns both round, as the sign of the shares.
        private static bool WriteYawPlusRoll(JObject settings, double rollContribution, bool inverted)
        {
            double sign = inverted ? -1.0 : 1.0;
            bool changed = Set(settings, "GyroSpace", "LocalSpace");
            changed |= Set(settings, "HorizontalControl", "YawPlusRoll");
            changed |= Set(settings, "VerticalControl", "Pitch");
            changed |= Set(settings, "HorizontalYawContribution", sign * 100.0);
            changed |= Set(settings, "HorizontalRollContribution", rollContribution == 0.0 ? 0.0 : sign * rollContribution);
            return changed;
        }

        // ---- GYRO_OUTPUT ---------------------------------------------------------------------------

        private static string OutputName(string mode)
        {
            switch (mode)
            {
                case "Mouse": return "MOUSE";
                case "LeftStick": return "LEFT_STICK";
                case "RightStick": return "RIGHT_STICK";
                case "PsMotion": return "PS_MOTION";
                default: return null;
            }
        }

        private static string OutputMode(string name)
        {
            switch (name)
            {
                case "LEFT_STICK": return "LeftStick";
                case "RIGHT_STICK": return "RightStick";
                case "PS_MOTION": return "PsMotion";
                default: return "Mouse";
            }
        }

        // The VIRTUAL_CONTROLLER the text says for the profile: NONE, XBOX, DS4, or null when the profile outputs
        // as a controller the text cannot name. JoyShockMapper rejects GYRO_OUTPUT = LEFT_STICK or RIGHT_STICK
        // without a virtual controller and PS_MOTION without DS4 (filterGyroOutput), so a line the generated
        // text could not keep is not written.
        internal static string TextVirtualController(JObject profileSettings)
        {
            if (!(profileSettings?["OutputGamepadSettings"] is JObject output)) return "NONE";
            if (output["Enabled"] != null && output["Enabled"].Type == JTokenType.Boolean && !output.Value<bool>("Enabled")) return "NONE";
            string type = output["OutputGamepad"]?.Type == JTokenType.String ? output.Value<string>("OutputGamepad") : "Xbox360";
            return type == "Xbox360" ? "XBOX" : type == "DualShock4" ? "DS4" : null;
        }

        private static JsmSettingRead ReadOutput(JObject settings, JObject profileSettings)
        {
            if (!TryText(settings, "OutputMode", "Mouse", out string mode)) return Unreadable("OutputMode");
            string name = OutputName(mode);
            if (name == null) return JsmSettingRead.UiOnly("the gyro output " + mode + " has no JoyShockMapper name", true);
            if (!TryBool(settings, "MotionPassthrough", false, out bool alsoMotion)) return Unreadable("MotionPassthrough");
            if (alsoMotion && name != "PS_MOTION")
            {
                return JsmSettingRead.UiOnly("the gyro also passes the motion sensors to the virtual controller (Also Pass Motion), which " +
                    "JoyShockMapper does only with GYRO_OUTPUT = PS_MOTION", true);
            }

            if (name == "MOUSE") return JsmSettingRead.Default;
            return OutputNeeds(name, profileSettings) is string why
                ? JsmSettingRead.UiOnly(why, false)
                : JsmSettingRead.Exact(new JsmSettingLine("GYRO_OUTPUT", name));
        }

        // Why JoyShockMapper would reject the output with the profile's virtual controller, or null.
        private static string OutputNeeds(string name, JObject profileSettings)
        {
            string controller = TextVirtualController(profileSettings);
            if (controller == null)
            {
                return "GYRO_OUTPUT = " + name + " needs a VIRTUAL_CONTROLLER line, and the profile outputs as a " +
                    JsmProfileSettingsProjection.OutputTypeTitle(profileSettings?["OutputGamepadSettings"]?["OutputGamepad"]?.ToString()) +
                    ", which the text cannot name";
            }

            if (name == "PS_MOTION" && controller != "DS4")
            {
                return "JoyShockMapper only accepts GYRO_OUTPUT = PS_MOTION with VIRTUAL_CONTROLLER = DS4; the profile's virtual controller is " + controller;
            }

            return controller == "NONE" ? "GYRO_OUTPUT = " + name + " needs a virtual controller, and the profile's output is off" : null;
        }

        private static bool WriteOutput(JObject settings, string name)
        {
            string mode = OutputMode(name);
            if (TryText(settings, "OutputMode", "Mouse", out string current) && current == mode && (mode != "Mouse" || settings["OutputMode"] == null))
            {
                return false;
            }

            if (mode == "Mouse")
            {
                // The app does not save the default.
                settings.Remove("OutputMode");
                return true;
            }

            settings["OutputMode"] = mode;
            return true;
        }

        // A GyroPassthruAction is JoyShockMapper's GYRO_OUTPUT = PS_MOTION when it runs whatever the buttons say
        // (JoyShockMapper passes motion ungated) and has no name to keep.
        private static string PassthruDifference(JObject payload)
        {
            JObject settings = payload?["Settings"] as JObject ?? new JObject();
            List<JoypadActionCodes> triggers = Triggers(settings);
            bool always = triggers != null && triggers.Count == 1 && triggers[0] == JoypadActionCodes.AlwaysOn;
            TryBool(settings, "TriggerActivates", true, out bool activates);
            TryNumber(settings, "ActivationHoldMs", 0.0, out double hold);
            if (!always || !activates || hold != 0.0)
            {
                return "the motion passthrough only runs while its gyro buttons say so, and JoyShockMapper's PS_MOTION always passes the motion";
            }

            return null;
        }

        private static IReadOnlyList<(string Group, JsmSettingRead Read)> ReadPassthru(JObject payload, JObject profileSettings)
        {
            string difference = PassthruDifference(payload);
            JsmSettingRead output = difference != null ? JsmSettingRead.UiOnly(difference, true)
                : OutputNeeds("PS_MOTION", profileSettings) is string why ? JsmSettingRead.UiOnly(why, false)
                : JsmSettingRead.Exact(new JsmSettingLine("GYRO_OUTPUT", "PS_MOTION"));
            return Groups.Select(group => (group, group == OutputGroup ? output : JsmSettingRead.Default)).ToList();
        }

        // A value the model holds in a shape the read does not expect is UI only, never an exception.
        private static JsmSettingRead Guarded(Func<JsmSettingRead> read)
        {
            try
            {
                return read();
            }
            catch (Exception exception) when (exception is FormatException || exception is InvalidCastException ||
                exception is OverflowException || exception is ArgumentException || exception is InvalidOperationException)
            {
                return JsmSettingRead.UiOnly("the stored value cannot be read: " + exception.Message, false);
            }
        }

        private static JsmSettingRead ReadSensitivity(JObject settings)
        {
            if (!TryText(settings, "AccelCurve", AppDefaultCurve, out string curve))
            {
                return Unreadable("AccelCurve");
            }

            if (!TryNumber(settings, "Sensitivity", AppDefaultSensitivity, out double sensitivity)) return Unreadable("Sensitivity");
            if (!TryNumber(settings, "VerticalSensitivity", AppDefaultVerticalSensitivity, out double vertical)) return Unreadable("VerticalSensitivity");
            if (!TryNumber(settings, "MinAccelXSens", AppDefaultSensitivity, out double minX)) return Unreadable("MinAccelXSens");
            if (!TryNumber(settings, "MinAccelYSens", AppDefaultVerticalSensitivity, out double minY)) return Unreadable("MinAccelYSens");
            if (!TryNumber(settings, "MaxAccelXSens", AppDefaultSensitivity, out double maxX)) return Unreadable("MaxAccelXSens");
            if (!TryNumber(settings, "MaxAccelYSens", AppDefaultVerticalSensitivity, out double maxY)) return Unreadable("MaxAccelYSens");
            if (!TryNumber(settings, "MinGyroThreshold", 0.0, out double minThreshold)) return Unreadable("MinGyroThreshold");
            if (!TryNumber(settings, "MaxGyroThreshold", 0.0, out double maxThreshold)) return Unreadable("MaxGyroThreshold");

            List<JsmSettingLine> lines = new List<JsmSettingLine>();
            string why;
            switch (curve)
            {
                case "None":
                    // Without a curve the app uses Sensitivity and VerticalSensitivity only; the
                    // acceleration values are kept for when a curve is chosen again (residue).
                    if ((why = SensitivityProblem("Sensitivity", sensitivity) ?? SensitivityProblem("VerticalSensitivity", vertical)) != null)
                    {
                        return JsmSettingRead.UiOnly(why, true);
                    }

                    if (sensitivity != 0.0 || vertical != 0.0)
                    {
                        lines.Add(new JsmSettingLine("GYRO_SENS", Sync.JsmFormat.Pair(sensitivity, vertical)));
                    }

                    why = Trial(settings, copy => WriteSensitivity(copy, sensitivity, vertical, sensitivity, vertical, 0.0, 0.0, created: false));
                    break;
                case "Linear":
                    // A linear curve uses the acceleration values only; Sensitivity and
                    // VerticalSensitivity are kept (residue).
                    why = SensitivityProblem("MinAccelXSens", minX) ?? SensitivityProblem("MinAccelYSens", minY) ??
                        SensitivityProblem("MaxAccelXSens", maxX) ?? SensitivityProblem("MaxAccelYSens", maxY) ??
                        ThresholdProblem("MinGyroThreshold", minThreshold) ?? ThresholdProblem("MaxGyroThreshold", maxThreshold);
                    if (why != null)
                    {
                        return JsmSettingRead.UiOnly(why, true);
                    }

                    if (minThreshold > maxThreshold)
                    {
                        return JsmSettingRead.UiOnly("MinGyroThreshold is above MaxGyroThreshold; JoyShockMapper does not swap them", true);
                    }

                    if (Same(minX, maxX) && Same(minY, maxY) && Same(minThreshold, 0.0) && Same(maxThreshold, 0.0))
                    {
                        return JsmSettingRead.UiOnly("a linear curve with no range: the same text would turn the curve off", false);
                    }

                    if (minX != 0.0 || minY != 0.0) lines.Add(new JsmSettingLine("MIN_GYRO_SENS", Sync.JsmFormat.Pair(minX, minY)));
                    if (maxX != 0.0 || maxY != 0.0) lines.Add(new JsmSettingLine("MAX_GYRO_SENS", Sync.JsmFormat.Pair(maxX, maxY)));
                    if (minThreshold != 0.0) lines.Add(new JsmSettingLine("MIN_GYRO_THRESHOLD", Sync.JsmFormat.Number(minThreshold)));
                    if (maxThreshold != 0.0) lines.Add(new JsmSettingLine("MAX_GYRO_THRESHOLD", Sync.JsmFormat.Number(maxThreshold)));
                    why = Trial(settings, copy => WriteSensitivity(copy, minX, minY, maxX, maxY, minThreshold, maxThreshold, created: false));
                    break;
                default:
                    if (curve == "Natural" || curve == "Power" || curve == "Quadratic" || curve == "Sigmoid" || curve == "Jump")
                    {
                        return ReadCurveSensitivity(settings, curve, minX, minY, maxX, maxY, minThreshold, maxThreshold);
                    }

                    return JsmSettingRead.UiOnly("the " + curve + " acceleration curve has no JoyShockMapper name", true);
            }

            return why != null ? JsmSettingRead.UiOnly(why, true) : JsmSettingRead.Exact(lines);
        }

        private static JsmSettingRead ReadSpace(JObject settings)
        {
            if (!TryText(settings, "GyroSpace", "LocalSpace", out string space))
            {
                return Unreadable("GyroSpace");
            }

            if (TryYawPlusRoll(settings, out double yawShare, out double rollShare))
            {
                return ReadYawPlusRoll(settings, yawShare, rollShare);
            }

            string name = SpaceName(space);
            if (name == null)
            {
                return JsmSettingRead.UiOnly("the gyro space " + space + " has no JoyShockMapper name", true);
            }

            string why = Trial(settings, copy => WriteSpace(copy, space));
            if (why != null)
            {
                return JsmSettingRead.UiOnly(why, true);
            }

            return name == "LOCAL" ? JsmSettingRead.Default : JsmSettingRead.Exact(new JsmSettingLine("GYRO_SPACE", name));
        }

        private static JsmSettingRead ReadAxisSource(JObject settings, bool horizontal)
        {
            string command = horizontal ? HorizontalSourceGroup : VerticalSourceGroup;
            if (!TryAxis(settings, horizontal, out string source, out _))
            {
                return Unreadable(horizontal ? "HorizontalControl" : "VerticalControl");
            }

            if (!TryText(settings, "GyroSpace", "LocalSpace", out string space))
            {
                return Unreadable("GyroSpace");
            }

            string name;
            switch (source)
            {
                case "Yaw": name = "Y"; break;
                case "Pitch": name = "X"; break;
                case "Roll": name = "Z"; break;
                case "None": name = "NONE"; break;
                case "YawPlusRoll":
                    // The horizontal source of GYRO_SPACE = YAW_PLUS_ROLL, which the space reads and writes.
                    if (horizontal && TryYawPlusRoll(settings, out double yawShare, out double rollShare))
                    {
                        string problem = YawPlusRollProblem(settings, yawShare, rollShare);
                        return problem == null ? JsmSettingRead.Default : JsmSettingRead.UiOnly(problem, true);
                    }

                    return JsmSettingRead.UiOnly("the " + source + " source has no JoyShockMapper name", true);
                default: return JsmSettingRead.UiOnly("the " + source + " source has no JoyShockMapper name", true);
            }

            string why = Trial(settings, copy => WriteAxisSource(copy, horizontal, source));
            if (why != null)
            {
                return JsmSettingRead.UiOnly(why, true);
            }

            if (name == (horizontal ? "Y" : "X"))
            {
                return JsmSettingRead.Default;
            }

            if (space != "LocalSpace")
            {
                return JsmSettingRead.UiOnly("the axis source applies only in LocalSpace", false);
            }

            return JsmSettingRead.Exact(new JsmSettingLine(command, name));
        }

        private static JsmSettingRead ReadAxisInvert(JObject settings, bool horizontal)
        {
            string command = horizontal ? HorizontalAxisGroup : VerticalAxisGroup;
            string spaceKey = horizontal ? "GyroSpaceInvertX" : "GyroSpaceInvertY";
            if (!TryAxis(settings, horizontal, out _, out bool inverted))
            {
                return Unreadable(horizontal ? "HorizontalInvert" : "VerticalInvert");
            }

            if (!TryBool(settings, spaceKey, false, out bool spaceInverted))
            {
                return Unreadable(spaceKey);
            }

            if (horizontal && TryYawPlusRoll(settings, out double yawShare, out double rollShare))
            {
                // The inversion of a YawPlusRoll source is the sign of its shares.
                string problem = YawPlusRollProblem(settings, yawShare, rollShare);
                if (problem != null) return JsmSettingRead.UiOnly(problem, true);
                inverted = yawShare < 0.0;
            }

            if (inverted != spaceInverted)
            {
                return JsmSettingRead.UiOnly("the local axis and the gyro space axis are inverted differently; " + command +
                    " inverts both", true);
            }

            string why = Trial(settings, copy => WriteAxisInvert(copy, horizontal, inverted));
            if (why != null)
            {
                return JsmSettingRead.UiOnly(why, true);
            }

            return inverted ? JsmSettingRead.Exact(new JsmSettingLine(command, "INVERTED")) : JsmSettingRead.Default;
        }

        private static JsmSettingRead ReadGyroButton(JObject settings)
        {
            List<JoypadActionCodes> triggers = Triggers(settings);
            if (triggers == null) return Unreadable("TriggerButtons");
            if (!TryBool(settings, "TriggerActivates", true, out bool activates)) return Unreadable("TriggerActivates");
            if (!TryText(settings, "EvalCond", "Or", out string evalCond)) return Unreadable("EvalCond");
            if (!TryBool(settings, "Toggle", false, out bool toggle)) return Unreadable("Toggle");
            if (!TryNumber(settings, "ActivationHoldMs", 0.0, out double holdMs)) return Unreadable("ActivationHoldMs");

            if (triggers.Count == 0)
            {
                return JsmSettingRead.UiOnly("there is no gyro trigger, so the app never turns the gyro on", true);
            }

            if (triggers.Count > 1)
            {
                return JsmSettingRead.UiOnly("several gyro trigger buttons (" + string.Join(", ", triggers) + "); JoyShockMapper has one", true);
            }

            if (evalCond != "Or")
            {
                return JsmSettingRead.UiOnly("the gyro trigger condition is " + evalCond, false);
            }

            JoypadActionCodes code = triggers[0];
            if (code == JoypadActionCodes.AlwaysOn)
            {
                // The model's "always on" is JoyShockMapper's default: no gyro button.
                if (!activates)
                {
                    return JsmSettingRead.UiOnly("AlwaysOn with TriggerActivates off", true);
                }

                return Trial(settings, copy => WriteGyroButton(copy, code, true)) is string alwaysOn
                    ? JsmSettingRead.UiOnly(alwaysOn, true)
                    : JsmSettingRead.Default;
            }

            JsmButtonTarget target = JsmButtonMap.Targets.FirstOrDefault(found => found.ActivationCode == code);
            if (target == null)
            {
                return JsmSettingRead.UiOnly("the gyro trigger " + code + " has no JoyShockMapper button", true);
            }

            if (toggle)
            {
                return JsmSettingRead.UiOnly("the gyro trigger toggles; " + (activates ? "GYRO_ON" : "GYRO_OFF") + " only works while held", true);
            }

            if (holdMs != 0.0)
            {
                return JsmSettingRead.UiOnly("the gyro trigger needs a hold of " + holdMs.ToString(CultureInfo.InvariantCulture) + " ms", true);
            }

            string why = Trial(settings, copy => WriteGyroButton(copy, code, activates));
            if (why != null)
            {
                return JsmSettingRead.UiOnly(why, true);
            }

            return JsmSettingRead.Exact(new JsmSettingLine(activates ? "GYRO_ON" : "GYRO_OFF", target.Name));
        }

        private static JsmSettingRead Unreadable(string key)
        {
            return JsmSettingRead.UiOnly(key + " is stored in a form the text cannot describe", false);
        }

        private static string SensitivityProblem(string key, double value)
        {
            if (value < 0.0) return key + " is negative";
            if (value > AppSensitivityMaximum) return key + " is above the app's maximum of " + MaximumText;
            if (!JsmNumber.IsExactModelValue(value)) return key + " " + value.ToString("R", CultureInfo.InvariantCulture) + " is not a JoyShockMapper (single precision) number";
            return null;
        }

        private static string ThresholdProblem(string key, double value)
        {
            if (value < 0.0) return key + " is negative";
            if (!JsmNumber.IsExactModelValue(value)) return key + " " + value.ToString("R", CultureInfo.InvariantCulture) + " is not a JoyShockMapper (single precision) number";
            return null;
        }

        // Runs a write on a copy of the settings: null when the copy is still equivalent (JsmModelEquivalence,
        // which counts a missing key as the app's value), otherwise why.
        private static string Trial(JObject settings, Func<JObject, bool> write)
        {
            JObject copy = (JObject)settings.DeepClone();
            write(copy);
            JObject before = new JObject { ["ActionMode"] = "GyroMouseAction", ["Settings"] = settings.DeepClone() };
            JObject after = new JObject { ["ActionMode"] = "GyroMouseAction", ["Settings"] = copy };
            string difference = JsmModelEquivalence.FirstDifference(after, before);
            return difference == null ? null : "writing it back would change " + difference.Replace("$.Settings.", string.Empty);
        }

        // ---- the writes: shared by the merge and the reads ---------------------------------------

        // Without a curve the app uses Sensitivity and VerticalSensitivity; with a linear curve the
        // acceleration values and thresholds (GyroMouse's sensitivity code). Only the values the curve
        // uses are written, so the others stay as the UI left them. A created action gets all of them.
        private static bool WriteSensitivity(JObject settings, double minX, double minY, double maxX, double maxY,
            double minThreshold, double maxThreshold, bool created)
        {
            bool none = Same(minX, maxX) && Same(minY, maxY) && Same(minThreshold, 0.0) && Same(maxThreshold, 0.0);
            bool changed = Set(settings, "AccelCurve", none ? "None" : "Linear");
            if (none || created)
            {
                changed |= Set(settings, "Sensitivity", maxX);
                changed |= Set(settings, "VerticalSensitivity", maxY);
            }

            if (!none || created)
            {
                changed |= Set(settings, "MinAccelXSens", minX);
                changed |= Set(settings, "MinAccelYSens", minY);
                changed |= Set(settings, "MaxAccelXSens", maxX);
                changed |= Set(settings, "MaxAccelYSens", maxY);
                changed |= Set(settings, "MinGyroThreshold", minThreshold);
                changed |= Set(settings, "MaxGyroThreshold", maxThreshold);
            }

            return changed;
        }

        private static bool WriteSpace(JObject settings, string space)
        {
            return Set(settings, "GyroSpace", space);
        }

        // A profile saved before the axis sources existed has no HorizontalControl: the loader then
        // takes the source from UseForXAxis and the invert from InvertX (GyroMouseSettings'
        // MigrateLegacyOrientation), and the same for the vertical axis. A write stores both keys of the
        // axis, so writing the source never drops a legacy invert and the other way round.
        private static bool WriteAxisSource(JObject settings, bool horizontal, string source)
        {
            TryAxis(settings, horizontal, out _, out bool currentInvert);
            return WriteAxis(settings, horizontal, source, currentInvert);
        }

        private static bool WriteAxisInvert(JObject settings, bool horizontal, bool inverted)
        {
            TryAxis(settings, horizontal, out string currentSource, out _);
            if (horizontal && currentSource == "YawPlusRoll")
            {
                // The inversion of a YawPlusRoll source is the sign of its shares; the roll share keeps its own sign.
                TryNumber(settings, "HorizontalYawContribution", 100.0, out double yawShare);
                TryNumber(settings, "HorizontalRollContribution", 100.0, out double rollShare);
                double rollContribution = RollContributionOf(yawShare, rollShare);
                bool shared = WriteYawPlusRoll(settings, rollContribution, inverted);
                shared |= Set(settings, "GyroSpaceInvertX", inverted);
                return shared;
            }

            bool changed = WriteAxis(settings, horizontal, currentSource, inverted);
            changed |= Set(settings, horizontal ? "GyroSpaceInvertX" : "GyroSpaceInvertY", inverted);
            return changed;
        }

        private static bool WriteAxis(JObject settings, bool horizontal, string source, bool inverted)
        {
            bool changed = Set(settings, horizontal ? "HorizontalControl" : "VerticalControl", source);
            changed |= Set(settings, horizontal ? "HorizontalInvert" : "VerticalInvert", inverted);
            return changed;
        }

        // A trigger already stored as this code (in any spelling) is left alone.
        private static bool WriteGyroButton(JObject settings, JoypadActionCodes code, bool activates)
        {
            List<JoypadActionCodes> current = Triggers(settings);
            bool changed = current != null && current.Count == 1 && current[0] == code
                ? false
                : Set(settings, "TriggerButtons", TriggerName(code));
            changed |= Set(settings, "TriggerActivates", activates);
            changed |= Set(settings, "EvalCond", "Or");
            return changed;
        }

        private static string TriggerName(JoypadActionCodes code)
        {
            return code == JoypadActionCodes.AlwaysOn ? OutputJoypadActionCodeHelper.ALWAYS_ON_TEXT : OutputJoypadActionCodeHelper.Convert(code);
        }

        // JsmModelEquivalence's rule 8: the owned keys of a GyroMouseAction's Settings, with every key the
        // action does not store filled in with what the loader uses (GyroMouseParams' defaults; for an
        // axis without its control key, the legacy UseForXAxis/InvertX reading), and the gyro trigger in
        // one spelling. A key holding a value of the wrong type is left as it is.
        internal static void NormaliseSettings(JObject settings)
        {
            foreach (KeyValuePair<string, JToken> pair in appDefaults)
            {
                if (settings[pair.Key] == null || settings[pair.Key].Type == JTokenType.Null)
                {
                    settings[pair.Key] = pair.Value.DeepClone();
                }
            }

            foreach (bool horizontal in new[] { true, false })
            {
                if (TryAxis(settings, horizontal, out string source, out bool inverted))
                {
                    settings[horizontal ? "HorizontalControl" : "VerticalControl"] = source;
                    settings[horizontal ? "HorizontalInvert" : "VerticalInvert"] = inverted;
                }
            }

            List<JoypadActionCodes> triggers = Triggers(settings);
            if (triggers != null)
            {
                settings["TriggerButtons"] = triggers.Count == 1
                    ? (JToken)TriggerName(triggers[0])
                    : new JArray(triggers.Select(TriggerName));
            }
        }

        // What the app uses for an owned key the action does not store (GyroMouseParams' defaults).
        private static readonly Dictionary<string, JToken> appDefaults = new Dictionary<string, JToken>(StringComparer.Ordinal)
        {
            ["AccelCurve"] = AppDefaultCurve,
            ["Sensitivity"] = AppDefaultSensitivity,
            ["VerticalSensitivity"] = AppDefaultVerticalSensitivity,
            ["MinAccelXSens"] = AppDefaultSensitivity,
            ["MinAccelYSens"] = AppDefaultVerticalSensitivity,
            ["MaxAccelXSens"] = AppDefaultSensitivity,
            ["MaxAccelYSens"] = AppDefaultVerticalSensitivity,
            ["MinGyroThreshold"] = 0.0,
            ["MaxGyroThreshold"] = 0.0,
            ["GyroSpace"] = "LocalSpace",
            ["GyroSpaceInvertX"] = false,
            ["GyroSpaceInvertY"] = false,
            ["TriggerActivates"] = true,
            ["EvalCond"] = "Or",
            ["OutputMode"] = "Mouse",
            ["GyroSmoothTime"] = DefaultSmoothTime,
            ["GyroSmoothThreshold"] = 0.0,
            ["GyroCutoffSpeed"] = 0.0,
            ["GyroCutoffRecovery"] = 0.0,
            ["NaturalVHalf"] = 20.0,
            ["PowerVRef"] = 1.0,
            ["PowerExponent"] = 1.0,
            ["SigmoidMid"] = 20.0,
            ["SigmoidWidth"] = 8.0,
            ["JumpTau"] = 1.5,
            ["HorizontalYawContribution"] = 100.0,
            ["HorizontalRollContribution"] = 100.0,
            ["GyroSmoothingDecay"] = false,
            ["GyroOneEuro"] = false,
            ["GyroOneEuroMinCutoff"] = 6.0,
            ["GyroOneEuroSpeedCoeff"] = 0.3,
            ["GyroAngleSnapDegrees"] = 0.0,
            ["GyroSmoothAngleSnap"] = false,
            ["DecelBrakeStrength"] = 0.0,
            ["DecelBrakeThreshold"] = 25.0,
            ["GyroTrackballDecay"] = 1.0,
        };

        private const string AppDefaultCurve = "None";
        private const double AppDefaultSensitivity = 4.0;
        private const double AppDefaultVerticalSensitivity = 0.6;

        // JoyShockMapper's GYRO_SMOOTH_TIME default.
        private const double DefaultSmoothTime = 0.125;

        // ---- reading stored values -----------------------------------------------------------------

        // The value the app uses: the stored one, or 'fallback' when the key is missing. False when
        // the key holds something else (a string where a number belongs).
        private static bool TryNumber(JObject settings, string key, double fallback, out double value)
        {
            JToken token = settings[key];
            value = fallback;
            if (token == null || token.Type == JTokenType.Null) return true;
            if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float) return false;
            value = token.Value<double>();
            return true;
        }

        private static bool TryBool(JObject settings, string key, bool fallback, out bool value)
        {
            JToken token = settings[key];
            value = fallback;
            if (token == null || token.Type == JTokenType.Null) return true;
            if (token.Type != JTokenType.Boolean) return false;
            value = token.Value<bool>();
            return true;
        }

        private static bool TryText(JObject settings, string key, string fallback, out string value)
        {
            JToken token = settings[key];
            value = fallback;
            if (token == null || token.Type == JTokenType.Null) return true;
            if (token.Type != JTokenType.String) return false;
            value = token.Value<string>();
            return true;
        }

        // The source and invert the loader ends up with for one axis (see WriteAxisSource).
        private static bool TryAxis(JObject settings, bool horizontal, out string source, out bool inverted)
        {
            string controlKey = horizontal ? "HorizontalControl" : "VerticalControl";
            if (settings[controlKey] != null && settings[controlKey].Type != JTokenType.Null)
            {
                bool ok = TryText(settings, controlKey, horizontal ? "Yaw" : "Pitch", out source);
                ok &= TryBool(settings, horizontal ? "HorizontalInvert" : "VerticalInvert", false, out inverted);
                return ok;
            }

            if (horizontal)
            {
                bool ok = TryText(settings, "UseForXAxis", "Yaw", out string legacy);
                source = legacy == "Roll" ? "Roll" : "Yaw";
                ok &= TryBool(settings, "InvertX", false, out inverted);
                return ok;
            }

            source = "Pitch";
            return TryBool(settings, "InvertY", false, out inverted);
        }

        // The gyro trigger buttons as the loader reads them (TriggerButtonsConverter): one name, or
        // a list. Missing is the app's default, AlwaysOn. Null when unreadable.
        private static List<JoypadActionCodes> Triggers(JObject settings)
        {
            JToken token = settings["TriggerButtons"];
            if (token == null || token.Type == JTokenType.Null)
            {
                return new List<JoypadActionCodes> { JoypadActionCodes.AlwaysOn };
            }

            List<JoypadActionCodes> codes = new List<JoypadActionCodes>();
            IEnumerable<JToken> items = token is JArray array ? array : (IEnumerable<JToken>)new[] { token };
            foreach (JToken item in items)
            {
                if (item.Type != JTokenType.String || !Enum.TryParse(item.Value<string>(), false, out JoypadActionCodes code) ||
                    !Enum.IsDefined(typeof(JoypadActionCodes), code))
                {
                    return null;
                }

                codes.Add(code);
            }

            return codes;
        }

        private static string SpaceName(string space)
        {
            switch (space)
            {
                case "LocalSpace": return "LOCAL";
                case "PlayerTurn": return "PLAYER_TURN";
                case "PlayerLean": return "PLAYER_LEAN";
                case "WorldTurn": return "WORLD_TURN";
                case "WorldLean": return "WORLD_LEAN";
                default: return null;
            }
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

        // Numbers are stored as the shortest decimal of JSM's float (JsmNumber.ToModelValue).
        // VerticalAccelerationScaleMode is not written: it belongs to the acceleration multiplier
        // (GyroMouseActionPropViewModel), and the sensitivity code never reads it.
        private static bool ApplySensitivity(JsmScriptState state, JObject settings, JsmMergeReport report, bool created)
        {
            JsmValue min = state.Settings.Get("MIN_GYRO_SENS");
            JsmValue max = state.Settings.Get("MAX_GYRO_SENS");
            JsmValue minThreshold = state.Settings.Get("MIN_GYRO_THRESHOLD");
            JsmValue maxThreshold = state.Settings.Get("MAX_GYRO_THRESHOLD");

            double minX = JsmNumber.ToModelValue(ClampSensitivity(min.X));
            double minY = JsmNumber.ToModelValue(ClampSensitivity(min.Y));
            double maxX = JsmNumber.ToModelValue(ClampSensitivity(max.X));
            double maxY = JsmNumber.ToModelValue(ClampSensitivity(max.Y));

            string curve = state.Settings.Get("ACCEL_CURVE")?.Name ?? "LINEAR";
            bool changed;
            if (curveModelNames.ContainsKey(curve))
            {
                Dictionary<string, double> values = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (var number in curveNumbers)
                {
                    values[number.Key] = JsmNumber.ToModelValue(state.Settings.Get(number.Text).X);
                }

                changed = WriteCurveSensitivity(settings, curve, minX, minY, maxX, maxY, JsmNumber.ToModelValue(minThreshold.X),
                    JsmNumber.ToModelValue(maxThreshold.X), values, created);
            }
            else
            {
                changed = WriteSensitivity(settings, minX, minY, maxX, maxY,
                    JsmNumber.ToModelValue(minThreshold.X), JsmNumber.ToModelValue(maxThreshold.X), created);
            }

            if (changed && HasAnyExplicit(state, "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD", "ACCEL_CURVE",
                "ACCEL_NATURAL_VHALF", "ACCEL_POWER_VREF", "ACCEL_POWER_EXPONENT", "ACCEL_SIGMOID_MID", "ACCEL_SIGMOID_WIDTH", "ACCEL_JUMP_TAU"))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "GYRO_SENS", UniversalInputId.Gyroscope.ToString(),
                    "updated sensitivity, acceleration range and thresholds", 0, FirstLine(state)));
            }

            return changed;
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

        private static void ApplySpaceAndAxes(JsmScriptState state, JObject settings, JsmMergeReport report, Func<string, bool> writes,
            Action<string, bool> written)
        {
            bool changed = false;
            void Apply(string group, Func<bool> write)
            {
                if (!writes(group))
                {
                    return;
                }

                bool groupChanged = write();
                written(group, groupChanged);
                changed |= groupChanged;
            }

            // With YAW_PLUS_ROLL JSM-CC ignores the two sources: the horizontal one is yaw plus roll and the vertical one pitch.
            bool yawPlusRoll = state.Settings.Get("GYRO_SPACE")?.Name == YawPlusRoll;
            Apply(SpaceGroup, () => ApplySpace(state, settings, report));
            Apply(HorizontalSourceGroup, () => !yawPlusRoll && WriteAxisSource(settings, true, AxisSource(state.Settings.Get("MOUSE_X_FROM_GYRO_AXIS")?.Name)));
            Apply(VerticalSourceGroup, () => WriteAxisSource(settings, false, yawPlusRoll ? "Pitch" : AxisSource(state.Settings.Get("MOUSE_Y_FROM_GYRO_AXIS")?.Name)));
            Apply(HorizontalAxisGroup, () => WriteAxisInvert(settings, true, AxisInverted(state.Settings.Get("GYRO_AXIS_X"))));
            Apply(VerticalAxisGroup, () => WriteAxisInvert(settings, false, AxisInverted(state.Settings.Get("GYRO_AXIS_Y"))));

            if (changed && HasAnyExplicit(state, "GYRO_SPACE", "ROLL_CONTRIBUTION", "MOUSE_X_FROM_GYRO_AXIS", "MOUSE_Y_FROM_GYRO_AXIS", "GYRO_AXIS_X", "GYRO_AXIS_Y"))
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
                double rollContribution = JsmNumber.ToModelValue(state.Settings.Get("ROLL_CONTRIBUTION").X);
                return WriteYawPlusRoll(settings, rollContribution, AxisInverted(state.Settings.Get("GYRO_AXIS_X")));
            }

            return WriteSpace(settings, Space(name));
        }

        // Model to text for MOUSE_X_FROM_GYRO_AXIS and MOUSE_Y_FROM_GYRO_AXIS: exact for
        // the base GyroMouseAction whose source is Yaw, Pitch, Roll or None, in LocalSpace for anything but
        // JSM's own default (Y for the X axis, X for the Y axis), which reads as Default.
        internal static JsmReadResult ReadAxisSource(UniversalProfile model, string key)
        {
            bool horizontal = key == HorizontalSourceGroup;
            if (!horizontal && key != VerticalSourceGroup)
            {
                throw new ArgumentException("not a gyro axis source command: " + key, nameof(key));
            }

            JsmSettingRead read = Read(model).Reads.Single(entry => entry.Group == key).Read;
            switch (read.Kind)
            {
                case JsmReadKind.Exact:
                    string name = read.Lines[0].Value;
                    return JsmReadResult.Exact(JsmValue.FromName(JsmValueKind.Enum, name, name));
                case JsmReadKind.UiOnly:
                    return JsmReadResult.UiOnly(read.Reasons);
                default:
                    return JsmReadResult.Default;
            }
        }

        private static bool ApplyGyroButton(JsmScriptState state, JObject settings, JsmMergeReport report,
            List<JsmDiagnostic> diagnostics, bool write)
        {
            JsmValue value = state.Settings.Get(JsmSettingKeys.GyroButton);
            if (value == null || value.GyroButton == null)
            {
                return false;
            }

            if (value.GyroButton.Kind == JsmGyroButtonKind.LeftStick ||
                value.GyroButton.Kind == JsmGyroButtonKind.RightStick)
            {
                if (state.Settings.TryGetExplicit(JsmSettingKeys.GyroButton, JsmButton.NONE, out _))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, value.Name, UniversalInputId.Gyroscope.ToString(),
                        "LEFT_STICK and RIGHT_STICK gyro gates need a new model field", 14, LineOf(state, JsmSettingKeys.GyroButton)));
                }

                return false;
            }

            string buttonName = value.GyroButton.Button;
            if (buttonName == "NONE")
            {
                if (!write)
                {
                    return false;
                }

                // No gyro button means the gyro is always on, as in JSM. An empty trigger list
                // would never be active, so the app's own "always on" is written instead.
                bool changedNone = WriteGyroButton(settings, JoypadActionCodes.AlwaysOn, true);
                // "GYRO_ON = NONE\" leaves an explicit value; the NO_GYRO_BUTTON macro only its line.
                int noneLine = state.Settings.TryGetExplicit(JsmSettingKeys.GyroButton, JsmButton.NONE, out _)
                    ? LineOf(state, JsmSettingKeys.GyroButton)
                    : NoGyroButtonLine(state);
                if (changedNone && noneLine > 0)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "NO_GYRO_BUTTON", UniversalInputId.Gyroscope.ToString(),
                        "removed gyro trigger button", 0, noneLine));
                }

                return changedNone;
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
                return false;
            }

            if (!write)
            {
                return false;
            }

            bool changed = WriteGyroButton(settings, target.ActivationCode.Value, value.Name != "GYRO_OFF");
            if (changed && state.Settings.TryGetExplicit(JsmSettingKeys.GyroButton, JsmButton.NONE, out _))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, value.Name ?? "GYRO_ON", UniversalInputId.Gyroscope.ToString(),
                    buttonName, 0, LineOf(state, JsmSettingKeys.GyroButton)));
            }

            return changed;
        }

        // The lines of every base gyro value the script wrote, and of NO_GYRO_BUTTON, in order.
        private static IEnumerable<int> GyroLines(JsmScriptState state)
        {
            List<int> lines = Keys.Where(key => state.Settings.TryGetExplicit(key, JsmButton.NONE, out _))
                .Select(key => LineOf(state, key)).ToList();
            lines.Add(NoGyroButtonLine(state));
            if (state.Origins.TryGetMacro(OneEuroMacro, out JsmOrigin euro)) lines.Add(euro.Line);
            return lines.Where(line => line > 0).Distinct().OrderBy(line => line);
        }

        private static int NoGyroButtonLine(JsmScriptState state)
        {
            return state.Origins.TryGetMacro(NoGyroButton, out JsmOrigin origin) ? origin.Line : 0;
        }

        private static bool HasNonDefaultGyroValue(JsmScriptState state, string except = null)
        {
            if (except != OneEuroMacro && state.Origins.TryGetMacro(OneEuroMacro, out _))
            {
                return true;
            }

            foreach (string key in Keys)
            {
                if (key == except || !state.Settings.TryGetExplicit(key, JsmButton.NONE, out JsmValue value))
                {
                    continue;
                }

                if (key == JsmSettingKeys.GyroButton)
                {
                    if (IsMergeableNonDefaultGyroButton(value)) return true;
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

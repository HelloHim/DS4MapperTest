using DS4MapperTest.Common;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    internal static class JsmProfileSettingsProjection
    {
        // The Implemented commands this projection applies (each Implemented command has one consumer).
        internal static readonly string[] ImplementedCommands =
        {
            "REAL_WORLD_CALIBRATION", "IN_GAME_SENS", "VIRTUAL_CONTROLLER", "LIGHT_BAR", "RUMBLE", "COUNTER_OS_MOUSE_SPEED", "IGNORE_OS_MOUSE_SPEED",
            "LEFT_STICK_AXIS", "RIGHT_STICK_AXIS", "STICK_AXIS_X", "STICK_AXIS_Y", "CONTROLLER_ORIENTATION",
        };

        // The projections, in the order the generator writes them. Calibration is one projection
        // that owns both REAL_WORLD_CALIBRATION and IN_GAME_SENS (they are written together).
        internal const string VirtualControllerProjection = "VIRTUAL_CONTROLLER";
        internal const string LightBarProjection = "LIGHT_BAR";
        internal const string CalibrationProjection = "REAL_WORLD_CALIBRATION";
        internal const string RumbleProjection = "RUMBLE";

        // COUNTER_OS_MOUSE_SPEED (with IGNORE_OS_MOUSE_SPEED, its off): ProfileSettings.CounterOsMouseSpeed.
        internal const string OsMouseSpeedProjection = "COUNTER_OS_MOUSE_SPEED";

        // LEFT_STICK_AXIS and RIGHT_STICK_AXIS (with the legacy STICK_AXIS_X and STICK_AXIS_Y, which set both) are one projection:
        // the four inversions ProfileSettings.LeftStickInvertX, LeftStickInvertY, RightStickInvertX and RightStickInvertY.
        // CONTROLLER_ORIENTATION is ProfileSettings.ControllerOrientation. Both turn each stick poll before any stick mode sees it
        // (StickActions.StickInputTransform).
        internal const string StickAxisProjection = "LEFT_STICK_AXIS";
        internal const string OrientationProjection = "CONTROLLER_ORIENTATION";

        internal static readonly string[] Projections =
        {
            VirtualControllerProjection, RumbleProjection, LightBarProjection, CalibrationProjection, OsMouseSpeedProjection,
            StickAxisProjection, OrientationProjection,
        };

        private static readonly string[] calibrationKeys = { "CalibRwc", "CalibInGameSens", "CalibCounts", "CalibMode", "CalibPreset" };

        public static void Merge(UniversalProfile model, JsmScriptState state, JsmMergeReport report,
            List<JsmDiagnostic> diagnostics, JsmMergeOptions options = null)
        {
            MergeCalibration(model, state, report, diagnostics);
            bool outputWasOn = OutputOn(Settings(model));
            MergeVirtualController(model, state, report, diagnostics, options ?? JsmMergeOptions.Apply);
            MergeRumble(model, state, report, outputWasOn);
            MergeLightBar(model, state, report);
            MergeOsMouseSpeed(model, state, report);
            MergeStickAxes(model, state, report);
            MergeOrientation(model, state, report);
            ReportChordedCalibration(state, diagnostics);
        }

        // Model to text for the profile settings. Exact means writing the lines back
        // changes nothing: each read runs the merge's own write on a copy.
        internal static IReadOnlyList<(string Projection, JsmSettingRead Read)> Read(UniversalProfile model)
        {
            JObject settings = model.ProfileSettings ?? new JObject();
            return new List<(string, JsmSettingRead)>
            {
                (VirtualControllerProjection, Guarded(() => ReadVirtualController(settings))),
                (RumbleProjection, Guarded(() => ReadRumble(settings))),
                (LightBarProjection, Guarded(() => ReadLightBar(settings))),
                (CalibrationProjection, Guarded(() => ReadCalibration(settings))),
                (OsMouseSpeedProjection, Guarded(() => ReadOsMouseSpeed(settings))),
                (StickAxisProjection, Guarded(() => ReadStickAxes(settings))),
                (OrientationProjection, Guarded(() => ReadOrientation(settings))),
            };
        }

        // The part of ProfileSettings a projection owns, as stored, for the generator's self check.
        internal static JToken Region(UniversalProfile model, string projection)
        {
            JObject settings = model.ProfileSettings ?? new JObject();
            switch (projection)
            {
                case VirtualControllerProjection:
                    // Only what VIRTUAL_CONTROLLER writes: the virtual stick settings in the same object are their
                    // own projections (JsmVirtualStickProjection), force feedback is the app's.
                    if (!(settings["OutputGamepadSettings"] is JObject output)) return JValue.CreateNull();
                    return new JObject
                    {
                        ["Enabled"] = output["Enabled"]?.DeepClone(),
                        ["OutputGamepad"] = output["OutputGamepad"]?.DeepClone(),
                    };
                case LightBarProjection:
                    return settings["LightbarSettings"]?.DeepClone() ?? JValue.CreateNull();
                case RumbleProjection:
                    return (settings["OutputGamepadSettings"] as JObject)?["ForceFeedbackEnabled"]?.DeepClone() ?? JValue.CreateNull();
                case OsMouseSpeedProjection:
                    return settings["CounterOsMouseSpeed"]?.DeepClone() ?? JValue.CreateNull();
                case StickAxisProjection:
                {
                    JObject axes = new JObject();
                    foreach (string key in stickAxisKeys)
                    {
                        axes[key] = settings[key]?.DeepClone() ?? JValue.CreateNull();
                    }

                    return axes;
                }

                case OrientationProjection:
                    return settings["ControllerOrientation"]?.DeepClone() ?? JValue.CreateNull();
                default:
                    JObject region = new JObject();
                    foreach (string key in calibrationKeys)
                    {
                        region[key] = settings[key]?.DeepClone() ?? JValue.CreateNull();
                    }

                    return region;
            }
        }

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

        // ---- calibration --------------------------------------------------------------------------

        private static void MergeCalibration(UniversalProfile model, JsmScriptState state, JsmMergeReport report,
            List<JsmDiagnostic> diagnostics)
        {
            bool hasRwc = state.Settings.TryGetExplicit("REAL_WORLD_CALIBRATION", JsmButton.NONE, out _);
            bool hasSens = state.Settings.TryGetExplicit("IN_GAME_SENS", JsmButton.NONE, out _);
            if (!hasRwc && !hasSens)
            {
                ResetIfLineGone(model, CalibrationProjection, report, settings => WriteCalibration(settings, 40.0, 1.0),
                    "REAL_WORLD_CALIBRATION = 40, IN_GAME_SENS = 1");
                return;
            }

            double rwc = JsmNumber.ToModelValue(Number(state.Settings.Get("REAL_WORLD_CALIBRATION"), 40.0));
            double inGameSens = JsmNumber.ToModelValue(Number(state.Settings.Get("IN_GAME_SENS"), 1.0));
            JObject settings = Settings(model);
            if (WriteCalibration(settings, rwc, inGameSens))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "Calibration", null,
                    "updated profile-wide real-world calibration and in-game sensitivity", 0,
                    LineOf(state, hasRwc ? "REAL_WORLD_CALIBRATION" : "IN_GAME_SENS")));
            }

            // Counts mode kept counts whose RWC is finer than a JoyShockMapper float: say so on the line.
            // Not for the last bits of the panel's own double arithmetic (30000 x 0.27 / 360 is
            // 22.500000000000004), which no decimal the user typed or reads describes.
            if (TryNumber(settings, "CalibRwc", out double kept) && !IsDoubleRounding(kept, rwc) &&
                state.Origins.TryGetSetting(hasRwc ? "REAL_WORLD_CALIBRATION" : "IN_GAME_SENS", JsmButton.NONE, out JsmOrigin origin))
            {
                TryNumber(settings, "CalibCounts", out double counts);
                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.MergedWithDifference, origin.Span, null, null,
                    "REAL_WORLD_CALIBRATION",
                    "Counts mode keeps " + Show(counts) + " counts at in-game sensitivity " + Show(inGameSens) + ", which is RWC " +
                    Show(kept) + "; JoyShockMapper holds it as the single precision number " + Sync.JsmFormat.Number(rwc))
                    .WithLine(origin.Line).WithFile(origin.File));
            }
        }

        private static string Show(double value) => value.ToString("R", CultureInfo.InvariantCulture);

        // Calibration is written as a whole: the two JSM numbers, the counts derived from them and the
        // preset that matches the value (the one already chosen while it still matches, as the
        // calibration panel does). A key that already holds what would be written is left alone.
        //
        // CalibMode is the app's input mode (which of Counts and RWC the panel edits), not something
        // JoyShockMapper has, so it is kept as it is: applying text never moves the panel out of
        // Counts mode. In Counts mode the counts are the master and the RWC is derived from them, as
        // the panel derives it (counts x in-game sensitivity / 360); when the stored counts already
        // give these two numbers they are kept, so counts typed in the panel survive a round trip
        // through the text (see KeepsCounts).
        private static bool WriteCalibration(JObject settings, double rwc, double inGameSens)
        {
            bool changed = false;
            if (!KeepsCounts(settings, rwc, inGameSens))
            {
                changed |= SetNumber(settings, "CalibRwc", rwc);
                changed |= SetNumber(settings, "CalibInGameSens", inGameSens);
                changed |= SetNumber(settings, "CalibCounts", Counts(rwc, inGameSens));
            }

            double stored = TryNumber(settings, "CalibRwc", out double current) ? current : rwc;

            // Without CalibPreset the loader picks the first preset matching the value.
            GameCalibPreset chosen = settings["CalibPreset"]?.Type == JTokenType.String
                ? GameCalibPreset.FindByName(settings["CalibPreset"].Value<string>())
                : null;
            string preset = (GameCalibPreset.MatchByRwc(stored, chosen) ?? GameCalibPreset.Custom).Name;
            changed |= SetText(settings, "CalibPreset", preset, (GameCalibPreset.MatchByRwc(stored) ?? GameCalibPreset.Custom).Name);
            return changed;
        }

        // A profile without CalibMode is in counts mode (ProfileSerializer.ShouldSerializeCalibMode).
        private static bool InCountsMode(JObject settings)
        {
            return !TryText(settings, "CalibMode", "CountsMode", out string mode) || mode != "RwcMode";
        }

        // Counts mode, and the stored calibration is what the panel derives from its counts
        // (CalibRwc = CalibCounts x CalibInGameSens / 360, GyroCalibrationViewModel.SyncCalibToProfile),
        // at this in-game sensitivity, with an RWC that JoyShockMapper's float reads as 'rwc'. The
        // stored counts and RWC then already say what the text says: nothing is written.
        //
        // RWC mode: the RWC is the master and the counts are derived from it (RWC x 360 / in-game
        // sensitivity). An RWC that differs from 'rwc' only in the last bits of double arithmetic (one
        // typed as Counts before the panel was switched: 30000 x 0.27 / 360 is 22.500000000000004) is
        // the same number, and is kept with its counts.
        private static bool KeepsCounts(JObject settings, double rwc, double inGameSens)
        {
            if (!TryNumber(settings, "CalibCounts", out double counts) || !TryNumber(settings, "CalibRwc", out double storedRwc) ||
                !TryNumber(settings, "CalibInGameSens", out double storedSens))
            {
                return false;
            }

            if (counts <= 0.0 || storedSens != inGameSens || !JsmNumber.IsNormalOrZero(storedRwc)) return false;
            if (InCountsMode(settings))
            {
                return storedRwc == counts * storedSens / 360.0 && JsmNumber.ToModelValue(storedRwc) == rwc;
            }

            return storedSens > 0.0 && counts == storedRwc * 360.0 / storedSens && IsDoubleRounding(storedRwc, rwc);
        }

        private static bool IsDoubleRounding(double stored, double rwc)
        {
            return Math.Abs(stored - rwc) <= 1e-12 * Math.Max(1.0, Math.Abs(rwc));
        }

        private static double Counts(double rwc, double inGameSens)
        {
            return inGameSens == 0.0 ? 0.0 : rwc * 360.0 / inGameSens;
        }

        private static JsmSettingRead ReadCalibration(JObject settings)
        {
            if (settings["CalibRwc"] == null && settings["CalibInGameSens"] == null)
            {
                return JsmSettingRead.UiOnly("the profile stores no calibration; the app takes it from its gyro, camera turn or flick stick actions", false);
            }

            if (!TryNumber(settings, "CalibRwc", out double rwc)) return Unreadable("CalibRwc");
            if (!TryNumber(settings, "CalibInGameSens", out double inGameSens)) return Unreadable("CalibInGameSens");
            if (!JsmNumber.IsExactModelValue(inGameSens))
            {
                return NotSinglePrecision("CalibInGameSens", inGameSens);
            }

            // The RWC the text states. In Counts mode an RWC derived from the counts may be finer than a
            // float: the text then states JoyShockMapper's float of it, and merging that line back keeps
            // the counts (KeepsCounts; the merge notes the difference, JSM0411). An RWC typed in RWC mode
            // must be a JoyShockMapper number itself, up to double rounding.
            double textRwc = rwc;
            if (!JsmNumber.IsExactModelValue(rwc))
            {
                if (!JsmNumber.IsNormalOrZero(rwc) || !KeepsCounts(settings, JsmNumber.ToModelValue(rwc), inGameSens))
                {
                    return NotSinglePrecision("CalibRwc", rwc);
                }

                textRwc = JsmNumber.ToModelValue(rwc);
            }

            string why = Trial(settings, copy => WriteCalibration(copy, textRwc, inGameSens));
            if (why != null)
            {
                bool countsAgree = TryNumber(settings, "CalibCounts", out double counts) &&
                    Math.Abs(counts - Counts(rwc, inGameSens)) <= 1e-6 * Math.Max(1.0, Math.Abs(counts));
                return countsAgree
                    ? JsmSettingRead.UiOnly(why, false)
                    : JsmSettingRead.UiOnly("the stored counts do not agree with REAL_WORLD_CALIBRATION and IN_GAME_SENS (" + why + ")", true);
            }

            if (textRwc == 40.0 && inGameSens == 1.0)
            {
                return JsmSettingRead.Default;
            }

            List<JsmSettingLine> lines = new List<JsmSettingLine>();
            if (textRwc != 40.0) lines.Add(new JsmSettingLine("REAL_WORLD_CALIBRATION", Sync.JsmFormat.Number(textRwc)));
            if (inGameSens != 1.0) lines.Add(new JsmSettingLine("IN_GAME_SENS", Sync.JsmFormat.Number(inGameSens)));
            return JsmSettingRead.Exact(lines);
        }

        private static JsmSettingRead NotSinglePrecision(string key, double value)
        {
            return JsmSettingRead.UiOnly(key + " " + value.ToString("R", CultureInfo.InvariantCulture) +
                " is not a JoyShockMapper (single precision) number", true);
        }

        // ---- VIRTUAL_CONTROLLER -------------------------------------------------------------------

        // Who selects the virtual controller (the override rule):
        //  - a VIRTUAL_CONTROLLER line in an explicit Apply selects its controller, also over a type chosen in
        //    the UI that the text cannot name (DualSense Edge, Switch Pro Controller 2);
        //  - a later UI choice of such a type takes effect at once. Every other merge (the editor's analysis,
        //    an automatic apply whose VIRTUAL_CONTROLLER line did not change) keeps it: the line stays in the
        //    text as written and carries JSM0413 on the effective line, naming the controller the profile uses;
        //  - text with no VIRTUAL_CONTROLLER line asks for nothing: an app-only selection reads UiOnly and is
        //    left alone (only an Exact selection goes back to NONE when its line is removed).
        // There is no separate ownership flag: the UI's choice is the model, so save, reload and reopening
        // the editor keep it, and the warning is worked out again from the model and the text each time.
        private static void MergeVirtualController(UniversalProfile model, JsmScriptState state, JsmMergeReport report,
            List<JsmDiagnostic> diagnostics, JsmMergeOptions options)
        {
            bool hasLine = state.Origins.TryGetSetting("VIRTUAL_CONTROLLER", JsmButton.NONE, out JsmOrigin origin);
            if (!hasLine)
            {
                ResetIfLineGone(model, VirtualControllerProjection, report, settings => WriteVirtualController(settings, "NONE"),
                    "VIRTUAL_CONTROLLER = NONE, the virtual pad is off");
                return;
            }

            string name = state.VirtualController.ToString();
            string uiOnlyType = AppOnlySelection(Settings(model));
            if (uiOnlyType != null && !options.ClaimsVirtualController)
            {
                diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.VirtualControllerOverridden, origin.Span, null, null,
                    OutputTypeTitle(uiOnlyType), RequestText(name)).WithLine(origin.Line).WithFile(origin.File));
                return;
            }

            if (WriteVirtualController(Settings(model), name))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "VIRTUAL_CONTROLLER", null,
                    uiOnlyType == null ? name : name + " (was " + OutputTypeTitle(uiOnlyType) + ", chosen in the app)", 0, LineOf(state, "VIRTUAL_CONTROLLER")));
            }
        }

        // The output type when the profile outputs as a controller JoyShockMapper cannot name, else null.
        // A disabled output is NONE, which the text can say.
        internal static string AppOnlySelection(JObject settings)
        {
            if (!(settings?["OutputGamepadSettings"] is JObject output)) return null;
            if (!TryBool(output, "Enabled", true, out bool enabled) || !enabled) return null;
            if (!TryText(output, "OutputGamepad", "Xbox360", out string type)) return null;
            return type == "Xbox360" || type == "DualShock4" || type == "None" ? null : type;
        }

        // The names the Other page shows for an output type (the app makes every DualSense an Edge).
        internal static string OutputTypeTitle(string type)
        {
            switch (type)
            {
                case "Xbox360": return "Xbox 360";
                case "DualShock4": return "DualShock 4";
                case "DualSense":
                case "DualSenseEdge": return "DualSense Edge";
                case "SwitchPro2": return "Switch Pro Controller 2";
                default: return type;
            }
        }

        private static string RequestText(string name) => name == "NONE" ? "NONE (no virtual controller)" : name;

        // NONE turns the output pad off and keeps its type. XBOX and DS4 turn it on with that type and
        // write both keys; a pad that is already on with that type is left alone. EmulatedControllerSettings
        // starts enabled as an Xbox 360 pad, which is what a missing key means.
        private static bool WriteVirtualController(JObject settings, string name)
        {
            JObject output = settings["OutputGamepadSettings"] as JObject;
            if (name == "NONE")
            {
                if (output == null)
                {
                    settings["OutputGamepadSettings"] = new JObject { ["Enabled"] = false };
                    return true;
                }

                return SetBool(output, "Enabled", false, true);
            }

            string type = name == "DS4" ? "DualShock4" : "Xbox360";
            if (output == null)
            {
                settings["OutputGamepadSettings"] = new JObject { ["Enabled"] = true, ["OutputGamepad"] = type };
                return true;
            }

            if (TryBool(output, "Enabled", true, out bool enabled) && enabled &&
                TryText(output, "OutputGamepad", "Xbox360", out string current) && current == type)
            {
                return false;
            }

            bool changed = Set(output, "Enabled", true);
            changed |= Set(output, "OutputGamepad", type);
            return changed;
        }

        // Disabled (or no output settings, which the button reads also treat as disabled) is JSM's
        // default NONE.
        private static JsmSettingRead ReadVirtualController(JObject settings)
        {
            if (!(settings["OutputGamepadSettings"] is JObject output))
            {
                return JsmSettingRead.Default;
            }

            if (!TryBool(output, "Enabled", true, out bool enabled)) return Unreadable("OutputGamepadSettings.Enabled");
            if (!enabled)
            {
                return JsmSettingRead.Default;
            }

            if (!TryText(output, "OutputGamepad", "Xbox360", out string type)) return Unreadable("OutputGamepadSettings.OutputGamepad");
            string name = type == "Xbox360" ? "XBOX" : type == "DualShock4" ? "DS4" : null;
            if (name == null)
            {
                // Never written as XBOX or DS4 (that would be a different controller), and no syntax is made up for
                // it; a VIRTUAL_CONTROLLER line already in the text stays, overridden (JSM0413).
                return JsmSettingRead.UiOnly("the virtual controller is a " + OutputTypeTitle(type) +
                    "; JoyShockMapper can only make XBOX or DS4, so no VIRTUAL_CONTROLLER line is written for it", true);
            }

            string why = Trial(settings, copy => WriteVirtualController(copy, name));
            return why != null
                ? JsmSettingRead.UiOnly(why, false)
                : JsmSettingRead.Exact(new JsmSettingLine("VIRTUAL_CONTROLLER", name));
        }

        // ---- RUMBLE -------------------------------------------------------------------------------
        //
        // JoyShockMapper's RUMBLE (a variable, default ON, kept by RESET_MAPPINGS): whether a game's rumble reaches
        // the controller (JoyShock::sendRumble, bb69784 JoyShock.cpp 94-101). The app's vibration option
        // (OutputGamepadSettings.ForceFeedbackEnabled), which the app stores only while the output is on: with the
        // output off there is nothing to relay and the read is the default.
        private static bool OutputOn(JObject settings)
        {
            return settings["OutputGamepadSettings"] is JObject output && TryBool(output, "Enabled", true, out bool enabled) && enabled;
        }

        private static JsmSettingRead ReadRumble(JObject settings)
        {
            if (!OutputOn(settings)) return JsmSettingRead.Default;
            JObject output = (JObject)settings["OutputGamepadSettings"];
            if (!TryBool(output, "ForceFeedbackEnabled", false, out bool on)) return Unreadable("OutputGamepadSettings.ForceFeedbackEnabled");
            return on ? JsmSettingRead.Default : JsmSettingRead.Exact(new JsmSettingLine("RUMBLE", "OFF"));
        }

        private static bool WriteRumble(JObject settings, bool on)
        {
            if (!(settings["OutputGamepadSettings"] is JObject output)) return false;
            return SetBool(output, "ForceFeedbackEnabled", on, false);
        }

        // A RUMBLE line sets the option; with none, rumble is JoyShockMapper's ON: an exact OFF goes back to ON, and an
        // output this text has just turned on starts with rumble on.
        private static void MergeRumble(UniversalProfile model, JsmScriptState state, JsmMergeReport report, bool outputWasOn)
        {
            JObject settings = Settings(model);
            if (state.Settings.TryGetExplicit("RUMBLE", JsmButton.NONE, out JsmValue value) && value != null)
            {
                if (OutputOn(settings) && WriteRumble(settings, value.IsOn))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "RUMBLE", null, value.IsOn ? "ON" : "OFF", 0, LineOf(state, "RUMBLE")));
                }

                return;
            }

            if (!outputWasOn && OutputOn(settings))
            {
                WriteRumble(settings, true);
                return;
            }

            ResetIfLineGone(model, RumbleProjection, report, s => WriteRumble(s, true), "RUMBLE = ON");
        }

        // ---- COUNTER_OS_MOUSE_SPEED and IGNORE_OS_MOUSE_SPEED --------------------------------------
        //
        // JoyShockMapper's os_mouse_speed macros (main.cpp do_COUNTER_OS_MOUSE_SPEED): with COUNTER the mouse calibration
        // is divided by the OS pointer speed; IGNORE, RESET_MAPPINGS and the start give it back to 1. The profile keeps
        // it as ProfileSettings.CounterOsMouseSpeed, which the mapper reads when the profile starts.
        private static JsmSettingRead ReadOsMouseSpeed(JObject settings)
        {
            if (!TryBool(settings, "CounterOsMouseSpeed", false, out bool on)) return Unreadable("CounterOsMouseSpeed");
            return on ? JsmSettingRead.Exact(new JsmSettingLine("COUNTER_OS_MOUSE_SPEED", string.Empty)) : JsmSettingRead.Default;
        }

        private static bool WriteOsMouseSpeed(JObject settings, bool on)
        {
            // The app does not save the default (off).
            if (on) return SetBool(settings, "CounterOsMouseSpeed", true, false);
            if (settings["CounterOsMouseSpeed"] == null) return false;
            settings.Remove("CounterOsMouseSpeed");
            return true;
        }

        // The state of the macro after the text: a COUNTER line that nothing later undid is on.
        private static void MergeOsMouseSpeed(UniversalProfile model, JsmScriptState state, JsmMergeReport report)
        {
            bool on = state.Origins.TryGetMacro("COUNTER_OS_MOUSE_SPEED", out JsmOrigin origin);
            if (on)
            {
                if (WriteOsMouseSpeed(Settings(model), true))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "COUNTER_OS_MOUSE_SPEED", null,
                        "the mouse calibration is divided by the OS pointer speed", 0, origin.Line));
                }

                return;
            }

            ResetIfLineGone(model, OsMouseSpeedProjection, report, settings => WriteOsMouseSpeed(settings, false),
                "IGNORE_OS_MOUSE_SPEED");
        }

        // ---- LEFT_STICK_AXIS, RIGHT_STICK_AXIS, STICK_AXIS_X and STICK_AXIS_Y ----------------------
        //
        // main.cpp 1259-1276: the raw stick is multiplied by the axis sign (STANDARD 1, INVERTED -1) before any stick mode
        // reads it, so an inverted stick is inverted for AIM, the flick stick, the directions and the rings alike. The legacy
        // STICK_AXIS_X and STICK_AXIS_Y write the same pairs for all sticks (the interpreter does that), so the text has the
        // two pair lines only. The app has no motion stick or touch stick, so their pairs are not read.
        private static readonly string[] stickAxisKeys = { "LeftStickInvertX", "LeftStickInvertY", "RightStickInvertX", "RightStickInvertY" };

        private static string AxisWord(bool inverted) => inverted ? "INVERTED" : "STANDARD";

        private static JsmSettingRead ReadStickAxes(JObject settings)
        {
            bool[] inverted = new bool[stickAxisKeys.Length];
            for (int i = 0; i < stickAxisKeys.Length; i++)
            {
                if (!TryBool(settings, stickAxisKeys[i], false, out inverted[i])) return Unreadable(stickAxisKeys[i]);
            }

            List<JsmSettingLine> lines = new List<JsmSettingLine>();
            if (inverted[0] || inverted[1]) lines.Add(new JsmSettingLine("LEFT_STICK_AXIS", AxisWord(inverted[0]) + " " + AxisWord(inverted[1])));
            if (inverted[2] || inverted[3]) lines.Add(new JsmSettingLine("RIGHT_STICK_AXIS", AxisWord(inverted[2]) + " " + AxisWord(inverted[3])));
            return JsmSettingRead.Exact(lines);
        }

        // The app does not save the default (not inverted).
        private static bool WriteStickAxes(JObject settings, bool[] inverted)
        {
            bool changed = false;
            for (int i = 0; i < stickAxisKeys.Length; i++)
            {
                if (inverted[i])
                {
                    changed |= SetBool(settings, stickAxisKeys[i], true, false);
                }
                else if (settings[stickAxisKeys[i]] != null)
                {
                    settings.Remove(stickAxisKeys[i]);
                    changed = true;
                }
            }

            return changed;
        }

        private static void MergeStickAxes(UniversalProfile model, JsmScriptState state, JsmMergeReport report)
        {
            string[] keys = { "LEFT_STICK_AXIS", "RIGHT_STICK_AXIS", "STICK_AXIS_X", "STICK_AXIS_Y" };
            if (!keys.Any(key => state.Settings.TryGetExplicit(key, JsmButton.NONE, out _)))
            {
                ResetIfLineGone(model, StickAxisProjection, report, settings => WriteStickAxes(settings, new bool[4]),
                    "LEFT_STICK_AXIS = STANDARD STANDARD, RIGHT_STICK_AXIS = STANDARD STANDARD");
                return;
            }

            JsmValue left = state.Settings.Get("LEFT_STICK_AXIS"), right = state.Settings.Get("RIGHT_STICK_AXIS");
            bool[] inverted =
            {
                left != null && left.Axis.First < 0, left != null && left.Axis.Second < 0,
                right != null && right.Axis.First < 0, right != null && right.Axis.Second < 0,
            };
            if (WriteStickAxes(Settings(model), inverted))
            {
                string first = keys.First(key => state.Settings.TryGetExplicit(key, JsmButton.NONE, out _));
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, first, null,
                    "left " + AxisWord(inverted[0]) + " " + AxisWord(inverted[1]) + ", right " + AxisWord(inverted[2]) + " " + AxisWord(inverted[3]),
                    0, LineOf(state, first)));
            }
        }

        // ---- CONTROLLER_ORIENTATION ---------------------------------------------------------------
        //
        // JoyShock.cpp 1106-1131: LEFT turns the stick a quarter turn one way, RIGHT the other, BACKWARD half a turn.
        // JOYCON_SIDEWAYS is the FORWARD of the app (see StickActions.ControllerOrientationChoice), kept in the profile.
        private static readonly string[][] orientationNames =
        {
            new[] { "FORWARD", "Forward" }, new[] { "LEFT", "Left" }, new[] { "RIGHT", "Right" },
            new[] { "BACKWARD", "Backward" }, new[] { "JOYCON_SIDEWAYS", "JoyconSideways" },
        };

        private static JsmSettingRead ReadOrientation(JObject settings)
        {
            if (!TryText(settings, "ControllerOrientation", "Forward", out string stored)) return Unreadable("ControllerOrientation");
            string[] known = orientationNames.FirstOrDefault(pair => string.Equals(pair[1], stored, StringComparison.OrdinalIgnoreCase));
            if (known == null) return Unreadable("ControllerOrientation");
            return known[0] == "FORWARD" ? JsmSettingRead.Default : JsmSettingRead.Exact(new JsmSettingLine("CONTROLLER_ORIENTATION", known[0]));
        }

        private static bool WriteOrientation(JObject settings, string textName)
        {
            string[] known = orientationNames.FirstOrDefault(pair => pair[0] == textName) ?? orientationNames[0];
            if (known[0] == "FORWARD")
            {
                if (settings["ControllerOrientation"] == null) return false;
                settings.Remove("ControllerOrientation");
                return true;
            }

            return SetText(settings, "ControllerOrientation", known[1], "Forward");
        }

        private static void MergeOrientation(UniversalProfile model, JsmScriptState state, JsmMergeReport report)
        {
            if (!state.Settings.TryGetExplicit("CONTROLLER_ORIENTATION", JsmButton.NONE, out _))
            {
                ResetIfLineGone(model, OrientationProjection, report, settings => WriteOrientation(settings, "FORWARD"), "CONTROLLER_ORIENTATION = FORWARD");
                return;
            }

            string name = state.Settings.Get("CONTROLLER_ORIENTATION")?.Name ?? "FORWARD";
            if (WriteOrientation(Settings(model), name))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "CONTROLLER_ORIENTATION", null, name, 0, LineOf(state, "CONTROLLER_ORIENTATION")));
            }
        }

        // ---- LIGHT_BAR ----------------------------------------------------------------------------

        private static void MergeLightBar(UniversalProfile model, JsmScriptState state, JsmMergeReport report)
        {
            if (!state.Settings.TryGetExplicit("LIGHT_BAR", JsmButton.NONE, out JsmValue value))
            {
                ResetIfLineGone(model, LightBarProjection, report, settings => WriteLightBar(LightBar(settings), 255, 255, 255),
                    "LIGHT_BAR = xFFFFFF");
                return;
            }

            if (WriteLightBar(LightBar(Settings(model)), value.Color.Red, value.Color.Green, value.Color.Blue))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "LIGHT_BAR", null,
                    value.Format(), 0, LineOf(state, "LIGHT_BAR")));
            }
        }

        private static JObject LightBar(JObject settings)
        {
            if (!(settings["LightbarSettings"] is JObject lightbar))
            {
                lightbar = new JObject();
                settings["LightbarSettings"] = lightbar;
            }

            return lightbar;
        }

        // A solid colour: Mode and SolidColor, both written once anything differs.
        private static bool WriteLightBar(JObject lightbar, byte red, byte green, byte blue)
        {
            if (TryText(lightbar, "Mode", "SolidColor", out string mode) && mode == "SolidColor" &&
                TryColor(lightbar, out byte currentRed, out byte currentGreen, out byte currentBlue) &&
                currentRed == red && currentGreen == green && currentBlue == blue)
            {
                return false;
            }

            bool changed = Set(lightbar, "Mode", "SolidColor");
            changed |= Set(lightbar, "SolidColor", new JObject { ["red"] = red, ["green"] = green, ["blue"] = blue });
            return changed;
        }

        // No light bar settings: nothing of the profile's own to say, JSM's default stands.
        private static JsmSettingRead ReadLightBar(JObject settings)
        {
            if (!(settings["LightbarSettings"] is JObject lightbar))
            {
                return JsmSettingRead.Default;
            }

            if (!TryText(lightbar, "Mode", "SolidColor", out string mode)) return Unreadable("LightbarSettings.Mode");
            if (mode != "SolidColor")
            {
                return JsmSettingRead.UiOnly("the light bar mode is " + mode + "; LIGHT_BAR sets one solid colour", false);
            }

            if (!TryColor(lightbar, out byte red, out byte green, out byte blue)) return Unreadable("LightbarSettings.SolidColor");
            string why = Trial(lightbar, copy => WriteLightBar(copy, red, green, blue));
            if (why != null)
            {
                return JsmSettingRead.UiOnly(why, false);
            }

            return red == 255 && green == 255 && blue == 255
                ? JsmSettingRead.Default
                : JsmSettingRead.Exact(new JsmSettingLine("LIGHT_BAR", Sync.JsmFormat.Color(red, green, blue)));
        }

        // The colour as DS4Color stores it; a missing SolidColor is DS4Color's default, black.
        private static bool TryColor(JObject lightbar, out byte red, out byte green, out byte blue)
        {
            red = green = blue = 0;
            JToken token = lightbar["SolidColor"];
            if (token == null || token.Type == JTokenType.Null)
            {
                return true;
            }

            if (!(token is JObject color))
            {
                return false;
            }

            return TryChannel(color, "red", out red) && TryChannel(color, "green", out green) && TryChannel(color, "blue", out blue);
        }

        private static bool TryChannel(JObject color, string key, out byte value)
        {
            value = 0;
            JToken token = color[key];
            if (token == null || token.Type == JTokenType.Null) return true;
            if (token.Type != JTokenType.Integer) return false;
            long channel = token.Value<long>();
            if (channel < 0 || channel > 255) return false;
            value = (byte)channel;
            return true;
        }

        // ---- shared -------------------------------------------------------------------------------

        // A projection with no line that reads Exact goes back to JSM's default,
        // reported as a Reset. Default and UiOnly projections with no line are left alone.
        private static void ResetIfLineGone(UniversalProfile model, string projection, JsmMergeReport report,
            Func<JObject, bool> writeDefault, string defaultText)
        {
            JsmSettingRead read = Read(model).Single(entry => entry.Projection == projection).Read;
            if (read.Kind != JsmReadKind.Exact)
            {
                return;
            }

            if (writeDefault(Settings(model)))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Reset, projection, null,
                    "its line is gone: back to JoyShockMapper's default (" + defaultText + ")"));
            }
        }

        private static void ReportChordedCalibration(JsmScriptState state, List<JsmDiagnostic> diagnostics)
        {
            foreach (string key in new[] { "REAL_WORLD_CALIBRATION", "IN_GAME_SENS" })
            {
                foreach (JsmButton chord in state.Settings.ChordsOf(key))
                {
                    if (state.Origins.TryGetSetting(key, chord, out JsmOrigin origin))
                    {
                        diagnostics.Add(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.ChordedCalibration,
                            origin.Span, null, null, key).WithLine(origin.Line).WithFile(origin.File));
                    }
                }
            }
        }

        private static JsmSettingRead Unreadable(string key)
        {
            return JsmSettingRead.UiOnly(key + " is stored in a form the text cannot describe", false);
        }

        // Runs a write on a copy: null when it changes nothing, otherwise why.
        private static string Trial(JObject settings, Func<JObject, bool> write)
        {
            JObject copy = (JObject)settings.DeepClone();
            write(copy);
            if (JToken.DeepEquals(copy, settings))
            {
                return null;
            }

            string key = copy.Properties().Select(property => property.Name)
                .Concat(settings.Properties().Select(property => property.Name))
                .Distinct()
                .FirstOrDefault(name => !JToken.DeepEquals(copy[name], settings[name]));
            return "writing it back would change " + (key ?? "the profile settings") + " (" + Show(settings[key]) + " to " + Show(copy[key]) + ")";
        }

        private static string Show(JToken token)
        {
            return token == null ? "missing" : token.ToString(Newtonsoft.Json.Formatting.None);
        }

        private static JObject Settings(UniversalProfile model)
        {
            if (model.ProfileSettings == null)
            {
                model.ProfileSettings = new JObject();
            }

            return model.ProfileSettings;
        }

        private static bool TryNumber(JObject obj, string key, out double value)
        {
            JToken token = obj[key];
            value = 0.0;
            if (token == null || (token.Type != JTokenType.Integer && token.Type != JTokenType.Float)) return false;
            value = token.Value<double>();
            return true;
        }

        private static bool TryBool(JObject obj, string key, bool fallback, out bool value)
        {
            JToken token = obj[key];
            value = fallback;
            if (token == null || token.Type == JTokenType.Null) return true;
            if (token.Type != JTokenType.Boolean) return false;
            value = token.Value<bool>();
            return true;
        }

        private static bool TryText(JObject obj, string key, string fallback, out string value)
        {
            JToken token = obj[key];
            value = fallback;
            if (token == null || token.Type == JTokenType.Null) return true;
            if (token.Type != JTokenType.String) return false;
            value = token.Value<string>();
            return true;
        }

        // A number key is written unless it already holds the value (no app default applies: the
        // loader works missing calibration out from the actions).
        private static bool SetNumber(JObject obj, string key, double value)
        {
            return TryNumber(obj, key, out double current) && current == value ? false : Set(obj, key, value);
        }

        private static bool SetBool(JObject obj, string key, bool value, bool fallback)
        {
            return TryBool(obj, key, fallback, out bool current) && current == value ? false : Set(obj, key, value);
        }

        private static bool SetText(JObject obj, string key, string value, string fallback)
        {
            return TryText(obj, key, fallback, out string current) && current == value ? false : Set(obj, key, value);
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

        private static double Number(JsmValue value, double fallback)
        {
            return value == null ? fallback : value.X;
        }

        private static int LineOf(JsmScriptState state, string key)
        {
            return state.Origins.TryGetSetting(key, JsmButton.NONE, out JsmOrigin origin) ? origin.Line : 0;
        }
    }
}

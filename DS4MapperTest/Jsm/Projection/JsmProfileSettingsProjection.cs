using DS4MapperTest.Common;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    internal static class JsmProfileSettingsProjection
    {
        // The Implemented commands this projection applies (each Implemented command has one consumer).
        internal static readonly string[] ImplementedCommands =
        {
            "REAL_WORLD_CALIBRATION", "IN_GAME_SENS", "VIRTUAL_CONTROLLER", "LIGHT_BAR",
        };

        public static void Merge(UniversalProfile model, JsmScriptState state, JsmMergeReport report,
            List<JsmDiagnostic> diagnostics)
        {
            MergeCalibration(model, state, report);
            MergeVirtualController(model, state, report);
            MergeLightBar(model, state, report);
            ReportChordedCalibration(state, diagnostics);
        }

        private static void MergeCalibration(UniversalProfile model, JsmScriptState state, JsmMergeReport report)
        {
            double rwc = Number(state.Settings.Get("REAL_WORLD_CALIBRATION"), 40.0);
            double inGameSens = Number(state.Settings.Get("IN_GAME_SENS"), 1.0);
            bool hasRwc = state.Settings.TryGetExplicit("REAL_WORLD_CALIBRATION", JsmButton.NONE, out _);
            bool hasSens = state.Settings.TryGetExplicit("IN_GAME_SENS", JsmButton.NONE, out _);
            if (!hasRwc && !hasSens)
            {
                return;
            }

            JObject settings = Settings(model);
            bool changed = false;
            changed |= Set(settings, "CalibRwc", rwc);
            changed |= Set(settings, "CalibInGameSens", inGameSens);
            changed |= Set(settings, "CalibCounts", inGameSens == 0.0 ? 0.0 : rwc * 360.0 / inGameSens);
            changed |= Set(settings, "CalibMode", "RwcMode");
            GameCalibPreset preset = GameCalibPreset.MatchByRwc(rwc) ?? GameCalibPreset.Custom;
            changed |= Set(settings, "CalibPreset", preset.Name);
            if (changed)
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "Calibration", null,
                    "updated profile-wide real-world calibration and in-game sensitivity", 0,
                    LineOf(state, hasRwc ? "REAL_WORLD_CALIBRATION" : "IN_GAME_SENS")));
            }
        }

        private static void MergeVirtualController(UniversalProfile model, JsmScriptState state, JsmMergeReport report)
        {
            bool hasLine = state.Origins.TryGetSetting("VIRTUAL_CONTROLLER", JsmButton.NONE, out _);
            if (!hasLine)
            {
                return;
            }

            JObject settings = Settings(model);
            JObject output = settings["OutputGamepadSettings"] as JObject ?? new JObject();
            string name = state.VirtualController.ToString();
            string before = output.ToString(Newtonsoft.Json.Formatting.None);
            if (name == "NONE")
            {
                output["Enabled"] = false;
            }
            else
            {
                output["Enabled"] = true;
                output["OutputGamepad"] = name == "DS4" ? "DualShock4" : "Xbox360";
            }
            settings.Remove("OutputGamepadSettings");
            settings.Add("OutputGamepadSettings", output);

            if (before != output.ToString(Newtonsoft.Json.Formatting.None))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "VIRTUAL_CONTROLLER", null,
                    name, 0, LineOf(state, "VIRTUAL_CONTROLLER")));
            }
        }

        private static void MergeLightBar(UniversalProfile model, JsmScriptState state, JsmMergeReport report)
        {
            if (!state.Settings.TryGetExplicit("LIGHT_BAR", JsmButton.NONE, out JsmValue value))
            {
                return;
            }

            JObject lightbar = Settings(model)["LightbarSettings"] as JObject ?? new JObject();
            Settings(model)["LightbarSettings"] = lightbar;
            string before = lightbar.ToString(Newtonsoft.Json.Formatting.None);
            lightbar["Mode"] = "SolidColor";
            lightbar["SolidColor"] = new JObject
            {
                ["red"] = value.Color.Red,
                ["green"] = value.Color.Green,
                ["blue"] = value.Color.Blue,
            };

            if (before != lightbar.ToString(Newtonsoft.Json.Formatting.None))
            {
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, "LIGHT_BAR", null,
                    value.Format(), 0, LineOf(state, "LIGHT_BAR")));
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

        private static JObject Settings(UniversalProfile model)
        {
            if (model.ProfileSettings == null)
            {
                model.ProfileSettings = new JObject();
            }

            return model.ProfileSettings;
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

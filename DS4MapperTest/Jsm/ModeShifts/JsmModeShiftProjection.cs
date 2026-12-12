using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.ModeShifts
{
    // "BUTTON,SETTING = value" lines other than the gyro sensitivity ones (those are the gyro's Button Sensitivity Override): the profile's
    // ModeShifts, one entry per button with a line for each setting it changes. The text owns the whole list: it writes every shift the
    // model holds, and merging the text back gives the same list.
    //
    //   ProfileSettings["ModeShifts"] = [ { "Button": "R", "Lines": [ { "Command": "STICK_SENS", "Value": "720" } ] } ]
    internal static class JsmModeShiftProjection
    {
        internal const string ProjectionName = "Mode shifts";
        internal const string SettingsKey = "ModeShifts";

        // Every line this projection can write.
        internal static IEnumerable<JsmEntryKey> Keys() =>
            JsmChordProjection.ChordButtons.SelectMany(chord => JsmModeShiftSettings.All
                .Select(setting => new JsmEntryKey(setting.Command, new JsmChord(JsmChordKind.Chord, chord.Button))));

        // ---- model to text ---------------------------------------------------------------------------

        internal static JsmSettingRead Read(UniversalProfile model)
        {
            if (!(model.ProfileSettings?[SettingsKey] is JArray shifts) || shifts.Count == 0) return JsmSettingRead.Default;
            List<JsmSettingLine> lines = new List<JsmSettingLine>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (JToken token in shifts)
            {
                string button = (string)token?["Button"];
                JsmButtonTarget target = button == null ? null : JsmButtonMap.ForName(button).FirstOrDefault(item => item.ActivationCode != null);
                if (target == null) return JsmSettingRead.UiOnly("a mode shift holds the button " + (button ?? "(none)") + ", which JoyShockMapper cannot name for a mode shift", false);
                foreach (JToken lineToken in token["Lines"] as JArray ?? new JArray())
                {
                    string command = (string)lineToken?["Command"];
                    string value = (string)lineToken?["Value"];
                    if (command == null || !JsmModeShiftSettings.IsSupported(command) || JsmModeShiftSettings.Parse(command, value) == null)
                    {
                        return JsmSettingRead.UiOnly("the mode shift of " + button + " has " + command + " = " + value + ", which JoyShockMapper cannot say", false);
                    }

                    // One line per button and setting: a later one replaces an earlier one in the text.
                    if (!seen.Add(button + "," + command)) return JsmSettingRead.UiOnly("the mode shift of " + button + " changes " + command + " twice", false);
                    lines.Add(new JsmSettingLine(target.Name + "," + command, value.Trim()));
                }
            }

            return lines.Count == 0 ? JsmSettingRead.Default : JsmSettingRead.Exact(lines);
        }

        // The part of the model this owns, for the generator's self check.
        internal static JToken Region(UniversalProfile model)
        {
            return model.ProfileSettings?[SettingsKey] is JArray shifts && shifts.Count > 0 ? shifts.DeepClone() : JValue.CreateNull();
        }

        // ---- text to model ---------------------------------------------------------------------------

        private sealed class ShiftLine
        {
            public JsmButton Chord;
            public string Command;
            public string Value;
            public JsmOrigin Origin;
        }

        // Runs with the settings merge. 'before' is what the model said before, so a list the text cannot say is kept.
        internal static void Merge(UniversalProfile model, JsmScriptState state, JsmSettingRead before, JsmMergeReport report, List<JsmDiagnostic> diagnostics)
        {
            List<ShiftLine> lines = new List<ShiftLine>();
            foreach (string key in state.Settings.Keys.Where(item => item == JsmSettingKeys.GyroButton || JsmModeShiftSettings.IsSupported(item)).OrderBy(item => item, StringComparer.Ordinal))
            {
                foreach (JsmButton chord in state.Settings.ChordsOf(key).Where(chord => chord != JsmButton.NONE))
                {
                    if (!state.Settings.TryGetExplicit(key, chord, out JsmValue value) || !state.Origins.TryGetSetting(key, chord, out JsmOrigin origin)) continue;
                    if (!JsmChordProjection.IsChordButton(chord))
                    {
                        NotMerged(report, diagnostics, chord, key, origin, "not a button that can hold a mode shift", "This button cannot hold a mode shift in the app yet.");
                        continue;
                    }

                    // GYRO_ON and GYRO_OFF share one variable; the value says which of them the line used.
                    string command = key == JsmSettingKeys.GyroButton ? value.Name : key;
                    if (command == null || JsmModeShiftSettings.Parse(command, value.Text) == null)
                    {
                        NotMerged(report, diagnostics, chord, command ?? key, origin, "the app cannot apply this value", "The app cannot apply this value while a button is held.");
                        continue;
                    }

                    lines.Add(new ShiftLine { Chord = chord, Command = command, Value = value.Text.Trim(), Origin = origin });
                }
            }

            JObject settings = model.ProfileSettings ?? (model.ProfileSettings = new JObject());
            if (lines.Count == 0)
            {
                // The text's list goes when its last line goes; a list the text cannot say stays.
                if (before.Kind == JsmReadKind.Exact && settings.Remove(SettingsKey))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Reset, ProjectionName, null, "its lines are gone: the mode shifts are removed"));
                }

                return;
            }

            // One shift per button, in the order of each button's first line; its lines in the order of the text.
            JArray list = new JArray();
            foreach (IGrouping<JsmButton, ShiftLine> group in lines.GroupBy(line => line.Chord).OrderBy(group => group.Min(line => line.Origin.Line)).ThenBy(group => group.Key))
            {
                JArray shiftLines = new JArray(group.OrderBy(line => line.Origin.Line).Select(line =>
                    new JObject { ["Command"] = line.Command, ["Value"] = line.Value }));
                list.Add(new JObject { ["Button"] = JsmButtons.NameOf(group.Key), ["Lines"] = shiftLines });
            }

            if (settings[SettingsKey] != null && JToken.DeepEquals(settings[SettingsKey], list)) return;
            settings[SettingsKey] = list;
            report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, ProjectionName, null,
                string.Join("; ", list.Select(shift => (string)shift["Button"] + ": " + string.Join(", ", ((JArray)shift["Lines"]).Select(line => (string)line["Command"] + " = " + (string)line["Value"])))),
                0, lines.Min(line => line.Origin.Line)));
        }

        private static void NotMerged(JsmMergeReport report, List<JsmDiagnostic> diagnostics, JsmButton chord, string key, JsmOrigin origin, string why, string message)
        {
            report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, JsmButtons.NameOf(chord) + "," + key, null, why, 0, origin.Line));
            diagnostics.Add(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Inert, origin.Span, message).WithLine(origin.Line).WithFile(origin.File));
        }
    }
}

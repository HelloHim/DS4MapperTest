using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DS4MapperTest.Jsm.Sync
{
    // Where a projection's lines go in the generated text (JSM_PLAN.md 8.3 step 3): settings by
    // category, then bindings. VIRTUAL_CONTROLLER comes first, so X_* bindings never precede it.
    internal enum JsmExportSection
    {
        Output,
        Calibration,
        Gyro,
        Timing,
        Bindings,
    }

    // What one projection says about a model for the generator.
    internal sealed class JsmExportRead
    {
        public JsmReadKind Kind { get; }
        public IReadOnlyList<JsmSettingLine> Lines { get; }
        public IReadOnlyList<JsmUiOnlyReason> Reasons { get; }

        // UI only content kept next to an Exact binding (Split's residue notes).
        public IReadOnlyList<JsmUiOnlyReason> ResidueNotes { get; }

        // A binding whose input holds an action of another kind: the step that will read it.
        public int BlockedStep { get; }

        // A binding's value, for the timing lines.
        public JsmButtonSlot Value { get; }

        public JsmExportRead(JsmReadKind kind, IReadOnlyList<JsmSettingLine> lines, IReadOnlyList<JsmUiOnlyReason> reasons,
            IReadOnlyList<JsmUiOnlyReason> residueNotes = null, int blockedStep = 0, JsmButtonSlot value = null)
        {
            Kind = kind;
            Lines = lines ?? Array.Empty<JsmSettingLine>();
            Reasons = reasons ?? Array.Empty<JsmUiOnlyReason>();
            ResidueNotes = residueNotes ?? Array.Empty<JsmUiOnlyReason>();
            BlockedStep = blockedStep;
            Value = value;
        }

        public static JsmExportRead From(JsmSettingRead read)
        {
            return new JsmExportRead(read.Kind, read.Lines, read.Reasons);
        }

        public static JsmExportRead UiOnly(string reason, bool affectsFeel)
        {
            return new JsmExportRead(JsmReadKind.UiOnly, null, new[] { new JsmUiOnlyReason(string.Empty, reason, affectsFeel) });
        }

        public string Reason => string.Join("; ", Reasons.Select(reason => reason.ToString()));
    }

    // One projection as the generator sees it: its read, and the part of the model it owns (the
    // self check blames the projections whose part changed when the text was merged back).
    internal sealed class JsmExportProjection
    {
        public string Name { get; }
        public string Feature { get; }
        public string Location { get; }
        public JsmExportSection Section { get; }
        public Func<UniversalProfile, JsmExportRead> Read { get; }
        public Func<UniversalProfile, JToken> Region { get; }

        public JsmExportProjection(string name, string feature, string location, JsmExportSection section,
            Func<UniversalProfile, JsmExportRead> read, Func<UniversalProfile, JToken> region)
        {
            Name = name;
            Feature = feature;
            Location = location;
            Section = section;
            Read = read;
            Region = region;
        }

        // The same projection with another read: the test seam for the self check's mutation control.
        public JsmExportProjection WithRead(Func<UniversalProfile, JsmExportRead> read)
        {
            return new JsmExportProjection(Name, Feature, Location, Section, read, Region);
        }

        public override string ToString() => Name;
    }

    // Generates official JSM text from a profile (JSM_PLAN.md 8.3, Step 7). Pure and deterministic:
    // the model is never changed, the same model always gives the same text and report, and nothing
    // throws (a failure is JSM0700 in the report, with empty text).
    //
    // Every projection is read against the model: Default (nothing to write), Exact (lines written),
    // UiOnly (no line; listed in the report). The text is then checked by running it: parse,
    // interpret, merge back onto the same model (JsmMergeCompiler), compare (JsmModelEquivalence). A
    // line the interpreter or the merge would flag (Error or Warning, rejected, inert) and a projection
    // whose part of the model changed are demoted to UiOnly and the check runs again, at most
    // MaxSelfCheckPasses times. In normal operation it finds nothing.
    //
    // There is no regeneration (principle 3, 8.1): TryGenerateInitialText refuses a profile that
    // already has stored text, and ExportToFile only writes a file.
    public static class JsmExporter
    {
        public const int MaxSelfCheckPasses = 5;

        private const string NewLine = "\r\n";

        private static readonly string[] timingCommands = { "HOLD_PRESS_TIME", "TURBO_PERIOD", "SIM_PRESS_WINDOW", "DBL_PRESS_WINDOW" };

        public static (string Text, JsmGenerationReport Report) Generate(UniversalProfile model)
        {
            return Generate(model, null);
        }

        // 'intercept' may replace any projection before generation (tests only).
        internal static (string Text, JsmGenerationReport Report) Generate(UniversalProfile model,
            Func<JsmExportProjection, JsmExportProjection> intercept)
        {
            try
            {
                if (model == null)
                {
                    return (string.Empty, Failed("there is no profile", Array.Empty<JsmUiOnlyItem>(), 0));
                }

                return GenerateCore(model.Clone(), intercept);
            }
            catch (Exception exception)
            {
                return (string.Empty, Failed("internal error: " + exception.GetType().Name + ": " + exception.Message,
                    Array.Empty<JsmUiOnlyItem>(), 0));
            }
        }

        // True when the profile already has JSM text (ExtensionData["jsm"].text, JSM_PLAN.md 8.1).
        public static bool HasStoredText(UniversalProfile model)
        {
            return model?.ExtensionData?["jsm"] is JObject jsm && jsm["text"] != null;
        }

        // First open of the JSM view (8.3): text for a profile that has none. False, with no text and
        // no report, for a profile that already has stored text: that text is never regenerated.
        public static bool TryGenerateInitialText(UniversalProfile model, out string text, out JsmGenerationReport report)
        {
            text = null;
            report = null;
            if (HasStoredText(model))
            {
                return false;
            }

            (text, report) = Generate(model);
            return report.Succeeded;
        }

        // Read only export of the current profile to a .txt file (UTF-8, no BOM). Neither the
        // profile nor its stored text is touched. Nothing is written when generation fails.
        public static JsmGenerationReport ExportToFile(UniversalProfile model, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A file path is needed.", nameof(path));
            (string text, JsmGenerationReport report) = Generate(model);
            if (report.Succeeded)
            {
                File.WriteAllText(path, text, new UTF8Encoding(false));
            }

            return report;
        }

        // ---- generation ---------------------------------------------------------------------------

        private static (string, JsmGenerationReport) GenerateCore(UniversalProfile model,
            Func<JsmExportProjection, JsmExportProjection> intercept)
        {
            JsmTimingSettings consensus = JsmMergeCompiler.Consensus(model);
            List<JsmExportProjection> projections = Projections(consensus)
                .Select(projection => intercept == null ? projection : intercept(projection) ?? projection)
                .ToList();
            Dictionary<string, JsmExportRead> reads = projections.ToDictionary(projection => projection.Name,
                projection => SafeRead(projection, model), StringComparer.Ordinal);
            JObject original = Json(model);

            List<JsmUiOnlyItem> demoted = new List<JsmUiOnlyItem>();
            HashSet<string> demotedNames = new HashSet<string>(StringComparer.Ordinal);
            string lastProblem = null;
            for (int pass = 1; pass <= MaxSelfCheckPasses; pass++)
            {
                Composition composition = Compose(model, projections, reads, demotedNames, consensus);
                JsmDocument document = JsmDocument.Parse(composition.Text, JsmCommandTable.Default);
                JsmInterpretResult run = JsmInterpreter.Run(document, null, null);
                JsmMergeResult merged = JsmMergeCompiler.Merge(model, run.State);

                List<(JsmExportProjection Owner, string Why)> flagged = Flagged(composition, document, run, merged, out string unowned);
                if (unowned != null)
                {
                    return (string.Empty, Failed(unowned, demoted, pass));
                }

                if (flagged.Count > 0)
                {
                    foreach ((JsmExportProjection owner, string why) in flagged)
                    {
                        Demote(owner, why, demoted, demotedNames);
                    }

                    lastProblem = flagged[0].Why;
                    continue;
                }

                if (!merged.Succeeded)
                {
                    return (string.Empty, Failed("the generated text does not merge back: " +
                        string.Join("; ", merged.Diagnostics.Select(diagnostic => diagnostic.Message)), demoted, pass));
                }

                UniversalProfile after = merged.Model;
                if (JsmModelEquivalence.AreEquivalent(Json(after), original))
                {
                    JsmGenerationReport report = BuildReport(model, projections, reads, demotedNames, demoted,
                        composition.LinesWritten, pass);
                    return (composition.Text, report);
                }

                lastProblem = "merging the text back changes " + JsmModelEquivalence.FirstDifference(Json(after), original);
                List<JsmExportProjection> responsible = projections
                    .Where(projection => composition.Written.Contains(projection.Name))
                    .Where(projection => !JsmModelEquivalence.AreEquivalent(SafeRegion(projection, after), SafeRegion(projection, model)))
                    .ToList();
                if (responsible.Count == 0)
                {
                    return (string.Empty, Failed(lastProblem + "; no written line is responsible", demoted, pass));
                }

                foreach (JsmExportProjection projection in responsible)
                {
                    string where = JsmModelEquivalence.FirstDifference(SafeRegion(projection, after), SafeRegion(projection, model));
                    Demote(projection, "does not round trip: merging its line back changes " + where, demoted, demotedNames);
                }
            }

            return (string.Empty, Failed("the text still does not round trip after " + MaxSelfCheckPasses +
                " self check passes: " + lastProblem, demoted, MaxSelfCheckPasses));
        }

        private static void Demote(JsmExportProjection projection, string why, List<JsmUiOnlyItem> demoted, HashSet<string> names)
        {
            if (names.Add(projection.Name))
            {
                demoted.Add(new JsmUiOnlyItem(projection.Feature, projection.Location, why, true));
            }
        }

        private static JsmGenerationReport Failed(string why, IReadOnlyList<JsmUiOnlyItem> demoted, int passes)
        {
            JsmDiagnostic failure = JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.InternalError, new JsmSpan(0, 0),
                "JSM text could not be generated: " + why);
            return new JsmGenerationReport(0, Array.Empty<JsmUiOnlyItem>(), demoted.ToList(), Array.Empty<JsmUiOnlyItem>(),
                new[] { failure }, passes);
        }

        private static JsmExportRead SafeRead(JsmExportProjection projection, UniversalProfile model)
        {
            try
            {
                return projection.Read(model) ?? JsmExportRead.UiOnly("no read", false);
            }
            catch (Exception exception)
            {
                return JsmExportRead.UiOnly("the model cannot be read here (" + exception.GetType().Name + ": " + exception.Message + ")", false);
            }
        }

        private static JToken SafeRegion(JsmExportProjection projection, UniversalProfile model)
        {
            try
            {
                return projection.Region?.Invoke(model) ?? JValue.CreateNull();
            }
            catch (Exception exception)
            {
                return new JValue("unreadable: " + exception.GetType().Name);
            }
        }

        private static JObject Json(UniversalProfile model)
        {
            return JObject.Parse(UniversalProfileSerializer.Serialize(model));
        }

        // ---- the projections ----------------------------------------------------------------------

        private static IEnumerable<JsmExportProjection> Projections(JsmTimingSettings consensus)
        {
            foreach (string name in JsmProfileSettingsProjection.Projections)
            {
                string projection = name;
                yield return new JsmExportProjection(projection, projection, SettingsLocation(projection),
                    projection == JsmProfileSettingsProjection.CalibrationProjection ? JsmExportSection.Calibration : JsmExportSection.Output,
                    model => JsmExportRead.From(JsmProfileSettingsProjection.Read(model).Single(read => read.Projection == projection).Read),
                    model => JsmProfileSettingsProjection.Region(model, projection));
            }

            foreach (string name in JsmGyroProjection.Groups)
            {
                string group = name;
                yield return new JsmExportProjection(group, group, "Gyroscope GyroMouseAction (set 0, layer 0): " +
                    string.Join(", ", JsmGyroProjection.OwnedKeys[group]), JsmExportSection.Gyro,
                    model => JsmExportRead.From(JsmGyroProjection.Read(model).Reads.Single(read => read.Group == group).Read),
                    model => JsmGyroProjection.Region(model, group));
            }

            // The timing lines follow from the written bindings (Compose); they own no model part.
            foreach (string command in timingCommands)
            {
                yield return new JsmExportProjection(command, command, "the time of every exact binding func",
                    JsmExportSection.Timing, model => new JsmExportRead(JsmReadKind.Default, null, null), null);
            }

            foreach (JsmButtonTarget target in JsmButtonMap.Targets.OrderBy(target => (int)target.Button))
            {
                JsmButtonTarget button = target;
                yield return new JsmExportProjection(button.Name, "Button " + button.Name, ButtonLocation(button),
                    JsmExportSection.Bindings, model => ReadButton(model, button, consensus),
                    model => JsmMergeCompiler.SlotSnapshot(model, button.Button));
            }
        }

        private static JsmExportRead ReadButton(UniversalProfile model, JsmButtonTarget target, JsmTimingSettings consensus)
        {
            JsmButtonRead read = JsmMergeCompiler.Read(model, target.Button, consensus);
            if (read.Kind != JsmReadKind.Exact)
            {
                return new JsmExportRead(read.Kind, null, read.Reasons, null, read.BlockedStep);
            }

            if (!JsmBindingFormatter.TryFormat(read.Value, read.Timing, out string baseText, out string doubleText))
            {
                return JsmExportRead.UiOnly("the binding has no JoyShockMapper spelling that reads back as itself", true);
            }

            List<JsmSettingLine> lines = new List<JsmSettingLine>();
            if (baseText != null) lines.Add(new JsmSettingLine(target.Name, baseText));
            if (doubleText != null) lines.Add(new JsmSettingLine(target.Name + "," + target.Name, doubleText));
            return new JsmExportRead(lines.Count == 0 ? JsmReadKind.Default : JsmReadKind.Exact, lines, null, read.ResidueNotes, 0, read.Value);
        }

        private static string SettingsLocation(string projection)
        {
            switch (projection)
            {
                case JsmProfileSettingsProjection.VirtualControllerProjection: return "ProfileSettings.OutputGamepadSettings";
                case JsmProfileSettingsProjection.LightBarProjection: return "ProfileSettings.LightbarSettings";
                default: return "ProfileSettings.CalibRwc, CalibInGameSens, CalibCounts, CalibMode, CalibPreset";
            }
        }

        private static string ButtonLocation(JsmButtonTarget target)
        {
            switch (target.Kind)
            {
                case JsmSlotKind.DPadDirection: return "set 0, layer 0: DPadAction Bindings." + target.Direction;
                case JsmSlotKind.StickDirection: return "set 0, layer 0: " + target.Inputs[0] + " StickPadAction Bindings." + target.Direction;
                case JsmSlotKind.TriggerSoftPull: return "set 0, layer 0: " + target.Inputs[0] + " soft pull";
                case JsmSlotKind.TriggerFullPull: return "set 0, layer 0: " + target.Inputs[0] + " full pull (or " + target.Inputs[1] + ")";
                default: return "set 0, layer 0: " + string.Join(" and ", target.Inputs);
            }
        }

        // ---- the text -----------------------------------------------------------------------------

        private sealed class Composition
        {
            public string Text { get; set; }
            public int LinesWritten { get; set; }

            // Line number (one based) -> the projection that wrote it.
            public Dictionary<int, JsmExportProjection> Owners { get; } = new Dictionary<int, JsmExportProjection>();

            public HashSet<string> Written { get; } = new HashSet<string>(StringComparer.Ordinal);
        }

        private static Composition Compose(UniversalProfile model, List<JsmExportProjection> projections,
            Dictionary<string, JsmExportRead> reads, HashSet<string> demoted, JsmTimingSettings consensus)
        {
            Composition composition = new Composition();
            List<string> lines = new List<string>();
            string name = Sanitise(model.DisplayName);
            lines.Add("# JoyShockMapper text generated from the profile \"" + name + "\".");
            lines.Add("# Only what JoyShockMapper can say exactly is written; everything else stays in the app.");
            lines.Add("# The generation report lists what was left out and why.");
            lines.Add("RESET_MAPPINGS");

            bool Writes(JsmExportProjection projection) =>
                !demoted.Contains(projection.Name) && reads[projection.Name].Kind == JsmReadKind.Exact;

            // Timing: the consensus value, when it is not JoyShockMapper's default and a written binding
            // uses it (JSM_PLAN.md 8.6(a)).
            List<JsmButtonSlot> written = projections
                .Where(projection => projection.Section == JsmExportSection.Bindings && Writes(projection))
                .Select(projection => reads[projection.Name].Value)
                .Where(value => value != null)
                .ToList();
            Dictionary<string, JsmSettingLine> timing = TimingLines(consensus, written);

            foreach (JsmExportSection section in new[] { JsmExportSection.Output, JsmExportSection.Calibration, JsmExportSection.Gyro,
                JsmExportSection.Timing, JsmExportSection.Bindings })
            {
                List<(JsmExportProjection Owner, JsmSettingLine Line)> block = new List<(JsmExportProjection, JsmSettingLine)>();
                foreach (JsmExportProjection projection in projections.Where(projection => projection.Section == section))
                {
                    if (demoted.Contains(projection.Name))
                    {
                        continue;
                    }

                    if (section == JsmExportSection.Timing)
                    {
                        if (timing.TryGetValue(projection.Name, out JsmSettingLine line)) block.Add((projection, line));
                        continue;
                    }

                    if (Writes(projection))
                    {
                        block.AddRange(reads[projection.Name].Lines.Select(line => (projection, line)));
                    }
                }

                if (block.Count == 0)
                {
                    continue;
                }

                lines.Add(string.Empty);
                foreach ((JsmExportProjection owner, JsmSettingLine line) in block)
                {
                    lines.Add(JsmFormat.Line(line.Command, line.Value));
                    composition.Owners[lines.Count] = owner;
                    composition.Written.Add(owner.Name);
                    composition.LinesWritten++;
                }
            }

            composition.Text = string.Join(NewLine, lines) + NewLine;
            return composition;
        }

        private static Dictionary<string, JsmSettingLine> TimingLines(JsmTimingSettings consensus, List<JsmButtonSlot> written)
        {
            JsmTimingSettings defaults = JsmTimingSettings.JsmDefaults;
            IEnumerable<JsmSlotItem> items = written.SelectMany(value => value.Items).ToList();
            Dictionary<string, JsmSettingLine> lines = new Dictionary<string, JsmSettingLine>(StringComparer.Ordinal);
            void Add(string command, int value, int jsmDefault, Func<JsmSlotItem, bool> uses)
            {
                if (value != jsmDefault && items.Any(uses))
                {
                    lines[command] = new JsmSettingLine(command, JsmFormat.Integer(value));
                }
            }

            Add("HOLD_PRESS_TIME", consensus.HoldPressTimeMs, defaults.HoldPressTimeMs,
                item => !item.Turbo && (item.Role.Kind == JsmFuncKind.Hold || item.Role.Kind == JsmFuncKind.Tap));
            Add("TURBO_PERIOD", consensus.TurboPeriodMs, defaults.TurboPeriodMs, item => item.Turbo);
            Add("SIM_PRESS_WINDOW", consensus.SimPressWindowMs, defaults.SimPressWindowMs, item => item.Role.Kind == JsmFuncKind.Simultaneous);
            Add("DBL_PRESS_WINDOW", consensus.DblPressWindowMs, defaults.DblPressWindowMs, item => item.Role.Kind == JsmFuncKind.Double);
            return lines;
        }

        // A comment line must not carry control characters (JSM0002).
        private static string Sanitise(string name)
        {
            string text = new string((name ?? string.Empty).Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            return text.Length == 0 ? "unnamed" : text;
        }

        // Lines the interpreter or the merge would flag: Error status, an Error or Warning diagnostic,
        // or a line the merge did not apply. 'unowned' is set when such a line is not a projection's
        // (the header or RESET_MAPPINGS): a generator bug that no demotion can fix.
        private static List<(JsmExportProjection, string)> Flagged(Composition composition, JsmDocument document,
            JsmInterpretResult run, JsmMergeResult merged, out string unowned)
        {
            unowned = null;
            List<(JsmExportProjection, string)> flagged = new List<(JsmExportProjection, string)>();
            for (int number = 1; number <= document.Lines.Count; number++)
            {
                JsmLine line = document.Lines[number - 1];
                List<string> problems = new List<string>();
                if (run.TryGetStatus(number, null, out JsmLineStatus status) && status == JsmLineStatus.Error)
                {
                    problems.Add("rejected");
                }

                IEnumerable<JsmDiagnostic> diagnostics = line.Diagnostics
                    .Concat(run.Diagnostics.Where(diagnostic => diagnostic.File == null && diagnostic.Line == number))
                    .Concat(merged.Diagnostics.Where(diagnostic => diagnostic.File == null && diagnostic.Line == number));
                problems.AddRange(diagnostics.Where(diagnostic => diagnostic.Severity == JsmSeverity.Error || diagnostic.Severity == JsmSeverity.Warning)
                    .Select(diagnostic => diagnostic.Code + " " + diagnostic.Message));
                problems.AddRange(merged.Report.Of(JsmMergeEntryKind.NotMerged).Where(entry => entry.Line == number)
                    .Select(entry => "not merged: " + entry.Detail));
                if (problems.Count == 0)
                {
                    continue;
                }

                string why = "the line '" + line.Raw + "' would be flagged: " + string.Join("; ", problems.Distinct());
                if (composition.Owners.TryGetValue(number, out JsmExportProjection owner))
                {
                    flagged.Add((owner, why));
                }
                else
                {
                    unowned = unowned ?? why;
                }
            }

            return flagged;
        }

        // ---- the report ---------------------------------------------------------------------------

        private static JsmGenerationReport BuildReport(UniversalProfile model, List<JsmExportProjection> projections,
            Dictionary<string, JsmExportRead> reads, HashSet<string> demotedNames, List<JsmUiOnlyItem> demoted,
            int linesWritten, int passes)
        {
            List<JsmUiOnlyItem> uiOnly = new List<JsmUiOnlyItem>();
            List<JsmUiOnlyItem> notYet = new List<JsmUiOnlyItem>();
            JsmGyroProjection.GyroRead gyro = SafeGyroRead(model);
            bool gyroIsMouse = gyro?.Mode == "GyroMouseAction";

            foreach (JsmExportProjection projection in projections)
            {
                if (demotedNames.Contains(projection.Name))
                {
                    continue;
                }

                JsmExportRead read = reads[projection.Name];
                if (read.Kind == JsmReadKind.UiOnly)
                {
                    // Stick and trigger slots in another mode, and gyro groups of another gyro action
                    // type, are covered by their NotExportedYet entry.
                    if (read.BlockedStep > 0 || (projection.Section == JsmExportSection.Gyro && !gyroIsMouse))
                    {
                        continue;
                    }

                    uiOnly.Add(new JsmUiOnlyItem(projection.Feature, projection.Location, read.Reason,
                        read.Reasons.Any(reason => reason.AffectsFeel)));
                }
                else if (read.Kind == JsmReadKind.Exact)
                {
                    foreach (JsmUiOnlyReason note in read.ResidueNotes)
                    {
                        uiOnly.Add(new JsmUiOnlyItem(projection.Feature, projection.Location,
                            "kept next to the line: " + note, note.AffectsFeel));
                    }
                }
            }

            JsmProfileScan scan = new JsmProfileScan(model);
            if (gyroIsMouse)
            {
                uiOnly.AddRange(GyroResidue(gyro.Settings));
            }

            uiOnly.AddRange(scan.OtherSetsAndLayers());
            uiOnly.AddRange(scan.ExtraInputs(notYet));
            uiOnly.AddRange(scan.ProfileWideOutputs());

            notYet.InsertRange(0, scan.Sticks().Concat(scan.DPad()).Concat(scan.Triggers()).Concat(scan.Chords()).Concat(GyroNotYet(gyro)));

            // A full pull line is written, but JoyShockMapper's default trigger mode (NO_FULL) never fires it.
            foreach ((string fullPull, string mode) in new[] { ("ZLF", "ZL_MODE"), ("ZRF", "ZR_MODE") })
            {
                if (projections.Any(projection => projection.Name == fullPull && !demotedNames.Contains(projection.Name) &&
                    reads[projection.Name].Kind == JsmReadKind.Exact) && !notYet.Any(item => item.Feature == mode))
                {
                    notYet.Add(new JsmUiOnlyItem(mode, "the " + fullPull + " line", "the " + fullPull + " binding is written, but without " + mode +
                        " JoyShockMapper never fires " + fullPull + " (its default is NO_FULL); trigger modes arrive with the trigger projection", true, 13));
                }
            }

            return new JsmGenerationReport(linesWritten, uiOnly, demoted.ToList(), notYet, Array.Empty<JsmDiagnostic>(), passes);
        }

        private static JsmGyroProjection.GyroRead SafeGyroRead(UniversalProfile model)
        {
            try
            {
                return JsmGyroProjection.Read(model);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static IEnumerable<JsmUiOnlyItem> GyroNotYet(JsmGyroProjection.GyroRead gyro)
        {
            if (gyro == null || gyro.Mode == null)
            {
                yield break;
            }

            if (gyro.Mode != "GyroMouseAction")
            {
                yield return new JsmUiOnlyItem("GYRO_OUTPUT", "Gyroscope (set 0, layer 0)",
                    "the gyroscope holds a " + gyro.Mode + "; only a GyroMouseAction is written, other gyro outputs arrive with the gyro extensions",
                    true, 14);
                yield break;
            }

            JObject settings = gyro.Settings;
            if (settings?["HorizontalControl"]?.Type == JTokenType.String && settings["HorizontalControl"].Value<string>() == "YawPlusRoll")
            {
                yield return new JsmUiOnlyItem("GYRO_SPACE = YAW_PLUS_ROLL", "Gyroscope GyroMouseAction HorizontalControl",
                    "a YawPlusRoll horizontal source is JSM-CC's YAW_PLUS_ROLL with ROLL_CONTRIBUTION", true, 14);
            }
        }

        // The gyro action's UI only settings that make it feel different from JoyShockMapper
        // (JSM_PLAN.md 3.2). A missing key is the app's own default (GyroMouseParams).
        private static IEnumerable<JsmUiOnlyItem> GyroResidue(JObject settings)
        {
            if (settings == null)
            {
                yield break;
            }

            const string where = "Gyroscope GyroMouseAction Settings.";
            double deadZone = Number(settings, "DeadZone", 0.2);
            if (deadZone != 0.0)
            {
                yield return new JsmUiOnlyItem("Gyro dead zone", where + "DeadZone", "the app drops gyro speeds below " + Show(deadZone) +
                    "; JoyShockMapper's GYRO_CUTOFF_SPEED is a different algorithm", true);
            }

            double verticalDeadZone = Number(settings, "VerticalDeadZone", 0.0);
            if (verticalDeadZone != 0.0)
            {
                yield return new JsmUiOnlyItem("Gyro vertical dead zone", where + "VerticalDeadZone", Show(verticalDeadZone) +
                    "; JoyShockMapper has no equivalent", true);
            }

            if (Bool(settings, "JitterCompensation", false))
            {
                yield return new JsmUiOnlyItem("Gyro jitter compensation", where + "JitterCompensation", "JoyShockMapper has no equivalent", true);
            }

            if (Bool(settings, "SmoothingEnabled", false))
            {
                yield return new JsmUiOnlyItem("Gyro smoothing", where + "SmoothingEnabled",
                    "the app's One Euro smoothing; JoyShockMapper's GYRO_SMOOTH_* is a different filter", true);
            }

            double minThreshold = Number(settings, "MinThreshold", 0.0);
            if (minThreshold != 1.0)
            {
                yield return new JsmUiOnlyItem("Gyro minimum output threshold", where + "MinThreshold",
                    minThreshold == 0.0
                        ? "0: only polls with no motion are dropped (1.0 turns it off); JoyShockMapper has no equivalent"
                        : "output below " + Show(minThreshold) + " is dropped (1.0 turns it off); JoyShockMapper has no equivalent",
                    minThreshold != 0.0);
            }

            double angleSnap = Number(settings, "GyroAngleSnapDegrees", 0.0);
            if (angleSnap != 0.0)
            {
                yield return new JsmUiOnlyItem("Gyro angle snap", where + "GyroAngleSnapDegrees", Show(angleSnap) +
                    " degrees; official JoyShockMapper has no angle snap", true);
            }

            if (Bool(settings, "GyroSmoothAngleSnap", false))
            {
                yield return new JsmUiOnlyItem("Gyro smooth angle snap", where + "GyroSmoothAngleSnap", "official JoyShockMapper has no angle snap", true);
            }

            bool compensation = Bool(settings, "MultiplierCompensation", false);
            if (compensation)
            {
                yield return new JsmUiOnlyItem("Gyro multiplier compensation", where + "MultiplierCompensation", "JoyShockMapper has no equivalent", true);
            }

            double multiplier = Number(settings, "AccelerationMultiplier", 1.0);
            if (multiplier != 1.0)
            {
                yield return new JsmUiOnlyItem("Gyro acceleration multiplier", where + "AccelerationMultiplier", Show(multiplier) +
                    (compensation ? "; JoyShockMapper has no equivalent" : "; unused while multiplier compensation is off"), compensation);
            }

            if (Bool(settings, "Toggle", false))
            {
                yield return new JsmUiOnlyItem("Gyro toggle", where + "Toggle", "the gyro trigger toggles; GYRO_ON and GYRO_OFF only work while held", true);
            }

            double holdMs = Number(settings, "ActivationHoldMs", 0.0);
            if (holdMs != 0.0)
            {
                yield return new JsmUiOnlyItem("Gyro activation hold", where + "ActivationHoldMs", Show(holdMs) +
                    " ms before the gyro trigger counts; JoyShockMapper has no equivalent", true);
            }

            if (Bool(settings, "InvertGyroEnabled", false))
            {
                yield return new JsmUiOnlyItem("Gyro invert by buttons", where + "InvertGyroEnabled",
                    "official JoyShockMapper only has the GYRO_INVERT binding, not a setting gated by buttons", true);
            }

            if (Bool(settings, "TriggerSensitivityModifierEnabled", false))
            {
                yield return new JsmUiOnlyItem("Trigger sensitivity modifier", where + "TriggerSensitivityModifierEnabled", "JoyShockMapper has no equivalent", true);
            }

            if (Bool(settings, "ButtonSensitivityOverrideEnabled", false))
            {
                yield return new JsmUiOnlyItem("Button sensitivity override", where + "ButtonSensitivityOverrideEnabled",
                    "like a JoyShockMapper modeshift (ZLF,GYRO_SENS = ...) but not the same, so it stays in the app", true);
            }

            if (Bool(settings, "UseMouseOffset", false))
            {
                yield return new JsmUiOnlyItem("Gyro mouse offset", where + "UseMouseOffset",
                    "adds a constant to every poll with motion; JoyShockMapper has no equivalent", true);
            }
        }

        private static double Number(JObject settings, string key, double fallback)
        {
            JToken token = settings[key];
            return token != null && (token.Type == JTokenType.Integer || token.Type == JTokenType.Float) ? token.Value<double>() : fallback;
        }

        private static bool Bool(JObject settings, string key, bool fallback)
        {
            JToken token = settings[key];
            return token != null && token.Type == JTokenType.Boolean ? token.Value<bool>() : fallback;
        }

        private static string Show(double value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }
    }

    // Walks the profile for the report's profile-wide entries: action types the text has no projection
    // for yet, other sets and layers, inputs JSM has no name for, and outputs JSM has no word for.
    internal sealed class JsmProfileScan
    {
        private static readonly string[] layerOutputs = { "HoldActionLayer" };

        private static readonly HashSet<UniversalInputId> coveredInputs = new HashSet<UniversalInputId>(
            JsmButtonMap.Targets.SelectMany(target => target.Inputs).Concat(new[]
            {
                UniversalInputId.DPadUp, UniversalInputId.DPadDown, UniversalInputId.DPadLeft, UniversalInputId.DPadRight,
                UniversalInputId.Gyroscope, UniversalInputId.LeftStick, UniversalInputId.RightStick,
                UniversalInputId.LeftTrigger, UniversalInputId.RightTrigger,
            }));

        private readonly UniversalProfile model;
        private readonly UniversalProfileActionLayer baseLayer;

        public JsmProfileScan(UniversalProfile model)
        {
            this.model = model;
            baseLayer = model.ActionSets.FirstOrDefault(set => set.Index == 0)?.Layers.FirstOrDefault(layer => layer.Index == 0);
        }

        private IEnumerable<UniversalProfileBinding> BaseBindings =>
            model.Bindings.Where(binding => binding.ActionSet == 0 && binding.ActionLayer == 0).OrderBy(binding => binding.Input);

        private JObject PayloadOf(UniversalProfileBinding binding)
        {
            JObject action = baseLayer?.Actions.FirstOrDefault(found => ((found["id"] ?? found["Id"])?.Type == JTokenType.Integer) &&
                (found["id"] ?? found["Id"]).Value<int>() == binding.Action);
            return action?["payload"] as JObject;
        }

        private JObject PayloadOf(UniversalInputId input)
        {
            UniversalProfileBinding binding = BaseBindings.FirstOrDefault(found => found.Input == input);
            return binding == null ? null : PayloadOf(binding);
        }

        private static string ModeOf(JObject payload)
        {
            return payload?["ActionMode"]?.Type == JTokenType.String ? payload["ActionMode"].Value<string>() : null;
        }

        public IEnumerable<JsmUiOnlyItem> Sticks()
        {
            foreach ((UniversalInputId input, string prefix) in new[] { (UniversalInputId.LeftStick, "LEFT"), (UniversalInputId.RightStick, "RIGHT") })
            {
                string mode = ModeOf(PayloadOf(input));
                if (mode == null || mode == "StickNoAction")
                {
                    continue;
                }

                string where = "set 0, layer 0: " + input + " " + mode;
                yield return mode == "StickPadAction"
                    ? new JsmUiOnlyItem(prefix + "_STICK_MODE settings", where,
                        "the direction bindings are written (JoyShockMapper's default NO_MOUSE); the stick's dead zones, ring and other settings arrive with the stick projection", true, 12)
                    : new JsmUiOnlyItem(prefix + "_STICK_MODE", where,
                        "the stick is a " + mode + "; without a stick mode line JoyShockMapper reads it as NO_MOUSE with no direction bindings", true, 12);
            }
        }

        // A D-pad that is not four direction buttons (a DPadAction in its standard mode): the four
        // direction slots are then not written, and this one entry says so.
        public IEnumerable<JsmUiOnlyItem> DPad()
        {
            JObject payload = PayloadOf(UniversalInputId.DPadUp) ?? PayloadOf(UniversalInputId.DPadDown) ??
                PayloadOf(UniversalInputId.DPadLeft) ?? PayloadOf(UniversalInputId.DPadRight);
            string mode = ModeOf(payload);
            bool diagonal = mode == "DPadAction" && payload["Settings"] is JObject settings &&
                settings["PadMode"]?.Type == JTokenType.String && settings["PadMode"].Value<string>() == "FourWayDiagonal";
            if (mode == null || mode == "DPadNoAction" || (mode == "DPadAction" && !diagonal))
            {
                yield break;
            }

            yield return new JsmUiOnlyItem("D-pad mode", "set 0, layer 0: D-pad " + mode + (diagonal ? " (FourWayDiagonal)" : string.Empty),
                "the D-pad is " + (diagonal ? "in its four way diagonal mode" : "a " + mode) +
                "; without UP, DOWN, LEFT and RIGHT lines JoyShockMapper reads it as four unbound buttons; D-pad modes arrive with the stick projection",
                true, 12);
        }

        public IEnumerable<JsmUiOnlyItem> Triggers()
        {
            foreach ((UniversalInputId input, string name) in new[] { (UniversalInputId.LeftTrigger, "ZL"), (UniversalInputId.RightTrigger, "ZR") })
            {
                string mode = ModeOf(PayloadOf(input));
                string where = "set 0, layer 0: " + input + " " + mode;
                switch (mode)
                {
                    case null:
                    case "TriggerNoAction":
                    case "ButtonAction":
                    case "ButtonNoAction":
                        break;
                    case "TriggerButtonAction":
                        yield return new JsmUiOnlyItem("TRIGGER_THRESHOLD", where,
                            "the " + name + " binding is written; the trigger's threshold and other settings arrive with the trigger projection", true, 13);
                        break;
                    case "TriggerDualStageAction":
                        yield return new JsmUiOnlyItem(name + "_MODE", where,
                            "the " + name + " and " + name + "F bindings are written; the dual stage mode arrives with the trigger projection (without " +
                            name + "_MODE JoyShockMapper never fires " + name + "F)", true, 13);
                        break;
                    default:
                        yield return new JsmUiOnlyItem(name + "_MODE", where,
                            "the trigger is a " + mode + "; trigger modes arrive with the trigger projection", true, 13);
                        break;
                }
            }
        }

        // Modeshifts: a func that holds a layer is JoyShockMapper's chord ("L,W = ...").
        public IEnumerable<JsmUiOnlyItem> Chords()
        {
            foreach (UniversalProfileBinding binding in BaseBindings)
            {
                JObject payload = PayloadOf(binding);
                int count = payload == null ? 0 : payload.DescendantsAndSelf().OfType<JObject>()
                    .Count(obj => obj["Type"]?.Type == JTokenType.String && layerOutputs.Contains(obj["Type"].Value<string>()));
                if (count > 0)
                {
                    yield return new JsmUiOnlyItem("Chords and modeshifts", "set 0, layer 0: " + binding.Input,
                        count + " hold layer output" + (count == 1 ? string.Empty : "s") + "; chord layers arrive with the chord projection", true, 11);
                }
            }
        }

        public IEnumerable<JsmUiOnlyItem> OtherSetsAndLayers()
        {
            foreach (UniversalProfileActionSet set in model.ActionSets.OrderBy(set => set.Index))
            {
                foreach (UniversalProfileActionLayer layer in set.Layers.OrderBy(layer => layer.Index))
                {
                    if ((set.Index == 0 && layer.Index == 0) || layer.Actions.Count == 0)
                    {
                        continue;
                    }

                    yield return new JsmUiOnlyItem("Action set " + set.Index + " \"" + set.Name + "\", layer " + layer.Index + " \"" + layer.Name + "\"",
                        "ActionSets", layer.Actions.Count + " action" + (layer.Actions.Count == 1 ? string.Empty : "s") +
                        "; the text describes set 0, layer 0 only", true);
                }
            }
        }

        // Base layer inputs JSM has no button for. Touch surfaces wait for the touchpad projection.
        public IEnumerable<JsmUiOnlyItem> ExtraInputs(List<JsmUiOnlyItem> notYet)
        {
            foreach (UniversalProfileBinding binding in BaseBindings)
            {
                if (coveredInputs.Contains(binding.Input))
                {
                    continue;
                }

                string mode = ModeOf(PayloadOf(binding));
                if (mode == null || mode.EndsWith("NoAction", StringComparison.Ordinal))
                {
                    continue;
                }

                string where = "set 0, layer 0: " + binding.Input + " " + mode;
                if (binding.Input.ToString().Contains("Touch"))
                {
                    notYet.Add(new JsmUiOnlyItem("Touchpad " + binding.Input, where, "touchpad modes arrive with the touchpad projection", true, 15));
                    continue;
                }

                yield return new JsmUiOnlyItem("Input " + binding.Input, where, "JoyShockMapper has no button name for this input", true);
            }
        }

        // Camera turn outputs and cycle bindings anywhere in the profile (JSM has no word for them).
        public IEnumerable<JsmUiOnlyItem> ProfileWideOutputs()
        {
            List<JObject> objects = model.ActionSets.SelectMany(set => set.Layers).SelectMany(layer => layer.Actions)
                .SelectMany(action => action.DescendantsAndSelf().OfType<JObject>()).ToList();
            int cameraTurns = objects.Count(obj => obj["Type"]?.Type == JTokenType.String && obj["Type"].Value<string>() == "CameraTurn");
            int cycleSteps = objects.Count(obj => obj["Type"]?.Type == JTokenType.String && obj["Type"].Value<string>() == "CycleStep");
            int cycleBindings = model.ProfileSettings?["CycleBindings"] is JArray cycles ? cycles.Count : 0;
            if (cameraTurns > 0)
            {
                yield return new JsmUiOnlyItem("Camera turn", "button outputs (all sets and layers)",
                    cameraTurns + " camera turn output" + (cameraTurns == 1 ? string.Empty : "s") + "; JoyShockMapper has no equivalent", true);
            }

            if (cycleBindings > 0 || cycleSteps > 0)
            {
                yield return new JsmUiOnlyItem("Cycle bindings", "ProfileSettings.CycleBindings and CycleStep outputs",
                    cycleBindings + " cycle binding" + (cycleBindings == 1 ? string.Empty : "s") + ", " + cycleSteps + " cycle step output" +
                    (cycleSteps == 1 ? string.Empty : "s") + "; JoyShockMapper has no equivalent", true);
            }
        }
    }
}

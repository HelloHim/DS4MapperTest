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
    // Generates official JSM text from a profile. Pure and deterministic:
    // the model is never changed, the same model always gives the same text and report, and nothing
    // throws (a failure is JSM0700 in the report, with empty text).
    //
    // Every projection of the registry (JsmProjectionRegistry, the list the sync walks too) is read
    // against the model: Default (nothing to write), Exact (lines written),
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

        public static (string Text, JsmGenerationReport Report) Generate(UniversalProfile model)
        {
            return Generate(model, JsmProjectionRegistry.Default);
        }

        // The text a profile opens with: every setting the app and the text share has its line, also at the default value, as JSM_custom_curve's
        // editor lists them. A default line says what its absence says, so a line that cannot be merged back is left out, quietly.
        public static (string Text, JsmGenerationReport Report) GenerateComplete(UniversalProfile model)
        {
            return Generate(model, JsmProjectionRegistry.Default, true, null);
        }

        // The default value lines the complete text has and a text lacks, for a profile whose text was written before: only those.
        internal static List<string> CompleteLines(UniversalProfile model)
        {
            List<string> fillers = new List<string>();
            Generate(model, JsmProjectionRegistry.Default, true, fillers);
            return fillers;
        }

        // 'intercept' may replace any projection before generation (tests only).
        internal static (string Text, JsmGenerationReport Report) Generate(UniversalProfile model,
            Func<JsmProjectionEntry, JsmProjectionEntry> intercept)
        {
            return Generate(model, JsmProjectionRegistry.Default.Select(intercept));
        }

        // Generation over another list of projections (tests: a projection registered later is written
        // with no other change).
        internal static (string Text, JsmGenerationReport Report) Generate(UniversalProfile model, JsmProjectionRegistry registry)
        {
            return Generate(model, registry, false, null);
        }

        private static (string Text, JsmGenerationReport Report) Generate(UniversalProfile model, JsmProjectionRegistry registry, bool complete,
            List<string> fillers)
        {
            try
            {
                if (model == null)
                {
                    return (string.Empty, Failed("there is no profile", Array.Empty<JsmUiOnlyItem>(), 0));
                }

                var result = GenerateCore(model.Clone(), registry ?? JsmProjectionRegistry.Default, complete, fillers);
                if (complete && !result.Item2.Succeeded)
                {
                    fillers?.Clear();
                    result = GenerateCore(model.Clone(), registry ?? JsmProjectionRegistry.Default, false, null);
                }

                return result;
            }
            catch (Exception exception)
            {
                return (string.Empty, Failed("internal error: " + exception.GetType().Name + ": " + exception.Message,
                    Array.Empty<JsmUiOnlyItem>(), 0));
            }
        }

        // True when the profile already has JSM text (ExtensionData["jsm"].text).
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

        private static (string, JsmGenerationReport) GenerateCore(UniversalProfile model, JsmProjectionRegistry registry, bool complete, List<string> fillers)
        {
            JsmProjectionContext context = new JsmProjectionContext(model);
            JsmTimingSettings consensus = context.Consensus;
            List<JsmProjectionEntry> projections = registry.Entries.ToList();
            Dictionary<string, JsmProjectionRead> reads = projections.ToDictionary(projection => projection.Name,
                projection => JsmProjectionRegistry.SafeRead(projection, model, context), StringComparer.Ordinal);
            JObject original = Json(model);

            List<JsmUiOnlyItem> demoted = new List<JsmUiOnlyItem>();
            HashSet<string> demotedNames = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> leftOut = new HashSet<string>(StringComparer.Ordinal);
            string lastProblem = null;
            for (int pass = 1; pass <= MaxSelfCheckPasses; pass++)
            {
                Composition composition = Compose(model, projections, reads, demotedNames, consensus, complete ? leftOut : null);
                JsmDocument document = JsmDocument.Parse(composition.Text, JsmCommandTable.Default);
                JsmInterpretResult run = JsmInterpreter.Run(document, null, null);
                JsmMergeResult merged = JsmMergeCompiler.Merge(model, run.State);

                List<(JsmProjectionEntry Owner, string Why)> flagged = Flagged(composition, document, run, merged, out string unowned);
                if (unowned != null)
                {
                    return (string.Empty, Failed(unowned, demoted, pass));
                }

                if (flagged.Count > 0)
                {
                    foreach ((JsmProjectionEntry owner, string why) in flagged)
                    {
                        if (composition.Fillers.Contains(owner.Name)) leftOut.Add(owner.Name);
                        else Demote(owner, why, demoted, demotedNames);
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
                    fillers?.AddRange(composition.FillerLines);
                    return (composition.Text, report);
                }

                lastProblem = "merging the text back changes " + JsmModelEquivalence.FirstDifference(Json(after), original);
                List<JsmProjectionEntry> responsible = projections
                    .Where(projection => composition.Written.Contains(projection.Name))
                    .Where(projection => !JsmModelEquivalence.AreEquivalent(SafeRegion(projection, after), SafeRegion(projection, model)))
                    .ToList();
                if (responsible.Count == 0)
                {
                    return (string.Empty, Failed(lastProblem + "; no written line is responsible", demoted, pass));
                }

                foreach (JsmProjectionEntry projection in responsible)
                {
                    if (composition.Fillers.Contains(projection.Name))
                    {
                        leftOut.Add(projection.Name);
                        continue;
                    }

                    string where = JsmModelEquivalence.FirstDifference(SafeRegion(projection, after), SafeRegion(projection, model));
                    Demote(projection, "does not round trip: merging its line back changes " + where, demoted, demotedNames);
                }
            }

            return (string.Empty, Failed("the text still does not round trip after " + MaxSelfCheckPasses +
                " self check passes: " + lastProblem, demoted, MaxSelfCheckPasses));
        }

        private static void Demote(JsmProjectionEntry projection, string why, List<JsmUiOnlyItem> demoted, HashSet<string> names)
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

        private static JToken SafeRegion(JsmProjectionEntry projection, UniversalProfile model)
        {
            return JsmProjectionRegistry.SafeRegion(projection, model);
        }

        private static JObject Json(UniversalProfile model)
        {
            return JObject.Parse(UniversalProfileSerializer.Serialize(model));
        }

        // ---- the text -----------------------------------------------------------------------------

        private sealed class Composition
        {
            public string Text { get; set; }
            public int LinesWritten { get; set; }

            // Line number (one based) -> the projection that wrote it.
            public Dictionary<int, JsmProjectionEntry> Owners { get; } = new Dictionary<int, JsmProjectionEntry>();

            public HashSet<string> Written { get; } = new HashSet<string>(StringComparer.Ordinal);

            // The projections whose lines are default value lines, and those lines (normalised).
            public HashSet<string> Fillers { get; } = new HashSet<string>(StringComparer.Ordinal);
            public List<string> FillerLines { get; } = new List<string>();
        }

        private static Composition Compose(UniversalProfile model, List<JsmProjectionEntry> projections,
            Dictionary<string, JsmProjectionRead> reads, HashSet<string> demoted, JsmTimingSettings consensus, HashSet<string> leftOut)
        {
            Composition composition = new Composition();
            List<string> lines = new List<string>();
            List<(string Key, JsmProjectionEntry Owner)> owned = new List<(string, JsmProjectionEntry)>();
            lines.Add("RESET_MAPPINGS");

            bool Writes(JsmProjectionEntry projection) =>
                !demoted.Contains(projection.Name) && reads[projection.Name].Kind == JsmReadKind.Exact;

            // Timing: the consensus value, when it is not JoyShockMapper's default and a written binding
            // uses it.
            List<JsmButtonSlot> written = projections
                .Where(projection => projection.Section == JsmProjectionSection.Bindings && Writes(projection))
                .Select(projection => reads[projection.Name].Value)
                .Where(value => value != null)
                .ToList();
            Dictionary<string, JsmSettingLine> timing = JsmProjectionRegistry.TimingLines(consensus, written);

            foreach (JsmProjectionSection section in new[] { JsmProjectionSection.Output, JsmProjectionSection.Calibration, JsmProjectionSection.Gyro,
                JsmProjectionSection.Sticks, JsmProjectionSection.Triggers, JsmProjectionSection.Timing, JsmProjectionSection.Bindings })
            {
                List<(JsmProjectionEntry Owner, JsmSettingLine Line)> block = new List<(JsmProjectionEntry, JsmSettingLine)>();
                foreach (JsmProjectionEntry projection in projections.Where(projection => projection.Section == section))
                {
                    if (demoted.Contains(projection.Name))
                    {
                        continue;
                    }

                    if (section == JsmProjectionSection.Timing)
                    {
                        if (timing.TryGetValue(projection.Name, out JsmSettingLine line)) block.Add((projection, line));
                        continue;
                    }

                    if (Writes(projection))
                    {
                        block.AddRange(reads[projection.Name].Lines.Select(line => (projection, line)));
                    }
                    else if (leftOut != null && !leftOut.Contains(projection.Name) && reads[projection.Name].Kind == JsmReadKind.Default &&
                        section != JsmProjectionSection.Bindings)
                    {
                        foreach (JsmSettingLine line in DefaultLines(projection))
                        {
                            block.Add((projection, line));
                            composition.Fillers.Add(projection.Name);
                        }
                    }
                }

                if (block.Count == 0)
                {
                    continue;
                }

                foreach ((JsmProjectionEntry owner, JsmSettingLine line) in block)
                {
                    string text = JsmFormat.Line(line.Command, line.Value);
                    lines.Add(text);
                    owned.Add((JsmccLayout.NormaliseLine(text), owner));
                    if (composition.Fillers.Contains(owner.Name) && reads[owner.Name].Kind == JsmReadKind.Default) composition.FillerLines.Add(JsmccLayout.NormaliseLine(text));
                    composition.Written.Add(owner.Name);
                    composition.LinesWritten++;
                }
            }

            // The text is laid out the way JSM_custom_curve's editor lays it out (JsmccLayout): the required lines, then each line in
            // its section. The lines move, so each line's owner is found again by its text.
            composition.Text = JsmccLayout.Normalise(string.Join(NewLine, lines));
            Dictionary<string, Queue<JsmProjectionEntry>> owners = new Dictionary<string, Queue<JsmProjectionEntry>>(StringComparer.Ordinal);
            foreach ((string key, JsmProjectionEntry owner) in owned)
            {
                if (!owners.TryGetValue(key, out Queue<JsmProjectionEntry> queue)) owners[key] = queue = new Queue<JsmProjectionEntry>();
                queue.Enqueue(owner);
            }

            string[] laidOut = composition.Text.Split(new[] { NewLine }, StringSplitOptions.None);
            for (int index = 0; index < laidOut.Length; index++)
            {
                if (owners.TryGetValue(laidOut[index], out Queue<JsmProjectionEntry> queue) && queue.Count > 0)
                {
                    composition.Owners[index + 1] = queue.Dequeue();
                }
            }

            return composition;
        }

        // The lines that say a projection is at the default: one per command it writes that has a value.
        private static IEnumerable<JsmSettingLine> DefaultLines(JsmProjectionEntry projection)
        {
            foreach (JsmEntryKey key in projection.Keys)
            {
                if (key.Chord.Kind != JsmChordKind.None || !JsmCommandTable.Default.TryGet(key.Command, out JsmCommand command) ||
                    command.Info.Kind == JsmCommandKind.Button || command.Info.Kind == JsmCommandKind.Macro || LeftOutOfDefaults.Contains(key.Command))
                {
                    continue;
                }

                string value = JsmProjectionEntry.NeutralText(key);
                if (!string.IsNullOrEmpty(value)) yield return new JsmSettingLine(key.Command, value);
            }
        }

        // Older names of other lines (STICK_AXIS_X sets both sticks): their default lines would say a thing twice.
        private static readonly HashSet<string> LeftOutOfDefaults = new HashSet<string>(StringComparer.Ordinal) { "STICK_AXIS_X", "STICK_AXIS_Y" };

        // A comment line must not carry control characters (JSM0002).
        private static string Sanitise(string name)
        {
            string text = new string((name ?? string.Empty).Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            return text.Length == 0 ? "unnamed" : text;
        }

        // Lines the interpreter or the merge would flag: Error status, an Error or Warning diagnostic,
        // or a line the merge did not apply. 'unowned' is set when such a line is not a projection's
        // (the header or RESET_MAPPINGS): a generator bug that no demotion can fix.
        private static List<(JsmProjectionEntry, string)> Flagged(Composition composition, JsmDocument document,
            JsmInterpretResult run, JsmMergeResult merged, out string unowned)
        {
            unowned = null;
            List<(JsmProjectionEntry, string)> flagged = new List<(JsmProjectionEntry, string)>();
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
                // A dead zone line the model keeps but does not use (Split Axes) is still the model's value.
                // So is a line whose output the profile's virtual controller lacks (JSM0414): the warning describes the profile.
                problems.AddRange(diagnostics.Where(diagnostic => (diagnostic.Severity == JsmSeverity.Error || diagnostic.Severity == JsmSeverity.Warning) &&
                        diagnostic.Code != JsmDiagnosticCodes.DormantDeadZone && diagnostic.Code != JsmDiagnosticCodes.OutputCapability)
                    .Select(diagnostic => diagnostic.Code + " " + diagnostic.Message));
                problems.AddRange(merged.Report.Of(JsmMergeEntryKind.NotMerged).Where(entry => entry.Line == number)
                    .Select(entry => "not merged: " + entry.Detail));
                if (problems.Count == 0)
                {
                    continue;
                }

                string why = "the line '" + line.Raw + "' would be flagged: " + string.Join("; ", problems.Distinct());
                if (composition.Owners.TryGetValue(number, out JsmProjectionEntry owner))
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

        private static JsmGenerationReport BuildReport(UniversalProfile model, List<JsmProjectionEntry> projections,
            Dictionary<string, JsmProjectionRead> reads, HashSet<string> demotedNames, List<JsmUiOnlyItem> demoted,
            int linesWritten, int passes)
        {
            List<JsmUiOnlyItem> uiOnly = new List<JsmUiOnlyItem>();
            List<JsmUiOnlyItem> notYet = new List<JsmUiOnlyItem>();
            JsmGyroProjection.GyroRead gyro = SafeGyroRead(model);
            bool gyroIsMouse = gyro?.Mode == "GyroMouseAction";

            foreach (JsmProjectionEntry projection in projections)
            {
                if (demotedNames.Contains(projection.Name))
                {
                    continue;
                }

                JsmProjectionRead read = reads[projection.Name];
                if (read.Kind == JsmReadKind.UiOnly)
                {
                    // Stick and trigger slots in another mode, and gyro groups of another gyro action
                    // type, are covered by their NotExportedYet entry.
                    if (read.BlockedStep > 0 || (projection.Section == JsmProjectionSection.Gyro && !gyroIsMouse))
                    {
                        continue;
                    }

                    // A stick setting is UI only because a stick is: its mode says why, once.
                    if (projection.Section == JsmProjectionSection.Sticks && !projection.Name.EndsWith("_STICK_MODE", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    uiOnly.Add(new JsmUiOnlyItem(projection.Feature, projection.Location, read.Reason,
                        read.Reasons.Any(reason => reason.AffectsFeel)));
                }
                // A stick at JoyShockMapper's defaults writes no line but can still hold the app's own settings
                // (a diagonal range, Split Axes), so its notes are listed too.
                else if (read.Kind == JsmReadKind.Exact || (read.Kind == JsmReadKind.Default && projection.Section == JsmProjectionSection.Sticks))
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
            uiOnly.AddRange(scan.LayerOutputs());

            notYet.InsertRange(0, scan.DPad().Concat(GyroNotYet(gyro)));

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

        }

        // The gyro action's UI only settings that make it feel different from JoyShockMapper
        //. A missing key is the app's own default (GyroMouseParams).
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

            // The Button Sensitivity Override is the gyro modeshift projection's: written as lines when
            // it reads exactly, listed with its reason when it does not.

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

        // Outputs that hold or change one of the app's layers: the text describes set 0, layer 0 only
        // and its chords are Chorded presses, so the app's layers stay in the app.
        public IEnumerable<JsmUiOnlyItem> LayerOutputs()
        {
            foreach (UniversalProfileBinding binding in BaseBindings)
            {
                JObject payload = PayloadOf(binding);
                int count = payload == null ? 0 : payload.DescendantsAndSelf().OfType<JObject>()
                    .Count(obj => obj["Type"]?.Type == JTokenType.String && layerOutputs.Contains(obj["Type"].Value<string>()));
                if (count > 0)
                {
                    yield return new JsmUiOnlyItem("Layer outputs", "set 0, layer 0: " + binding.Input,
                        count + " hold layer output" + (count == 1 ? string.Empty : "s") + "; the app's layers stay in the app, the text describes set 0, layer 0 only", true);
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

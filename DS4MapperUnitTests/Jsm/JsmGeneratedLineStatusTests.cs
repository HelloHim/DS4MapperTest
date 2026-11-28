using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using static DS4MapperUnitTests.Jsm.JsmExportTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // Every line the generator writes is a line the app runs: its status is Ok (never Pending,
    // Preserved or Ignored) and neither the parser, the interpreter nor the merge back onto the same
    // profile says anything about it, not even an Info note (except JSM0411 on a Counts-mode RWC finer than a float, which
    // says the app keeps the exact counts). A generated profile therefore opens in
    // the editor with nothing marked.
    [TestClass]
    public class JsmGeneratedLineStatusTests
    {
        public TestContext TestContext { get; set; }

        // The one warning a generated line may carry: an inner dead zone line kept but not active because the
        // profile's stick uses Split Axes with sizes of its own. Checked against the profile on its own terms,
        // and the message must name exactly those sticks.
        private static bool IsDormantLine(UniversalProfile profile, string raw, string message)
        {
            string command = raw.Contains('=') ? raw.Substring(0, raw.IndexOf('=')).Trim() : string.Empty;
            JsmStick[] sticks = command == "LEFT_STICK_DEADZONE_INNER" ? new[] { JsmStick.Left }
                : command == "RIGHT_STICK_DEADZONE_INNER" ? new[] { JsmStick.Right }
                : command == "STICK_DEADZONE_INNER" ? new[] { JsmStick.Left, JsmStick.Right }
                : Array.Empty<JsmStick>();
            List<JsmStick> dormant = sticks.Where(stick =>
            {
                Newtonsoft.Json.Linq.JObject payload = JsmMergeTestKit.PayloadOf(profile, JsmStickProjection.Input(stick));
                return payload != null && JsmStickProjection.DeadZoneDormant(payload["Settings"] as Newtonsoft.Json.Linq.JObject, (string)payload["ActionMode"]);
            }).ToList();
            return dormant.Count > 0 && message == JsmStickProjection.DormantMessage(dormant);
        }

        // What is wrong with the generated text of a profile, one entry per finding; empty when clean.
        private static List<string> Findings(UniversalProfile profile, out int lines)
        {
            (string text, JsmGenerationReport report) = JsmExporter.Generate(profile);
            List<string> findings = new List<string>();
            lines = 0;
            if (!report.Succeeded)
            {
                findings.Add("generation failed: " + string.Join("; ", report.Failures.Select(failure => failure.Message)));
                return findings;
            }

            JsmDocument document = JsmDocument.Parse(text, JsmCommandTable.Default);
            JsmInterpretResult run = JsmInterpreter.Run(document, null, null);
            JsmMergeResult merged = JsmMergeCompiler.Merge(profile, run.State);
            for (int index = 0; index < document.Lines.Count; index++)
            {
                JsmLine line = document.Lines[index];
                if (line.Kind == JsmLineKind.Blank || line.Kind == JsmLineKind.Comment) continue;
                // The two TELEMETRY lines are in every text (JsmccLayout); the app handles them itself, so they read Ignored.
                if (IsTelemetryLine(line.Raw)) continue;

                lines++;
                JsmLineStatus status = run.StatusOf(index + 1);
                if (status != JsmLineStatus.Ok)
                {
                    findings.Add("line " + (index + 1) + " '" + line.Raw + "' is " + status);
                }
            }

            foreach (JsmDiagnostic diagnostic in document.Diagnostics.Concat(run.Diagnostics).Concat(merged.Diagnostics))
            {
                string raw = diagnostic.Line > 0 && diagnostic.Line <= document.Lines.Count ? document.Lines[diagnostic.Line - 1].Raw : string.Empty;
                if (IsTelemetryLine(raw)) continue;
                if (diagnostic.Code == JsmDiagnosticCodes.DormantDeadZone && IsDormantLine(profile, raw, diagnostic.Message)) continue;
                // A line whose output the profile's virtual controller lacks: only where it really lacks it.
                if (diagnostic.Code == JsmDiagnosticCodes.OutputCapability && LacksTheOutput(profile, diagnostic.Message)) continue;
                // A Counts-mode RWC finer than a JSM float: the line states JSM's float and the note says the app keeps the counts.
                if (diagnostic.Code == JsmDiagnosticCodes.MergedWithDifference && IsCountsFinerThanAFloat(profile, raw)) continue;
                findings.Add(diagnostic.Severity + " " + diagnostic.Code + " line " + diagnostic.Line + " '" + raw + "': " + diagnostic.Message);
            }

            return findings;
        }

        private static bool IsTelemetryLine(string raw) => raw.TrimStart().StartsWith("TELEMETRY_", StringComparison.OrdinalIgnoreCase);

        // Only for a profile in Counts mode whose stored RWC a float cannot hold, on the line stating that float.
        private static bool IsCountsFinerThanAFloat(UniversalProfile profile, string raw)
        {
            Newtonsoft.Json.Linq.JObject settings = profile.ProfileSettings;
            if (settings == null || (string)settings["CalibMode"] == "RwcMode" || settings["CalibRwc"] == null) return false;
            double rwc = (double)settings["CalibRwc"];
            string jsmFloat = ((float)rwc).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            return jsmFloat != rwc.ToString("R", System.Globalization.CultureInfo.InvariantCulture) &&
                raw.Trim() == "REAL_WORLD_CALIBRATION = " + jsmFloat;
        }

        private static bool LacksTheOutput(UniversalProfile profile, string message)
        {
            string type = DS4MapperTest.Jsm.Projection.JsmOutputCapabilities.OutputType(profile);
            if (type == null) return false;
            if (message.Contains("has no touchpad")) return !DS4MapperTest.Jsm.Projection.JsmOutputCapabilities.HasTouchpad(type);
            if (message.Contains("has no motion sensors")) return !DS4MapperTest.Jsm.Projection.JsmOutputCapabilities.HasMotion(type);
            return false;
        }

        [TestMethod]
        public void EveryTemplate_GeneratedLinesAreOkAndSilent()
        {
            List<string> failures = new List<string>();
            int templates = 0, lines = 0;
            foreach ((string name, UniversalProfile profile) in JsmMergeTestKit.Templates())
            {
                templates++;
                List<string> findings = Findings(profile, out int written);
                lines += written;
                failures.AddRange(findings.Select(finding => name + ": " + finding));
            }

            TestContext.WriteLine(templates + " templates, " + lines + " command lines");
            Assert.AreEqual(26, templates, "templates checked");
            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures.Take(10)));
        }

        [TestMethod]
        public void GeneratedProfiles_GeneratedLinesAreOkAndSilent()
        {
            Random random = new Random(GeneratedSeed + 7);
            List<(string Name, UniversalProfile Profile)> templates = JsmMergeTestKit.Templates().ToList();
            List<JsmSlotCorpus.Slot> slots = JsmSlotCorpus.Generated(500, GeneratedSeed + 7);
            List<string> failures = new List<string>();
            int lines = 0;
            for (int i = 0; i < 2000; i++)
            {
                List<string> findings = Findings(RandomProfile(random, templates, slots), out int written);
                lines += written;
                failures.AddRange(findings.Select(finding => "#" + i + ": " + finding));
            }

            TestContext.WriteLine("2000 generated profiles, " + lines + " command lines");
            Assert.IsTrue(lines > 10000, "enough lines are checked: " + lines);
            Assert.AreEqual(0, failures.Count, failures.Count + " findings: " + string.Join(" || ", failures.Take(10)));
        }

        // A later step: profiles whose sticks are of every kind the stick projections read.
        [TestMethod]
        public void StickProfiles_GeneratedLinesAreOkAndSilent()
        {
            Random random = new Random(GeneratedSeed + 12);
            List<string> failures = new List<string>();
            int lines = 0, stickLines = 0;
            for (int i = 0; i < 2000; i++)
            {
                UniversalProfile profile = JsmMergeTestKit.Baseline();
                if (random.Next(2) == 0) profile = JsmMergeTestKit.Merge(profile, JsmStickProjectionTests.RandomStickScript(random)).Model;
                if (random.Next(4) != 0) profile = JsmStickKit.WithAction(profile, DS4MapperTest.Universal.UniversalInputId.RightStick, JsmStickProjectionTests.RandomStickPayload(random));
                if (random.Next(4) != 0) profile = JsmStickKit.WithAction(profile, DS4MapperTest.Universal.UniversalInputId.LeftStick, JsmStickProjectionTests.RandomStickPayload(random));
                List<string> findings = Findings(profile, out int written);
                lines += written;
                stickLines += JsmExporter.Generate(profile).Text.Split('\n').Count(line => line.Contains("STICK") || line.Contains("FLICK") || line.Contains("ROTATE_"));
                failures.AddRange(findings.Select(finding => "#" + i + ": " + finding));
            }

            TestContext.WriteLine("2000 stick profiles, " + lines + " command lines, " + stickLines + " stick lines");
            Assert.IsTrue(stickLines > 1000, "enough stick lines are checked: " + stickLines);
            Assert.AreEqual(0, failures.Count, failures.Count + " findings: " + string.Join(" || ", failures.Take(10)));
        }
    }
}

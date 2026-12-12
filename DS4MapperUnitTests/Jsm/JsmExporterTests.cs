using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Globalization;
using System.Text;
using static DS4MapperUnitTests.Jsm.JsmExportTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // The generator: generated text merged back onto the
    // same profile changes nothing, for every template profile and for seeded random profiles; the
    // text is official, deterministic and idempotent; the report says what stays in the UI.
    [TestClass]
    public class JsmExporterTests
    {
        private const string UpdateVariable = "JSM_UPDATE_GOLDEN";

        public TestContext TestContext { get; set; }

        private static string GeneratedDirectory()
        {
            return Path.Combine(JsmInterpreterTestKit.GoldenDirectory(), "generated");
        }

        // "DualSense/Default - XInput.json" -> "DualSense - Default - XInput".
        private static string GoldenName(string template)
        {
            return Path.ChangeExtension(template, null).Replace("/", " - ");
        }

        // ---- round trip identity ---------------------------------------------------------------

        [TestMethod]
        public void EveryTemplate_GeneratedTextMergesBackUnchanged()
        {
            List<string> failures = new List<string>();
            List<int> written = new List<int>();
            foreach ((string name, UniversalProfile profile) in JsmMergeTestKit.Templates())
            {
                RoundTrip result = Check(profile);
                written.Add(result.Report.LinesWritten);
                TestContext.WriteLine(name + ": " + result.Report.LinesWritten + " lines, " + result.Report.UiOnly.Count + " UI only, " +
                    result.Report.NotExportedYet.Count + " not exported yet, " + result.Report.Demoted.Count + " demoted");
                if (result.Problem != null)
                {
                    failures.Add(name + ": " + result.Problem);
                }
            }

            foreach (string skipped in JsmMergeTestKit.NotMigrated) TestContext.WriteLine("skipped, not migrated by the app: " + skipped);
            written.Sort();
            TestContext.WriteLine("lines written per template: min " + written.First() + ", median " + written[written.Count / 2] + ", max " + written.Last());
            Assert.AreEqual(26, written.Count, "templates checked");
            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures.Take(5)));
        }

        [TestMethod]
        public void GeneratedProfiles_GeneratedTextMergesBackUnchanged()
        {
            Random random = new Random(GeneratedSeed);
            List<(string Name, UniversalProfile Profile)> templates = JsmMergeTestKit.Templates().ToList();
            List<JsmSlotCorpus.Slot> slots = JsmSlotCorpus.Generated(500, GeneratedSeed);
            List<string> failures = new List<string>();
            int gyro = 0, gyroLines = 0, lines = 0, uiOnly = 0;
            for (int i = 0; i < 2000; i++)
            {
                UniversalProfile profile = RandomProfile(random, templates, slots);
                RoundTrip result = Check(profile);
                if (result.Problem != null)
                {
                    failures.Add("#" + i + ": " + result.Problem + " <<" + result.Text + ">>");
                    if (failures.Count >= 5) break;
                    continue;
                }

                bool hasGyro = profile.Bindings.Any(b => b.ActionSet == 0 && b.ActionLayer == 0 && b.Input == UniversalInputId.Gyroscope);
                gyro += hasGyro ? 1 : 0;
                gyroLines += result.Text.Contains("GYRO_") || result.Text.Contains("MOUSE_X_FROM") ? 1 : 0;
                lines += result.Report.LinesWritten;
                uiOnly += result.Report.UiOnly.Count;
            }

            TestContext.WriteLine("2000 generated profiles: " + gyro + " with a gyro action, " + gyroLines + " with gyro lines, " +
                lines + " lines written, " + uiOnly + " UI only items");
            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures));
            Assert.IsTrue(gyroLines > 200, "enough generated profiles exercise the gyro lines: " + gyroLines);
        }

        // ---- idempotence and determinism ---------------------------------------------------------

        [TestMethod]
        public void EveryTemplate_GenerationIsIdempotent()
        {
            foreach ((string name, UniversalProfile profile) in JsmMergeTestKit.Templates())
            {
                RoundTrip first = Check(profile);
                Assert.IsNull(first.Problem, name);

                (string again, _) = JsmExporter.Generate(first.Merged);
                Assert.AreEqual(first.Text, again, name + ": generate, merge back, generate again gives the same text");

                JsmScriptState state = JsmMergeTestKit.State(first.Text);
                JsmMergeResult once = JsmMergeCompiler.Merge(profile, state);
                JsmMergeResult twice = JsmMergeCompiler.Merge(once.Model, JsmMergeTestKit.State(first.Text));
                Assert.IsTrue(twice.Report.NoChanges, name + ": " + twice.Report.Render());
                Assert.AreEqual(JsmMergeTestKit.Json(once.Model).ToString(Formatting.None), JsmMergeTestKit.Json(twice.Model).ToString(Formatting.None),
                    name + ": merging the generated text twice is a no-op");
            }
        }

        [TestMethod]
        public void GeneratedProfiles_GenerationIsIdempotent()
        {
            Random random = new Random(GeneratedSeed + 1);
            List<(string Name, UniversalProfile Profile)> templates = JsmMergeTestKit.Templates().ToList();
            List<JsmSlotCorpus.Slot> slots = JsmSlotCorpus.Generated(500, GeneratedSeed + 1);
            for (int i = 0; i < 300; i++)
            {
                UniversalProfile profile = RandomProfile(random, templates, slots);
                RoundTrip first = Check(profile);
                Assert.IsNull(first.Problem, "#" + i);
                (string again, JsmGenerationReport report) = JsmExporter.Generate(first.Merged);
                Assert.AreEqual(first.Text, again, "#" + i);
                Assert.AreEqual(first.Report.Render(), report.Render(), "#" + i + ": the report describes the same model");
                JsmMergeResult twice = JsmMergeCompiler.Merge(first.Merged, JsmMergeTestKit.State(first.Text));
                Assert.IsTrue(twice.Report.NoChanges, "#" + i + ": " + twice.Report.Render());
            }
        }

        [TestMethod]
        public void Generation_IsDeterministic_AndUsesCrlfAndTheHeader()
        {
            foreach ((string name, UniversalProfile profile) in JsmMergeTestKit.Templates())
            {
                (string text, JsmGenerationReport report) = JsmExporter.Generate(profile);
                (string again, JsmGenerationReport reportAgain) = JsmExporter.Generate(profile.Clone());
                Assert.AreEqual(text, again, name);
                Assert.AreEqual(report.Render(), reportAgain.Render(), name);

                string[] lines = text.Split("\r\n");
                Assert.AreEqual(string.Empty, lines.Last(), name + ": the text ends with a line ending");
                Assert.IsFalse(text.Replace("\r\n", string.Empty).Contains('\n'), name + ": only \\r\\n line endings");
                // JSM_custom_curve's layout (JsmccLayout): the required lines open every text.
                StringAssert.StartsWith(text, "# Required Settings\r\nRESET_MAPPINGS\r\nTELEMETRY_ENABLED = ON\r\nTELEMETRY_PORT = 8974\r\n", name);
                Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(text, @"\d{4}-\d{2}-\d{2}|\d{1,2}/\d{1,2}/\d{4}"), name + ": no date");
            }
        }

        // ---- golden text and the report --------------------------------------------------------

        [TestMethod]
        public void EveryTemplate_MatchesItsGoldenText()
        {
            string directory = GeneratedDirectory();
            bool update = Environment.GetEnvironmentVariable(UpdateVariable) == "1";
            List<string> different = new List<string>();
            foreach ((string name, UniversalProfile profile) in JsmMergeTestKit.Templates())
            {
                (string text, JsmGenerationReport report) = JsmExporter.Generate(profile);
                string textPath = Path.Combine(directory, GoldenName(name) + ".generated.txt");
                string reportPath = Path.Combine(directory, GoldenName(name) + ".report.txt");
                JsmGoldenPreview.Write(textPath, text);
                JsmGoldenPreview.Write(reportPath, report.Render());
                if (update)
                {
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(textPath, text, new UTF8Encoding(false));
                    File.WriteAllText(reportPath, report.Render(), new UTF8Encoding(false));
                }

                if (!File.Exists(textPath) || File.ReadAllText(textPath, Encoding.UTF8) != text)
                {
                    different.Add(Path.GetFileName(textPath));
                }

                if (!File.Exists(reportPath) || File.ReadAllText(reportPath, Encoding.UTF8) != report.Render())
                {
                    different.Add(Path.GetFileName(reportPath));
                }
            }

            Assert.AreEqual(0, different.Count, "Generated text differs from its golden or is missing: " + string.Join(", ", different) +
                ". Review the change, then regenerate with " + UpdateVariable + "=1.");
        }

        // A profile like the app's default: a GyroMouseAction that keeps the app's dead zone of 0.2
        // (not stored, so the default applies), jitter compensation and the mouse offset turned on.
        private static UniversalProfile DefaultLikeGyroProfile()
        {
            UniversalProfile profile = JsmMergeTestKit.Templates().Single(t => t.Name == "DualSense/Default - XInput.json").Profile;
            SetPayload(profile, UniversalInputId.Gyroscope, JObject.Parse(
                @"{""ActionMode"":""GyroMouseAction"",""Settings"":{""Sensitivity"":2.0,""VerticalSensitivity"":1.5,""JitterCompensation"":true,""UseMouseOffset"":true,
                   ""TriggerButtons"":""AxisRTrigger"",""TriggerActivates"":true,""EvalCond"":""Or"",
                   ""HorizontalControl"":""Yaw"",""VerticalControl"":""Pitch"",""HorizontalInvert"":false,""VerticalInvert"":false}}"));
            return profile;
        }

        [TestMethod]
        public void Report_ListsTheGyroUiOnlySettingsThatChangeFeel()
        {
            UniversalProfile profile = DefaultLikeGyroProfile();
            RoundTrip result = Check(profile);
            Assert.IsNull(result.Problem);
            TestContext.WriteLine(result.Text);
            TestContext.WriteLine(result.Report.Render());

            JsmUiOnlyItem deadZone = result.Report.UiOnly.Single(item => item.Feature == "Gyro dead zone");
            Assert.IsTrue(deadZone.AffectsFeelInJsm);
            StringAssert.Contains(deadZone.Reason, "0.2");
            Assert.IsTrue(result.Report.UiOnly.Single(item => item.Feature == "Gyro jitter compensation").AffectsFeelInJsm);
            Assert.IsTrue(result.Report.UiOnly.Single(item => item.Feature == "Gyro mouse offset").AffectsFeelInJsm);

            // The parts JSM can say are written.
            StringAssert.Contains(result.Text, "GYRO_SENS = 2 1.5\r\n");
            StringAssert.Contains(result.Text, "GYRO_ON = ZR\r\n");

            // UseMouseOffset false is not worth reporting, and never appears in the text.
            JObject settings = (JObject)JsmMergeTestKit.PayloadOf(profile, UniversalInputId.Gyroscope)["Settings"];
            settings["UseMouseOffset"] = false;
            (string text, JsmGenerationReport report) = JsmExporter.Generate(profile);
            Assert.IsFalse(report.UiOnly.Any(item => item.Feature == "Gyro mouse offset"));
            Assert.IsFalse(text.Contains("OFFSET", StringComparison.Ordinal));
        }

        [TestMethod]
        public void Report_ListsEveryGyroResidueThatIsSet()
        {
            UniversalProfile profile = DefaultLikeGyroProfile();
            JObject settings = (JObject)JsmMergeTestKit.PayloadOf(profile, UniversalInputId.Gyroscope)["Settings"];
            settings["VerticalDeadZone"] = 0.1;
            settings["SmoothingEnabled"] = true;
            settings["MinThreshold"] = 0.5;
            settings["GyroAngleSnapDegrees"] = 5.0;
            settings["GyroSmoothAngleSnap"] = true;
            settings["MultiplierCompensation"] = true;
            settings["AccelerationMultiplier"] = 1.5;
            settings["Toggle"] = true;
            settings["ActivationHoldMs"] = 120;
            settings["InvertGyroEnabled"] = true;
            settings["TriggerSensitivityModifierEnabled"] = true;
            // A customised override held by a paddle (no JSM name): it changes the feel and stays in the app.
            settings["ButtonSensitivityOverrideEnabled"] = true;
            settings["ButtonSensitivityOverrideButtons"] = "BtnLGrip";
            settings["ButtonSensitivityOverrideCustomised"] = true;
            settings["ButtonSensitivityOverrideSensitivity"] = 2.0;
            settings["AccelCurve"] = "Cubic";

            RoundTrip result = Check(profile);
            Assert.IsNull(result.Problem);
            string[] expected =
            {
                "Gyro dead zone", "Gyro vertical dead zone", "Gyro jitter compensation", "Gyro smoothing", "Gyro minimum output threshold",
                "Gyro multiplier compensation", "Gyro acceleration multiplier", "Gyro toggle",
                "Gyro activation hold", "Gyro invert by buttons", "Trigger sensitivity modifier", "Button sensitivity override", "Gyro mouse offset",
            };
            foreach (string feature in expected)
            {
                JsmUiOnlyItem item = result.Report.UiOnly.SingleOrDefault(found => found.Feature == feature);
                Assert.IsNotNull(item, feature + " is reported: " + result.Report.Render());
                Assert.IsTrue(item.AffectsFeelInJsm, feature);
            }

            // The Cubic curve makes the sensitivity UI only, and the toggle makes GYRO_ON UI only.
            JsmUiOnlyItem curve = result.Report.UiOnly.Single(item => item.Feature == "GYRO_SENS");
            StringAssert.Contains(curve.Reason, "Cubic");
            Assert.IsTrue(curve.AffectsFeelInJsm);
            Assert.IsTrue(result.Report.UiOnly.Any(item => item.Feature == "GYRO_ON" && item.Reason.Contains("toggles")));
            Assert.IsFalse(result.Text.Contains("GYRO_SENS") || result.Text.Contains("GYRO_ON"), result.Text);
        }

        // No line is ever written for a projection that reads UiOnly.
        [TestMethod]
        public void NoLineIsWrittenForAUiOnlyProjection()
        {
            Random random = new Random(GeneratedSeed + 2);
            List<(string Name, UniversalProfile Profile)> templates = JsmMergeTestKit.Templates().ToList();
            List<JsmSlotCorpus.Slot> slots = JsmSlotCorpus.Generated(500, GeneratedSeed + 2);
            int checkedUiOnly = 0;
            IEnumerable<UniversalProfile> profiles = templates.Select(t => t.Profile)
                .Concat(Enumerable.Range(0, 300).Select(_ => RandomProfile(random, templates, slots)));
            foreach (UniversalProfile profile in profiles)
            {
                (string text, JsmGenerationReport report) = JsmExporter.Generate(profile);
                Assert.IsTrue(report.Succeeded, report.Render());
                string[] lines = text.Split("\r\n");
                foreach (JsmButtonTarget target in JsmButtonMap.Targets)
                {
                    if (JsmMergeCompiler.Read(profile, target.Button, JsmMergeCompiler.Consensus(profile)).Kind != JsmReadKind.UiOnly) continue;
                    checkedUiOnly++;
                    Assert.IsFalse(lines.Any(line => line.StartsWith(target.Name + " = ", StringComparison.Ordinal) ||
                        line.StartsWith(target.Name + "," + target.Name + " = ", StringComparison.Ordinal)), target.Name + ": " + text);
                }

                foreach ((string group, JsmSettingRead read) in JsmGyroProjection.Read(profile).Reads)
                {
                    if (read.Kind != JsmReadKind.UiOnly) continue;
                    checkedUiOnly++;
                    string[] commands = group == JsmGyroProjection.SensitivityGroup
                        ? new[] { "GYRO_SENS", "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD" }
                        : group == JsmGyroProjection.ButtonGroup ? new[] { "GYRO_ON", "GYRO_OFF", "NO_GYRO_BUTTON" } : new[] { group };
                    Assert.IsFalse(lines.Any(line => commands.Any(command => line.StartsWith(command + " = ", StringComparison.Ordinal))), group + ": " + text);
                    Assert.IsTrue(report.UiOnly.Any(item => item.Feature == group) || report.NotExportedYet.Any(item => item.Feature == "GYRO_OUTPUT"),
                        group + " is reported: " + report.Render());
                }
            }

            Assert.IsTrue(checkedUiOnly > 1000, "UI only projections checked: " + checkedUiOnly);
        }

        [TestMethod]
        public void GenerationReport_ListsAppOnlyTriggers_AndRemainingFeatures()
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            SetPayload(profile, UniversalInputId.RightStick, JObject.Parse(@"{""ActionMode"":""StickMouseAction"",""Settings"":{""OutputCurve"":""Quadratic""}}"));
            SetPayload(profile, UniversalInputId.LeftStick, JObject.Parse(@"{""ActionMode"":""StickPadAction"",""Bindings"":{},""Settings"":{""PadMode"":""EightWay""}}"));
            SetPayload(profile, UniversalInputId.LeftTrigger, JObject.Parse(@"{""ActionMode"":""TriggerDualStageAction"",""SoftPull"":{""Functions"":[]},""FullPull"":{""Functions"":[]}}"));
            SetPayload(profile, UniversalInputId.RightTrigger, JObject.Parse(@"{""ActionMode"":""TriggerButtonAction"",""Functions"":[]}"));
            SetPayload(profile, UniversalInputId.DPadUp, JObject.Parse(@"{""ActionMode"":""DPadTranslateAction""}"));
            SetPayload(profile, UniversalInputId.LeftShoulder, JObject.Parse(
                @"{""ActionMode"":""ButtonAction"",""Functions"":[{""Type"":""NormalPress"",""OutputActions"":[{""Type"":""HoldActionLayer"",""ChangeToLayer"":1}]}]}"));

            (string text, JsmGenerationReport report) = JsmExporter.Generate(profile);
            TestContext.WriteLine(report.Render());
            Assert.IsTrue(report.Succeeded, report.Render());
            // A later step: the sticks are read by their mode projections. These two use settings JoyShockMapper does not
            // have, so they are UI only, each reported once by its mode (they were "not exported yet" before).
            Assert.IsTrue(report.UiOnly.Any(item => item.Feature == "Right stick mode" && item.Reason.Contains("output curve Quadratic")), report.Render());
            Assert.IsTrue(report.UiOnly.Any(item => item.Feature == "Left stick mode" && item.Reason.Contains("EightWay mode")), report.Render());
            Assert.IsFalse(report.NotExportedYet.Any(item => item.Feature.Contains("STICK_MODE")));
            Assert.IsTrue(report.UiOnly.Any(item => item.Feature == "Left trigger mode" && item.Reason.Contains("below the safe minimum")));
            Assert.IsFalse(report.NotExportedYet.Any(item => item.Feature == "ZL_MODE"));
            Assert.IsTrue(report.UiOnly.Any(item => item.Feature == "TRIGGER_THRESHOLD" && item.Step == 0));
            // The app's layers stay in the app (the text's chords are Chorded presses): UI only, not "later".
            Assert.IsTrue(report.UiOnly.Any(item => item.Feature == "Layer outputs" && item.Step == 0 && item.Location.Contains("LeftShoulder")));
            Assert.IsFalse(report.NotExportedYet.Any(item => item.Location.Contains("LeftShoulder")));
            Assert.IsTrue(report.NotExportedYet.Any(item => item.Feature == "D-pad mode" && item.Step == 12 && item.Reason.Contains("DPadTranslateAction")));
            Assert.IsFalse(report.UiOnly.Any(item => item.Feature == "Button UP"), "a D-pad in another mode is reported once, as NotExportedYet");
            Assert.IsFalse(report.UiOnly.Any(item => item.Feature.StartsWith("Button R", StringComparison.Ordinal) && item.Location.Contains("RightStick")),
                "a stick in another mode is reported once, by its mode");
            Assert.IsFalse(text.Contains("_STICK_MODE") || text.Contains("ZL_MODE") || text.Contains("TRIGGER_THRESHOLD"));
        }

        [TestMethod]
        public void ASeparateFullPullButton_StaysUiOnly_WithoutADualStageTrigger()
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            SetPayload(profile, UniversalInputId.RightTriggerFullPull, JObject.Parse(
                @"{""ActionMode"":""ButtonAction"",""Functions"":[{""Type"":""NormalPress"",""OutputActions"":[{""Type"":""Keyboard"",""Code"":""F""}]}]}"));

            RoundTrip result = Check(profile);
            Assert.IsNull(result.Problem, result.Text);
            Assert.IsFalse(result.Text.Contains("ZRF = F"));
            JsmUiOnlyItem button = result.Report.UiOnly.Single(item => item.Feature == "Button ZRF");
            Assert.AreEqual(0, button.Step);
            StringAssert.Contains(button.Reason, "separate full pull button stays in the app");
        }

        [TestMethod]
        public void Report_ListsOtherLayersExtraInputsCameraTurnAndCycles()
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            profile.ActionSets[0].Layers.Add(new UniversalProfileActionLayer { Index = 1, Name = "Aim" });
            profile.ActionSets[0].Layers[1].Actions.Add(new JObject { ["id"] = 0, ["type"] = "ButtonNoAction", ["payload"] = new JObject { ["Id"] = 0, ["ActionMode"] = "ButtonNoAction" } });
            SetPayload(profile, UniversalInputId.LeftRearPrimary, JObject.Parse(
                @"{""ActionMode"":""ButtonAction"",""Functions"":[{""Type"":""NormalPress"",""OutputActions"":[{""Type"":""Keyboard"",""Code"":""A""}]}]}"));
            SetPayload(profile, UniversalInputId.FaceButtonEast, JObject.Parse(
                @"{""ActionMode"":""ButtonAction"",""Functions"":[{""Type"":""NormalPress"",""OutputActions"":[{""Type"":""CameraTurn"",""CameraTurnDegrees"":90}]}]}"));
            profile.ProfileSettings["CycleBindings"] = new JArray(new JObject { ["CycleId"] = "c" });

            (_, JsmGenerationReport report) = JsmExporter.Generate(profile);
            TestContext.WriteLine(report.Render());
            Assert.IsTrue(report.UiOnly.Any(item => item.Feature.StartsWith("Action set 0", StringComparison.Ordinal) && item.Feature.Contains("layer 1")));
            Assert.IsTrue(report.UiOnly.Any(item => item.Feature == "Input LeftRearPrimary" && item.AffectsFeelInJsm));
            Assert.IsTrue(report.UiOnly.Any(item => item.Feature == "Camera turn"));
            Assert.IsTrue(report.UiOnly.Any(item => item.Feature == "Cycle bindings"));
            Assert.IsFalse(JsmExporter.Generate(profile).Text.Contains("\r\nE = "), "a binding that sends only a camera turn has no line");
        }

        [TestMethod]
        public void Report_ListsButtonResidueKeptNextToAWrittenLine()
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            SetPayload(profile, UniversalInputId.FaceButtonEast, JObject.Parse(
                @"{""ActionMode"":""ButtonAction"",""Functions"":[{""Type"":""NormalPress"",""Settings"":{""Interruptable"":false},
                   ""OutputActions"":[{""Type"":""Keyboard"",""Code"":""Q""},{""Type"":""CameraTurn"",""CameraTurnDegrees"":90}]}]}"));

            RoundTrip result = Check(profile);
            Assert.IsNull(result.Problem);
            TestContext.WriteLine(result.Text + result.Report.Render());
            StringAssert.Contains(result.Text, "\r\nE = Q\r\n");
            Assert.IsTrue(result.Report.UiOnly.Any(item => item.Feature == "Button E" && item.Reason.StartsWith("kept next to the line", StringComparison.Ordinal)),
                result.Report.Render());
        }

        // ---- timing ------------------------------------------------------------------------------

        [TestMethod]
        public void Timing_IsWrittenOnlyWhenItDiffersFromJsmAndAWrittenBindingUsesIt()
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            JObject Hold(string tap, string hold, int ms) => JObject.Parse(
                @"{""ActionMode"":""ButtonAction"",""Functions"":[
                    {""Type"":""Release"",""Settings"":{""MaxHoldTimeEnabled"":true,""MaxHoldTimeMs"":" + ms + @",""DelayDuration"":40},""OutputActions"":[{""Type"":""Keyboard"",""Code"":""" + tap + @"""}]},
                    {""Type"":""HoldPress"",""Settings"":{""HoldTime"":" + ms + @"},""OutputActions"":[{""Type"":""Keyboard"",""Code"":""" + hold + @"""}]}]}");
            SetPayload(profile, UniversalInputId.FaceButtonEast, Hold("R", "E", 200));
            SetPayload(profile, UniversalInputId.FaceButtonSouth, Hold("F", "G", 200));
            SetPayload(profile, UniversalInputId.FaceButtonWest, Hold("H", "J", 300));

            RoundTrip result = Check(profile);
            Assert.IsNull(result.Problem, result.Text);
            TestContext.WriteLine(result.Text + result.Report.Render());
            StringAssert.Contains(result.Text, "HOLD_PRESS_TIME = 200\r\n");
            StringAssert.Contains(result.Text, "E = R E\r\n", "the shortest spelling of a tap then a hold");
            Assert.IsFalse(result.Text.Contains("\r\nW = "), "W's hold time differs from the consensus: UI only");
            Assert.IsTrue(result.Report.UiOnly.Any(item => item.Feature == "Button W"));
            Assert.IsFalse(result.Text.Contains("DBL_PRESS_WINDOW") || result.Text.Contains("TURBO_PERIOD") || result.Text.Contains("SIM_PRESS_WINDOW"));

            // At JSM's own 150 ms nothing is written.
            UniversalProfile standard = JsmMergeTestKit.Baseline();
            SetPayload(standard, UniversalInputId.FaceButtonEast, Hold("R", "E", 150));
            Assert.IsFalse(JsmExporter.Generate(standard).Text.Contains("HOLD_PRESS_TIME"));
        }

        // ---- gyro, calibration and profile settings ----------------------------------------------

        [TestMethod]
        [DataRow("{\"Sensitivity\":2.0,\"VerticalSensitivity\":2.0}", "GYRO_SENS = 2")]
        [DataRow("{\"Sensitivity\":1.3,\"VerticalSensitivity\":0.1}", "GYRO_SENS = 1.3 0.1")]
        [DataRow("{\"AccelCurve\":\"Linear\",\"MinAccelXSens\":1.0,\"MinAccelYSens\":1.0,\"MaxAccelXSens\":3.0,\"MaxAccelYSens\":2.5,\"MinGyroThreshold\":5.0,\"MaxGyroThreshold\":50.0}",
            "MIN_GYRO_SENS = 1\r\nMAX_GYRO_SENS = 3 2.5\r\nMIN_GYRO_THRESHOLD = 5\r\nMAX_GYRO_THRESHOLD = 50")]
        [DataRow("{\"Sensitivity\":2.0,\"VerticalSensitivity\":2.0,\"GyroSpace\":\"PlayerTurn\"}", "GYRO_SPACE = PLAYER_TURN")]
        [DataRow("{\"Sensitivity\":2.0,\"VerticalSensitivity\":2.0,\"HorizontalControl\":\"Roll\",\"VerticalControl\":\"None\"}", "MOUSE_X_FROM_GYRO_AXIS = Z\r\nMOUSE_Y_FROM_GYRO_AXIS = NONE")]
        [DataRow("{\"Sensitivity\":2.0,\"VerticalSensitivity\":2.0,\"HorizontalControl\":\"Yaw\",\"HorizontalInvert\":true,\"GyroSpaceInvertX\":true}", "GYRO_AXIS_X = INVERTED")]
        [DataRow("{\"Sensitivity\":2.0,\"VerticalSensitivity\":2.0,\"InvertX\":true,\"GyroSpaceInvertX\":true}", "GYRO_AXIS_X = INVERTED")]
        [DataRow("{\"Sensitivity\":2.0,\"VerticalSensitivity\":2.0,\"TriggerButtons\":\"BtnLShoulder\",\"TriggerActivates\":false}", "GYRO_OFF = L")]
        public void Gyro_ExactValuesAreWritten(string settings, string expected)
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            SetPayload(profile, UniversalInputId.Gyroscope, new JObject { ["ActionMode"] = "GyroMouseAction", ["Settings"] = JObject.Parse(settings) });

            RoundTrip result = Check(profile);
            Assert.IsNull(result.Problem, result.Text);
            StringAssert.Contains(result.Text, "\r\n" + expected + "\r\n", result.Text);
        }

        [TestMethod]
        [DataRow("{\"AccelCurve\":\"Cubic\"}", "GYRO_SENS", "Cubic")]
        [DataRow("{\"Sensitivity\":0.123456789012,\"VerticalSensitivity\":1.0}", "GYRO_SENS", "single precision")]
        [DataRow("{\"HorizontalControl\":\"Yaw\",\"HorizontalInvert\":true,\"GyroSpaceInvertX\":false}", "GYRO_AXIS_X", "inverted differently")]
        [DataRow("{\"GyroSpace\":\"PlayerTurn\",\"HorizontalControl\":\"Roll\"}", "MOUSE_X_FROM_GYRO_AXIS", "LocalSpace")]
        [DataRow("{\"HorizontalControl\":\"YawPlusRoll\",\"HorizontalYawContribution\":60.0}", "MOUSE_X_FROM_GYRO_AXIS", "yaw share")]
        [DataRow("{\"HorizontalControl\":\"YawPlusRoll\",\"VerticalControl\":\"Roll\"}", "MOUSE_X_FROM_GYRO_AXIS", "vertical")]
        [DataRow("{\"TriggerButtons\":[\"BtnSouth\",\"BtnEast\"]}", "GYRO_ON", "several")]
        [DataRow("{\"TriggerButtons\":[]}", "GYRO_ON", "never")]
        [DataRow("{\"TriggerButtons\":\"BtnSouth\",\"ActivationHoldMs\":100}", "GYRO_ON", "hold")]
        public void Gyro_ValuesJsmCannotSayStayInTheUi(string settings, string feature, string reason)
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            JObject values = JObject.Parse(settings);
            values["Sensitivity"] ??= 2.0;
            values["VerticalSensitivity"] ??= 2.0;
            SetPayload(profile, UniversalInputId.Gyroscope, new JObject { ["ActionMode"] = "GyroMouseAction", ["Settings"] = values });

            RoundTrip result = Check(profile);
            Assert.IsNull(result.Problem, result.Text);
            JsmUiOnlyItem item = result.Report.UiOnly.SingleOrDefault(found => found.Feature == feature);
            Assert.IsNotNull(item, result.Report.Render());
            StringAssert.Contains(item.Reason, reason);
        }

        [TestMethod]
        public void Calibration_VirtualControllerAndLightBar_AreWritten()
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            profile.ProfileSettings["CalibRwc"] = 5.3333;
            profile.ProfileSettings["CalibInGameSens"] = 2.0;
            profile.ProfileSettings["CalibCounts"] = 5.3333 * 360.0 / 2.0;
            profile.ProfileSettings["CalibMode"] = "RwcMode";
            profile.ProfileSettings["CalibPreset"] = "Custom";
            profile.ProfileSettings["OutputGamepadSettings"] = new JObject { ["Enabled"] = true, ["OutputGamepad"] = "DualShock4" };
            profile.ProfileSettings["LightbarSettings"] = new JObject { ["Mode"] = "SolidColor", ["SolidColor"] = new JObject { ["red"] = 18, ["green"] = 52, ["blue"] = 86 } };

            RoundTrip result = Check(profile);
            Assert.IsNull(result.Problem, result.Text);
            // The vibration option is off (the app's default): JoyShockMapper's RUMBLE default is ON, so it is said.
            // Each line is under the heading JSM_custom_curve's editor files it under (the virtual controller first, which is the one difference).
            StringAssert.Contains(result.Text, "# Virtual Controller\r\nVIRTUAL_CONTROLLER = DS4\r\n");
            StringAssert.Contains(result.Text, "# Custom\r\nRUMBLE = OFF\r\n");
            StringAssert.Contains(result.Text, "# Global\r\nLIGHT_BAR = x123456\r\n");
            StringAssert.Contains(result.Text, "# Gyro Behavior\r\nREAL_WORLD_CALIBRATION = 5.3333\r\nIN_GAME_SENS = 2\r\n");
        }

        [TestMethod]
        public void Calibration_InCountsMode_IsWritten()
        {
            // Counts mode is only how the panel takes the numbers: the calibration itself is the same
            // REAL_WORLD_CALIBRATION and IN_GAME_SENS, and merging them back keeps Counts mode.
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            profile.ProfileSettings["CalibRwc"] = 14.2857;
            profile.ProfileSettings["CalibInGameSens"] = 1.0;
            profile.ProfileSettings["CalibCounts"] = 14.2857 * 360.0;
            profile.ProfileSettings.Remove("CalibMode");
            profile.ProfileSettings["CalibPreset"] = "VALORANT"; // the panel matches the preset to the RWC

            RoundTrip result = Check(profile);
            Assert.IsNull(result.Problem, result.Text);
            StringAssert.Contains(result.Text, "\r\nREAL_WORLD_CALIBRATION = 14.2857\r\n");
            Assert.IsFalse(result.Report.UiOnly.Any(found => found.Feature == "REAL_WORLD_CALIBRATION"), result.Report.Render());
        }

        [TestMethod]
        public void Calibration_InCountsMode_WithCountsThatDisagree_StaysInTheUi()
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            profile.ProfileSettings["CalibRwc"] = 14.2857;
            profile.ProfileSettings["CalibInGameSens"] = 1.0;
            profile.ProfileSettings["CalibCounts"] = 30303.0303;
            profile.ProfileSettings.Remove("CalibMode");

            RoundTrip result = Check(profile);
            Assert.IsNull(result.Problem, result.Text);
            Assert.IsFalse(result.Text.Contains("REAL_WORLD_CALIBRATION"));
            JsmUiOnlyItem item = result.Report.UiOnly.Single(found => found.Feature == "REAL_WORLD_CALIBRATION");
            StringAssert.Contains(item.Reason, "do not agree");
            Assert.IsTrue(item.AffectsFeelInJsm);
        }

        // ---- read only API -------------------------------------------------------------------------

        [TestMethod]
        public void TryGenerateInitialText_RefusesAProfileWithStoredText()
        {
            UniversalProfile profile = JsmMergeTestKit.Templates().First().Profile;
            Assert.IsTrue(JsmExporter.TryGenerateInitialText(profile, out string text, out JsmGenerationReport report));
            Assert.IsTrue(text.Length > 0);
            Assert.IsTrue(report.Succeeded);

            profile.ExtensionData["jsm"] = new JObject { ["version"] = 1, ["text"] = "GYRO_SENS = 2\r\n" };
            string before = JsmMergeTestKit.Json(profile).ToString(Formatting.None);
            Assert.IsFalse(JsmExporter.TryGenerateInitialText(profile, out text, out report));
            Assert.IsNull(text);
            Assert.IsNull(report);
            Assert.AreEqual(before, JsmMergeTestKit.Json(profile).ToString(Formatting.None));
        }

        [TestMethod]
        public void ExportToFile_WritesTheTextAndNeverTouchesTheProfileOrItsStoredText()
        {
            UniversalProfile profile = JsmMergeTestKit.Templates().First().Profile;
            profile.ExtensionData["jsm"] = new JObject { ["version"] = 1, ["text"] = "# mine\r\nGYRO_SENS = 2\r\n" };
            string before = JsmMergeTestKit.Json(profile).ToString(Formatting.None);
            string path = Path.Combine(Path.GetTempPath(), "jsm-export-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                JsmGenerationReport report = JsmExporter.ExportToFile(profile, path);
                Assert.IsTrue(report.Succeeded);
                Assert.AreEqual(JsmExporter.Generate(profile).Text, File.ReadAllText(path, Encoding.UTF8));
                Assert.AreEqual(before, JsmMergeTestKit.Json(profile).ToString(Formatting.None));
                Assert.AreEqual("# mine\r\nGYRO_SENS = 2\r\n", (string)profile.ExtensionData["jsm"]["text"]);
            }
            finally
            {
                File.Delete(path);
            }
        }

        // ---- never throws ----------------------------------------------------------------------------

        [TestMethod]
        public void RandomAndMalformedModels_NeverThrow()
        {
            Random random = new Random(GeneratedSeed + 3);
            List<(string Name, UniversalProfile Profile)> templates = JsmMergeTestKit.Templates().ToList();
            List<JsmSlotCorpus.Slot> slots = JsmSlotCorpus.Generated(500, GeneratedSeed + 3);
            int failed = 0;
            for (int i = 0; i < 2000; i++)
            {
                UniversalProfile profile = RandomProfile(random, templates, slots);
                Break(profile, random);
                (string text, JsmGenerationReport report) result = default;
                try
                {
                    result = JsmExporter.Generate(profile);
                }
                catch (Exception exception)
                {
                    Assert.Fail("#" + i + " threw " + exception);
                }

                Assert.IsNotNull(result.report, "#" + i);
                if (!result.report.Succeeded)
                {
                    failed++;
                    Assert.AreEqual(string.Empty, result.text, "#" + i + ": a failed generation has no text");
                    Assert.IsTrue(result.report.Failures.All(failure => failure.Code == JsmDiagnosticCodes.InternalError), "#" + i);
                }
            }

            (string none, JsmGenerationReport nullReport) = JsmExporter.Generate(null);
            Assert.AreEqual(string.Empty, none);
            Assert.AreEqual(JsmDiagnosticCodes.InternalError, nullReport.Failures.Single().Code);
            TestContext.WriteLine("malformed models that ended in JSM0700: " + failed + " of 2000");
        }

        // Damages the profile in the ways a hand edited or broken file can be damaged.
        private static void Break(UniversalProfile profile, Random random)
        {
            List<JObject> actions = profile.ActionSets.SelectMany(set => set.Layers).SelectMany(layer => layer.Actions).ToList();
            int damage = random.Next(4);
            for (int i = 0; i < damage && actions.Count > 0; i++)
            {
                JObject action = actions[random.Next(actions.Count)];
                JObject payload = action["payload"] as JObject;
                switch (random.Next(9))
                {
                    case 0: payload?.Remove("Functions"); break;
                    case 1: if (payload != null) payload["ActionMode"] = "UnknownActionMode"; break;
                    case 2: if (payload != null) payload["Functions"] = "not a list"; break;
                    case 3: action["payload"] = new JArray(1, 2); break;
                    case 4: if (payload?["Settings"] is JObject settings) foreach (JProperty property in settings.Properties().ToList()) property.Value = "wrong"; break;
                    case 5: action["id"] = "seven"; break;
                    case 6: if (payload?["Functions"] is JArray funcs && funcs.Count > 0) funcs[0] = 42; break;
                    case 7: action.Remove("payload"); break;
                    default: if (payload != null) payload["Settings"] = new JArray(); break;
                }
            }

            switch (random.Next(6))
            {
                case 0: profile.ProfileSettings["CalibRwc"] = "abc"; break;
                case 1: profile.ProfileSettings["OutputGamepadSettings"] = 5; break;
                case 2: profile.ProfileSettings["LightbarSettings"] = new JObject { ["Mode"] = "SolidColor", ["SolidColor"] = "red" }; break;
                case 3: profile.Bindings.Add(new UniversalProfileBinding { ActionSet = 0, ActionLayer = 0, Input = UniversalInputId.FaceButtonNorth, Action = 999 }); break;
                case 4: profile.ProfileSettings = null; break;
                default: break;
            }
        }
    }
}

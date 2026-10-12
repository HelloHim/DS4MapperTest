using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmExportTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // The generator's self check (JSM_PLAN.md 8.3 step 4) as mutation control: a deliberately broken
    // read, injected through JsmExporter's test seam, is caught and demoted, never silently written;
    // a profile the demotions cannot fix gives no text and JSM0700.
    [TestClass]
    public class JsmGenerationSelfCheckTests
    {
        public TestContext TestContext { get; set; }

        private static JsmProjectionRead Exact(string command, string value)
        {
            return new JsmProjectionRead(JsmReadKind.Exact, new[] { new JsmSettingLine(command, value) }, null);
        }

        // E holds a turbo binding, which reads UiOnly; the broken read claims it is "E = Q".
        private static UniversalProfile TurboOnE()
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            SetPayload(profile, UniversalInputId.FaceButtonEast, JObject.Parse(
                @"{""ActionMode"":""ButtonAction"",""Functions"":[{""Type"":""NormalPress"",""Settings"":{""TurboEnabled"":true,""TurboDurationMs"":40},
                   ""OutputActions"":[{""Type"":""Keyboard"",""Code"":""Q""}]}]}"));
            SetPayload(profile, UniversalInputId.FaceButtonSouth, JObject.Parse(
                @"{""ActionMode"":""ButtonAction"",""Functions"":[{""Type"":""NormalPress"",""OutputActions"":[{""Type"":""Keyboard"",""Code"":""Space""}]}]}"));
            return profile;
        }

        [TestMethod]
        public void ABrokenButtonRead_IsCaughtAndDemoted()
        {
            UniversalProfile profile = TurboOnE();
            Assert.IsFalse(JsmExporter.Generate(profile).Text.Contains("\r\nE = "), "the real read keeps the turbo binding in the UI");

            (string text, JsmGenerationReport report) = JsmExporter.Generate(profile,
                projection => projection.Name == "E" ? projection.WithRead(model => Exact("E", "Q")) : projection);

            TestContext.WriteLine(text + report.Render());
            Assert.IsTrue(report.Succeeded, report.Render());
            Assert.IsFalse(text.Contains("\r\nE = "), "the broken line is never emitted");
            StringAssert.Contains(text, "\r\nS = SPACE\r\n", "the other lines stay");
            JsmUiOnlyItem demoted = report.Demoted.Single();
            Assert.AreEqual("Button E", demoted.Feature);
            StringAssert.Contains(demoted.Reason, "does not round trip");
            Assert.AreEqual(2, report.SelfCheckPasses);
        }

        [TestMethod]
        public void ABrokenGyroRead_IsCaughtAndDemoted()
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            SetPayload(profile, UniversalInputId.Gyroscope, JObject.Parse(
                @"{""ActionMode"":""GyroMouseAction"",""Settings"":{""AccelCurve"":""Cubic"",""Sensitivity"":2.0,""VerticalSensitivity"":2.0,
                   ""MinAccelXSens"":1.0,""MaxAccelXSens"":3.0,""MinGyroThreshold"":5.0,""MaxGyroThreshold"":50.0}}"));

            (string text, JsmGenerationReport report) = JsmExporter.Generate(profile,
                projection => projection.Name == JsmGyroProjection.SensitivityGroup ? projection.WithRead(model => Exact("GYRO_SENS", "2")) : projection);

            TestContext.WriteLine(text + report.Render());
            Assert.IsTrue(report.Succeeded, report.Render());
            Assert.IsFalse(text.Contains("GYRO_SENS"), text);
            Assert.AreEqual("GYRO_SENS", report.Demoted.Single().Feature);
            Assert.IsNull(Check(profile).Problem, "without the fault the profile round trips");
        }

        // A read whose line the interpreter rejects is demoted before the merge is even compared.
        [TestMethod]
        public void ARejectedLine_IsDemoted()
        {
            UniversalProfile profile = TurboOnE();
            (string text, JsmGenerationReport report) = JsmExporter.Generate(profile,
                projection => projection.Name == "LIGHT_BAR" ? projection.WithRead(model => Exact("LIGHT_BAR", "NOT_A_COLOUR")) : projection);

            TestContext.WriteLine(text + report.Render());
            Assert.IsTrue(report.Succeeded, report.Render());
            Assert.IsFalse(text.Contains("LIGHT_BAR"));
            StringAssert.Contains(report.Demoted.Single().Reason, "would be flagged");
        }

        // E really reads "E = SPACE" but the broken read writes "E = Q": dropping the line does not help,
        // because a binding JSM can say and the text does not mention is reset (JSM_PLAN.md 8.6(c)).
        [TestMethod]
        public void AFaultTheDemotionsCannotFix_GivesNoTextAndJsm0700()
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            SetPayload(profile, UniversalInputId.FaceButtonEast, JObject.Parse(
                @"{""ActionMode"":""ButtonAction"",""Functions"":[{""Type"":""NormalPress"",""OutputActions"":[{""Type"":""Keyboard"",""Code"":""Space""}]}]}"));

            (string text, JsmGenerationReport report) = JsmExporter.Generate(profile,
                projection => projection.Name == "E" ? projection.WithRead(model => Exact("E", "Q")) : projection);

            TestContext.WriteLine(report.Render());
            Assert.AreEqual(string.Empty, text);
            Assert.IsFalse(report.Succeeded);
            JsmDiagnostic failure = report.Failures.Single();
            Assert.AreEqual(JsmDiagnosticCodes.InternalError, failure.Code);
            Assert.AreEqual(JsmSeverity.Error, failure.Severity);
            Assert.IsTrue(report.SelfCheckPasses <= JsmExporter.MaxSelfCheckPasses);
            Assert.AreEqual("Button E", report.Demoted.Single().Feature, "the report still says what was tried");
            Assert.AreEqual(0, report.LinesWritten);
        }

        // Every projection broken at once: still no exception, and never text that does not round trip.
        [TestMethod]
        public void EveryReadBroken_NeverEmitsTextThatDoesNotRoundTrip()
        {
            foreach ((string name, UniversalProfile profile) in JsmMergeTestKit.Templates().Take(6))
            {
                (string text, JsmGenerationReport report) = JsmExporter.Generate(profile,
                    projection => projection.WithRead(model => Exact("GYRO_SENS", "3")));
                if (report.Succeeded)
                {
                    Assert.IsNull(JsmModelEquivalence.FirstDifference(
                        JsmMergeTestKit.Json(DS4MapperTest.Jsm.Translation.JsmMergeCompiler.Merge(profile, JsmMergeTestKit.State(text)).Model),
                        JsmMergeTestKit.Json(profile)), name);
                }
                else
                {
                    Assert.AreEqual(string.Empty, text, name);
                }
            }
        }

        // A read that throws is UI only, not a crash (N is unbound, so leaving it out changes nothing).
        [TestMethod]
        public void AReadThatThrows_IsUiOnly()
        {
            UniversalProfile profile = TurboOnE();
            (string text, JsmGenerationReport report) = JsmExporter.Generate(profile,
                projection => projection.Name == "N" ? projection.WithRead(model => throw new InvalidOperationException("boom")) : projection);

            Assert.IsTrue(report.Succeeded, report.Render());
            Assert.IsFalse(text.Contains("\r\nN = "), text);
            Assert.IsTrue(report.UiOnly.Any(item => item.Feature == "Button N" && item.Reason.Contains("boom")), report.Render());
        }
    }
}

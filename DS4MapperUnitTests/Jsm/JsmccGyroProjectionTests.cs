using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmMergeTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // The JSM_custom_curve gyro commands (ACCEL_*, GYRO_SMOOTHING_DECAY, ONE_EURO_*, GYRO_ANGLE_SNAP*, DECEL_BRAKE_*,
    // ROLL_CONTRIBUTION with GYRO_SPACE = YAW_PLUS_ROLL): the text to model merge, model to text, and the line patcher.
    // The feel is compared with JSM-CC's in JsmGyroParityTests.
    [TestClass]
    public class JsmccGyroProjectionTests
    {
        private static UniversalProfile FromText(string text) => Merge(Baseline(), text).Model;

        private static JObject Settings(UniversalProfile model) => (JObject)PayloadOf(model, UniversalInputId.Gyroscope)["Settings"];

        private static string Generated(UniversalProfile model) => JsmExporter.Generate(model).Text;

        private static string Json(UniversalProfile model, bool _ = true) => JsmMergeTestKit.Json(model).ToString(Formatting.None);

        // Text to model to text to model: the second model is the first, and the text says what the text said.
        private static string RoundTrip(string text, params string[] expectedLines)
        {
            UniversalProfile first = FromText(text);
            string generated = Generated(first);
            foreach (string line in expectedLines)
            {
                StringAssert.Contains(generated, line, "generated text: " + generated);
            }

            UniversalProfile second = FromText(generated);
            // The gyro action as the loader reads it (a missing key is the app's own value).
            JObject a = (JObject)Settings(first).DeepClone();
            JObject b = (JObject)Settings(second).DeepClone();
            JsmGyroProjection.NormaliseSettings(a);
            JsmGyroProjection.NormaliseSettings(b);
            Assert.IsTrue(JToken.DeepEquals(a, b), "the generated text merges back to the same gyro action: " + generated + "\n" + a + "\n" + b);
            JsmMergeResult again = Merge(first, generated);
            Assert.IsTrue(again.Report.NoChanges, again.Report.Render());
            return generated;
        }

        // ---- the commands are Implemented ------------------------------------------------------------

        [TestMethod]
        [DataRow("ACCEL_CURVE")]
        [DataRow("ACCEL_NATURAL_VHALF")]
        [DataRow("ACCEL_POWER_VREF")]
        [DataRow("ACCEL_POWER_EXPONENT")]
        [DataRow("ACCEL_SIGMOID_MID")]
        [DataRow("ACCEL_SIGMOID_WIDTH")]
        [DataRow("ACCEL_JUMP_TAU")]
        [DataRow("ONE_EURO_FILTER")]
        [DataRow("ONE_EURO_MIN_CUTOFF")]
        [DataRow("ONE_EURO_SPEED_COEFF")]
        [DataRow("GYRO_ANGLE_SNAP")]
        [DataRow("GYRO_ANGLE_SNAP_EASE")]
        [DataRow("ROLL_CONTRIBUTION")]
        [DataRow("GYRO_SMOOTHING_DECAY")]
        [DataRow("DECEL_BRAKE_STRENGTH")]
        [DataRow("DECEL_BRAKE_THRESHOLD")]
        public void TheCommandIsImplemented(string name)
        {
            Assert.IsTrue(JsmCommandTable.Default.TryGet(name, out JsmCommand command));
            Assert.AreEqual(JsmSupport.Implemented, command.Info.Support, name);
        }

        // ---- ACCEL_CURVE -----------------------------------------------------------------------------

        private const string Range = "MIN_GYRO_SENS = 1\nMAX_GYRO_SENS = 3\nMIN_GYRO_THRESHOLD = 5\nMAX_GYRO_THRESHOLD = 50\n";

        [TestMethod]
        public void Merge_Natural_WritesTheCurveAndItsNumber()
        {
            JObject settings = Settings(FromText(Range + "ACCEL_CURVE = NATURAL\nACCEL_NATURAL_VHALF = 80"));
            Assert.AreEqual("Natural", settings.Value<string>("AccelCurve"));
            Assert.AreEqual(80.0, settings.Value<double>("NaturalVHalf"));
            Assert.AreEqual(5.0, settings.Value<double>("MinGyroThreshold"));
            Assert.AreEqual(50.0, settings.Value<double>("MaxGyroThreshold"), "the maximum threshold is not a span for NATURAL");
            Assert.AreEqual(1.0, settings.Value<double>("MinAccelXSens"));
            Assert.AreEqual(3.0, settings.Value<double>("MaxAccelXSens"));
        }

        [TestMethod]
        public void Merge_TheNumbersThatAreNotSaidAreJsmCcsDefaults()
        {
            JObject natural = Settings(FromText(Range + "ACCEL_CURVE = NATURAL"));
            Assert.AreEqual(200.0, natural.Value<double>("NaturalVHalf"));
            JObject power = Settings(FromText(Range + "ACCEL_CURVE = POWER"));
            Assert.AreEqual(0.01, power.Value<double>("PowerVRef"), 1e-12);
            Assert.AreEqual(0.5, power.Value<double>("PowerExponent"), 1e-12);
            JObject sigmoid = Settings(FromText(Range + "ACCEL_CURVE = SIGMOID"));
            Assert.AreEqual(20.0, sigmoid.Value<double>("SigmoidMid"));
            Assert.AreEqual(8.0, sigmoid.Value<double>("SigmoidWidth"));
            JObject jump = Settings(FromText(Range + "ACCEL_CURVE = JUMP"));
            Assert.AreEqual(1.5, jump.Value<double>("JumpTau"), 1e-12);
        }

        // JSM-CC measures the top of QUADRATIC and JUMP from MAX_GYRO_THRESHOLD past the minimum; the app's thresholds are speeds.
        [TestMethod]
        [DataRow("QUADRATIC", "Quadratic")]
        [DataRow("JUMP", "Jump")]
        public void Merge_QuadraticAndJump_TheMaximumThresholdIsTheSpanPastTheMinimum(string name, string curve)
        {
            JObject settings = Settings(FromText(Range + "ACCEL_CURVE = " + name));
            Assert.AreEqual(curve, settings.Value<string>("AccelCurve"));
            Assert.AreEqual(5.0, settings.Value<double>("MinGyroThreshold"));
            Assert.AreEqual(55.0, settings.Value<double>("MaxGyroThreshold"));
        }

        [TestMethod]
        public void Merge_ALineThatIsGone_PutsTheCurveBackToLinear()
        {
            UniversalProfile natural = FromText(Range + "ACCEL_CURVE = NATURAL");
            JObject settings = Settings(Merge(natural, Range).Model);
            Assert.AreEqual("Linear", settings.Value<string>("AccelCurve"));
            Assert.AreEqual(50.0, settings.Value<double>("MaxGyroThreshold"));
        }

        [TestMethod]
        [DataRow("ACCEL_CURVE = NATURAL\nACCEL_NATURAL_VHALF = 80", "ACCEL_CURVE = NATURAL", "ACCEL_NATURAL_VHALF = 80")]
        [DataRow("ACCEL_CURVE = POWER\nACCEL_POWER_VREF = 30\nACCEL_POWER_EXPONENT = 1.7", "ACCEL_CURVE = POWER", "ACCEL_POWER_VREF = 30")]
        [DataRow("ACCEL_CURVE = POWER", "ACCEL_CURVE = POWER")]
        [DataRow("ACCEL_CURVE = QUADRATIC", "ACCEL_CURVE = QUADRATIC", "MAX_GYRO_THRESHOLD = 50")]
        [DataRow("ACCEL_CURVE = SIGMOID\nACCEL_SIGMOID_MID = 33.5\nACCEL_SIGMOID_WIDTH = 4", "ACCEL_SIGMOID_MID = 33.5", "ACCEL_SIGMOID_WIDTH = 4")]
        [DataRow("ACCEL_CURVE = JUMP\nACCEL_JUMP_TAU = 0", "ACCEL_CURVE = JUMP", "ACCEL_JUMP_TAU = 0")]
        public void Generate_ACurve_SaysItAndMergesBack(string curveText, params string[] lines)
        {
            string generated = RoundTrip(Range + curveText, lines);
            // A number JSM-CC already has is not written.
            if (!curveText.Contains("ACCEL_NATURAL_VHALF")) Assert.IsFalse(generated.Contains("ACCEL_NATURAL_VHALF"), generated);
        }

        [TestMethod]
        public void Generate_TheDefaultCurveWritesNoCurveLine()
        {
            string generated = Generated(FromText(Range));
            Assert.IsFalse(generated.Contains("ACCEL_"), generated);
        }

        [TestMethod]
        public void Read_ACubicCurveHasNoName()
        {
            UniversalProfile model = FromText(Range);
            Settings(model)["AccelCurve"] = "Cubic";
            JsmGyroProjection.GyroRead read = JsmGyroProjection.Read(model);
            JsmSettingRead sensitivity = read.Reads.Single(entry => entry.Group == JsmGyroProjection.SensitivityGroup).Read;
            Assert.AreEqual(JsmReadKind.UiOnly, sensitivity.Kind);
        }

        // A curve the app made from the UI with the app's own numbers is written with the numbers JSM-CC would not default to.
        [TestMethod]
        public void Generate_AnAppCurveWithTheAppsOwnNumbers_SaysThemAll()
        {
            UniversalProfile model = FromText(Range);
            JObject settings = Settings(model);
            settings["AccelCurve"] = "Power";
            settings.Remove("PowerVRef");
            settings.Remove("PowerExponent");
            string generated = Generated(model);
            StringAssert.Contains(generated, "ACCEL_CURVE = POWER");
            StringAssert.Contains(generated, "ACCEL_POWER_VREF = 1");
            StringAssert.Contains(generated, "ACCEL_POWER_EXPONENT = 1");
            JObject back = Settings(FromText(generated));
            Assert.AreEqual(1.0, back.Value<double>("PowerVRef"));
            Assert.AreEqual(1.0, back.Value<double>("PowerExponent"));
        }

        // ---- GYRO_SMOOTHING_DECAY, ONE_EURO_*, GYRO_ANGLE_SNAP*, DECEL_BRAKE_* ---------------------------

        [TestMethod]
        public void Merge_TheSwitchesAndNumbers()
        {
            JObject settings = Settings(FromText(
                "GYRO_SMOOTHING_DECAY = ON\nONE_EURO_FILTER\nONE_EURO_MIN_CUTOFF = 1.5\nONE_EURO_SPEED_COEFF = 0.05\n" +
                "GYRO_ANGLE_SNAP = 12\nGYRO_ANGLE_SNAP_EASE = ON\nDECEL_BRAKE_STRENGTH = 0.8\nDECEL_BRAKE_THRESHOLD = 40\nGYRO_SENS = 2"));
            Assert.IsTrue(settings.Value<bool>("GyroSmoothingDecay"));
            Assert.IsTrue(settings.Value<bool>("GyroOneEuro"));
            Assert.AreEqual(1.5, settings.Value<double>("GyroOneEuroMinCutoff"));
            Assert.AreEqual(0.05, settings.Value<double>("GyroOneEuroSpeedCoeff"), 1e-12);
            Assert.AreEqual(12.0, settings.Value<double>("GyroAngleSnapDegrees"));
            Assert.IsTrue(settings.Value<bool>("GyroSmoothAngleSnap"));
            Assert.AreEqual(0.8, settings.Value<double>("DecelBrakeStrength"), 1e-7);
            Assert.AreEqual(40.0, settings.Value<double>("DecelBrakeThreshold"));
        }

        // JSM-CC's own filters: the snap is 0 to 45, the strength 0 to 1.
        [TestMethod]
        public void Merge_TheValuesAreClampedAsJsmCcClampsThem()
        {
            JObject settings = Settings(FromText("GYRO_ANGLE_SNAP = 80\nDECEL_BRAKE_STRENGTH = 4\nONE_EURO_MIN_CUTOFF = -3\nGYRO_SENS = 2"));
            Assert.AreEqual(45.0, settings.Value<double>("GyroAngleSnapDegrees"));
            Assert.AreEqual(1.0, settings.Value<double>("DecelBrakeStrength"));
            Assert.AreEqual(0.0, settings.Value<double>("GyroOneEuroMinCutoff"));
        }

        [TestMethod]
        [DataRow("GYRO_SMOOTHING_DECAY = ON", "GYRO_SMOOTHING_DECAY = ON")]
        [DataRow("GYRO_ANGLE_SNAP = 12", "GYRO_ANGLE_SNAP = 12")]
        [DataRow("GYRO_ANGLE_SNAP_EASE = ON", "GYRO_ANGLE_SNAP_EASE = ON")]
        [DataRow("GYRO_ANGLE_SNAP = 30\nGYRO_ANGLE_SNAP_EASE = ON", "GYRO_ANGLE_SNAP = 30", "GYRO_ANGLE_SNAP_EASE = ON")]
        [DataRow("DECEL_BRAKE_STRENGTH = 0.5", "DECEL_BRAKE_STRENGTH = 0.5")]
        [DataRow("DECEL_BRAKE_STRENGTH = 0.5\nDECEL_BRAKE_THRESHOLD = 12", "DECEL_BRAKE_THRESHOLD = 12")]
        [DataRow("ONE_EURO_MIN_CUTOFF = 1.5", "ONE_EURO_MIN_CUTOFF = 1.5")]
        [DataRow("ONE_EURO_SPEED_COEFF = 0.1", "ONE_EURO_SPEED_COEFF = 0.1")]
        public void Generate_SaysTheValuesAndMergesBack(string text, params string[] lines)
        {
            RoundTrip("GYRO_SENS = 2\n" + text, lines);
        }

        [TestMethod]
        public void Generate_TheDefaultsWriteNothing()
        {
            string generated = Generated(FromText("GYRO_SENS = 2"));
            foreach (string name in new[] { "SMOOTHING_DECAY", "ONE_EURO", "ANGLE_SNAP", "DECEL_BRAKE", "ROLL_CONTRIBUTION", "ACCEL_" })
            {
                Assert.IsFalse(generated.Contains(name), name + ": " + generated);
            }
        }

        [TestMethod]
        public void Merge_ALineThatIsGone_PutsTheSettingBack()
        {
            UniversalProfile on = FromText("GYRO_SENS = 2\nGYRO_SMOOTHING_DECAY = ON\nGYRO_ANGLE_SNAP = 10\nDECEL_BRAKE_STRENGTH = 0.5\nONE_EURO_FILTER");
            JsmMergeResult result = Merge(on, "GYRO_SENS = 2");
            JObject settings = Settings(result.Model);
            Assert.IsFalse(settings.Value<bool?>("GyroSmoothingDecay") ?? false);
            Assert.AreEqual(0.0, settings.Value<double?>("GyroAngleSnapDegrees") ?? 0.0);
            Assert.AreEqual(0.0, settings.Value<double?>("DecelBrakeStrength") ?? 0.0);
            Assert.IsFalse(settings.Value<bool?>("GyroOneEuro") ?? false);
            Assert.IsTrue(result.Report.Entries.Any(entry => entry.Kind == JsmMergeEntryKind.Reset), result.Report.Render());
        }

        // ---- ONE_EURO_FILTER, a macro -----------------------------------------------------------------

        [TestMethod]
        public void OneEuroFilter_IsOnWhileALineSaysSo_AndRESETMAPPINGSForgetsIt()
        {
            Assert.IsTrue(Settings(FromText("GYRO_SENS = 2\nONE_EURO_FILTER")).Value<bool>("GyroOneEuro"));
            Assert.IsFalse(Settings(FromText("GYRO_SENS = 2\nONE_EURO_FILTER\nRESET_MAPPINGS\nGYRO_SENS = 2")).Value<bool?>("GyroOneEuro") ?? false);
        }

        [TestMethod]
        public void OneEuroFilter_AloneCreatesTheGyroAction()
        {
            Assert.IsTrue(Settings(FromText("ONE_EURO_FILTER")).Value<bool>("GyroOneEuro"));
        }

        [TestMethod]
        public void OneEuroFilter_Generate_WritesTheMacroWithNoValue()
        {
            string generated = RoundTrip("GYRO_SENS = 2\nONE_EURO_FILTER", "ONE_EURO_FILTER");
            Assert.IsFalse(generated.Contains("ONE_EURO_FILTER ="), generated);
        }

        [TestMethod]
        public void OneEuroFilter_Patch_AddsTheLine_AndRemovesItAgain()
        {
            const string text = "GYRO_SENS = 2\r\n";
            UniversalProfile off = FromText(text);
            UniversalProfile on = off.Clone();
            Settings(on)["GyroOneEuro"] = true;

            string added = JsmLinePatcherTests.Patch(text, off, on).Document.Text;
            StringAssert.Contains(added, "ONE_EURO_FILTER");
            string removed = JsmLinePatcherTests.Patch(added, on, off).Document.Text;
            Assert.AreEqual(text.TrimEnd(), removed.TrimEnd());
        }

        // The macro has no opposite, so a line with a comment to keep is commented out.
        [TestMethod]
        public void OneEuroFilter_Patch_ACommentedLineIsCommentedOutWhenTheProfileTurnsItOff()
        {
            const string text = "GYRO_SENS = 2\r\nONE_EURO_FILTER # my filter\r\n";
            UniversalProfile on = FromText(text);
            UniversalProfile off = on.Clone();
            Settings(off).Remove("GyroOneEuro");
            string patched = JsmLinePatcherTests.Patch(text, on, off).Document.Text;
            StringAssert.Contains(patched, "# ONE_EURO_FILTER # my filter");
            Assert.IsFalse(Settings(FromText(patched)).Value<bool?>("GyroOneEuro") ?? false, patched);
        }

        // ---- GYRO_SPACE = YAW_PLUS_ROLL with ROLL_CONTRIBUTION ---------------------------------------

        [TestMethod]
        public void Merge_YawPlusRoll_IsTheHorizontalSourceWithTheRollShare()
        {
            JObject settings = Settings(FromText("GYRO_SENS = 2\nGYRO_SPACE = YAW_PLUS_ROLL\nROLL_CONTRIBUTION = 40"));
            Assert.AreEqual("LocalSpace", settings.Value<string>("GyroSpace"));
            Assert.AreEqual("YawPlusRoll", settings.Value<string>("HorizontalControl"));
            Assert.AreEqual("Pitch", settings.Value<string>("VerticalControl"));
            Assert.AreEqual(100.0, settings.Value<double>("HorizontalYawContribution"));
            Assert.AreEqual(40.0, settings.Value<double>("HorizontalRollContribution"));
        }

        [TestMethod]
        public void Merge_YawPlusRoll_InvertedTurnsBothSharesRound()
        {
            JObject settings = Settings(FromText("GYRO_SENS = 2\nGYRO_SPACE = YAW_PLUS_ROLL\nROLL_CONTRIBUTION = -30\nGYRO_AXIS_X = INVERTED"));
            Assert.AreEqual(-100.0, settings.Value<double>("HorizontalYawContribution"));
            Assert.AreEqual(30.0, settings.Value<double>("HorizontalRollContribution"));
        }

        [TestMethod]
        public void Merge_YawPlusRoll_IgnoresTheAxisSources()
        {
            JObject settings = Settings(FromText("GYRO_SENS = 2\nGYRO_SPACE = YAW_PLUS_ROLL\nMOUSE_X_FROM_GYRO_AXIS = Z\nMOUSE_Y_FROM_GYRO_AXIS = Y"));
            Assert.AreEqual("YawPlusRoll", settings.Value<string>("HorizontalControl"));
            Assert.AreEqual("Pitch", settings.Value<string>("VerticalControl"));
        }

        [TestMethod]
        public void Merge_LeavingYawPlusRoll_PutsTheSourcesBack()
        {
            UniversalProfile ypr = FromText("GYRO_SENS = 2\nGYRO_SPACE = YAW_PLUS_ROLL\nROLL_CONTRIBUTION = 40");
            JObject settings = Settings(Merge(ypr, "GYRO_SENS = 2").Model);
            Assert.AreEqual("LocalSpace", settings.Value<string>("GyroSpace"));
            Assert.AreEqual("Yaw", settings.Value<string>("HorizontalControl"));
            Assert.AreEqual("Pitch", settings.Value<string>("VerticalControl"));
        }

        [TestMethod]
        [DataRow("GYRO_SPACE = YAW_PLUS_ROLL", "GYRO_SPACE = YAW_PLUS_ROLL")]
        [DataRow("GYRO_SPACE = YAW_PLUS_ROLL\nROLL_CONTRIBUTION = 40", "GYRO_SPACE = YAW_PLUS_ROLL", "ROLL_CONTRIBUTION = 40")]
        [DataRow("GYRO_SPACE = YAW_PLUS_ROLL\nROLL_CONTRIBUTION = -25.5", "ROLL_CONTRIBUTION = -25.5")]
        [DataRow("GYRO_SPACE = YAW_PLUS_ROLL\nROLL_CONTRIBUTION = 40\nGYRO_AXIS_X = INVERTED", "ROLL_CONTRIBUTION = 40", "GYRO_AXIS_X = INVERTED")]
        [DataRow("GYRO_SPACE = YAW_PLUS_ROLL\nGYRO_AXIS_Y = INVERTED", "GYRO_SPACE = YAW_PLUS_ROLL", "GYRO_AXIS_Y = INVERTED")]
        public void Generate_YawPlusRoll_SaysItAndMergesBack(string text, params string[] lines)
        {
            string generated = RoundTrip("GYRO_SENS = 2\n" + text, lines);
            Assert.IsFalse(generated.Contains("MOUSE_X_FROM_GYRO_AXIS"), generated);
        }

        // A Yaw plus Roll source with another share of the yaw is the app's own, which the text cannot say.
        [TestMethod]
        public void Read_YawPlusRollWithAnotherYawShare_StaysInTheUi()
        {
            UniversalProfile model = FromText("GYRO_SENS = 2\nGYRO_SPACE = YAW_PLUS_ROLL\nROLL_CONTRIBUTION = 40");
            Settings(model)["HorizontalYawContribution"] = 60.0;
            JsmGyroProjection.GyroRead read = JsmGyroProjection.Read(model);
            Assert.AreEqual(JsmReadKind.UiOnly, read.Reads.Single(entry => entry.Group == JsmGyroProjection.SpaceGroup).Read.Kind);
            Assert.AreEqual(JsmReadKind.UiOnly, read.Reads.Single(entry => entry.Group == JsmGyroProjection.HorizontalSourceGroup).Read.Kind);
        }

        // ---- mode shifts ----------------------------------------------------------------------------

        // JSM-CC lets any setting be a mode shift ("ZL,ACCEL_CURVE = POWER"); the app cannot change these while a button is
        // held yet, so the line is reported and the base is left as it is.
        [TestMethod]
        [DataRow("ZL,ACCEL_CURVE = POWER", "ZL,ACCEL_CURVE")]
        [DataRow("ZL,GYRO_ANGLE_SNAP = 20", "ZL,GYRO_ANGLE_SNAP")]
        [DataRow("ZR,DECEL_BRAKE_STRENGTH = 1", "ZR,DECEL_BRAKE_STRENGTH")]
        public void Merge_AModeShiftOfANewSetting_IsAModeShiftAndTheBaseIsLeftAlone(string line, string subject)
        {
            JsmMergeResult result = Merge(Baseline(), "GYRO_SENS = 2\n" + line);
            Assert.IsFalse(result.Report.Entries.Any(entry => entry.Kind == JsmMergeEntryKind.NotMerged), result.Report.Render());
            JArray shifts = (JArray)result.Model.ProfileSettings["ModeShifts"];
            Assert.AreEqual(subject.Split(',')[1], (string)shifts[0]["Lines"][0]["Command"]);
            JObject settings = Settings(result.Model);
            Assert.AreEqual("None", settings.Value<string>("AccelCurve"));
            Assert.AreEqual(0.0, settings.Value<double?>("GyroAngleSnapDegrees") ?? 0.0);
            Assert.AreEqual(0.0, settings.Value<double?>("DecelBrakeStrength") ?? 0.0);
        }

        // ---- the report -----------------------------------------------------------------------------

        [TestMethod]
        public void Merge_ReportsTheLinesItApplied()
        {
            JsmMergeResult result = Merge(Baseline(), "GYRO_SENS = 2\nGYRO_ANGLE_SNAP = 10\nDECEL_BRAKE_STRENGTH = 0.5\nONE_EURO_FILTER\nGYRO_SPACE = YAW_PLUS_ROLL");
            string report = result.Report.Render();
            StringAssert.Contains(report, "GYRO_ANGLE_SNAP");
            StringAssert.Contains(report, "DECEL_BRAKE_STRENGTH");
            StringAssert.Contains(report, "ONE_EURO_FILTER");
            Assert.IsFalse(result.Report.Entries.Any(entry => entry.Kind == JsmMergeEntryKind.NotMerged), report);
        }
    }
}

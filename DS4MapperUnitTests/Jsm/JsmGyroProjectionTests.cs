using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmMergeTestKit;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmGyroProjectionTests
    {
        [TestMethod]
        public void Baseline_HasJsmCalibrationAndVirtualControllerOff()
        {
            UniversalProfile profile = Baseline();
            Assert.AreEqual(40.0, (double)profile.ProfileSettings["CalibRwc"], 1e-9);
            Assert.AreEqual(1.0, (double)profile.ProfileSettings["CalibInGameSens"], 1e-9);
            Assert.AreEqual(14400.0, (double)profile.ProfileSettings["CalibCounts"], 1e-9);
            Assert.AreEqual("RwcMode", (string)profile.ProfileSettings["CalibMode"]);
            Assert.AreEqual(false, (bool)profile.ProfileSettings["OutputGamepadSettings"]["Enabled"]);
        }

        [TestMethod]
        public void GyroSensitivity_CreatesJsmFaithfulGyroMouseAction()
        {
            UniversalProfile profile = Merge(Baseline(), "GYRO_SENS = 2 3\nMIN_GYRO_THRESHOLD = 5\nMAX_GYRO_THRESHOLD = 10").Model;
            JObject payload = PayloadOf(profile, UniversalInputId.Gyroscope);
            JObject settings = (JObject)payload["Settings"];

            Assert.AreEqual("GyroMouseAction", (string)payload["ActionMode"]);
            Assert.AreEqual(2.0, (double)settings["Sensitivity"], 1e-9);
            Assert.AreEqual(3.0, (double)settings["VerticalSensitivity"], 1e-9);
            Assert.AreEqual(2.0, (double)settings["MinAccelXSens"], 1e-9);
            Assert.AreEqual(3.0, (double)settings["MinAccelYSens"], 1e-9);
            Assert.AreEqual(5.0, (double)settings["MinGyroThreshold"], 1e-9);
            Assert.AreEqual(10.0, (double)settings["MaxGyroThreshold"], 1e-9);
            Assert.AreEqual("Linear", (string)settings["AccelCurve"]);
            Assert.AreEqual(0.0, (double)settings["DeadZone"], 1e-9);
            Assert.AreEqual(false, (bool)settings["JitterCompensation"]);
            Assert.AreEqual(false, (bool)settings["VerticalAccelerationScaleMode"]);
            Assert.AreEqual(1.0, (double)settings["MinThreshold"], 1e-9);
        }

        [TestMethod]
        public void GyroMerge_KeepsDeadZoneAndJitterResidue()
        {
            UniversalProfile profile = Baseline();
            JObject payload = JObject.Parse(@"{""Id"":7,""ActionMode"":""GyroMouseAction"",""Settings"":{""DeadZone"":0.2,""JitterCompensation"":true,""Sensitivity"":4.0,""VerticalSensitivity"":0.6}}");
            profile.ActionSets[0].Layers[0].Actions.Add(new JObject { ["id"] = 7, ["type"] = "GyroMouseAction", ["payload"] = payload });
            profile.Bindings.Add(new UniversalProfileBinding { ActionSet = 0, ActionLayer = 0, Input = UniversalInputId.Gyroscope, ValueKind = UniversalInputValueKind.Gyroscope, Action = 7, LegacyInput = "Gyroscope" });

            JsmMergeResult result = Merge(profile, "GYRO_SENS = 1 2\nMOUSE_X_FROM_GYRO_AXIS = Z\nMOUSE_Y_FROM_GYRO_AXIS = X");
            JObject settings = (JObject)PayloadOf(result.Model, UniversalInputId.Gyroscope)["Settings"];
            Assert.AreEqual(1.0, (double)settings["Sensitivity"], 1e-9);
            Assert.AreEqual(2.0, (double)settings["VerticalSensitivity"], 1e-9);
            Assert.AreEqual("Roll", (string)settings["HorizontalControl"]);
            Assert.AreEqual("Pitch", (string)settings["VerticalControl"]);
            Assert.AreEqual(0.2, (double)settings["DeadZone"], 1e-9);
            Assert.AreEqual(true, (bool)settings["JitterCompensation"]);
        }

        [TestMethod]
        public void GyroButton_UnsupportedActivationCandidateWarnsAndDoesNotMerge()
        {
            UniversalProfile profile = Baseline();
            string before = Json(profile).ToString(Formatting.None);

            JsmMergeResult result = Merge(profile, "GYRO_ON = MIC");

            Assert.IsNull(PayloadOf(result.Model, UniversalInputId.Gyroscope));
            Assert.IsTrue(result.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.NotAGyroTrigger));
            Assert.AreEqual(before, Json(result.Model).ToString(Formatting.None));
        }

        [TestMethod]
        [DataRow("GYRO_SENS = 150\r\n")]
        [DataRow("GYRO_SENS = 150 160\r\n")]
        public void GyroSensitivity_AboveAppLimitClampsModelWarnsAndKeepsTextUsable(string text)
        {
            JsmDocument document = JsmDocument.Parse(text, DS4MapperTest.Jsm.Commands.JsmCommandTable.Default);
            JsmMergeResult result = Merge(Baseline(), text);
            JObject settings = (JObject)PayloadOf(result.Model, UniversalInputId.Gyroscope)["Settings"];

            Assert.AreEqual(100.0, (double)settings["Sensitivity"], 1e-9);
            Assert.AreEqual(100.0, (double)settings["VerticalSensitivity"], 1e-9);
            Assert.AreEqual(100.0, (double)settings["MinAccelXSens"], 1e-9);
            Assert.AreEqual(100.0, (double)settings["MinAccelYSens"], 1e-9);
            Assert.AreEqual(100.0, (double)settings["MaxAccelXSens"], 1e-9);
            Assert.AreEqual(100.0, (double)settings["MaxAccelYSens"], 1e-9);
            Assert.AreEqual(text, document.Text);
            Assert.AreEqual(JsmLineStatus.Ok, document.Lines[0].Status);
            JsmDiagnostic warning = result.Diagnostics.Single(d => d.Code == JsmDiagnosticCodes.OutOfRange);
            Assert.AreEqual(1, warning.Line);
            Assert.AreEqual(JsmSeverity.Warning, warning.Severity);
            Assert.AreEqual("applied as 100: this app's maximum is 100", warning.Message);
        }

        [TestMethod]
        [DataRow("GYRO_SENS = 150")]
        [DataRow("GYRO_SENS = 150 160")]
        public void GyroSensitivity_ClampedTextMergedTwiceIsANoop(string text)
        {
            JsmMergeResult first = Merge(Baseline(), text);
            string afterFirst = Json(first.Model).ToString(Formatting.None);

            JsmMergeResult second = Merge(first.Model, text);

            Assert.AreEqual(afterFirst, Json(second.Model).ToString(Formatting.None));
            Assert.IsTrue(second.Report.Render().Length == 0 ||
                !second.Report.Render().Contains("updated sensitivity, acceleration range and thresholds"));
            Assert.IsTrue(second.Report.NoChanges, second.Report.Render());
        }

        [TestMethod]
        public void GyroSensitivity_MinMaxVariantsClampAndWarnPerLine()
        {
            JsmMergeResult result = Merge(Baseline(), "MIN_GYRO_SENS = 150\nMAX_GYRO_SENS = 150 160");
            JObject settings = (JObject)PayloadOf(result.Model, UniversalInputId.Gyroscope)["Settings"];

            Assert.AreEqual(100.0, (double)settings["MinAccelXSens"], 1e-9);
            Assert.AreEqual(100.0, (double)settings["MinAccelYSens"], 1e-9);
            Assert.AreEqual(100.0, (double)settings["MaxAccelXSens"], 1e-9);
            Assert.AreEqual(100.0, (double)settings["MaxAccelYSens"], 1e-9);
            CollectionAssert.AreEqual(new[] { 1, 2 },
                result.Diagnostics.Where(d => d.Code == JsmDiagnosticCodes.OutOfRange).Select(d => d.Line).ToArray());
        }

        [TestMethod]
        [DataRow(50.0)]
        [DataRow(99.9)]
        [DataRow(100.0)]
        public void GyroSensitivity_AtOrBelowTheLimitDoesNotWarnAndIsKept(double value)
        {
            string number = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            JsmMergeResult result = Merge(Baseline(), "GYRO_SENS = " + number + " " + number);
            JObject settings = (JObject)PayloadOf(result.Model, UniversalInputId.Gyroscope)["Settings"];

            // JSM numbers are single precision (as in JoyShockMapper), so 99.9 reads as 99.9000015.
            Assert.IsFalse(result.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.OutOfRange));
            Assert.AreEqual(value, (double)settings["Sensitivity"], 1e-5);
            Assert.AreEqual(value, (double)settings["VerticalSensitivity"], 1e-5);
        }

        // Desktop.txt takes MAX_GYRO_SENS = 16 from its _2Dmouse.txt include; the legacy JSON the
        // mapper loads, once saved by the app, still says 16.
        [TestMethod]
        public void Desktop_GyroSensitivitySixteenSurvivesTheLegacySave()
        {
            JsmScriptState state = State(JsmCorpus.Get("GyroConfigs/Desktop.txt").Text, JsmInterpreterTestKit.CorpusResolver());
            JsmMergeResult result = JsmMergeCompiler.Merge(JsmBaseline.CreateProfile("Desktop"), state);
            JObject legacy = JObject.Parse(DS4MapperTest.Universal.Mapping.UniversalProfileRuntimeCompiler
                .Compile(result.Model, JsmRig.Capabilities()).LegacyJson);
            JObject saved = TemplateProfileRoundTripTests.Save(legacy.ToString(Formatting.None));

            JObject gyro = saved["ActionSets"][0]["ActionLayers"][0]["MappedActions"].OfType<JObject>()
                .Single(action => (string)action["ActionMode"] == "GyroMouseAction");
            Assert.AreEqual(16.0, (double)gyro["Settings"]["Sensitivity"], 1e-9);
            Assert.AreEqual(16.0, (double)gyro["Settings"]["MaxAccelXSens"], 1e-9);
            Assert.AreEqual(8.0, (double)gyro["Settings"]["MinAccelXSens"], 1e-9);
        }

        [TestMethod]
        public void GyroAxisNone_MergesAsTheNoneSource()
        {
            JsmMergeResult result = Merge(Baseline(), "GYRO_SENS = 1\nMOUSE_X_FROM_GYRO_AXIS = NONE");
            Assert.IsFalse(result.Report.Render().Contains("NONE needs GyroLocalAxisSource.None"), result.Report.Render());
            Assert.AreEqual("None", (string)PayloadOf(result.Model, UniversalInputId.Gyroscope)["Settings"]["HorizontalControl"]);
            Assert.AreEqual("Pitch", (string)PayloadOf(result.Model, UniversalInputId.Gyroscope)["Settings"]["VerticalControl"]);
        }

        [TestMethod]
        public void ProfileSettings_MergeCalibrationVirtualControllerAndLightbar()
        {
            JsmMergeResult result = Merge(Baseline(),
                "REAL_WORLD_CALIBRATION = 80\nIN_GAME_SENS = 2\nVIRTUAL_CONTROLLER = DS4\nLIGHT_BAR = x123456");
            JObject settings = result.Model.ProfileSettings;
            Assert.AreEqual(80.0, (double)settings["CalibRwc"], 1e-9);
            Assert.AreEqual(2.0, (double)settings["CalibInGameSens"], 1e-9);
            Assert.AreEqual(14400.0, (double)settings["CalibCounts"], 1e-9);
            Assert.AreEqual("RwcMode", (string)settings["CalibMode"]);
            Assert.AreEqual(true, (bool)settings["OutputGamepadSettings"]["Enabled"]);
            Assert.AreEqual("DualShock4", (string)settings["OutputGamepadSettings"]["OutputGamepad"]);
            Assert.AreEqual("SolidColor", (string)settings["LightbarSettings"]["Mode"]);
            Assert.AreEqual(0x12, (int)settings["LightbarSettings"]["SolidColor"]["red"]);
            Assert.AreEqual(0x34, (int)settings["LightbarSettings"]["SolidColor"]["green"]);
            Assert.AreEqual(0x56, (int)settings["LightbarSettings"]["SolidColor"]["blue"]);
        }
    }
}

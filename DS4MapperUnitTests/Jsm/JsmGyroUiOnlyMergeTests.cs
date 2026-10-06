using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmMergeTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // The merge changes Step 7 needed (JSM_PLAN.md 8.4 step 5 for the gyro and profile settings): a gyro
    // projection that reads UiOnly and has no line is left alone; the sensitivity lines write only the
    // values the resulting curve uses; numbers are stored as the decimal of JSM's float; the chosen
    // calibration preset is kept while it still matches.
    [TestClass]
    public class JsmGyroUiOnlyMergeTests
    {
        private static UniversalProfile WithGyro(string settings)
        {
            UniversalProfile profile = Baseline();
            JsmExportTestKit.SetPayload(profile, UniversalInputId.Gyroscope,
                new JObject { ["ActionMode"] = "GyroMouseAction", ["Settings"] = JObject.Parse(settings) });
            return profile;
        }

        private static JObject Gyro(UniversalProfile profile) => (JObject)PayloadOf(profile, UniversalInputId.Gyroscope)["Settings"];

        [TestMethod]
        public void AUiOnlyGroupWithoutALine_IsLeftAlone()
        {
            UniversalProfile profile = WithGyro("{\"AccelCurve\":\"Cubic\",\"Sensitivity\":3.0,\"MinAccelXSens\":1.0,\"MaxAccelXSens\":5.0,\"TriggerButtons\":[]}");
            JObject before = (JObject)Gyro(profile).DeepClone();

            JsmMergeResult result = Merge(profile, "GYRO_SPACE = PLAYER_TURN");

            JObject after = Gyro(result.Model);
            Assert.AreEqual("PlayerTurn", (string)after["GyroSpace"]);
            foreach (string key in new[] { "AccelCurve", "Sensitivity", "MinAccelXSens", "MaxAccelXSens", "TriggerButtons" })
            {
                Assert.IsTrue(JToken.DeepEquals(before[key], after[key]), key + ": " + after[key]);
            }

            Assert.IsNull(after["VerticalSensitivity"], "the Cubic group is not written at all");
        }

        [TestMethod]
        public void AUiOnlyGroupWithALine_IsWritten()
        {
            JsmMergeResult result = Merge(WithGyro("{\"AccelCurve\":\"Cubic\",\"Sensitivity\":3.0}"), "GYRO_SENS = 2");
            Assert.AreEqual("None", (string)Gyro(result.Model)["AccelCurve"]);
            Assert.AreEqual(2.0, (double)Gyro(result.Model)["Sensitivity"]);

            JsmMergeResult on = Merge(WithGyro("{\"TriggerButtons\":[]}"), "NO_GYRO_BUTTON");
            Assert.AreEqual("AlwaysOn", (string)Gyro(on.Model)["TriggerButtons"]);
        }

        [TestMethod]
        public void GyroSens_WritesOnlyWhatTheCurveUses()
        {
            JsmMergeResult none = Merge(WithGyro("{\"AccelCurve\":\"Linear\",\"Sensitivity\":3.0,\"MinAccelXSens\":1.0,\"MaxAccelXSens\":5.0,\"MinGyroThreshold\":5.0}"),
                "GYRO_SENS = 2 1.5");
            JObject flat = Gyro(none.Model);
            Assert.AreEqual("None", (string)flat["AccelCurve"]);
            Assert.AreEqual(2.0, (double)flat["Sensitivity"]);
            Assert.AreEqual(1.5, (double)flat["VerticalSensitivity"]);
            Assert.AreEqual(1.0, (double)flat["MinAccelXSens"], "unused without a curve: kept");
            Assert.AreEqual(5.0, (double)flat["MaxAccelXSens"]);
            Assert.AreEqual(5.0, (double)flat["MinGyroThreshold"]);

            JsmMergeResult linear = Merge(WithGyro("{\"Sensitivity\":3.0,\"VerticalSensitivity\":0.6}"),
                "MIN_GYRO_SENS = 1\nMAX_GYRO_SENS = 4\nMAX_GYRO_THRESHOLD = 50");
            JObject curve = Gyro(linear.Model);
            Assert.AreEqual("Linear", (string)curve["AccelCurve"]);
            Assert.AreEqual(1.0, (double)curve["MinAccelXSens"]);
            Assert.AreEqual(4.0, (double)curve["MaxAccelYSens"]);
            Assert.AreEqual(50.0, (double)curve["MaxGyroThreshold"]);
            Assert.AreEqual(3.0, (double)curve["Sensitivity"], "unused with a curve: kept");
            Assert.AreEqual(0.6, (double)curve["VerticalSensitivity"]);
        }

        [TestMethod]
        public void VerticalAccelerationScaleMode_IsNotOwnedByGyroSens()
        {
            JsmMergeResult result = Merge(WithGyro("{\"VerticalAccelerationScaleMode\":true}"), "GYRO_SENS = 2");
            Assert.AreEqual(true, (bool)Gyro(result.Model)["VerticalAccelerationScaleMode"]);
            Assert.AreEqual(false, (bool)Gyro(Merge(Baseline(), "GYRO_SENS = 2").Model)["VerticalAccelerationScaleMode"], "a created action starts JSM faithful");
        }

        [TestMethod]
        [DataRow("GYRO_SENS = 1.3", 1.3)]
        [DataRow("GYRO_SENS = 99.9", 99.9)]
        [DataRow("GYRO_SENS = 0.1", 0.1)]
        public void Numbers_AreStoredAsTheDecimalOfJsmsFloat(string line, double expected)
        {
            Assert.AreEqual(expected, (double)Gyro(Merge(Baseline(), line).Model)["Sensitivity"], 0.0);
        }

        [TestMethod]
        public void Calibration_IsStoredAsTyped_AndKeepsTheChosenPreset()
        {
            UniversalProfile profile = Baseline();
            profile.ProfileSettings["CalibPreset"] = "Destiny 2";
            JsmMergeResult result = Merge(profile, "REAL_WORLD_CALIBRATION = 151.5152");
            Assert.AreEqual(151.5152, (double)result.Model.ProfileSettings["CalibRwc"], 0.0);
            Assert.AreEqual(151.5152 * 360.0, (double)result.Model.ProfileSettings["CalibCounts"], 0.0);
            Assert.AreEqual("Destiny 2", (string)result.Model.ProfileSettings["CalibPreset"]);

            JsmMergeResult other = Merge(Baseline(), "REAL_WORLD_CALIBRATION = 151.5152");
            Assert.AreEqual("COD / OW2", (string)other.Model.ProfileSettings["CalibPreset"], "without a choice, the first match");
        }

        [TestMethod]
        public void VirtualController_AndLightBar_LeaveMatchingSettingsAlone()
        {
            UniversalProfile profile = Baseline();
            profile.ProfileSettings["OutputGamepadSettings"] = new JObject { ["Enabled"] = true, ["OutputGamepad"] = "Xbox360", ["ForceFeedbackEnabled"] = true };
            profile.ProfileSettings["LightbarSettings"] = new JObject { ["Mode"] = "SolidColor", ["SolidColor"] = new JObject { ["red"] = 1, ["green"] = 2, ["blue"] = 3 } };
            string before = Json(profile).ToString(Newtonsoft.Json.Formatting.None);

            JsmMergeResult result = Merge(profile, "VIRTUAL_CONTROLLER = XBOX\nLIGHT_BAR = x010203");

            Assert.AreEqual(before, Json(result.Model).ToString(Newtonsoft.Json.Formatting.None));
            Assert.IsTrue(result.Report.NoChanges, result.Report.Render());
        }
    }
}

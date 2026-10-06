using System.Globalization;
using DS4MapperTest;
using DS4MapperTest.GyroActions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests
{
    // Every gyro sensitivity value (Sensitivity, VerticalSensitivity and the four
    // acceleration curve bounds) shares one upper limit of 100, both for the base
    // settings and for the Button Sensitivity Override. Lower bounds are unchanged.
    [TestClass]
    public class GyroSensitivityLimitTests
    {
        private const double DELTA = 0.0000001;
        private const double CAP = 100.0;

        private static readonly string[] SensitivityKeys =
        {
            "Sensitivity", "VerticalSensitivity", "MinAccelXSens", "MinAccelYSens", "MaxAccelXSens", "MaxAccelYSens",
        };

        [TestMethod]
        [DataRow(10.0)]
        [DataRow(16.0)]
        [DataRow(49.9)]
        [DataRow(50.0)]
        [DataRow(80.0)]
        [DataRow(99.9)]
        [DataRow(100.0)]
        public void GyroSensitivityValuesWithinLimitRoundTrip(double value)
        {
            GyroMouseSerializer serializer = DeserializeGyroMouse(SettingsJson(value));
            string json = JsonConvert.SerializeObject(
                new GyroMouseSerializer(null, (GyroMouse)serializer.MapAction),
                Formatting.None);

            GyroMouseSerializer restored = new();
            JsonConvert.PopulateObject(json, restored);
            restored.PopulateMap();

            AssertAllSensitivityValues((GyroMouse)restored.MapAction, value);
        }

        [TestMethod]
        [DataRow(100.5)]
        [DataRow(150.0)]
        [DataRow(1000.0)]
        public void GyroSensitivityValuesAboveLimitLoadAsHundred(double value)
        {
            GyroMouseSerializer serializer = DeserializeGyroMouse(SettingsJson(value));

            AssertAllSensitivityValues((GyroMouse)serializer.MapAction, CAP);
        }

        // 99e04bc briefly lowered the Max accel limit from 100 to 50, which cut
        // saved profiles. 80 must load as 80 again.
        [TestMethod]
        public void MaxAccelEightyLoadsAsEighty()
        {
            GyroMouseSerializer serializer = DeserializeGyroMouse(@"{
                ""MaxAccelXSens"": 80.0,
                ""MaxAccelYSens"": 80.0
            }");

            GyroMouse action = (GyroMouse)serializer.MapAction;
            Assert.AreEqual(80.0, action.mouseParams.maxAccelXSens, DELTA);
            Assert.AreEqual(80.0, action.mouseParams.maxAccelYSens, DELTA);
        }

        // Each key at (and below) the limit it had before any of the cap changes
        // loads unchanged: Sensitivity had none, VerticalSensitivity 10, and the
        // accel bounds 100.
        [TestMethod]
        [DataRow("Sensitivity", 0.5)]
        [DataRow("Sensitivity", 4.0)]
        [DataRow("Sensitivity", 10.0)]
        [DataRow("Sensitivity", 100.0)]
        [DataRow("VerticalSensitivity", 0.6)]
        [DataRow("VerticalSensitivity", 10.0)]
        [DataRow("MinAccelXSens", 4.0)]
        [DataRow("MinAccelXSens", 100.0)]
        [DataRow("MinAccelYSens", 0.6)]
        [DataRow("MinAccelYSens", 100.0)]
        [DataRow("MaxAccelXSens", 4.0)]
        [DataRow("MaxAccelXSens", 100.0)]
        [DataRow("MaxAccelYSens", 0.6)]
        [DataRow("MaxAccelYSens", 100.0)]
        public void ValuesAtOrBelowTheOldLimitsLoadUnchanged(string key, double value)
        {
            GyroMouseSerializer serializer = DeserializeGyroMouse(
                "{ \"" + key + "\": " + Number(value) + " }");

            Assert.AreEqual(value, ValueOf((GyroMouse)serializer.MapAction, key), DELTA);
        }

        // Only the upper limit moved: Sensitivity still has no lower bound and the
        // other values still stop at 0.
        [TestMethod]
        public void LowerBoundsAreUnchanged()
        {
            GyroMouseSerializer serializer = DeserializeGyroMouse(SettingsJson(-1.0));

            GyroMouse action = (GyroMouse)serializer.MapAction;
            Assert.AreEqual(-1.0, action.mouseParams.sensitivity, DELTA);
            Assert.AreEqual(0.0, action.mouseParams.verticalSensitivity, DELTA);
            Assert.AreEqual(0.0, action.mouseParams.minAccelXSens, DELTA);
            Assert.AreEqual(0.0, action.mouseParams.minAccelYSens, DELTA);
            Assert.AreEqual(0.0, action.mouseParams.maxAccelXSens, DELTA);
            Assert.AreEqual(0.0, action.mouseParams.maxAccelYSens, DELTA);
        }

        // --- Button Sensitivity Override ------------------------------------------------

        // While the override is not customised it mirrors the base values, and the
        // first edit snapshots them; neither step may cut a base value up to the cap.
        [TestMethod]
        [DataRow(16.0)]
        [DataRow(100.0)]
        public void BaseSensitivitySurvivesTheOverrideMirrorAndSnapshot(double value)
        {
            GyroMouse action = (GyroMouse)DeserializeGyroMouse(SettingsJson(value)).MapAction;
            ref ButtonSensitivityOverrideSettings settings = ref action.mouseParams.buttonSensitivityOverride;

            AssertAllSensitivityValues(settings.Resolve(action.mouseParams), value);

            settings.Customise(action.mouseParams);
            AssertAllSensitivityValues(settings.Resolve(action.mouseParams), value);
            AssertAllSensitivityValues(action, value);
        }

        [TestMethod]
        [DataRow(16.0)]
        [DataRow(100.0)]
        public void CustomisedOverrideSensitivitySurvivesSaveAndLoad(double value)
        {
            GyroMouseSerializer serializer = DeserializeGyroMouse(OverrideSettingsJson(value));
            string json = JsonConvert.SerializeObject(
                new GyroMouseSerializer.GyroMouseSettings((GyroMouse)serializer.MapAction));
            GyroMouseSerializer restored = DeserializeGyroMouse(json);

            ButtonSensitivityOverrideSettings settings =
                ((GyroMouse)restored.MapAction).mouseParams.buttonSensitivityOverride;
            Assert.IsTrue(settings.customised);
            AssertAllSensitivityValues(settings.values, value);
        }

        [TestMethod]
        public void OverrideSensitivityAboveLimitLoadsAsHundred()
        {
            GyroMouseSerializer serializer = DeserializeGyroMouse(OverrideSettingsJson(150.0));

            AssertAllSensitivityValues(
                ((GyroMouse)serializer.MapAction).mouseParams.buttonSensitivityOverride.values, CAP);
        }

        // --- Templates --------------------------------------------------------------------

        // No shipped template should change when saved because of the cap: every gyro
        // sensitivity value a template holds comes back exactly. (Today no template
        // holds a gyro mouse action, so this guards future templates; the existing
        // template round trip tests cover the rest of the JSON.)
        [TestMethod]
        public void EveryTemplate_SavesItsGyroSensitivityValuesUnchanged()
        {
            List<string> failures = new List<string>();
            foreach (string file in TemplateProfileRoundTripTests.TemplateFiles())
            {
                JObject original = JObject.Parse(File.ReadAllText(file));
                JObject saved = TemplateProfileRoundTripTests.Save(original.ToString(Formatting.None));
                JObject savedAgain = TemplateProfileRoundTripTests.Save(saved.ToString(Formatting.None));
                if (!JToken.DeepEquals(saved, savedAgain)) failures.Add(file + ": save is not stable");

                foreach (JObject action in original.Descendants().OfType<JObject>()
                    .Where(candidate => (string)candidate["ActionMode"] == "GyroMouseAction"))
                {
                    JObject savedAction = saved.SelectToken(action.Parent.Parent.Path)?
                        .OfType<JObject>().SingleOrDefault(candidate => (int)candidate["Id"] == (int)action["Id"]);
                    foreach (string key in SensitivityKeys)
                    {
                        JToken originalValue = action["Settings"]?[key];
                        if (originalValue == null) continue;
                        JToken savedValue = savedAction?["Settings"]?[key];
                        if (savedValue == null || (double)savedValue != (double)originalValue)
                        {
                            failures.Add(file + " action " + action["Id"] + " " + key + ": " + originalValue + " saved as " + savedValue);
                        }
                    }
                }
            }

            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures));
        }

        private static GyroMouseSerializer DeserializeGyroMouse(string settingsJson)
        {
            string json = @"{
              ""Id"": 0,
              ""ActionMode"": ""GyroMouseAction"",
              ""Settings"": " + settingsJson + @"
            }";

            GyroMouseSerializer serializer = new();
            JsonConvert.PopulateObject(json, serializer);
            serializer.PopulateMap();
            return serializer;
        }

        private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static string SettingsJson(double value)
        {
            return "{ " + string.Join(", ", SensitivityKeys.Select(key => "\"" + key + "\": " + Number(value))) + " }";
        }

        private static string OverrideSettingsJson(double value)
        {
            return "{ \"ButtonSensitivityOverrideEnabled\": true, " +
                "\"ButtonSensitivityOverrideButtons\": \"BtnEast\", " +
                "\"ButtonSensitivityOverrideCustomised\": true, " +
                string.Join(", ", SensitivityKeys.Select(key => "\"ButtonSensitivityOverride" + key + "\": " + Number(value))) +
                " }";
        }

        private static double ValueOf(GyroMouse action, string key)
        {
            return key switch
            {
                "Sensitivity" => action.mouseParams.sensitivity,
                "VerticalSensitivity" => action.mouseParams.verticalSensitivity,
                "MinAccelXSens" => action.mouseParams.minAccelXSens,
                "MinAccelYSens" => action.mouseParams.minAccelYSens,
                "MaxAccelXSens" => action.mouseParams.maxAccelXSens,
                "MaxAccelYSens" => action.mouseParams.maxAccelYSens,
                _ => throw new ArgumentException(key),
            };
        }

        private static void AssertAllSensitivityValues(GyroMouse action, double expected)
        {
            Assert.AreEqual(expected, action.mouseParams.sensitivity, DELTA);
            Assert.AreEqual(expected, action.mouseParams.verticalSensitivity, DELTA);
            Assert.AreEqual(expected, action.mouseParams.minAccelXSens, DELTA);
            Assert.AreEqual(expected, action.mouseParams.minAccelYSens, DELTA);
            Assert.AreEqual(expected, action.mouseParams.maxAccelXSens, DELTA);
            Assert.AreEqual(expected, action.mouseParams.maxAccelYSens, DELTA);
        }

        private static void AssertAllSensitivityValues(GyroSensitivityValues values, double expected)
        {
            Assert.AreEqual(expected, values.sensitivity, DELTA);
            Assert.AreEqual(expected, values.verticalSensitivity, DELTA);
            Assert.AreEqual(expected, values.minAccelXSens, DELTA);
            Assert.AreEqual(expected, values.minAccelYSens, DELTA);
            Assert.AreEqual(expected, values.maxAccelXSens, DELTA);
            Assert.AreEqual(expected, values.maxAccelYSens, DELTA);
        }
    }
}

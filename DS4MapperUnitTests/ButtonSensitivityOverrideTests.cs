using System.Reflection;
using Newtonsoft.Json;
using DS4MapperTest;
using DS4MapperTest.GyroActions;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.SteamControllerLibrary;

namespace DS4MapperUnitTests
{
    [TestClass]
    public class ButtonSensitivityOverrideTests
    {
        private const double DELTA = 0.0000001;
        private const double FRAME_TIME = 0.004;
        private const double YAW_DPS = 20.0;

        // --- Settings model ------------------------------------------------------------

        [TestMethod]
        public void DefaultsAreDisabledWithNoButtonsAndFollowTheBase()
        {
            GyroMouse action = new();
            ButtonSensitivityOverrideSettings settings = action.mouseParams.buttonSensitivityOverride;

            Assert.IsFalse(settings.enabled);
            Assert.IsFalse(settings.HasButtons);
            Assert.IsFalse(settings.andCond);
            Assert.IsFalse(settings.customised);
        }

        [TestMethod]
        public void UncustomisedOverrideResolvesToTheCurrentBaseValues()
        {
            GyroMouse action = new();
            action.mouseParams.sensitivity = 3.5;
            action.mouseParams.verticalSensitivity = 1.25;
            action.mouseParams.accelCurve = GyroMouseAccelCurveChoice.Natural;
            action.mouseParams.naturalVHalf = 33.0;

            GyroSensitivityValues resolved =
                action.mouseParams.buttonSensitivityOverride.Resolve(action.mouseParams);

            Assert.AreEqual(3.5, resolved.sensitivity, DELTA);
            Assert.AreEqual(1.25, resolved.verticalSensitivity, DELTA);
            Assert.AreEqual(GyroMouseAccelCurveChoice.Natural, resolved.accelCurve);
            Assert.AreEqual(33.0, resolved.naturalVHalf, DELTA);

            // Following the base means a later base change shows up straight away.
            action.mouseParams.sensitivity = 6.0;
            Assert.AreEqual(6.0,
                action.mouseParams.buttonSensitivityOverride.Resolve(action.mouseParams).sensitivity, DELTA);
        }

        [TestMethod]
        public void CustomiseSnapshotsTheBaseThenStopsFollowingIt()
        {
            GyroMouse action = new();
            action.mouseParams.sensitivity = 3.0;
            action.mouseParams.verticalSensitivity = 1.0;

            action.mouseParams.buttonSensitivityOverride.Customise(action.mouseParams);
            action.mouseParams.buttonSensitivityOverride.values.sensitivity = 9.0;

            // Edited field differs, untouched field still matches the base it was copied from.
            action.mouseParams.sensitivity = 5.0;
            action.mouseParams.verticalSensitivity = 2.0;
            GyroSensitivityValues resolved =
                action.mouseParams.buttonSensitivityOverride.Resolve(action.mouseParams);
            Assert.AreEqual(9.0, resolved.sensitivity, DELTA);
            Assert.AreEqual(1.0, resolved.verticalSensitivity, DELTA);
        }

        [TestMethod]
        public void CustomiseTwiceKeepsTheFirstEdit()
        {
            GyroMouse action = new();
            action.mouseParams.buttonSensitivityOverride.Customise(action.mouseParams);
            action.mouseParams.buttonSensitivityOverride.values.sensitivity = 9.0;

            action.mouseParams.sensitivity = 1.0;
            action.mouseParams.buttonSensitivityOverride.Customise(action.mouseParams);

            Assert.AreEqual(9.0, action.mouseParams.buttonSensitivityOverride.values.sensitivity, DELTA);
        }

        // --- Runtime -------------------------------------------------------------------

        private static double RunFrame(GyroMouse action, bool buttonHeld)
        {
            TestMapper mapper = new();
            SteamControllerState state = new() { A = buttonHeld, timeElapsed = FRAME_TIME };
            typeof(TestMapper).GetField("currentMapperState", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(mapper, state);

            GyroEventFrame frame = new()
            {
                AngGyroYaw = YAW_DPS,
                timeElapsed = FRAME_TIME,
            };
            action.Prepare(mapper, ref frame);

            return (double)typeof(GyroMouse).GetField("xMotion", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(action);
        }

        private static GyroMouse CreateOverrideAction(double baseSensitivity, double overrideSensitivity)
        {
            GyroMouse action = new();
            action.mouseParams.sensitivity = baseSensitivity;
            action.mouseParams.minAccelXSens = baseSensitivity;
            action.mouseParams.maxAccelXSens = baseSensitivity;
            action.mouseParams.buttonSensitivityOverride.enabled = true;
            action.mouseParams.buttonSensitivityOverride.triggerButtons = new[] { JoypadActionCodes.BtnSouth };
            action.mouseParams.buttonSensitivityOverride.Customise(action.mouseParams);
            action.mouseParams.buttonSensitivityOverride.values.sensitivity = overrideSensitivity;
            return action;
        }

        [TestMethod]
        public void HeldButtonAppliesTheOverrideSensitivity()
        {
            double baseMotion = RunFrame(CreateOverrideAction(4.0, 8.0), buttonHeld: false);
            double heldMotion = RunFrame(CreateOverrideAction(4.0, 8.0), buttonHeld: true);

            Assert.AreNotEqual(0.0, baseMotion);
            Assert.AreEqual(2.0, heldMotion / baseMotion, 0.000001);
        }

        [TestMethod]
        public void ReleasedButtonFallsBackToTheBaseSensitivity()
        {
            GyroMouse plain = new();
            plain.mouseParams.sensitivity = 4.0;
            double expected = RunFrame(plain, buttonHeld: false);

            Assert.AreEqual(expected, RunFrame(CreateOverrideAction(4.0, 8.0), buttonHeld: false), DELTA);
        }

        [TestMethod]
        public void DisabledOverrideIsIgnoredWhileTheButtonIsHeld()
        {
            GyroMouse action = CreateOverrideAction(4.0, 8.0);
            action.mouseParams.buttonSensitivityOverride.enabled = false;

            double baseMotion = RunFrame(CreateOverrideAction(4.0, 8.0), buttonHeld: false);
            Assert.AreEqual(baseMotion, RunFrame(action, buttonHeld: true), DELTA);
        }

        [TestMethod]
        public void OverrideWithoutButtonsNeverApplies()
        {
            GyroMouse action = CreateOverrideAction(4.0, 8.0);
            action.mouseParams.buttonSensitivityOverride.triggerButtons = [];

            double baseMotion = RunFrame(CreateOverrideAction(4.0, 8.0), buttonHeld: false);
            Assert.AreEqual(baseMotion, RunFrame(action, buttonHeld: true), DELTA);
        }

        [TestMethod]
        public void UncustomisedOverrideMatchesTheBaseWhileHeld()
        {
            GyroMouse action = CreateOverrideAction(4.0, 8.0);
            action.mouseParams.buttonSensitivityOverride.customised = false;

            double baseMotion = RunFrame(CreateOverrideAction(4.0, 8.0), buttonHeld: false);
            Assert.AreEqual(baseMotion, RunFrame(action, buttonHeld: true), DELTA);
        }

        [TestMethod]
        public void OverrideCanSwitchToADifferentCurveWhileHeld()
        {
            GyroMouse action = CreateOverrideAction(4.0, 4.0);
            ref ButtonSensitivityOverrideSettings settings = ref action.mouseParams.buttonSensitivityOverride;
            settings.values.accelCurve = GyroMouseAccelCurveChoice.Linear;
            settings.values.minAccelXSens = 1.0;
            settings.values.maxAccelXSens = 1.0;
            settings.values.minGyroThreshold = 0.0;
            settings.values.maxGyroThreshold = 100.0;

            double baseMotion = RunFrame(CreateOverrideAction(4.0, 4.0), buttonHeld: false);
            Assert.AreEqual(0.25, RunFrame(action, buttonHeld: true) / baseMotion, 0.000001);
        }

        // --- Layer inheritance -----------------------------------------------------------

        [TestMethod]
        public void LayeredActionInheritsTheOverrideFromItsParent()
        {
            GyroMouse parent = CreateOverrideAction(4.0, 8.0);
            GyroMouse child = new();
            child.SoftCopyFromParent(parent);

            Assert.IsTrue(child.mouseParams.buttonSensitivityOverride.enabled);
            Assert.IsTrue(child.mouseParams.buttonSensitivityOverride.customised);
            Assert.AreEqual(8.0, child.mouseParams.buttonSensitivityOverride.values.sensitivity, DELTA);
            CollectionAssert.Contains(child.mouseParams.buttonSensitivityOverride.triggerButtons,
                JoypadActionCodes.BtnSouth);
        }

        [TestMethod]
        public void LayeredActionKeepsItsOwnOverrideOnceChanged()
        {
            GyroMouse parent = CreateOverrideAction(4.0, 8.0);
            GyroMouse child = new();
            child.ChangedProperties.Add(GyroMouse.PropertyKeyStrings.BUTTON_SENSITIVITY_OVERRIDE);
            child.SoftCopyFromParent(parent);

            Assert.IsFalse(child.mouseParams.buttonSensitivityOverride.enabled);
        }

        // --- Serialisation ---------------------------------------------------------------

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

        private static string SerializeSettings(GyroMouse action)
        {
            return JsonConvert.SerializeObject(new GyroMouseSerializer.GyroMouseSettings(action));
        }

        [TestMethod]
        public void DeserializesTheOverrideFromJson()
        {
            GyroMouseSerializer serializer = DeserializeGyroMouse(@"{
                ""ButtonSensitivityOverrideEnabled"": true,
                ""ButtonSensitivityOverrideButtons"": ""BtnEast"",
                ""ButtonSensitivityOverrideEvalCond"": ""And"",
                ""ButtonSensitivityOverrideCustomised"": true,
                ""ButtonSensitivityOverrideAccelCurve"": ""Natural"",
                ""ButtonSensitivityOverrideSensitivity"": 7.5,
                ""ButtonSensitivityOverrideVerticalSensitivity"": 2.5,
                ""ButtonSensitivityOverrideNaturalVHalf"": 42.0
            }");

            GyroMouse action = (GyroMouse)serializer.MapAction;
            ButtonSensitivityOverrideSettings settings = action.mouseParams.buttonSensitivityOverride;
            Assert.IsTrue(settings.enabled);
            Assert.IsTrue(settings.andCond);
            Assert.IsTrue(settings.customised);
            CollectionAssert.Contains(settings.triggerButtons, JoypadActionCodes.BtnEast);
            Assert.AreEqual(GyroMouseAccelCurveChoice.Natural, settings.values.accelCurve);
            Assert.AreEqual(7.5, settings.values.sensitivity, DELTA);
            Assert.AreEqual(2.5, settings.values.verticalSensitivity, DELTA);
            Assert.AreEqual(42.0, settings.values.naturalVHalf, DELTA);
            Assert.IsTrue(action.ChangedProperties.Contains(
                GyroMouse.PropertyKeyStrings.BUTTON_SENSITIVITY_OVERRIDE));
        }

        [TestMethod]
        public void ProfileWithoutOverrideKeysKeepsTheFeatureOff()
        {
            GyroMouseSerializer serializer = DeserializeGyroMouse(@"{ ""Sensitivity"": 5.0 }");

            GyroMouse action = (GyroMouse)serializer.MapAction;
            Assert.IsFalse(action.mouseParams.buttonSensitivityOverride.enabled);
            Assert.IsFalse(action.mouseParams.buttonSensitivityOverride.customised);
            Assert.IsFalse(action.ChangedProperties.Contains(
                GyroMouse.PropertyKeyStrings.BUTTON_SENSITIVITY_OVERRIDE));
        }

        [TestMethod]
        public void UntouchedOverrideWritesNothingToTheProfile()
        {
            Assert.IsFalse(SerializeSettings(new GyroMouse()).Contains("ButtonSensitivityOverride"));
        }

        [TestMethod]
        public void UncustomisedOverrideWritesTheButtonsButNotTheMirroredValues()
        {
            GyroMouse action = new();
            action.ChangedProperties.Add(GyroMouse.PropertyKeyStrings.BUTTON_SENSITIVITY_OVERRIDE);
            action.mouseParams.buttonSensitivityOverride.enabled = true;

            string json = SerializeSettings(action);
            StringAssert.Contains(json, "ButtonSensitivityOverrideEnabled");
            StringAssert.Contains(json, "ButtonSensitivityOverrideButtons");
            Assert.IsFalse(json.Contains("ButtonSensitivityOverrideSensitivity"));
            Assert.IsFalse(json.Contains("ButtonSensitivityOverrideCustomised"));
        }

        [TestMethod]
        public void CustomisedOverrideRoundTripsThroughJson()
        {
            GyroMouse action = CreateOverrideAction(4.0, 8.0);
            action.ChangedProperties.Add(GyroMouse.PropertyKeyStrings.BUTTON_SENSITIVITY_OVERRIDE);
            action.mouseParams.buttonSensitivityOverride.andCond = true;

            string json = SerializeSettings(action);
            GyroMouseSerializer restored = DeserializeGyroMouse(json);

            ButtonSensitivityOverrideSettings settings =
                ((GyroMouse)restored.MapAction).mouseParams.buttonSensitivityOverride;
            Assert.IsTrue(settings.enabled);
            Assert.IsTrue(settings.andCond);
            Assert.IsTrue(settings.customised);
            Assert.AreEqual(8.0, settings.values.sensitivity, DELTA);
            CollectionAssert.Contains(settings.triggerButtons, JoypadActionCodes.BtnSouth);
        }
    }
}

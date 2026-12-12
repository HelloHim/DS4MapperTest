using DS4MapperTest.Jsm.Projection;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // One test per normalisation rule documented on JsmModelEquivalence, and
    // the differences it must not ignore.
    [TestClass]
    public class JsmModelEquivalenceTests
    {
        private static bool Same(string a, string b) => JsmModelEquivalence.AreEquivalent(JObject.Parse(a), JObject.Parse(b));

        [TestMethod]
        public void Ignores_KeyOrder_ActionIds_AndNumberSpelling()
        {
            Assert.IsTrue(Same("{\"Id\":1,\"ActionMode\":\"ButtonAction\",\"Name\":\"n\",\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"CameraTurn\",\"Angle\":90}]}]}",
                "{\"Name\":\"n\",\"Functions\":[{\"OutputActions\":[{\"Angle\":90.0,\"Type\":\"CameraTurn\"}],\"Type\":\"NormalPress\"}],\"ActionMode\":\"ButtonAction\",\"Id\":\"7\"}"));
        }

        [TestMethod]
        public void Ignores_SettingsAtTheLoadersDefault_AndTheSerializerArtefact()
        {
            Assert.IsTrue(Same("{\"Functions\":[{\"Type\":\"HoldPress\",\"OutputActions\":[]}]}",
                "{\"Functions\":[{\"Type\":\"HoldPress\",\"OutputActions\":[],\"Settings\":{\"HoldTime\":450,\"Toggle\":false}}]}"));
            Assert.IsTrue(Same("{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[]}]}",
                "{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[],\"Settings\":{\"FireDelayMs\":0,\"ShouldSerializeFireDelayMs\":false,\"Interruptable\":true}}]}"));
            Assert.IsFalse(Same("{\"Functions\":[{\"Type\":\"HoldPress\",\"OutputActions\":[]}]}",
                "{\"Functions\":[{\"Type\":\"HoldPress\",\"OutputActions\":[],\"Settings\":{\"HoldTime\":150}}]}"));
            Assert.IsFalse(Same("{\"Functions\":[{\"Type\":\"HoldPress\",\"OutputActions\":[]}]}",
                "{\"Functions\":[{\"Type\":\"HoldPress\",\"OutputActions\":[],\"Settings\":{\"Interruptable\":false}}]}"),
                "a legacy Interruptable false changes the regular press");
        }

        [TestMethod]
        public void Ignores_TheSpellingOfAJoypadCode()
        {
            Assert.IsTrue(Same("{\"Functions\":[{\"Type\":\"SimultaneousPress\",\"OutputActions\":[{\"Type\":\"GamepadControl\",\"PadOutput\":\"BtnSouth\"}],\"Settings\":{\"Trigger\":\"BtnEast\"}}]}",
                "{\"Functions\":[{\"Type\":\"SimultaneousPress\",\"OutputActions\":[{\"Type\":\"GamepadControl\",\"PadOutput\":\"X360_A\"}],\"Settings\":{\"Trigger\":\"X360_B\"}}]}"));
        }

        [TestMethod]
        public void AButtonActionWithNoFuncs_IsAButtonNoAction()
        {
            Assert.IsTrue(Same("{\"Id\":1,\"ActionMode\":\"ButtonAction\",\"Functions\":[]}", "{\"Id\":2,\"ActionMode\":\"ButtonNoAction\"}"));
        }

        [TestMethod]
        public void Counts_FuncOrder_OutputOrder_KeySpelling_AndUnknownKeys()
        {
            Assert.IsFalse(Same("{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[]},{\"Type\":\"HoldPress\",\"OutputActions\":[]}]}",
                "{\"Functions\":[{\"Type\":\"HoldPress\",\"OutputActions\":[]},{\"Type\":\"NormalPress\",\"OutputActions\":[]}]}"));
            Assert.IsFalse(Same("{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"A\"},{\"Type\":\"Keyboard\",\"Code\":\"B\"}]}]}",
                "{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"B\"},{\"Type\":\"Keyboard\",\"Code\":\"A\"}]}]}"));
            Assert.IsFalse(Same("{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"Enter\"}]}]}",
                "{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"Return\"}]}]}"));
            Assert.IsFalse(Same("{\"Id\":1,\"ActionMode\":\"ButtonNoAction\"}", "{\"Id\":1,\"ActionMode\":\"ButtonNoAction\",\"Extra\":1}"));
            Assert.IsFalse(Same("{\"Id\":1,\"ActionMode\":\"ButtonNoAction\"}", "{\"Id\":1,\"ActionMode\":\"ButtonNoAction\",\"Name\":\"x\"}"));
        }

        // Rule 8: in a GyroMouseAction, an owned settings key that is missing equals the key at the value
        // the loader then uses; the axis keys follow the legacy reading; the trigger compares by code.
        private static bool SameGyro(string a, string b) =>
            Same("{\"Id\":3,\"ActionMode\":\"GyroMouseAction\",\"Settings\":" + a + "}", "{\"Id\":3,\"ActionMode\":\"GyroMouseAction\",\"Settings\":" + b + "}");

        [TestMethod]
        public void Ignores_GyroKeysAtTheLoadersDefault()
        {
            Assert.IsTrue(SameGyro("{}", "{\"AccelCurve\":\"None\",\"Sensitivity\":4.0,\"VerticalSensitivity\":0.6,\"MinAccelXSens\":4,\"MinAccelYSens\":0.6," +
                "\"MaxAccelXSens\":4,\"MaxAccelYSens\":0.6,\"MinGyroThreshold\":0,\"MaxGyroThreshold\":0,\"GyroSpace\":\"LocalSpace\"," +
                "\"GyroSpaceInvertX\":false,\"GyroSpaceInvertY\":false,\"TriggerButtons\":\"AlwaysOn\",\"TriggerActivates\":true,\"EvalCond\":\"Or\"," +
                "\"HorizontalControl\":\"Yaw\",\"HorizontalInvert\":false,\"VerticalControl\":\"Pitch\",\"VerticalInvert\":false}"));
            Assert.IsTrue(SameGyro("{\"UseForXAxis\":\"Roll\",\"InvertX\":true}", "{\"UseForXAxis\":\"Roll\",\"InvertX\":true,\"HorizontalControl\":\"Roll\",\"HorizontalInvert\":true}"),
                "a profile from before the axis sources reads its legacy keys");
            Assert.IsTrue(SameGyro("{\"TriggerButtons\":\"Empty\"}", "{\"TriggerButtons\":\"AlwaysOn\"}"));
            Assert.IsTrue(SameGyro("{\"TriggerButtons\":[\"BtnSouth\"]}", "{\"TriggerButtons\":\"X360_A\"}"));

            Assert.IsFalse(SameGyro("{}", "{\"Sensitivity\":2.0}"));
            Assert.IsFalse(SameGyro("{}", "{\"GyroSpace\":\"PlayerTurn\"}"));
            Assert.IsFalse(SameGyro("{\"UseForXAxis\":\"Roll\"}", "{\"UseForXAxis\":\"Roll\",\"HorizontalControl\":\"Yaw\"}"),
                "once HorizontalControl is stored the legacy key no longer counts");
            Assert.IsFalse(SameGyro("{}", "{\"TriggerButtons\":[]}"), "no trigger is not AlwaysOn");
            Assert.IsFalse(SameGyro("{}", "{\"DeadZone\":0.2}"), "UI only keys are not filled in");
            Assert.IsFalse(Same("{\"ActionMode\":\"GyroMouseJoystickAction\",\"Settings\":{}}",
                "{\"ActionMode\":\"GyroMouseJoystickAction\",\"Settings\":{\"Sensitivity\":4.0}}"), "only GyroMouseAction");
        }

        [TestMethod]
        public void FirstLoss_AllowsAddedKeys_ButNotLostOnes()
        {
            JObject written = JObject.Parse("{\"Id\":1,\"ActionMode\":\"TriggerButtonAction\",\"Functions\":[]}");
            JObject saved = JObject.Parse("{\"Id\":1,\"ActionMode\":\"TriggerButtonAction\",\"Functions\":[],\"Settings\":{\"DeadZone\":0.0}}");
            Assert.IsNull(JsmModelEquivalence.FirstLoss(saved, written));
            Assert.AreEqual("$.Settings (lost)", JsmModelEquivalence.FirstLoss(written, saved));
        }
    }
}

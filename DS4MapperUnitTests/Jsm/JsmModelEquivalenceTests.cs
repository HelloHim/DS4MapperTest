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

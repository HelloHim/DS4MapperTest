using DS4MapperTest.Jsm.Parsing;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmKeyNamesTests
    {
        [TestMethod]
        public void Classify_Samples()
        {
            Assert.AreEqual(JsmKeyKind.Key, JsmKeyNames.Classify("LMOUSE"));
            Assert.AreEqual(JsmKeyKind.Key, JsmKeyNames.Classify("A"));
            Assert.AreEqual(JsmKeyKind.Key, JsmKeyNames.Classify("N5"));
            Assert.AreEqual(JsmKeyKind.Key, JsmKeyNames.Classify("F24"));
            Assert.AreEqual(JsmKeyKind.Key, JsmKeyNames.Classify("+"));
            Assert.AreEqual(JsmKeyKind.None, JsmKeyNames.Classify("NONE"));
            Assert.AreEqual(JsmKeyKind.Calibrate, JsmKeyNames.Classify("CALIBRATE"));
            Assert.AreEqual(JsmKeyKind.GyroAction, JsmKeyNames.Classify("GYRO_ON"));
            Assert.AreEqual(JsmKeyKind.Gamepad, JsmKeyNames.Classify("X_A"));
            Assert.AreEqual(JsmKeyKind.Gamepad, JsmKeyNames.Classify("PS_CROSS"));
            Assert.AreEqual(JsmKeyKind.Rumble, JsmKeyNames.Classify("R8000"));
            Assert.AreEqual(JsmKeyKind.Command, JsmKeyNames.Classify("\"x\""));
            Assert.AreEqual(JsmKeyKind.Unknown, JsmKeyNames.Classify("lmouse"));
            Assert.AreEqual(JsmKeyKind.Unknown, JsmKeyNames.Classify("@"));
            Assert.AreEqual(JsmKeyKind.Unknown, JsmKeyNames.Classify("BTN_SOUTH"));
        }

        [TestMethod]
        public void RumbleCodes()
        {
            Assert.IsTrue(JsmKeyNames.IsRumbleCode("R0000"));
            Assert.IsTrue(JsmKeyNames.IsRumbleCode("RABCD"));
            Assert.IsFalse(JsmKeyNames.IsRumbleCode("Rabcd"));
            Assert.IsFalse(JsmKeyNames.IsRumbleCode("R800"));
            Assert.IsFalse(JsmKeyNames.IsRumbleCode("RIGHT"));
        }

        [TestMethod]
        public void ButtonNames()
        {
            Assert.IsTrue(JsmKeyNames.IsButtonCommandName("-"));
            Assert.IsTrue(JsmKeyNames.IsButtonCommandName("+"));
            Assert.IsTrue(JsmKeyNames.IsButtonCommandName("SL"));
            Assert.IsTrue(JsmKeyNames.IsButtonCommandName("T25"));
            Assert.IsFalse(JsmKeyNames.IsButtonCommandName("T26"));
            Assert.IsTrue(JsmKeyNames.IsButtonEnumName("MINUS"));
            Assert.IsFalse(JsmKeyNames.IsButtonEnumName("-"));
            Assert.IsTrue(JsmKeyNames.IsMacroCommandName("RESET_MAPPINGS"));
            Assert.IsFalse(JsmKeyNames.IsMacroCommandName("reset_mappings"));
        }

        [TestMethod]
        public void Suggest_FindsNearNames()
        {
            CollectionAssert.Contains(JsmKeyNames.Suggest("LMOSE").ToArray(), "LMOUSE");
            Assert.AreEqual(0, JsmKeyNames.Suggest("QQQQQQQQQQQQ").Count);
        }
    }
}

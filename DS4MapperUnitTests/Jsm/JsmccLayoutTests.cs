using DS4MapperTest.Jsm.Sync;

namespace DS4MapperUnitTests.Jsm
{
    // JSM_custom_curve's editor lays a config out in a fixed order on every Apply (configSerializer.ts). The expected texts here are worked
    // out by hand from that code: the section and keymap orders, the stick and touch sorts, and what each key is filed under.
    [TestClass]
    public class JsmccLayoutTests
    {
        private static string Lf(string text) => text.Replace("\r\n", "\n");

        [TestMethod]
        public void ALooseScript_IsFiledUnderTheEditorsHeadings()
        {
            string loose = "E = A\nGYRO_SENS = 2\nHOLD_PRESS_TIME = 200\nRIGHT_STICK_MODE = AIM\nSTICK_SENS = 360\nT3 = X\n" +
                "TOUCHPAD_MODE = GRID_AND_STICK\nL,GYRO_SENS = 3\n# a full line comment\nR,STICK_SENS = 500\nLUP = W\n";
            string expected =
                "# Required Settings\nRESET_MAPPINGS\nTELEMETRY_ENABLED = ON\nTELEMETRY_PORT = 8974\n\n" +
                "# Sensitivity\nGYRO_SENS = 2\nL,GYRO_SENS = 3\n\n" +
                "# Global\nHOLD_PRESS_TIME = 200\n\n" +
                "# Face Buttons\nE = A\n\n" +
                "# Touchpad\nTOUCHPAD_MODE = GRID_AND_STICK\nT3 = X\n\n" +
                "# Stick bindings\nLUP = W\n\n" +
                "# Sticks\nSTICK_SENS = 360\nRIGHT_STICK_MODE = AIM\n\n" +
                "# Misc keymap\nR,STICK_SENS = 500\n";
            Assert.AreEqual(expected, Lf(JsmccLayout.Normalise(loose)));
        }

        [TestMethod]
        public void TheThreeRequiredLines_AreInEveryText_AndOnlyOnce()
        {
            foreach (string text in new[] { string.Empty, "E = A", "TELEMETRY_PORT = 1\nRESET_MAPPINGS\nE = A\nRESET_MAPPINGS\nTELEMETRY_ENABLED = OFF" })
            {
                string laidOut = Lf(JsmccLayout.Normalise(text));
                StringAssert.StartsWith(laidOut, "# Required Settings\nRESET_MAPPINGS\nTELEMETRY_ENABLED = ON\nTELEMETRY_PORT = 8974\n");
                Assert.AreEqual(1, laidOut.Split("RESET_MAPPINGS").Length - 1, text);
                Assert.AreEqual(1, laidOut.Split("TELEMETRY_PORT").Length - 1, text);
                Assert.AreEqual(1, laidOut.Split("TELEMETRY_ENABLED").Length - 1, text);
            }
        }

        [TestMethod]
        public void LayingOutTwice_ChangesNothing()
        {
            string once = JsmccLayout.Normalise("S = B\nZL,E = C\nGYRO_ON = L\nZLF = D\nMISC1 = F\nGRID_SIZE = 2 2\nT1 = G\nLEFT_STICK_MODE = FLICK\nSTICK_SENS = 1\nCLEAR\nSOMETHING_ELSE = 4\n");
            Assert.AreEqual(once, JsmccLayout.Normalise(once));
        }

        [TestMethod]
        public void TheSticksAreSorted_TheDefaultsThenTheLeftThenTheRight()
        {
            string text = JsmccLayout.Normalise("RIGHT_STICK_MODE = AIM\nLEFT_STICK_MODE = FLICK\nRIGHT_STICK_DEADZONE_INNER = 0.1\nSTICK_SENS = 360\nLEFT_RING_MODE = INNER\nSTICK_DEADZONE_INNER = 0.2\n");
            StringAssert.Contains(Lf(text), "# Sticks\nSTICK_DEADZONE_INNER = 0.2\nSTICK_SENS = 360\nLEFT_STICK_MODE = FLICK\nLEFT_RING_MODE = INNER\nRIGHT_STICK_DEADZONE_INNER = 0.1\nRIGHT_STICK_MODE = AIM\n");
        }

        [TestMethod]
        public void TheTouchSort_PutsTheSpecialBindsThenTheModeThenTheGridThenTheTouchBindings()
        {
            string text = Lf(JsmccLayout.Normalise("T2 = B\nCAPTURE = C\nTOUCH = D\nGYRO_ON = T1\nGRID_SIZE = 2 2\nT1 = A\nTOUCHPAD_SENS = 1\nTOUCHPAD_MODE = MOUSE\n"));
            StringAssert.Contains(text, "# Touchpad\nGYRO_ON = T1\nTOUCHPAD_MODE = MOUSE\nGRID_SIZE = 2 2\nTOUCHPAD_SENS = 1\nTOUCH = D\nCAPTURE = C\nT1 = A\nT2 = B\n");
        }

        [TestMethod]
        public void TheVirtualController_IsWrittenBeforeTheBindingsThatNeedIt()
        {
            // The one difference from the editor, which files it under Custom, after the bindings JoyShockMapper would then refuse.
            string text = Lf(JsmccLayout.Normalise("E = X_B\nVIRTUAL_CONTROLLER = DS4\n"));
            Assert.IsTrue(text.IndexOf("VIRTUAL_CONTROLLER = DS4", StringComparison.Ordinal) < text.IndexOf("E = X_B", StringComparison.Ordinal), text);
            StringAssert.Contains(text, "# Virtual Controller\nVIRTUAL_CONTROLLER = DS4\n");
        }

        [TestMethod]
        public void ALineAfterTheValue_IsKept_AndAFullLineCommentIsNot()
        {
            string text = Lf(JsmccLayout.Normalise("# gone\nE = A # kept\n"));
            StringAssert.Contains(text, "E = A # kept");
            Assert.IsFalse(text.Contains("gone"));
        }

        [TestMethod]
        public void TheTidy_KeepsTheOrder_WhenLayingOutWouldChangeWhatTheScriptSays()
        {
            // A RESET_MAPPINGS in the middle wipes what came before it; the editor would hoist it, and the bindings above it would survive.
            string text = "E = A\r\nRESET_MAPPINGS\r\nS = B\r\n";
            string tidy = JsmTextTidy.Tidy(text, null);
            Assert.AreNotEqual(JsmccLayout.Normalise(text), tidy);
            StringAssert.Contains(tidy, "TELEMETRY_ENABLED = ON");
            StringAssert.Contains(tidy, "TELEMETRY_PORT = 8974");
            Assert.IsTrue(tidy.IndexOf("E = A", StringComparison.Ordinal) < tidy.LastIndexOf("RESET_MAPPINGS", StringComparison.Ordinal), "the order is kept: " + tidy);
        }
    }
}

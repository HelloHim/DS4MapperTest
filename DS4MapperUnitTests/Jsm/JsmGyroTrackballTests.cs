using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // GYRO_TRACKBALL, GYRO_TRACK_X, GYRO_TRACK_Y and TRACKBALL_DECAY. The maths is compared with JSM-CC's C++ every poll in
    // JsmGyroParityTests; these tests cover the text and the button side.
    [TestClass]
    public class JsmGyroTrackballTests
    {
        [TestMethod]
        [DataRow("GYRO_TRACKBALL", true, true)]
        [DataRow("GYRO_TRACK_X", true, false)]
        [DataRow("GYRO_TRACK_Y", false, true)]
        public void TheBinding_HoldsTheTrackballOnItsAxes_UntilItIsReleased(string output, bool x, bool y)
        {
            JsmRig rig = JsmRig.FromText("GYRO_SENS = 2\nS = " + output);
            rig.Tick(5);
            Assert.IsFalse(rig.Mapper.GyroTrackballXHeld);
            Assert.IsFalse(rig.Mapper.GyroTrackballYHeld);

            rig.Press(UniversalInputId.FaceButtonSouth).Tick(5);
            Assert.AreEqual(x, rig.Mapper.GyroTrackballXHeld, output + " X");
            Assert.AreEqual(y, rig.Mapper.GyroTrackballYHeld, output + " Y");

            rig.Release(UniversalInputId.FaceButtonSouth).Tick(5);
            Assert.IsFalse(rig.Mapper.GyroTrackballXHeld, "released");
            Assert.IsFalse(rig.Mapper.GyroTrackballYHeld, "released");
        }

        [TestMethod]
        public void TwoBindingsOnOneAxis_KeepItHeldUntilBothAreReleased()
        {
            JsmRig rig = JsmRig.FromText("GYRO_SENS = 2\nS = GYRO_TRACK_X\nE = GYRO_TRACKBALL");
            rig.Press(UniversalInputId.FaceButtonSouth).Tick(5).Press(UniversalInputId.FaceButtonEast).Tick(5);
            Assert.IsTrue(rig.Mapper.GyroTrackballXHeld);
            Assert.IsTrue(rig.Mapper.GyroTrackballYHeld);

            rig.Release(UniversalInputId.FaceButtonEast).Tick(5);
            Assert.IsTrue(rig.Mapper.GyroTrackballXHeld, "the other binding still holds X");
            Assert.IsFalse(rig.Mapper.GyroTrackballYHeld);

            rig.Release(UniversalInputId.FaceButtonSouth).Tick(5);
            Assert.IsFalse(rig.Mapper.GyroTrackballXHeld);
        }

        // Held after a steady turn with the controller at rest, the cursor keeps rolling; a faster decay slows it sooner.
        [TestMethod]
        public void HeldAtRest_TheCursorKeepsRolling_AndTheDecayBrakesIt()
        {
            int Rolled(string extra, bool hold)
            {
                JsmRig rig = JsmRig.FromText("GYRO_SENS = 2\nREAL_WORLD_CALIBRATION = 40\nIN_GAME_SENS = 1\nS = GYRO_TRACKBALL\n" + extra);
                rig.SetGyro(60.0, 0.0, 0.0).Tick(400);
                if (hold) rig.Press(UniversalInputId.FaceButtonSouth);
                rig.SetGyro(0.0, 0.0, 0.0).Tick(1);
                int before = rig.MouseX;
                rig.Tick(400);
                return Math.Abs(rig.MouseX - before);
            }

            int free = Rolled("TRACKBALL_DECAY = 0", hold: true);
            int braked = Rolled("TRACKBALL_DECAY = 6", hold: true);
            int notHeld = Rolled("TRACKBALL_DECAY = 0", hold: false);
            Assert.IsTrue(free > 0, "the trackball keeps the cursor rolling: " + free);
            Assert.IsTrue(braked < free, "the decay slows it: " + braked + " against " + free);
            Assert.AreEqual(0, notHeld, "without the button the cursor stops with the controller");
        }

        [TestMethod]
        public void Invert_FlipsTheGyroOnItsAxes_WhileHeld()
        {
            int Rolled(string output, bool hold, double yaw, double pitch, out int y)
            {
                JsmRig rig = JsmRig.FromText("GYRO_SENS = 2\nREAL_WORLD_CALIBRATION = 40\nIN_GAME_SENS = 1\nS = " + output);
                if (hold) rig.Press(UniversalInputId.FaceButtonSouth);
                rig.SetGyro(yaw, pitch, 0.0).Tick(300);
                y = rig.MouseY;
                return rig.MouseX;
            }

            int plainX = Rolled("GYRO_INVERT", false, 60.0, 40.0, out int plainY);
            Assert.AreNotEqual(0, plainX);
            Assert.AreNotEqual(0, plainY);
            int bothX = Rolled("GYRO_INVERT", true, 60.0, 40.0, out int bothY);
            Assert.AreEqual(-plainX, bothX, 3);
            Assert.AreEqual(-plainY, bothY, 3);
            int xOnly = Rolled("GYRO_INV_X", true, 60.0, 40.0, out int xOnlyY);
            Assert.AreEqual(-plainX, xOnly, 3);
            Assert.AreEqual(plainY, xOnlyY, 3);
            int yOnly = Rolled("GYRO_INV_Y", true, 60.0, 40.0, out int yOnlyY);
            Assert.AreEqual(plainX, yOnly, 3);
            Assert.AreEqual(-plainY, yOnlyY, 3);
        }

        [TestMethod]
        public void OnAndOff_AsBindings_OverrideTheGyroButton_TheLaterPressWins()
        {
            int Rolled(string text, params UniversalInputId[] presses)
            {
                JsmRig rig = JsmRig.FromText("GYRO_SENS = 2\nREAL_WORLD_CALIBRATION = 40\nIN_GAME_SENS = 1\n" + text);
                foreach (UniversalInputId press in presses) rig.Press(press).Tick(2);
                rig.SetGyro(60.0, 0.0, 0.0).Tick(300);
                return Math.Abs(rig.MouseX);
            }

            Assert.AreNotEqual(0, Rolled("S = GYRO_OFF"), "the gyro is on until the binding is held");
            Assert.AreEqual(0, Rolled("S = GYRO_OFF", UniversalInputId.FaceButtonSouth), "held GYRO_OFF stops the gyro");
            Assert.AreNotEqual(0, Rolled("GYRO_ON = ZR\nS = GYRO_ON\nE = GYRO_OFF", UniversalInputId.FaceButtonEast, UniversalInputId.FaceButtonSouth), "GYRO_ON pressed after GYRO_OFF wins");
            Assert.AreEqual(0, Rolled("S = GYRO_ON\nE = GYRO_OFF", UniversalInputId.FaceButtonSouth, UniversalInputId.FaceButtonEast), "GYRO_OFF pressed after GYRO_ON wins");
        }

        [TestMethod]
        public void Merge_TheBindingAndTheDecay_ComeBackAsText()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "GYRO_SENS = 2\nTRACKBALL_DECAY = 2.5\nS = GYRO_TRACKBALL\nE = GYRO_TRACK_X\nW = GYRO_TRACK_Y");
            string text = JsmExporter.Generate(result.Model).Text;
            StringAssert.Contains(text, "TRACKBALL_DECAY = 2.5");
            StringAssert.Contains(text, "S = GYRO_TRACKBALL");
            StringAssert.Contains(text, "E = GYRO_TRACK_X");
            StringAssert.Contains(text, "W = GYRO_TRACK_Y");

            JsmMergeResult again = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text);
            Assert.AreEqual(2.5, GyroSettings(again.Model).Value<double>("GyroTrackballDecay"));
            Assert.AreEqual(JsmExporter.Generate(again.Model).Text, text, "the text is stable");
        }

        [TestMethod]
        public void Merge_TheDefaultDecay_IsNotStored_AndALineThatIsGoneGoesBack()
        {
            UniversalProfile model = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "GYRO_SENS = 2\nTRACKBALL_DECAY = 4").Model;
            Assert.AreEqual(4.0, GyroSettings(model).Value<double>("GyroTrackballDecay"));

            JsmMergeResult gone = JsmMergeTestKit.Merge(model, "GYRO_SENS = 2");
            Assert.AreEqual(1.0, GyroSettings(gone.Model)["GyroTrackballDecay"]?.Value<double>() ?? 1.0, "back to JoyShockMapper's default of 1");
            Assert.IsTrue(gone.Report.Entries.Any(entry => entry.Kind == JsmMergeEntryKind.Reset));
        }

        private static JObject GyroSettings(UniversalProfile model)
        {
            return (JObject)JsmMergeTestKit.PayloadOf(model, UniversalInputId.Gyroscope)["Settings"];
        }
    }
}

using DS4MapperTest;
using DS4MapperTest.GyroActions;
using DS4MapperTest.StickActions;
using DS4MapperTest.TriggerActions;
using DS4MapperTest.Universal;

namespace DS4MapperUnitTests.Jsm
{
    // Every setting the text can mode shift, not only numbers: a shifted stick, trigger, motion stick or gyro setting is in force while the
    // button is held, and the profile's own comes back when it is let go.
    [TestClass]
    public class JsmModeShiftEngineTests
    {
        private static ActionLayer Layer(JsmRig rig) => rig.Mapper.ActionProfile.CurrentActionSet.CurrentActionLayer;

        [TestMethod]
        public void AStickModeShift_SwapsTheStickAction_AndTheOriginalComesBack()
        {
            JsmRig rig = JsmRig.FromText("RIGHT_STICK_MODE = FLICK\nR,RIGHT_STICK_MODE = AIM");
            rig.Tick(20);
            StickMapAction original = Layer(rig).stickActionDict["RightStick"];
            Assert.IsInstanceOfType(original, typeof(StickFlickStick));
            rig.Press(UniversalInputId.RightShoulder).Tick(20);
            Assert.IsInstanceOfType(Layer(rig).stickActionDict["RightStick"], typeof(StickMouse), "held");
            rig.Release(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreSame(original, Layer(rig).stickActionDict["RightStick"], "released: the very action it had");
        }

        [TestMethod]
        public void AShiftedStickMode_MovesTheMouseWhileHeld()
        {
            JsmRig rig = JsmRig.FromText("RIGHT_STICK_MODE = FLICK\nR,RIGHT_STICK_MODE = AIM");
            rig.Tick(20);
            rig.Press(UniversalInputId.RightShoulder).Tick(20);
            int before = rig.MouseX;
            rig.SetStick(UniversalInputId.RightStick, 1.0, 0.0).Tick(300);
            Assert.IsTrue(rig.MouseX - before > 20, "the stick aims while R is held: " + (rig.MouseX - before));
        }

        [TestMethod]
        public void LettingGo_IgnoresTheStickUntilItIsCentred()
        {
            JsmRig rig = JsmRig.FromText("RIGHT_STICK_MODE = FLICK\nR,RIGHT_STICK_MODE = AIM");
            rig.Tick(20);
            rig.Press(UniversalInputId.RightShoulder).Tick(20);
            rig.SetStick(UniversalInputId.RightStick, 1.0, 0.0).Tick(200);
            rig.Release(UniversalInputId.RightShoulder).Tick(20);
            int after = rig.MouseX;
            rig.Tick(300);
            Assert.AreEqual(after, rig.MouseX, "the stick is still pushed, and a flick stick would turn the view; it is ignored");
            rig.SetStick(UniversalInputId.RightStick, 0.0, 0.0).Tick(50);
            StickMapAction restored = Layer(rig).stickActionDict["RightStick"];
            Assert.IsInstanceOfType(restored, typeof(StickFlickStick));
        }

        [TestMethod]
        public void TheMotionStickMode_CanBeShifted()
        {
            JsmRig rig = JsmRig.FromText("MOTION_STICK_MODE = NO_MOUSE\nR,MOTION_STICK_MODE = AIM");
            rig.Tick(20);
            Assert.IsFalse(Layer(rig).stickActionDict["MotionStick"] is StickMouse);
            rig.Press(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreEqual(DS4MapperTest.GyroActions.JsmMotionStickMode.Aim, rig.Mapper.ActionProfile.MotionStickMode);
            Assert.IsInstanceOfType(Layer(rig).stickActionDict["MotionStick"], typeof(StickMouse));
            rig.Release(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreEqual(DS4MapperTest.GyroActions.JsmMotionStickMode.NoMouse, rig.Mapper.ActionProfile.MotionStickMode);
            Assert.IsFalse(Layer(rig).stickActionDict["MotionStick"] is StickMouse);
        }

        [TestMethod]
        public void ATriggerModeShift_ChangesTheTriggerAction()
        {
            JsmRig rig = JsmRig.FromText("ZL_MODE = NO_FULL\nZL = A\nR,ZL_MODE = NO_SKIP\nR,ZLF = B");
            rig.Tick(20);
            TriggerMapAction original = Layer(rig).triggerActionDict["LeftTrigger"];
            rig.Press(UniversalInputId.RightShoulder).Tick(20);
            TriggerMapAction shifted = Layer(rig).triggerActionDict["LeftTrigger"];
            Assert.AreNotSame(original, shifted);
            rig.Release(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreSame(original, Layer(rig).triggerActionDict["LeftTrigger"]);
        }

        [TestMethod]
        public void AGyroSettingShift_SwapsTheGyroAction()
        {
            JsmRig rig = JsmRig.FromText("GYRO_SPACE = LOCAL\nGYRO_SENS = 2\nR,GYRO_SPACE = PLAYER_TURN");
            rig.Tick(20);
            GyroMapAction original = Layer(rig).gyroActionDict["Gyroscope"];
            rig.Press(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreNotSame(original, Layer(rig).gyroActionDict["Gyroscope"], "held");
            rig.Release(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreSame(original, Layer(rig).gyroActionDict["Gyroscope"]);
        }

        [TestMethod]
        public void TwoShifts_TheLatestPressedWinsEachSetting_AndTheOtherStaysInForce()
        {
            JsmRig rig = JsmRig.FromText("RIGHT_STICK_MODE = AIM\nSTICK_SENS = 360\nR,STICK_SENS = 500\nR,STICK_POWER = 2\nL,STICK_SENS = 900");
            StickMouse stick() => (StickMouse)Layer(rig).stickActionDict["RightStick"];
            rig.Tick(20);
            rig.Press(UniversalInputId.RightShoulder).Tick(20);
            rig.Press(UniversalInputId.LeftShoulder).Tick(20);
            Assert.AreEqual(900.0, stick().DegreesPerSecond, "L was pressed last");
            Assert.AreEqual(2.0, stick().StickPower, "R's power is still in force");
            rig.Release(UniversalInputId.LeftShoulder).Tick(20);
            Assert.AreEqual(500.0, stick().DegreesPerSecond);
            rig.Release(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreEqual(360.0, stick().DegreesPerSecond);
            Assert.AreEqual(1.0, stick().StickPower);
        }

        [TestMethod]
        public void TheHoldTime_CanBeShifted_AndAPressUnderWayIsNotCutOff()
        {
            // Tapped A, held B (JoyShockMapper's ' and _ modifiers), with a short hold time that R makes long.
            JsmRig rig = JsmRig.FromText("HOLD_PRESS_TIME = 150\nE = A' B_\nR,HOLD_PRESS_TIME = 600");
            rig.Tick(20);
            MapAction original = Layer(rig).buttonActionDict["FaceButtonEast"];
            rig.Press(UniversalInputId.FaceButtonEast).Tick(300);
            Assert.IsTrue(rig.IsDown("B"), "without R, 300 ms is a hold");
            rig.Release(UniversalInputId.FaceButtonEast).Tick(50);

            rig.Press(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreNotSame(original, Layer(rig).buttonActionDict["FaceButtonEast"], "the button action carries R's hold time while R is held");
            rig.RefreshClock();
            rig.Press(UniversalInputId.FaceButtonEast).Tick(300);
            Assert.IsFalse(rig.IsDown("B"), "with R, 300 ms is not yet a hold");
            rig.Tick(400);
            Assert.IsTrue(rig.IsDown("B"), "with R, 700 ms is a hold");

            // R lets go mid press: the press carries on, and the original comes back afterwards.
            rig.Release(UniversalInputId.RightShoulder).Tick(20);
            Assert.IsTrue(rig.IsDown("B"), "the press under way is not cut off");
            rig.Release(UniversalInputId.FaceButtonEast).Tick(50);
            rig.Tick(20);
            Assert.AreSame(original, Layer(rig).buttonActionDict["FaceButtonEast"]);
        }
    }
}

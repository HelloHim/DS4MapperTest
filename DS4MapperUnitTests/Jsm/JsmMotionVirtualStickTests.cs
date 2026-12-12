using DS4MapperTest.GyroActions;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.StickActions;
using DS4MapperTest.Universal;

namespace DS4MapperUnitTests.Jsm
{
    // MOTION_STICK_MODE = LEFT_STEER_X, RIGHT_STEER_X, LEFT_STICK, RIGHT_STICK and the angle and wind modes (JSM-CC 0ace2da main.cpp 1285-1375).
    [TestClass]
    public class JsmMotionVirtualStickTests
    {
        private const double G = 9.80665;

        // The steering code of main.cpp, line for line.
        private static float? JsmSteer(float gx, float gy, float gz, float inner, float outer, float power, float uInner, float uOuter, float unpower)
        {
            float len3D = MathF.Sqrt(gx * gx + gy * gy + gz * gz);
            if (!(len3D > 0)) return null;
            float gravDirX = gx / len3D;
            float leanAngle = MathF.Asin(Math.Clamp(gravDirX, -1.0f, 1.0f)) * 180.0f / MathF.PI;
            float leanSign = leanAngle < 0.0f ? -1.0f : 1.0f;
            float absLeanAngle = MathF.Abs(leanAngle);
            if (gy > 0.0f) absLeanAngle = 180.0f - absLeanAngle;
            float remapped = MathF.Pow(Math.Clamp((absLeanAngle - inner) / (180.0f - outer - inner), 0.0f, 1.0f), power);
            float live = 1.0f - uOuter - uInner;
            if (live <= 0.0f) return null;
            if (unpower != 0.0f) remapped = MathF.Pow(remapped, 1.0f / unpower);
            if (remapped < 1.0f) remapped = uInner + remapped * live;
            return leanSign * remapped;
        }

        [TestMethod]
        public void Steer_IsJsmsForEveryLean()
        {
            JsmMotionStickSettings settings = new JsmMotionStickSettings { InnerDeadzone = 15, OuterDeadzone = 135, LeanThreshold = 15 };
            foreach ((float uInner, float uOuter, float unpower) in new[] { (0.0f, 0.0f, 0.0f), (0.2f, 0.1f, 2.0f) })
            {
                int compared = 0;
                for (int pitch = -170; pitch <= 170; pitch += 5)
                {
                    for (int roll = -170; roll <= 170; roll += 5)
                    {
                        double p = pitch * Math.PI / 180, r = roll * Math.PI / 180;
                        float gx = (float)(Math.Sin(r) * Math.Cos(p)), gy = (float)(-Math.Cos(r) * Math.Cos(p)), gz = (float)(-Math.Sin(p));
                        JsmMotionStickOutput motion = JsmMotionStick.Process(settings, gx, gy, gz);
                        bool written = JsmMotionStick.Steer(motion, 15.0f, 135.0f, 1.0f, new JsmUndeadzone(uInner, uOuter, unpower), out float value);
                        float? expected = JsmSteer(gx, gy, gz, 15.0f, 135.0f, 1.0f, uInner, uOuter, unpower);
                        Assert.AreEqual(expected.HasValue, written, "pitch " + pitch + " roll " + roll);
                        if (expected.HasValue)
                        {
                            // Where the remap reaches 1 the curve jumps; allow the float edge.
                            Assert.AreEqual(expected.Value, value, 1e-5, "pitch " + pitch + " roll " + roll);
                            compared++;
                        }
                    }
                }

                Assert.IsTrue(compared > 1000);
            }
        }

        [TestMethod]
        public void Steer_TheRealMapper_LeaningRightSteersRight_AndFlatIsCentred()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nMOTION_STICK_MODE = LEFT_STEER_X\nMOTION_DEADZONE_INNER = 10\nMOTION_DEADZONE_OUTER = 100");
            double s = Math.Sin(Math.PI / 4), c = Math.Cos(Math.PI / 4);
            rig.SetAccel(0, G, 0).Tick(2000);
            Assert.AreEqual(0.0, rig.PadState.LX, 1e-3, "flat");
            rig.SetAccel(-G * s, G * c, 0).Tick(3000);
            Assert.IsTrue(rig.PadState.LX > 0.1, "leaned right: " + rig.PadState.LX);
            double right = rig.PadState.LX;
            rig.SetAccel(G * s, G * c, 0).Tick(3000);
            Assert.IsTrue(rig.PadState.LX < -0.1, "leaned left: " + rig.PadState.LX);
            Assert.AreEqual(right, -rig.PadState.LX, 0.05, "the same lean the other way");
            Assert.AreEqual(0.0, rig.PadState.LY, 1e-9);
            Assert.AreEqual(0.0, rig.PadState.RX, 1e-9, "the other virtual stick stays centred");
        }

        [TestMethod]
        public void VirtualStickMode_TheStickTiltIsTheVirtualStick()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nMOTION_STICK_MODE = RIGHT_STICK\nMOTION_DEADZONE_INNER = 5\nMOTION_DEADZONE_OUTER = 100");
            double s = Math.Sin(Math.PI / 4), c = Math.Cos(Math.PI / 4);
            rig.SetAccel(0, G, 0).Tick(2000);
            Assert.AreEqual(0.0, rig.PadState.RX, 1e-3);
            rig.SetAccel(-G * s, G * c, 0).Tick(3000);
            Assert.IsTrue(rig.PadState.RX > 0.05, "tilted right: " + rig.PadState.RX);
            Assert.AreEqual(0.0, rig.PadState.LX, 1e-9, "the other virtual stick stays centred");
        }

        [TestMethod]
        public void NoMouseDirections_AreOnlyForTheNoMouseModes()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nMOTION_STICK_MODE = RIGHT_STICK\nMLEFT = A\nMRIGHT = B");
            double s = Math.Sin(Math.PI / 4), c = Math.Cos(Math.PI / 4);
            rig.SetAccel(-G * s, G * c, 0).Tick(3000);
            Assert.IsFalse(rig.IsDown("A") || rig.IsDown("B"), "the directions are NO_MOUSE's");
        }

        // ---- the touch stick -------------------------------------------------------------------------------

        private static JsmRig Drag(JsmRig rig, string mode, double dx)
        {
            // The touch stick starts where the finger lands; a drag to the right is stick right.
            rig.SetTouch(UniversalInputId.PrimaryTouchSurface, (0, 0.3, 0.5)).Tick(3);
            for (int i = 1; i <= 20; i++) rig.SetTouch(UniversalInputId.PrimaryTouchSurface, (0, 0.3 + dx * i / 20.0, 0.5)).Tick(2);
            return rig;
        }

        [TestMethod]
        public void TouchStick_VirtualStick_AFingerDragIsTheStick()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nTOUCH_STICK_MODE = LEFT_STICK\nTOUCH_STICK_RADIUS = 300\nTOUCH_DEADZONE_INNER = 0.1");
            Drag(rig, "LEFT_STICK", 0.1).Tick(3);
            Assert.IsTrue(rig.PadState.LX > 0.1, "dragged right: " + rig.PadState.LX);
            Assert.AreEqual(0.0, rig.PadState.RX, 1e-9);
            rig.SetTouch(UniversalInputId.PrimaryTouchSurface).Tick(5);
            Assert.AreEqual(0.0, rig.PadState.LX, 0.2, "lifted: the stick comes back");
        }

        [TestMethod]
        public void TouchStick_AngleTo_AndWind_RunToo()
        {
            JsmRig angle = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nTOUCH_STICK_MODE = RIGHT_ANGLE_TO_X\nTOUCH_STICK_RADIUS = 300\nTOUCH_DEADZONE_INNER = 0.1");
            Drag(angle, "RIGHT_ANGLE_TO_X", 0.1).Tick(3);
            Assert.IsTrue(angle.PadState.RX > 0.5, "dragged right is across: " + angle.PadState.RX);

            JsmRig wind = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nTOUCH_STICK_MODE = LEFT_WIND_X\nTOUCH_STICK_RADIUS = 300\nTOUCH_DEADZONE_INNER = 0.1");
            Drag(wind, "LEFT_WIND_X", 0.1).Tick(3);
            Assert.AreEqual(0.0, wind.PadState.RX, 1e-9);
        }

        [TestMethod]
        public void TouchStick_Merge_TheModesComeBackAsText()
        {
            foreach (string mode in new[] { "LEFT_STICK", "RIGHT_WIND_X", "LEFT_ANGLE_TO_Y" })
            {
                JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "VIRTUAL_CONTROLLER = XBOX\nTOUCH_STICK_MODE = " + mode);
                StringAssert.Contains(JsmExporter.Generate(result.Model).Text, "TOUCH_STICK_MODE = " + mode);
            }
        }

        // ---- SET_MOTION_STICK_NEUTRAL --------------------------------------------------------------------------

        [TestMethod]
        public void Neutral_TheGravityWhenItWasSet_BecomesStraightDown()
        {
            JsmMotionNeutral neutral = new JsmMotionNeutral();
            Assert.AreEqual((0.3f, -0.9f, 0.1f), neutral.Apply(0.3f, -0.9f, 0.1f), "no neutral set: unchanged");
            foreach ((float gx, float gy, float gz) in new[] { (0.5f, -0.8f, 0.2f), (-0.6f, -0.6f, 0.5f), (0.0f, -0.2f, 0.9f) })
            {
                float length = MathF.Sqrt(gx * gx + gy * gy + gz * gz);
                neutral.SetFromGravity(gx / length, gy / length, gz / length);
                (float x, float y, float z) = neutral.Apply(gx / length, gy / length, gz / length);
                Assert.AreEqual(0.0f, x, 2e-3f);
                Assert.AreEqual(-1.0f, y, 2e-3f);
                Assert.AreEqual(0.0f, z, 2e-3f);
            }

            neutral.Reset();
            Assert.AreEqual((0.3f, -0.9f, 0.1f), neutral.Apply(0.3f, -0.9f, 0.1f));
        }

        [TestMethod]
        public void Neutral_TheRealMapper_TheWayTheControllerIsHeldBecomesFlat()
        {
            JsmRig rig = JsmRig.FromText("MOTION_STICK_MODE = NO_MOUSE\nMLEFT = A\nMRIGHT = B");
            double s = Math.Sin(Math.PI / 4), c = Math.Cos(Math.PI / 4);
            rig.SetAccel(-G * s, G * c, 0).Tick(3000);
            Assert.IsTrue(rig.IsDown("B"), "tilted right");
            rig.Mapper.RequestMotionStickNeutral();
            rig.Tick(200);
            Assert.IsFalse(rig.IsDown("A") || rig.IsDown("B"), "the way it is held now is flat");
            rig.SetAccel(0, G, 0).Tick(3000);
            Assert.IsTrue(rig.IsDown("A"), "level is now tilted the other way");
        }

        [TestMethod]
        public void Merge_TheMotionModesComeBackAsText()
        {
            foreach (string mode in new[] { "LEFT_STEER_X", "RIGHT_STEER_X", "LEFT_STICK", "RIGHT_WIND_X", "LEFT_ANGLE_TO_Y" })
            {
                JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "VIRTUAL_CONTROLLER = XBOX\nMOTION_STICK_MODE = " + mode);
                string text = JsmExporter.Generate(result.Model).Text;
                StringAssert.Contains(text, "MOTION_STICK_MODE = " + mode);
            }
        }
    }
}

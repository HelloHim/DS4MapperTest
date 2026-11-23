using DS4MapperTest.GyroActions;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.StickActions;
using DS4MapperTest.Universal.Profiles;

namespace DS4MapperUnitTests.Jsm
{
    // The motion stick (MUP, MDOWN, MLEFT, MRIGHT, MRING with MOTION_STICK_MODE, MOTION_RING_MODE, MOTION_STICK_AXIS,
    // MOTION_DEADZONE_INNER and _OUTER) and leaning (LEAN_LEFT, LEAN_RIGHT with LEAN_THRESHOLD), from the gravity
    // direction (main.cpp 1280-1327 at JSM_custom_curve 0ace2da).
    [TestClass]
    public class JsmMotionStickTests
    {
        private const double G = 9.80665;

        // JoyShockMapper's motion stick and lean, line for line, for a gravity direction (controller space).
        private static (bool Up, bool Down, bool Left, bool Right, bool Ring, bool LeanLeft, bool LeanRight) Jsm(
            float gx, float gy, float gz, float inner = 15, float outer = 135, float lean = 15, bool innerRing = false)
        {
            float calX = gx, calY = -gz;
            float len2D = MathF.Sqrt(gx * gx + gz * gz);
            float deflection = (float)(MathF.Atan2(len2D, -gy) / Math.PI);
            if (len2D > 0)
            {
                calX *= deflection / len2D;
                calY *= deflection / len2D;
            }

            JsmStickReference.ProcessDeadZones(ref calX, ref calY, inner / 180.0f, 1.0f - outer / 180.0f);
            float absX = MathF.Abs(calX), absY = MathF.Abs(calY), length = MathF.Sqrt(calX * calX + calY * calY);
            bool ring = innerRing ? length > 0 && length < 0.7f : length > 0.7f;
            float len3D = MathF.Sqrt(gx * gx + gy * gy + gz * gz);
            float dirX = gx / len3D;
            float sinLean = (float)Math.Sin(lean * Math.PI / 180.0f);
            return (calY > 0.5f * absX, calY < -0.5f * absX, calX < -0.5f * absY, calX > 0.5f * absY, ring, dirX < -sinLean, dirX > sinLean);
        }

        [TestMethod]
        public void Process_IsJsmsForEveryDirection()
        {
            JsmMotionStickSettings settings = new JsmMotionStickSettings
            {
                InnerDeadzone = 15, OuterDeadzone = 135, LeanThreshold = 15, RingMode = StickRingMode.Outer,
            };
            for (int pitch = -170; pitch <= 170; pitch += 5)
            {
                for (int roll = -170; roll <= 170; roll += 5)
                {
                    double p = pitch * Math.PI / 180, r = roll * Math.PI / 180;
                    float gx = (float)(Math.Sin(r) * Math.Cos(p)), gy = (float)(-Math.Cos(r) * Math.Cos(p)), gz = (float)(-Math.Sin(p));
                    JsmMotionStickOutput app = JsmMotionStick.Process(settings, gx, gy, gz);
                    var jsm = Jsm(gx, gy, gz);
                    string at = "pitch " + pitch + " roll " + roll;
                    Assert.AreEqual(jsm.Up, app.Up, at);
                    Assert.AreEqual(jsm.Down, app.Down, at);
                    Assert.AreEqual(jsm.Left, app.Left, at);
                    Assert.AreEqual(jsm.Right, app.Right, at);
                    Assert.AreEqual(jsm.Ring, app.Ring, at);
                    Assert.AreEqual(jsm.LeanLeft, app.LeanLeft, at);
                    Assert.AreEqual(jsm.LeanRight, app.LeanRight, at);
                }
            }
        }

        // Rolled 30 degrees to the right (SDL's accelerometer: the right side down), then to the left, then flat.
        [TestMethod]
        public void Lean_TheRealMapper_FollowsTheAccelerometer()
        {
            JsmRig rig = JsmRig.FromText("LEAN_LEFT = A\nLEAN_RIGHT = B");
            double s = Math.Sin(Math.PI / 6), c = Math.Cos(Math.PI / 6);
            rig.SetAccel(0, G, 0).Tick(500);
            Assert.IsFalse(rig.IsDown("A") || rig.IsDown("B"), "flat");
            rig.SetAccel(-G * s, G * c, 0).Tick(2000);
            Assert.IsTrue(rig.IsDown("B"), "leaned right");
            Assert.IsFalse(rig.IsDown("A"));
            rig.SetAccel(G * s, G * c, 0).Tick(2000);
            Assert.IsTrue(rig.IsDown("A"), "leaned left");
            Assert.IsFalse(rig.IsDown("B"));
            rig.SetAccel(0, G, 0).Tick(2000);
            Assert.IsFalse(rig.IsDown("A") || rig.IsDown("B"), "flat again");
        }

        // Tipped 60 degrees with the far edge down is up on the motion stick, and past the outer ring.
        [TestMethod]
        public void MotionStick_TheRealMapper_PressesUpAndTheRing()
        {
            JsmRig rig = JsmRig.FromText("MUP = U\nMDOWN = D\nMRING = G");
            double s = Math.Sin(Math.PI / 3), c = Math.Cos(Math.PI / 3);
            rig.SetAccel(0, G, 0).Tick(500);
            Assert.IsFalse(rig.IsDown("U") || rig.IsDown("G"), "flat is the centre");
            rig.SetAccel(0, G * c, G * s).Tick(2000);
            Assert.IsTrue(rig.IsDown("U") && rig.IsDown("G"));
            Assert.IsFalse(rig.IsDown("D"));
            rig.SetAccel(0, G * c, -G * s).Tick(2000);
            Assert.IsTrue(rig.IsDown("D"));
            Assert.IsFalse(rig.IsDown("U"));
        }

        [TestMethod]
        public void Merge_TheMotionSettings_AndTheTextComesBack()
        {
            const string text = "MOTION_STICK_MODE = INNER_RING\nMOTION_DEADZONE_INNER = 10\nMOTION_DEADZONE_OUTER = 100\nMOTION_STICK_AXIS = INVERTED STANDARD\n" +
                "LEAN_THRESHOLD = 25\nMUP = A\nLEAN_LEFT = B";
            UniversalProfile model = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;
            Assert.AreEqual("InnerRing", model.ProfileSettings.Value<string>("MotionStickMode"));
            Assert.AreEqual("Inner", model.ProfileSettings.Value<string>("MotionRingMode"));
            Assert.AreEqual(25.0, model.ProfileSettings.Value<double>("LeanThreshold"));
            string generated = JsmExporter.Generate(model).Text;
            foreach (string line in new[] { "MOTION_STICK_MODE = INNER_RING", "MOTION_RING_MODE = INNER", "MOTION_DEADZONE_INNER = 10", "MOTION_DEADZONE_OUTER = 100",
                "MOTION_STICK_AXIS = INVERTED STANDARD", "LEAN_THRESHOLD = 25", "MUP = A", "LEAN_LEFT = B" })
            {
                StringAssert.Contains(generated, line);
            }

            JsmRig rig = JsmRig.FromModel(model);
            Assert.AreEqual(JsmMotionStickMode.InnerRing, rig.Mapper.ActionProfile.MotionStickMode);
            Assert.AreEqual(25.0, rig.Mapper.ActionProfile.LeanThreshold);
        }
    }
}

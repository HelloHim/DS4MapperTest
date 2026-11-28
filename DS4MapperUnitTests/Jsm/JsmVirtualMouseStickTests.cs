using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // The mouse modes of the motion stick and the touch stick (MOTION_STICK_MODE and TOUCH_STICK_MODE = AIM, FLICK and so on): the text
    // sets up a stick action under the Motion Stick or Touch Stick input, and the real mapper runs it from the virtual stick.
    [TestClass]
    public class JsmVirtualMouseStickTests
    {
        private const double G = 9.80665;

        [TestMethod]
        public void Merge_MotionAim_SetsUpAnAimStickWithTheSharedSettings_AndNoZonesOfItsOwn()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "MOTION_STICK_MODE = AIM\nSTICK_SENS = 720");
            JObject payload = JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.MotionStick);
            Assert.IsNotNull(payload);
            Assert.AreEqual("StickMouseAction", payload["ActionMode"]?.ToString());
            Assert.AreEqual(720.0, payload["Settings"]["DegreesPerSecond"].Value<double>());
            Assert.AreEqual(0.0, payload["Settings"]["DeadZone"].Value<double>());
            Assert.AreEqual(1.0, payload["Settings"]["MaxZone"].Value<double>());
            Assert.IsNull(JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.TouchStick));
        }

        [TestMethod]
        public void Merge_TouchFlick_SetsUpAFlickStick()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "TOUCH_STICK_MODE = FLICK\nFLICK_TIME = 0.2");
            JObject payload = JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.TouchStick);
            Assert.IsNotNull(payload);
            Assert.AreEqual("StickFlickStickAction", payload["ActionMode"]?.ToString());
            Assert.AreEqual(0.2, payload["Settings"]["FlickTime"].Value<double>(), 1e-9);
        }

        [TestMethod]
        public void Merge_LeavingTheMouseMode_TakesTheActionAway()
        {
            JsmMergeResult first = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "MOTION_STICK_MODE = AIM");
            Assert.IsNotNull(JsmMergeTestKit.PayloadOf(first.Model, UniversalInputId.MotionStick));
            JsmMergeResult second = JsmMergeTestKit.Merge(first.Model, "MOTION_STICK_MODE = NO_MOUSE");
            Assert.IsNull(JsmMergeTestKit.PayloadOf(second.Model, UniversalInputId.MotionStick));
        }

        [TestMethod]
        public void Merge_TheSharedSettingsAreOneForEveryStick()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "LEFT_STICK_MODE = AIM\nMOTION_STICK_MODE = AIM\nSTICK_SENS = 500");
            Assert.AreEqual(500.0, JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.LeftStick)["Settings"]["DegreesPerSecond"].Value<double>());
            Assert.AreEqual(500.0, JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.MotionStick)["Settings"]["DegreesPerSecond"].Value<double>());
        }

        [TestMethod]
        public void Generate_TheTextComesBack()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "MOTION_STICK_MODE = AIM\nSTICK_SENS = 720\nTOUCH_STICK_MODE = FLICK");
            string text = JsmExporter.Generate(result.Model).Text;
            StringAssert.Contains(text, "MOTION_STICK_MODE = AIM");
            StringAssert.Contains(text, "STICK_SENS = 720");
            StringAssert.Contains(text, "TOUCH_STICK_MODE = FLICK");
            JsmMergeResult again = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text);
            Assert.AreEqual(720.0, JsmMergeTestKit.PayloadOf(again.Model, UniversalInputId.MotionStick)["Settings"]["DegreesPerSecond"].Value<double>());
            Assert.IsNotNull(JsmMergeTestKit.PayloadOf(again.Model, UniversalInputId.TouchStick));
        }

        [TestMethod]
        public void MotionStick_Aim_TiltingTheControllerMovesTheMouse()
        {
            JsmRig rig = JsmRig.FromText("MOTION_STICK_MODE = AIM\nMOTION_DEADZONE_INNER = 5\nMOTION_DEADZONE_OUTER = 100");
            double s = Math.Sin(Math.PI / 4), c = Math.Cos(Math.PI / 4);
            rig.SetAccel(0, G, 0).Tick(500);
            int flatX = rig.MouseX;
            rig.SetAccel(-G * s, G * c, 0).Tick(1000);
            Assert.IsTrue(rig.MouseX - flatX > 10, "tilted right moves the mouse right: " + (rig.MouseX - flatX));
        }

        // Turns the controller round at a fixed tilt: the stick angle goes from 'from' by 'step' degrees a poll, and what was pressed on the way comes back.
        private static HashSet<string> Circle(JsmRig rig, double from, double step, int polls, string[] outputs)
        {
            HashSet<string> pressed = new HashSet<string>();
            double tilt = 60.0 * Math.PI / 180.0;
            for (int i = 0; i < polls; i++)
            {
                double angle = (from + step * i) * Math.PI / 180.0;
                rig.SetAccel(G * Math.Sin(tilt) * Math.Cos(angle), G * Math.Cos(tilt), -G * Math.Sin(tilt) * Math.Sin(angle)).Tick(10);
                foreach (string output in outputs) if (rig.IsDown(output)) pressed.Add(output);
            }

            return pressed;
        }

        [TestMethod]
        public void MotionStick_ScrollWheel_TurningTheControllerRoundPulsesMLeftAndMRight()
        {
            string text = "MOTION_STICK_MODE = SCROLL_WHEEL\nSCROLL_SENS = 30\nMOTION_DEADZONE_INNER = 5\nMOTION_DEADZONE_OUTER = 100\nMLEFT = A\nMRIGHT = B";
            JsmRig counter = JsmRig.FromText(text);
            counter.SetAccel(0, G, 0).Tick(500);
            HashSet<string> left = Circle(counter, 0, 5, 150, new[] { "A", "B" });
            Assert.IsTrue(left.Contains("A") && !left.Contains("B"), "counter-clockwise pulses MLEFT: " + string.Join(",", left));

            JsmRig clockwise = JsmRig.FromText(text);
            clockwise.SetAccel(0, G, 0).Tick(500);
            HashSet<string> right = Circle(clockwise, 0, -5, 150, new[] { "A", "B" });
            Assert.IsTrue(right.Contains("B") && !right.Contains("A"), "clockwise pulses MRIGHT: " + string.Join(",", right));
        }

        [TestMethod]
        public void MotionStick_ScrollWheel_Merge_SetsUpACircularWithScrollSens()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "MOTION_STICK_MODE = SCROLL_WHEEL\nSCROLL_SENS = 45\nMLEFT = A");
            JObject payload = JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.MotionStick);
            Assert.AreEqual("StickCircularAction", payload["ActionMode"]?.ToString());
            Assert.AreEqual(45.0, payload["Settings"]["DegreesPerPulse"].Value<double>());
            string text = JsmExporter.Generate(result.Model).Text;
            StringAssert.Contains(text, "MOTION_STICK_MODE = SCROLL_WHEEL");
            StringAssert.Contains(text, "SCROLL_SENS = 45");
            StringAssert.Contains(text, "MLEFT = A");
        }

        [TestMethod]
        public void MotionStick_NoMouse_RunsNoAction()
        {
            JsmRig rig = JsmRig.FromText("MOTION_STICK_MODE = NO_MOUSE");
            double s = Math.Sin(Math.PI / 4), c = Math.Cos(Math.PI / 4);
            rig.SetAccel(-G * s, G * c, 0).Tick(1000);
            Assert.AreEqual(0, rig.MouseX);
        }

        [TestMethod]
        public void TouchStick_Aim_ADragMovesTheMouse_AndLiftingStopsIt()
        {
            JsmRig rig = JsmRig.FromText("TOUCH_STICK_MODE = AIM\nTOUCH_STICK_RADIUS = 300\nTOUCH_DEADZONE_INNER = 0.1");
            rig.SetTouch(UniversalInputId.PrimaryTouchSurface, (0, 0.3, 0.5)).Tick(3);
            for (int i = 1; i <= 20; i++) rig.SetTouch(UniversalInputId.PrimaryTouchSurface, (0, 0.3 + 0.1 * i / 20.0, 0.5)).Tick(2);
            rig.Tick(200);
            Assert.IsTrue(rig.MouseX > 10, "dragged right: " + rig.MouseX);
            rig.SetTouch(UniversalInputId.PrimaryTouchSurface).Tick(500);
            int afterLift = rig.MouseX;
            rig.Tick(200);
            Assert.AreEqual(afterLift, rig.MouseX, "lifted: the mouse stops");
        }
    }
}

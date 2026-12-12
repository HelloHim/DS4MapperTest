using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.StickActions;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // LRING, RRING, LEFT_RING_MODE and RIGHT_RING_MODE: the stick ring buttons, pressed in every stick mode from the stick
    // after JoyShockMapper's dead zones (JoyShock::processStick 1135-1154 at JSM_custom_curve 0ace2da).
    [TestClass]
    public class JsmStickRingTests
    {
        private static readonly UniversalInputId L = UniversalInputId.LeftStick;

        // JoyShockMapper's ring, line for line: processDeadZones, then the length, then the ring test.
        private static bool JsmRing(float x, float y, bool inner, float innerDeadzone, float outerDeadzone)
        {
            JsmStickReference.ProcessDeadZones(ref x, ref y, innerDeadzone, 1.0f - outerDeadzone);
            float stickLength = MathF.Sqrt(x * x + y * y);
            return inner ? stickLength > 0.0f && stickLength < 0.7f : stickLength > 0.7f;
        }

        private static bool RingDown(JsmRig rig, double x, double y)
        {
            rig.SetStick(L, x, y).Tick(2);
            return rig.IsDown("X");
        }

        [TestMethod]
        public void TheRingFunction_IsJsmsForEveryLengthAndZone()
        {
            foreach ((float inner, float outer) in new[] { (0.15f, 0.1f), (0.0f, 0.0f), (0.3f, 0.2f), (0.5f, 0.45f) })
            {
                for (int i = 0; i <= 2000; i++)
                {
                    float length = i / 2000.0f;
                    foreach (double angle in new[] { 0.0, 0.7, 2.2, 4.0 })
                    {
                        float x = length * (float)Math.Cos(angle), y = length * (float)Math.Sin(angle);
                        Assert.AreEqual(JsmRing(x, y, false, inner, outer), StickRing.IsPressed(x, y, StickRingMode.Outer, inner, outer), "outer " + length);
                        Assert.AreEqual(JsmRing(x, y, true, inner, outer), StickRing.IsPressed(x, y, StickRingMode.Inner, inner, outer), "inner " + length);
                    }
                }
            }
        }

        [TestMethod]
        public void OuterRing_IsPressedPastSeventyPercent_InEveryStickMode()
        {
            foreach (string mode in new[] { "", "LEFT_STICK_MODE = AIM\n", "LEFT_STICK_MODE = FLICK\n", "LEFT_STICK_MODE = NO_MOUSE\n", "LEFT_STICK_MODE = MOUSE_AREA\n" })
            {
                JsmRig rig = JsmRig.FromText(mode + "LRING = X");
                Assert.IsFalse(RingDown(rig, 0.0, 0.0), mode);
                Assert.IsFalse(RingDown(rig, 0.5, 0.0), mode);
                Assert.IsTrue(RingDown(rig, 0.0, -0.95), mode + "pushed down");
                Assert.IsTrue(RingDown(rig, 0.7, 0.7), mode + "diagonal");
                Assert.IsFalse(RingDown(rig, 0.1, 0.0), mode + "released");
            }
        }

        [TestMethod]
        public void InnerRing_IsPressedOutsideTheDeadZoneAndInsideSeventyPercent()
        {
            foreach (string text in new[] { "LEFT_RING_MODE = INNER\nLRING = X", "LEFT_STICK_MODE = INNER_RING\nLRING = X" })
            {
                JsmRig rig = JsmRig.FromText(text);
                Assert.IsFalse(RingDown(rig, 0.0, 0.0), text);
                Assert.IsFalse(RingDown(rig, 0.1, 0.0), text + ": inside the inner dead zone");
                Assert.IsTrue(RingDown(rig, 0.4, 0.0), text);
                Assert.IsFalse(RingDown(rig, 1.0, 0.0), text + ": past the ring");
            }
        }

        // The ring is measured after the stick's own dead zones, the ones the text gives that stick.
        [TestMethod]
        public void TheRing_UsesTheSticksDeadZones()
        {
            const string text = "LEFT_STICK_MODE = AIM\nLEFT_STICK_DEADZONE_INNER = 0.4\nLEFT_STICK_DEADZONE_OUTER = 0.2\nLRING = X";
            JsmRig rig = JsmRig.FromText(text);
            foreach (double length in new[] { 0.5, 0.6, 0.66, 0.67, 0.7, 0.75 })
            {
                Assert.AreEqual(JsmRing((float)length, 0.0f, false, 0.4f, 0.2f), RingDown(rig, length, 0.0), "length " + length);
            }

            // A stick with nothing bound has JoyShockMapper's default dead zones (0.15 and 0.1).
            JsmRig unbound = JsmRig.FromText("RRING = X");
            foreach (double length in new[] { 0.6, 0.7, 0.72, 0.75, 0.8 })
            {
                unbound.SetStick(UniversalInputId.RightStick, length, 0.0).Tick(2);
                Assert.AreEqual(JsmRing((float)length, 0.0f, false, 0.15f, 0.1f), unbound.IsDown("X"), "unbound length " + length);
            }
        }

        // A ring takes any binding: here a tap and a hold.
        [TestMethod]
        public void TheRingTakesAnyBinding_TapAndHoldToo()
        {
            JsmRig rig = JsmRig.FromText("RRING = X Y");
            rig.SetStick(UniversalInputId.RightStick, 0.0, 1.0).Tick(400);
            Assert.IsTrue(rig.IsDown("Y"), "held: the hold binding");
            rig.SetStick(UniversalInputId.RightStick, 0.0, 0.0).Tick(50);
            Assert.IsFalse(rig.IsDown("Y"));
        }

        [TestMethod]
        public void Merge_PutsTheBindingOnTheRingInput_AndTheTextComesBack()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "RIGHT_RING_MODE = INNER\nRRING = X\nLRING = SPACE");
            UniversalProfile model = result.Model;
            Assert.IsTrue(model.Bindings.Any(binding => binding.Input == UniversalInputId.RightStickRing), "RRING has its own input");
            Assert.IsTrue(model.Bindings.Any(binding => binding.Input == UniversalInputId.LeftStickRing));
            Assert.AreEqual("Inner", model.ProfileSettings.Value<string>("RightStickRingMode"));
            Assert.IsNull(model.ProfileSettings["LeftStickRingMode"], "the default is not stored");

            string text = JsmExporter.Generate(model).Text;
            StringAssert.Contains(text, "RIGHT_RING_MODE = INNER");
            StringAssert.Contains(text, "RRING = X");
            StringAssert.Contains(text, "LRING = SPACE");
            Assert.IsFalse(text.Contains("LEFT_RING_MODE"), "nothing for the default");

            UniversalProfile again = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;
            Assert.AreEqual("Inner", again.ProfileSettings.Value<string>("RightStickRingMode"));
        }

        [TestMethod]
        public void Merge_ARingModeLineThatIsGone_GoesBackToOuter()
        {
            UniversalProfile inner = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "LEFT_RING_MODE = INNER").Model;
            Assert.AreEqual("Inner", inner.ProfileSettings.Value<string>("LeftStickRingMode"));
            JsmMergeResult gone = JsmMergeTestKit.Merge(inner, "GYRO_SENS = 2");
            Assert.IsNull(gone.Model.ProfileSettings["LeftStickRingMode"]);
            Assert.IsTrue(gone.Report.Entries.Any(entry => entry.Kind == JsmMergeEntryKind.Reset));
        }

        // The app's profile keeps the mode and loads it back.
        [TestMethod]
        public void TheProfileSettings_ReachTheMapper()
        {
            JsmRig rig = JsmRig.FromText("LEFT_RING_MODE = INNER\nLRING = X");
            Assert.AreEqual(StickRingMode.Inner, rig.Mapper.ActionProfile.LeftStickRingMode);
            Assert.AreEqual(StickRingMode.Outer, rig.Mapper.ActionProfile.RightStickRingMode);
        }
    }
}

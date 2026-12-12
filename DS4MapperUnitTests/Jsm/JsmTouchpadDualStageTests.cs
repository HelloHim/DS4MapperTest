using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // TOUCHPAD_DUAL_STAGE_MODE: a touch is the soft stage (TOUCH) and a click the full stage (CAPTURE), run by the trigger dual
    // stage machine (JoyShock::handleTriggerChange fed 0.99 for a touch and 1.0 for a click, main.cpp 1413-1416).
    [TestClass]
    public class JsmTouchpadDualStageTests
    {
        private static readonly UniversalInputId Pad = UniversalInputId.PrimaryTouchSurface;
        private static readonly UniversalInputId Click = UniversalInputId.PrimaryTouchSurfaceClick;

        private static JsmRig Rig(string mode)
        {
            return JsmRig.FromText((mode == null ? string.Empty : "TOUCHPAD_DUAL_STAGE_MODE = " + mode + "\n") + "TOUCH = A\nCAPTURE = B");
        }

        private static JsmRig Touch(JsmRig rig, int ticks) => rig.SetTouch(Pad, (0, 0.5, 0.5)).Press(UniversalInputId.PrimaryTouchContact).Tick(ticks);
        private static JsmRig Lift(JsmRig rig, int ticks) => rig.SetTouch(Pad).Release(UniversalInputId.PrimaryTouchContact).Release(Click).Tick(ticks);
        private static bool EverDown(JsmRig rig, string output) => rig.Timeline.Any(edge => edge.Output == output && edge.Down);

        [TestMethod]
        public void NoSkip_TheDefault_HoldsTheTouchAndAddsTheClick()
        {
            JsmRig rig = Rig(null);
            Touch(rig, 5);
            Assert.IsTrue(rig.IsDown("A"));
            Assert.IsFalse(rig.IsDown("B"));
            rig.Press(Click).Tick(5);
            Assert.IsTrue(rig.IsDown("A"), "the touch stays held");
            Assert.IsTrue(rig.IsDown("B"));
            rig.Release(Click).Tick(5);
            Assert.IsTrue(rig.IsDown("A"));
            Assert.IsFalse(rig.IsDown("B"));
            Lift(rig, 5);
            Assert.IsFalse(rig.IsDown("A"));
        }

        [TestMethod]
        public void NoSkip_AsText_BehavesLikeTheDefault()
        {
            JsmRig rig = Rig("NO_SKIP");
            Touch(rig, 5).Press(Click).Tick(5);
            Assert.IsTrue(rig.IsDown("A"));
            Assert.IsTrue(rig.IsDown("B"));
        }

        [TestMethod]
        public void NoFull_TheClickBindingNeverFires()
        {
            JsmRig rig = Rig("NO_FULL");
            Touch(rig, 5).Press(Click).Tick(20);
            Assert.IsTrue(rig.IsDown("A"));
            Assert.IsFalse(EverDown(rig, "B"));
            Lift(rig, 5);
            Assert.IsFalse(rig.IsDown("A"));
        }

        [TestMethod]
        public void NoSkipExclusive_TheClickReplacesTheTouchUntilItIsReleased()
        {
            JsmRig rig = Rig("NO_SKIP_EXCLUSIVE");
            Touch(rig, 5);
            Assert.IsTrue(rig.IsDown("A"));
            rig.Press(Click).Tick(5);
            Assert.IsFalse(rig.IsDown("A"), "the touch binding is released while the click is held");
            Assert.IsTrue(rig.IsDown("B"));
            rig.Release(Click).Tick(5);
            Assert.IsTrue(rig.IsDown("A"), "back to the touch");
            Assert.IsFalse(rig.IsDown("B"));
        }

        [TestMethod]
        public void MustSkip_TheTouchWaitsForTheSkipDelay_AndAQuickClickSkipsIt()
        {
            JsmRig slow = Rig("MUST_SKIP");
            Touch(slow, 100);
            Assert.IsFalse(slow.IsDown("A"), "within the skip delay");
            slow.Tick(100);
            Assert.IsTrue(slow.IsDown("A"), "past the 150 ms skip delay");

            JsmRig quick = Rig("MUST_SKIP");
            Touch(quick, 30).Press(Click).Tick(30);
            Assert.IsTrue(quick.IsDown("B"));
            Assert.IsFalse(EverDown(quick, "A"), "the touch binding was skipped");
        }

        [TestMethod]
        public void MaySkip_AQuickTapStillFiresTheTouch()
        {
            JsmRig rig = Rig("MAY_SKIP");
            Touch(rig, 30);
            Assert.IsFalse(rig.IsDown("A"), "held back while it may be skipped");
            Lift(rig, 2);
            Assert.IsTrue(EverDown(rig, "A"), "a quick tap sends the touch binding");
            rig.Tick(5);
            Assert.IsFalse(rig.IsDown("A"));
        }

        [TestMethod]
        public void MaySkipR_TheTouchIsHeldAtOnce_AndAQuickClickTakesItBack()
        {
            JsmRig rig = Rig("MAY_SKIP_R");
            Touch(rig, 10);
            Assert.IsTrue(rig.IsDown("A"), "responsive: held at once");
            rig.Press(Click).Tick(5);
            Assert.IsFalse(rig.IsDown("A"), "a quick click removes the touch");
            Assert.IsTrue(rig.IsDown("B"));
        }

        [TestMethod]
        public void TheSkipDelay_IsTheTriggersWhenOneUsesASkipMode()
        {
            JsmRig rig = JsmRig.FromText("TOUCHPAD_DUAL_STAGE_MODE = MUST_SKIP\nZL_MODE = MUST_SKIP\nTRIGGER_SKIP_DELAY = 300\nTOUCH = A\nCAPTURE = B");
            Touch(rig, 200);
            Assert.IsFalse(rig.IsDown("A"), "300 ms delay");
            rig.Tick(150);
            Assert.IsTrue(rig.IsDown("A"));
        }

        [TestMethod]
        public void Merge_TheModeComesBackAsText_AndTheDefaultIsNotStored()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "TOUCHPAD_DUAL_STAGE_MODE = MAY_SKIP_R");
            string text = JsmExporter.Generate(result.Model).Text;
            StringAssert.Contains(text, "TOUCHPAD_DUAL_STAGE_MODE = MAY_SKIP_R");
            Assert.AreEqual(JsmExporter.Generate(JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model).Text, text);

            UniversalProfile plain = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "TOUCHPAD_DUAL_STAGE_MODE = NO_SKIP").Model;
            Assert.IsFalse(JsmExporter.Generate(plain).Text.Contains("TOUCHPAD_DUAL_STAGE_MODE"));

            JsmMergeResult gone = JsmMergeTestKit.Merge(result.Model, "TOUCH = A");
            Assert.IsFalse(JsmExporter.Generate(gone.Model).Text.Contains("TOUCHPAD_DUAL_STAGE_MODE"), "a line that is gone goes back to NO_SKIP");
        }

        [TestMethod]
        public void Merge_TheVigemAnalogModes_AreRejected()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "TOUCHPAD_DUAL_STAGE_MODE = X_LT");
            Assert.IsFalse(JsmExporter.Generate(result.Model).Text.Contains("TOUCHPAD_DUAL_STAGE_MODE = X_LT"));
        }
    }
}

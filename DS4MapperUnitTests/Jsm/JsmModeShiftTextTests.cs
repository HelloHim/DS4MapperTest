using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.StickActions;
using DS4MapperTest.Universal;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // "BUTTON,SETTING = value" in the text: merged into the profile's mode shifts, written back, and run by the real mapper.
    [TestClass]
    public class JsmModeShiftTextTests
    {
        private const string Script = "RIGHT_STICK_MODE = AIM\nSTICK_SENS = 360\nR,STICK_SENS = 720\nR,TOUCH_STICK_RADIUS = 500\nL,STICK_SENS = 900 450";

        [TestMethod]
        public void Merge_PutsTheLinesInTheProfilesModeShifts_ByButton()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), Script);
            JArray shifts = (JArray)result.Model.ProfileSettings["ModeShifts"];
            Assert.AreEqual(2, shifts.Count);
            Assert.AreEqual("R", (string)shifts[0]["Button"]);
            Assert.AreEqual(2, ((JArray)shifts[0]["Lines"]).Count);
            Assert.AreEqual("STICK_SENS", (string)shifts[0]["Lines"][0]["Command"]);
            Assert.AreEqual("720", (string)shifts[0]["Lines"][0]["Value"]);
            Assert.AreEqual("L", (string)shifts[1]["Button"]);
            Assert.AreEqual("900 450", (string)shifts[1]["Lines"][0]["Value"]);
        }

        [TestMethod]
        public void Generate_WritesTheShiftsBack_AndTheTextMergesToTheSameList()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), Script);
            string text = JsmExporter.Generate(result.Model).Text;
            StringAssert.Contains(text, "R,STICK_SENS = 720");
            StringAssert.Contains(text, "R,TOUCH_STICK_RADIUS = 500");
            StringAssert.Contains(text, "L,STICK_SENS = 900 450");
            JsmMergeResult again = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text);
            Assert.IsTrue(JToken.DeepEquals(result.Model.ProfileSettings["ModeShifts"], again.Model.ProfileSettings["ModeShifts"]));
        }

        [TestMethod]
        public void TakingTheLinesAway_TakesTheShiftsAway()
        {
            JsmMergeResult first = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), Script);
            JsmMergeResult second = JsmMergeTestKit.Merge(first.Model, "RIGHT_STICK_MODE = AIM\nSTICK_SENS = 360");
            Assert.IsNull(second.Model.ProfileSettings["ModeShifts"]);
        }

        [TestMethod]
        public void AShiftOnAButtonThatCannotHoldOne_IsNotMerged()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "LUP,STICK_SENS = 720");
            Assert.IsNull(result.Model.ProfileSettings["ModeShifts"]);
            Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.NotMerged).Any(entry => entry.Subject == "LUP,STICK_SENS"));
        }

        [TestMethod]
        public void TheGyroSensitivityShifts_StayTheGyrosOwn()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "ZLF,GYRO_SENS = 0.5\nR,STICK_SENS = 720");
            JArray shifts = (JArray)result.Model.ProfileSettings["ModeShifts"];
            Assert.AreEqual(1, shifts.Count);
            Assert.AreEqual("R", (string)shifts[0]["Button"]);
        }

        [TestMethod]
        public void TheRealMapper_RunsShiftsWrittenAsText()
        {
            JsmRig rig = JsmRig.FromText(Script);
            StickMouse stick() => (StickMouse)rig.Mapper.ActionProfile.CurrentActionSet.CurrentActionLayer.stickActionDict["RightStick"];
            rig.Tick(20);
            Assert.AreEqual(360.0, stick().DegreesPerSecond);
            rig.Press(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreEqual(720.0, stick().DegreesPerSecond);
            Assert.AreEqual(500.0, rig.Mapper.ActionProfile.TouchStickRadius);
            rig.Release(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreEqual(360.0, stick().DegreesPerSecond);
            Assert.AreEqual(300.0, rig.Mapper.ActionProfile.TouchStickRadius);
        }
    }
}

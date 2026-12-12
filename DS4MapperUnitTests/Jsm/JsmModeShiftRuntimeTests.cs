using DS4MapperTest;
using DS4MapperTest.StickActions;
using DS4MapperTest.Universal;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // Mode shifts (BUTTON,SETTING = value) through the real mapper: the settings are in force while the button is held.
    [TestClass]
    public class JsmModeShiftRuntimeTests
    {
        internal static JsmRig WithShifts(string text, params (string Button, (string Command, string Value)[] Lines)[] shifts)
        {
            JsmRig source = JsmRig.FromText(text);
            DS4MapperTest.Universal.Profiles.UniversalProfile model = source.Model;
            JArray array = new JArray(shifts.Select(shift => new JObject
            {
                ["Button"] = shift.Button,
                ["Lines"] = new JArray(shift.Lines.Select(line => new JObject { ["Command"] = line.Command, ["Value"] = line.Value })),
            }));
            model.ProfileSettings["ModeShifts"] = array;
            return JsmRig.FromModel(model);
        }

        private static StickMouse RightStick(JsmRig rig) =>
            (StickMouse)rig.Mapper.ActionProfile.CurrentActionSet.CurrentActionLayer.stickActionDict["RightStick"];

        [TestMethod]
        public void AShiftedStickSpeed_IsInForceOnlyWhileTheButtonIsHeld()
        {
            JsmRig rig = WithShifts("RIGHT_STICK_MODE = AIM\nSTICK_SENS = 360", ("R", new[] { ("STICK_SENS", "720") }));
            rig.Tick(20);
            Assert.AreEqual(360.0, RightStick(rig).DegreesPerSecond);
            rig.Press(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreEqual(720.0, RightStick(rig).DegreesPerSecond, "held");
            rig.Release(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreEqual(360.0, RightStick(rig).DegreesPerSecond, "released");
        }

        [TestMethod]
        public void TheLatestPressedShiftWins_AndTheEarlierOneComesBack()
        {
            JsmRig rig = WithShifts("RIGHT_STICK_MODE = AIM\nSTICK_SENS = 360",
                ("R", new[] { ("STICK_SENS", "500") }), ("L", new[] { ("STICK_SENS", "900") }));
            rig.Press(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreEqual(500.0, RightStick(rig).DegreesPerSecond);
            rig.Press(UniversalInputId.LeftShoulder).Tick(20);
            Assert.AreEqual(900.0, RightStick(rig).DegreesPerSecond, "L was pressed last");
            rig.Release(UniversalInputId.LeftShoulder).Tick(20);
            Assert.AreEqual(500.0, RightStick(rig).DegreesPerSecond, "back to R's");
            rig.Release(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreEqual(360.0, RightStick(rig).DegreesPerSecond);
        }

        [TestMethod]
        public void AProfileWideSetting_IsShiftedToo()
        {
            JsmRig rig = WithShifts("", ("R", new[] { ("TOUCH_STICK_RADIUS", "500"), ("LEFT_RING_MODE", "INNER") }));
            Assert.AreEqual(300.0, rig.Mapper.ActionProfile.TouchStickRadius);
            rig.Press(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreEqual(500.0, rig.Mapper.ActionProfile.TouchStickRadius);
            Assert.AreEqual(StickRingMode.Inner, rig.Mapper.ActionProfile.LeftStickRingMode);
            rig.Release(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreEqual(300.0, rig.Mapper.ActionProfile.TouchStickRadius);
            Assert.AreEqual(StickRingMode.Outer, rig.Mapper.ActionProfile.LeftStickRingMode);
        }

        [TestMethod]
        public void ALineTheAppCannotApply_IsLeftOut()
        {
            JsmRig rig = WithShifts("", ("R", new[] { ("NOT_A_SETTING", "1"), ("TOUCH_STICK_RADIUS", "not a number") }));
            rig.Press(UniversalInputId.RightShoulder).Tick(20);
            Assert.AreEqual(300.0, rig.Mapper.ActionProfile.TouchStickRadius);
        }
    }
}

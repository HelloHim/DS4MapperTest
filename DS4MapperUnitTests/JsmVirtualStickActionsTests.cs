using DS4MapperTest;
using DS4MapperTest.StickActions;
using DS4MapperTest.ViewModels;
using Newtonsoft.Json;

namespace DS4MapperUnitTests
{
    // Choosing a mouse mode for the motion stick or the touch stick in the editor sets up the stick action that holds its speed.
    [TestClass]
    public class JsmVirtualStickActionsTests
    {
        private static ActionLayer BaseLayer(Profile profile) => profile.ActionSets[0].DefaultActionLayer;

        [TestMethod]
        public void AMouseMode_CreatesTheAction_AndAnotherModeTakesItAway()
        {
            Profile profile = new Profile();
            Assert.IsTrue(JsmVirtualStickActions.Sync(profile, JsmVirtualStickActions.MotionBindingId, "Aim"));
            Assert.IsInstanceOfType(BaseLayer(profile).stickActionDict["MotionStick"], typeof(StickMouse));
            Assert.IsFalse(JsmVirtualStickActions.Sync(profile, JsmVirtualStickActions.MotionBindingId, "Aim"), "nothing to change");

            Assert.IsTrue(JsmVirtualStickActions.Sync(profile, JsmVirtualStickActions.MotionBindingId, "HybridAim"));
            Assert.IsInstanceOfType(BaseLayer(profile).stickActionDict["MotionStick"], typeof(StickHybridAim));

            Assert.IsTrue(JsmVirtualStickActions.Sync(profile, JsmVirtualStickActions.MotionBindingId, "NoMouse"));
            Assert.IsInstanceOfType(BaseLayer(profile).stickActionDict["MotionStick"], typeof(StickNoAction));
            Assert.IsFalse(JsmVirtualStickActions.Sync(profile, JsmVirtualStickActions.MotionBindingId, "LeftStick"));
        }

        [TestMethod]
        public void TheRows_EditTheActionsNumbers()
        {
            Profile profile = new Profile();
            JsmVirtualStickActions.Sync(profile, JsmVirtualStickActions.MotionBindingId, "Aim");
            int changes = 0;
            StickMouse aim = (StickMouse)BaseLayer(profile).stickActionDict["MotionStick"];
            List<JsmVirtualStickSettingRow> rows = JsmVirtualStickSettingRow.For(aim, "Motion stick", () => changes++);
            JsmVirtualStickSettingRow speed = rows.Single(row => row.Command == "STICK_SENS" && row.Title.EndsWith("Speed"));
            speed.NumberValue = 720;
            Assert.AreEqual(720.0, aim.DegreesPerSecond);
            Assert.AreEqual(1, changes);
            speed.NumberValue = 99999;
            Assert.AreEqual(7200.0, aim.DegreesPerSecond, "clamped");

            JsmVirtualStickActions.Sync(profile, JsmVirtualStickActions.TouchBindingId, "ScrollWheel");
            Assert.AreEqual(1, JsmVirtualStickSettingRow.For(BaseLayer(profile).stickActionDict["TouchStick"], "Touch stick", () => { }).Count);
            Assert.AreEqual(0, JsmVirtualStickSettingRow.For(null, "Touch stick", () => { }).Count);
        }

        [TestMethod]
        public void TheFlickSubMode_FollowsTheMode()
        {
            Profile profile = new Profile();
            JsmVirtualStickActions.Sync(profile, JsmVirtualStickActions.TouchBindingId, "Flick");
            StickFlickStick flick = (StickFlickStick)BaseLayer(profile).stickActionDict["TouchStick"];
            Assert.AreEqual(FlickStickSubMode.Standard, flick.SubMode);
            Assert.IsTrue(JsmVirtualStickActions.Sync(profile, JsmVirtualStickActions.TouchBindingId, "FlickOnly"));
            Assert.AreEqual(FlickStickSubMode.FlickOnly, flick.SubMode);
        }

        [TestMethod]
        public void TheCard_ChoosingTheModeSetsUpTheAction()
        {
            Profile profile = new Profile();
            JsmProfileSettingRow row = JsmProfileSettingRow.All(() => profile, () =>
            {
                JsmVirtualStickActions.Sync(profile, JsmVirtualStickActions.MotionBindingId, profile.MotionStickMode.ToString());
            }).Single(item => item.Command == "MOTION_STICK_MODE");
            Assert.IsTrue(row.Choices.Contains("Aim") && row.Choices.Contains("HybridAim"));
            row.ChoiceValue = "MouseRing";
            Assert.IsInstanceOfType(BaseLayer(profile).stickActionDict["MotionStick"], typeof(StickMouseRing));
            row.ChoiceValue = "ScrollWheel";
            Assert.IsInstanceOfType(BaseLayer(profile).stickActionDict["MotionStick"], typeof(StickCircular));
        }
    }
}

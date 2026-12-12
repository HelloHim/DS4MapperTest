using DS4MapperTest;
using DS4MapperTest.StickActions;
using DS4MapperTest.ViewModels;
using DS4MapperTest.ViewModels.StickActionPropViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DS4MapperUnitTests
{
    // Every stick mode is one entry of the stick's mode list: the modes that are one action with a setting set (the virtual stick and its shapes,
    // flick only and rotate only, the scroll wheel) change that setting and keep the action, and each mode keeps its entry when the page is read again.
    [TestClass]
    public class StickModeListTests
    {
        private const int Joystick = 1, VirtualStick = 14, AngleToX = 15, AngleToY = 16, WindX = 17;
        private const int FlickStick = 6, FlickOnly = 11, RotateOnly = 12, Circular = 4, ScrollWheel = 13;

        [TestInitialize]
        public void TestInitialize()
        {
            ProfileSerializer.EventInputMapper = new SendInputMapping();
        }

        [TestMethod]
        public void TheList_HasEveryMode()
        {
            using StickModeSettingsTests.OfflineEditorFixture fixture = StickModeSettingsTests.OfflineEditorFixture.OpenBlank();
            string[] names = fixture.EditorVM.LeftStickKeybinds.ModeItems.Select(item => item.DisplayName).ToArray();
            foreach (string expected in new[] { "Unbound", "Joystick", "Virtual Stick", "Angle To X", "Angle To Y", "Wind X", "Directional Pad", "Joystick Mouse",
                "Flick Stick", "Flick Only", "Rotate Only", "Hybrid Aim", "Mouse Ring", "Mouse Area", "Scroll Wheel", "Circular", "Absolute Mouse" })
            {
                CollectionAssert.Contains(names, expected);
            }

            Assert.AreEqual(names.Length, fixture.EditorVM.LeftStickKeybinds.ModeItems.Select(item => item.Index).Distinct().Count());
        }

        [TestMethod]
        public void TheVirtualStickModes_AreOneJoystick_WithTheOutputAndShapeSet()
        {
            using StickModeSettingsTests.OfflineEditorFixture fixture = StickModeSettingsTests.OfflineEditorFixture.OpenBlank();
            StickSideViewModel stick = fixture.EditorVM.LeftStickKeybinds;

            stick.SelectedModeIndex = Joystick;
            StickTranslate joystick = (StickTranslate)stick.CurrentAction;
            Assert.IsFalse(joystick.JsmOutput);

            stick.SelectedModeIndex = AngleToY;
            Assert.AreSame(joystick, stick.CurrentAction, "the mode is a setting of the Joystick");
            Assert.IsTrue(joystick.JsmOutput);
            Assert.AreEqual(JsmStickShape.AngleToY, joystick.JsmShape);
            Assert.IsTrue(((StickTranslatePropViewModel)stick.SettingsViewModel).ShowShapeSettings);

            stick.SelectedModeIndex = VirtualStick;
            Assert.AreEqual(JsmStickShape.Stick, joystick.JsmShape);
            Assert.IsFalse(((StickTranslatePropViewModel)stick.SettingsViewModel).ShowShapeSettings, "the stick power is for the angle and wind shapes");

            stick.SelectedModeIndex = WindX;
            Assert.AreEqual(JsmStickShape.WindX, joystick.JsmShape);

            stick.SelectedModeIndex = Joystick;
            Assert.IsFalse(joystick.JsmOutput);

            // Read again, as when the profile changes underneath the page, the mode is the same entry.
            stick.SelectedModeIndex = AngleToX;
            stick.Refresh();
            Assert.AreEqual(AngleToX, stick.SelectedModeIndex);
            Assert.AreEqual("Angle To X", stick.CurrentModeDisplayName);
        }

        [TestMethod]
        public void TheFlickModes_AreOneFlickStick_WithTheModeSet()
        {
            using StickModeSettingsTests.OfflineEditorFixture fixture = StickModeSettingsTests.OfflineEditorFixture.OpenBlank();
            StickSideViewModel stick = fixture.EditorVM.RightStickKeybinds;

            stick.SelectedModeIndex = FlickStick;
            StickFlickStick flick = (StickFlickStick)stick.CurrentAction;
            Assert.AreEqual(FlickStickSubMode.Standard, flick.SubMode);

            stick.SelectedModeIndex = RotateOnly;
            Assert.AreSame(flick, stick.CurrentAction);
            Assert.AreEqual(FlickStickSubMode.RotateOnly, flick.SubMode);
            Assert.IsFalse(((StickFlickStickPropViewModel)stick.SettingsViewModel).ShowFlickSettings, "no flick settings for a stick that only rotates");

            stick.SelectedModeIndex = FlickOnly;
            Assert.AreEqual(FlickStickSubMode.FlickOnly, flick.SubMode);
            Assert.IsFalse(((StickFlickStickPropViewModel)stick.SettingsViewModel).ShowRotationSettings);

            stick.Refresh();
            Assert.AreEqual(FlickOnly, stick.SelectedModeIndex);
        }

        [TestMethod]
        public void TheScrollWheel_IsTheCircularStick_WithPulses()
        {
            using StickModeSettingsTests.OfflineEditorFixture fixture = StickModeSettingsTests.OfflineEditorFixture.OpenBlank();
            StickSideViewModel stick = fixture.EditorVM.LeftStickKeybinds;

            stick.SelectedModeIndex = Circular;
            StickCircular circular = (StickCircular)stick.CurrentAction;
            Assert.AreEqual(StickCircular.CircularOutputMode.Ticks, circular.OutputMode);

            stick.SelectedModeIndex = ScrollWheel;
            Assert.AreSame(circular, stick.CurrentAction);
            Assert.AreEqual(StickCircular.CircularOutputMode.JsmPulses, circular.OutputMode);
            stick.Refresh();
            Assert.AreEqual(ScrollWheel, stick.SelectedModeIndex);

            // Going from a mode of another action makes the action and sets its mode.
            stick.SelectedModeIndex = Joystick;
            stick.SelectedModeIndex = ScrollWheel;
            Assert.AreEqual(StickCircular.CircularOutputMode.JsmPulses, ((StickCircular)stick.CurrentAction).OutputMode);
        }
    }
}

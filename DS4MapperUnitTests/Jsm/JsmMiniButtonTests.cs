using DS4MapperTest.Universal;

namespace DS4MapperUnitTests.Jsm
{
    // LMINI and RMINI work as in JSM-CC: pressed from the inputs the controller has its mini shoulder buttons on.
    [TestClass]
    public class JsmMiniButtonTests
    {
        // 32 hex digits: byte 0 the bus, byte 15 the Flydigi model.
        private static string FlydigiGuid(int model) => "03" + new string('0', 28) + model.ToString("x2");

        [TestMethod]
        public void Sources_AreJsmCcsPerController()
        {
            Assert.IsTrue(JsmMiniButtons.TryGetSources(new UniversalDeviceIdentity("sdl", "1", vendorId: 0x2dc8, productId: 0x6009), out UniversalInputId left, out UniversalInputId right));
            Assert.AreEqual((UniversalInputId.LeftRearPrimary, UniversalInputId.RightRearPrimary), (left, right), "8BitDo Pro 3");
            Assert.IsTrue(JsmMiniButtons.TryGetSources(new UniversalDeviceIdentity("sdl", "1", vendorId: 0x2dc8, productId: 0x6012), out left, out right), "8BitDo Ultimate 2");
            Assert.IsTrue(JsmMiniButtons.TryGetSources(new UniversalDeviceIdentity("sdl", "1", vendorId: 0x3537, productId: 0x10B8, guid: "03" + new string('0', 30)), out left, out right));
            Assert.AreEqual((UniversalInputId.MiscButton2, UniversalInputId.MiscButton3), (left, right), "G7 Pro 8K over USB");
            Assert.IsFalse(JsmMiniButtons.TryGetSources(new UniversalDeviceIdentity("sdl", "1", vendorId: 0x3537, productId: 0x10B8, guid: "05" + new string('0', 30)), out _, out _), "no mini buttons over Bluetooth");
            Assert.IsTrue(JsmMiniButtons.TryGetSources(new UniversalDeviceIdentity("sdl", "1", vendorId: 0x37d7, productId: 0x2501, guid: FlydigiGuid(4)), out left, out right));
            Assert.AreEqual((UniversalInputId.MiscButton2, UniversalInputId.MiscButton3), (left, right), "Flydigi Apex 5");
            Assert.IsTrue(JsmMiniButtons.TryGetSources(new UniversalDeviceIdentity("sdl", "1", vendorId: 0x37d7, productId: 0x2401, guid: FlydigiGuid(21)), out left, out right));
            Assert.AreEqual((UniversalInputId.MiscButton4, UniversalInputId.MiscButton5), (left, right), "Flydigi Vader 5 Pro");
            Assert.IsFalse(JsmMiniButtons.TryGetSources(new UniversalDeviceIdentity("sdl", "1", vendorId: 0x37d7, productId: 0x2401, guid: FlydigiGuid(9)), out _, out _), "another Flydigi");
            Assert.IsFalse(JsmMiniButtons.TryGetSources(new UniversalDeviceIdentity("sdl", "1", vendorId: 0x054c, productId: 0x0ce6), out _, out _), "a DualSense");
            Assert.IsFalse(JsmMiniButtons.TryGetSources(null, out _, out _));
        }

        [TestMethod]
        public void LMini_AndRMini_AreFiredByTheControllersOwnButtons()
        {
            JsmRig rig = JsmRig.FromTextOn("LMINI = A\nRMINI = B", 0x2dc8, 0x6009);
            rig.Press(UniversalInputId.LeftRearPrimary).Tick(20);
            Assert.IsTrue(rig.IsDown("A"));
            Assert.IsFalse(rig.IsDown("B"));
            rig.Release(UniversalInputId.LeftRearPrimary).Press(UniversalInputId.RightRearPrimary).Tick(20);
            Assert.IsFalse(rig.IsDown("A"));
            Assert.IsTrue(rig.IsDown("B"));

            JsmRig flydigi = JsmRig.FromTextOn("LMINI = A", 0x37d7, 0x2401, FlydigiGuid(21));
            flydigi.Press(UniversalInputId.MiscButton4).Tick(20);
            Assert.IsTrue(flydigi.IsDown("A"), "Misc 4 is the Vader 5 Pro's LMINI");
            flydigi.Release(UniversalInputId.MiscButton4).Press(UniversalInputId.MiscButton2).Tick(20);
            Assert.IsFalse(flydigi.IsDown("A"), "Misc 2 is not");
        }

        [TestMethod]
        public void OnAnotherController_TheMiniButtonsDoNothing()
        {
            JsmRig rig = JsmRig.FromTextOn("LMINI = A", 0x054c, 0x0ce6);
            rig.Press(UniversalInputId.MiscButton2).Press(UniversalInputId.LeftRearPrimary).Tick(20);
            Assert.IsFalse(rig.IsDown("A"));
        }

        [TestMethod]
        public void TheTextRoundTrips()
        {
            DS4MapperTest.Jsm.Translation.JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "LMINI = A\nRMINI = B");
            string text = DS4MapperTest.Jsm.Sync.JsmExporter.Generate(result.Model).Text;
            StringAssert.Contains(text, "LMINI = A");
            StringAssert.Contains(text, "RMINI = B");
        }
    }
}

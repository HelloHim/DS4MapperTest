using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.TriggerActions;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;

namespace DS4MapperUnitTests.Jsm
{
    // ADAPTIVE_TRIGGER, LEFT_TRIGGER_EFFECT, RIGHT_TRIGGER_EFFECT and the offsets and ranges: the DualSense trigger effect
    // bytes (SDLWrapper's LoadTriggerEffect with Nielk1's TriggerEffectGenerator) and JoyShockMapper's ON resistance that
    // follows the trigger mode (JoyShock::handleTriggerChange at JSM_custom_curve 0ace2da).
    [TestClass]
    public class JsmAdaptiveTriggerTests
    {
        private static byte[] Bytes(params int[] values)
        {
            byte[] data = new byte[11];
            for (int i = 0; i < values.Length; i++) data[i] = (byte)values[i];
            return data;
        }

        private static byte[] Load(string text)
        {
            Assert.IsTrue(AdaptiveTriggerSetting.TryParse(text, out AdaptiveTriggerSetting effect), text);
            return DualSenseTriggerEffect.Load(effect);
        }

        [TestMethod]
        public void Effects_AreTheGeneratorsBytes()
        {
            // Feedback from zone 2 at strength 5: zones 2 to 9 active, each with force 4 in three bits.
            CollectionAssert.AreEqual(Bytes(0x21, 0xFC, 0x03, 0x00, 0x49, 0x92, 0x24), Load("RESISTANCE 2 5"));
            CollectionAssert.AreEqual(Bytes(0x02, 2, 7, 8), Load("SEMI_AUTOMATIC 2 7 8"), "Simple_Weapon");
            CollectionAssert.AreEqual(Bytes(0x06, 10, 8, 3), Load("AUTOMATIC 3 8 10"), "Simple_Vibration: frequency, amplitude, position");
            CollectionAssert.AreEqual(Bytes(0x05), Load("AUTOMATIC 3 0 10"), "no amplitude is off");
            CollectionAssert.AreEqual(Bytes(0x22, 0x84, 0x00, 0x3B), Load("BOW 2 7 4 8"), "zones 2 and 7, strength 4 and snap 8");
            CollectionAssert.AreEqual(Bytes(0x23, 0x04, 0x02, 0x1E, 5), Load("GALLOPING 2 9 3 6 5"));
            CollectionAssert.AreEqual(Bytes(0x27, 0x02, 0x02, 0x1A, 20, 30), Load("MACHINE 1 9 2 3 20 30"));
            CollectionAssert.AreEqual(Bytes(0x21), Load("RESISTANCE 12 5"), "out of range: the generator leaves the bytes alone");
            CollectionAssert.AreEqual(Bytes(0x05), Load("OFF"));
            CollectionAssert.AreEqual(Bytes(0x05), DualSenseTriggerEffect.Load(default), "ON alone is no effect");
        }

        [TestMethod]
        public void Effects_ParseAndFormatLikeJsm()
        {
            foreach (string text in new[] { "OFF", "ON", "RESISTANCE 2 5", "BOW 2 7 4 8", "GALLOPING 2 9 3 6 5", "SEMI_AUTOMATIC 2 7 8",
                "AUTOMATIC 3 8 10", "MACHINE 1 9 2 3 20 30", "SEGMENT 10 20 255" })
            {
                Assert.IsTrue(AdaptiveTriggerSetting.TryParse(text, out AdaptiveTriggerSetting effect), text);
                Assert.AreEqual(text, effect.Format());
            }

            Assert.IsFalse(AdaptiveTriggerSetting.TryParse("RESISTANCE 2", out _), "too few numbers");
            Assert.IsFalse(AdaptiveTriggerSetting.TryParse("WOBBLE 1 2", out _));
            Assert.IsFalse(AdaptiveTriggerSetting.TryParse("RESISTANCE -1 2", out _));
        }

        private static (byte[] Left, byte[] Right) Sent(JsmRig rig)
        {
            UniversalController controller = (UniversalController)rig.Mapper.Controller;
            controller.TryTakeTriggerEffect(out byte[] left, out byte[] right);
            return (left, right);
        }

        // JoyShockMapper's default: ON. At rest a dual stage trigger has a light segment where the soft pull starts
        // (offset 25 + 0.05 of the range 150, to 0.15 of it, force 10% of 65535 written into a byte).
        [TestMethod]
        public void On_ADualStageTriggerAtRest_HasALightSegment_AndPullingItBuildsResistance()
        {
            JsmRig rig = JsmRig.FromText("ZL_MODE = NO_SKIP\nZL = A\nZLF = B");
            rig.Tick(2);
            (byte[] left, byte[] right) = Sent(rig);
            // The app's dual stage trigger keeps its safe minimum threshold 0.02 (JsmTriggerProjection.SafeMinimum) where
            // JoyShockMapper's default is 0: the segment starts at 25 + 0.07 x 150 = 35.5 and ends at 25 + 0.17 x 150 = 50.5.
            CollectionAssert.AreEqual(Bytes(0x02, 35, 50, 6553 & 0xFF), left);
            CollectionAssert.AreEqual(Bytes(0x01, 32, 0xFF), right, "the right trigger is NO_FULL, JoyShockMapper's default: full resistance from the start");

            rig.SetTrigger(UniversalInputId.LeftTrigger, 0.5).Tick(1);
            rig.Tick(1);
            byte[] held = Sent(rig).Left;
            Assert.AreEqual(0x02, held[0], "a soft press keeps the segment");
            Assert.IsTrue(held[1] > 35, "and moves it towards the full pull");
        }

        [TestMethod]
        public void AnEffectLine_IsSent_AndOffClearsBoth()
        {
            JsmRig rig = JsmRig.FromText("LEFT_TRIGGER_EFFECT = RESISTANCE 2 5\nRIGHT_TRIGGER_EFFECT = AUTOMATIC 3 8 10");
            rig.Tick(2);
            (byte[] left, byte[] right) = Sent(rig);
            CollectionAssert.AreEqual(Load("RESISTANCE 2 5"), left);
            CollectionAssert.AreEqual(Load("AUTOMATIC 3 8 10"), right);

            JsmRig off = JsmRig.FromText("ADAPTIVE_TRIGGER = OFF\nLEFT_TRIGGER_EFFECT = RESISTANCE 2 5");
            off.Tick(2);
            Assert.IsNull(Sent(off).Left, "a profile that never turned them on sends nothing");
        }

        [TestMethod]
        public void AProfileOfTheAppsOwn_SendsNothing_AndItsTextSaysOff()
        {
            UniversalProfile app = JsmMergeTestKit.Baseline();
            app.ProfileSettings.Remove("AdaptiveTrigger");
            JsmRig rig = JsmRig.FromModel(app);
            rig.Tick(3);
            Assert.IsNull(Sent(rig).Left);
            StringAssert.Contains(JsmExporter.Generate(app).Text, "ADAPTIVE_TRIGGER = OFF");
            Assert.IsFalse(JsmExporter.Generate(JsmMergeTestKit.Baseline()).Text.Contains("ADAPTIVE_TRIGGER"), "JoyShockMapper's ON is not written");
        }

        [TestMethod]
        public void Merge_TheTriggerSettings_AndTheTextComesBack()
        {
            const string text = "LEFT_TRIGGER_EFFECT = BOW 2 7 4 8\nRIGHT_TRIGGER_EFFECT = SEMI_AUTOMATIC 2 7 8\nLEFT_TRIGGER_OFFSET = 30\n" +
                "LEFT_TRIGGER_RANGE = 120\nRIGHT_TRIGGER_OFFSET = 20\nRIGHT_TRIGGER_RANGE = 160";
            UniversalProfile model = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;
            Assert.AreEqual("BOW 2 7 4 8", model.ProfileSettings.Value<string>("LeftTriggerEffect"));
            Assert.AreEqual(120.0, model.ProfileSettings.Value<double>("LeftTriggerRange"));
            string generated = JsmExporter.Generate(model).Text;
            foreach (string line in text.Split('\n')) StringAssert.Contains(generated, line);

            JsmRig rig = JsmRig.FromModel(model);
            Assert.IsTrue(rig.Mapper.ActionProfile.AdaptiveTrigger);
            Assert.AreEqual(AdaptiveTriggerMode.Bow, rig.Mapper.ActionProfile.LeftTriggerEffect.Mode);
            Assert.AreEqual(160.0, rig.Mapper.ActionProfile.RightTriggerRange);

            // Text with no ADAPTIVE_TRIGGER line turns an app profile's adaptive triggers on, as JoyShockMapper would.
            UniversalProfile app = JsmMergeTestKit.Baseline();
            app.ProfileSettings.Remove("AdaptiveTrigger");
            JsmMergeResult result = JsmMergeTestKit.Merge(app, "GYRO_SENS = 2");
            Assert.AreEqual("On", result.Model.ProfileSettings.Value<string>("AdaptiveTrigger"));

            JsmMergeResult bad = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "LEFT_TRIGGER_EFFECT = WOBBLE 1 2");
            Assert.IsTrue(bad.Report.Of(JsmMergeEntryKind.NotMerged).Any(entry => entry.Subject == "LEFT_TRIGGER_EFFECT"));
        }
    }
}

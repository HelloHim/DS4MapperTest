using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;

namespace DS4MapperUnitTests.Jsm
{
    // The translation table, as revised by the spikes: one JSM item to one app func.
    // Values are shown resolved with the JSM default timing (HOLD_PRESS_TIME 150,
    // DBL_PRESS_WINDOW 150, SIM_PRESS_WINDOW 50, the 40 ms pulse).
    [TestClass]
    public class JsmBindingTranslatorTests
    {
        private static JsmTranslation Base(string text, bool virtualController = true)
        {
            return JsmBindingTranslator.Translate(JsmBindingValueParser.Parse(text).Value, null, null, JsmTimingSettings.JsmDefaults, virtualController);
        }

        private static string Of(string text) => Base(text).Value.ToString();

        [TestMethod]
        [DataRow("A", "Press[A]", DisplayName = "K: regular press")]
        [DataRow("A\\", "Press[A]", DisplayName = "K\\: regular press")]
        [DataRow("!A\\", "Start[A] time 40", DisplayName = "!K\\: instant press")]
        [DataRow("A'", "Tap[A] time 150 delay 40", DisplayName = "K': tap")]
        [DataRow("A_", "Hold[A] time 150", DisplayName = "K_: hold")]
        [DataRow("!A/", "Release[A] delay 40", DisplayName = "!K/: release")]
        [DataRow("^A/", "Release[A] toggle delay 40", DisplayName = "^K/: toggled release")]
        [DataRow("A+", "Press[A] turbo period 80", DisplayName = "K+: turbo")]
        [DataRow("^A+", "Press[A] toggle turbo period 80", DisplayName = "^K+: toggled turbo")]
        [DataRow("!A+", "Start[A] turbo time 40 period 80", DisplayName = "!K+: instant turbo")]
        [DataRow("!A_", "Hold[A] instant time 150", DisplayName = "!K_: instant tap on hold")]
        [DataRow("^A", "Press[A] toggle", DisplayName = "^K: toggle")]
        [DataRow("^A\\", "Press[A] toggle", DisplayName = "^K\\: toggle")]
        [DataRow("!A", "Start[A] time 40", DisplayName = "!K: instant, start event by default")]
        public void Table22_EachRow(string text, string expected)
        {
            JsmTranslation translation = Base(text);
            Assert.AreEqual(expected, translation.Value.ToString());
            Assert.AreEqual(0, translation.Problems.Count);
            Assert.IsTrue(translation.Mergeable);
        }

        [TestMethod]
        public void EventDefaults_TwoItemsAreTapThenHold()
        {
            Assert.AreEqual("Tap[R] time 150 delay 40 | Hold[E] time 150", Of("R E"));
            Assert.AreEqual(Of("R' E_"), Of("R E"), "the defaults of two items are tap and hold");
        }

        [TestMethod]
        public void ThreeItems_EachHaveTheirOwnEvent()
        {
            JsmTranslation translation = Base("!1\\ LMOUSE+ !Q/");
            Assert.AreEqual(0, translation.Problems.Count, string.Join("; ", translation.Problems));
            Assert.AreEqual(3, translation.Value.Items.Count);
            CollectionAssert.AreEqual(new[] { JsmFuncKind.Press, JsmFuncKind.Start, JsmFuncKind.Release },
                translation.Value.Items.Select(item => item.Role.Kind).ToArray());
            Assert.IsTrue(translation.Value.Items[0].Turbo, "LMOUSE+ is a regular press with turbo");
        }

        [TestMethod]
        public void SeveralKeysOnOneEvent_ShareTheFunc()
        {
            JsmSlotItem item = Base("LSHIFT A").Value.Items[0];
            Assert.AreEqual(JsmFuncKind.Tap, item.Role.Kind, "two items are a tap and a hold");
            JsmSlotItem both = Base("LSHIFT\\ A\\").Value.Items.Single();
            Assert.AreEqual(2, both.Outputs.Count);
        }

        [TestMethod]
        public void None_UnbindsTheButton()
        {
            JsmTranslation none = Base("NONE");
            Assert.IsTrue(none.Value.IsEmpty);
            Assert.IsTrue(none.Mergeable);
            Assert.IsTrue(Base("").Value.IsEmpty);
        }

        [TestMethod]
        public void DoublePress_IsADoubleItem()
        {
            JsmTranslation translation = JsmBindingTranslator.Translate(JsmBindingValueParser.Parse("A").Value,
                JsmBindingValueParser.Parse("X").Value, null, JsmTimingSettings.JsmDefaults, false);
            Assert.AreEqual("Press[A] | Double[X] time 150 limit 150", translation.Value.ToString());
        }

        [TestMethod]
        public void SimultaneousPress_IsASimultaneousItemOnTheMirroredCode()
        {
            JsmSimultaneousSource source = new JsmSimultaneousSource(JsmButton.R, JsmBindingValueParser.Parse("Q").Value, (uint)JoypadActionCodes.BtnRShoulder);
            JsmTranslation translation = JsmBindingTranslator.Translate(null, null, new[] { source }, JsmTimingSettings.JsmDefaults, false);
            JsmSlotItem item = translation.Value.Items.Single();
            Assert.AreEqual(JsmFuncKind.Simultaneous, item.Role.Kind);
            Assert.AreEqual((uint)JoypadActionCodes.BtnRShoulder, item.Role.Trigger);
            Assert.AreEqual(50, item.TimeMs);

            JsmSimultaneousSource toggled = new JsmSimultaneousSource(JsmButton.R, JsmBindingValueParser.Parse("^Q").Value, (uint)JoypadActionCodes.BtnRShoulder);
            JsmTranslation refused = JsmBindingTranslator.Translate(null, null, new[] { toggled }, JsmTimingSettings.JsmDefaults, false);
            Assert.IsTrue(refused.Value.IsEmpty);
            Assert.AreEqual(JsmChordKind.Simultaneous, refused.Problems.Single().Kind);
            Assert.AreEqual(JsmButton.R, refused.Problems.Single().Partner);
            Assert.IsFalse(refused.Mergeable);
        }

        // X_* and PS_* need VIRTUAL_CONTROLLER; without it they are left out and reported.
        [TestMethod]
        public void PadOutputs_NeedAVirtualController()
        {
            JsmTranslation with = Base("X_A", true);
            Assert.AreEqual(0, with.Problems.Count);
            Assert.AreEqual(1, with.Value.Items.Single().Outputs.Count);

            JsmTranslation without = Base("X_A", false);
            Assert.IsTrue(without.Value.IsEmpty);
            StringAssert.Contains(without.Problems.Single().Message, "VIRTUAL_CONTROLLER");
            Assert.IsFalse(without.Mergeable, "nothing of the line can be merged: the slot is left alone");

            JsmTranslation partial = Base("A X_B", false);
            Assert.AreEqual(1, partial.Problems.Count);
            Assert.AreEqual("Tap[A] time 150 delay 40", partial.Value.ToString(), "the other item keeps its event");
            Assert.IsTrue(partial.Mergeable);
        }

        [TestMethod]
        public void ItemsWithoutAnAppFunc_AreProblems_AndOnlyThoseLinesAreNotMergeable()
        {
            JsmTranslation gyro = Base("SMALL_RUMBLE");
            Assert.AreEqual(1, gyro.Problems.Count);
            Assert.IsFalse(gyro.Mergeable);

            JsmTranslation mixed = Base("A SMALL_RUMBLE");
            Assert.AreEqual(1, mixed.Problems.Count);
            Assert.AreEqual("Tap[A] time 150 delay 40", mixed.Value.ToString());
            Assert.IsTrue(mixed.Mergeable);
        }

        [TestMethod]
        public void Timing_ComesFromTheScript_InWholeMilliseconds()
        {
            JsmTimingSettings timing = JsmBindingTranslator.TimingOf(JsmMergeTestKit.State(
                "HOLD_PRESS_TIME = 200.5\nTURBO_PERIOD = 90\nSIM_PRESS_WINDOW = 33.4\nDBL_PRESS_WINDOW = 250"));
            Assert.AreEqual(201, timing.HoldPressTimeMs);
            Assert.AreEqual(90, timing.TurboPeriodMs);
            Assert.AreEqual(33, timing.SimPressWindowMs);
            Assert.AreEqual(250, timing.DblPressWindowMs);
            Assert.AreEqual(JsmTimingSettings.JsmDefaults.HoldPressTimeMs, JsmBindingTranslator.TimingOf(JsmMergeTestKit.State("")).HoldPressTimeMs);

            JsmTranslation hold = JsmBindingTranslator.Translate(JsmBindingValueParser.Parse("A_").Value, null, null, timing, false);
            Assert.AreEqual("Hold[A] time 201", hold.Value.ToString());
        }
    }
}

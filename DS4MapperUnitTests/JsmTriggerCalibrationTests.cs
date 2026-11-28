using DS4MapperTest.MapperUtil;
using DS4MapperUnitTests.Jsm;

namespace DS4MapperUnitTests
{
    // CALIBRATE_TRIGGERS (JsmTriggerCalibration): the steps of JoyShockMapper-CC's calibrateTriggers.
    [TestClass]
    public class JsmTriggerCalibrationTests
    {
        // A trigger that is pressed against an effect starting at 'feel': nothing until the effect reaches it, then it travels to full
        // over 150 units of effect start.
        private static float Position(int effectStart, int feel) => effectStart < feel ? 0.0f : Math.Min(1.0f, (effectStart - feel + 1) / 150.0f);

        [TestMethod]
        public void TheWizard_FindsTheOffsetAndRangeOfBothTriggers()
        {
            JsmTriggerCalibration calibration = new JsmTriggerCalibration();
            Assert.IsFalse(calibration.Active);
            calibration.Start();
            Assert.IsTrue(calibration.Active);

            // The prompt for the right trigger, then D-pad down.
            calibration.Update(10, 0, 0, false, false, false);
            StringAssert.Contains(calibration.Message, "right trigger");
            calibration.Update(10, 0, 0, true, false, false);

            for (int i = 0; i < 20000 && calibration.Active && !calibration.Message.Contains("left trigger"); i++)
            {
                calibration.Update(10, 0, Position(calibration.RightEffect.Start, 40), false, false, false);
            }

            Assert.IsTrue(calibration.Message.Contains("left trigger"), "moved on to the left trigger");
            Assert.AreEqual(41, calibration.RightOffset, 2, "the effect start where the right trigger first moved");
            Assert.AreEqual(150, calibration.RightRange, 3, "the travel to full");

            calibration.Update(10, 0, 0, false, true, false);
            for (int i = 0; i < 20000 && calibration.Active && !calibration.Completed; i++)
            {
                calibration.Update(10, Position(calibration.LeftEffect.Start, 70), 0, false, false, false);
            }

            Assert.IsTrue(calibration.Completed);
            Assert.IsFalse(calibration.Active);
            Assert.AreEqual(71, calibration.LeftOffset, 2);
            Assert.AreEqual(150, calibration.LeftRange, 3);
        }

        [TestMethod]
        public void TheWizard_SendsAFullForceSegmentThatStartsWhereItIsUpTo()
        {
            JsmTriggerCalibration calibration = new JsmTriggerCalibration();
            calibration.Start();
            calibration.Update(10, 0, 0, false, false, false);
            calibration.Update(10, 0, 0, true, false, false);
            for (int i = 0; i < 40; i++) calibration.Update(10, 0, 0, false, false, false);
            Assert.AreEqual(DS4MapperTest.TriggerActions.AdaptiveTriggerMode.Segment, calibration.RightEffect.Mode);
            Assert.AreEqual(255, calibration.RightEffect.Force);
            Assert.AreEqual(255, calibration.RightEffect.End);
            Assert.IsTrue(calibration.RightEffect.Start > 0, "it moved up: " + calibration.RightEffect.Start);
        }

        [TestMethod]
        public void Home_AbandonsAtAnyStep()
        {
            foreach (int polls in new[] { 0, 3, 50 })
            {
                JsmTriggerCalibration calibration = new JsmTriggerCalibration();
                calibration.Start();
                for (int i = 0; i < polls; i++) calibration.Update(10, 0, 0, i == 2, false, false);
                calibration.Update(10, 0, 0, false, false, true);
                Assert.IsFalse(calibration.Active);
                Assert.IsFalse(calibration.Completed);
                StringAssert.Contains(calibration.Message, "abandoned");
            }
        }

        [TestMethod]
        public void TheRealMapper_RunsTheWizard_AndHomeAbandonsIt()
        {
            JsmRig rig = JsmRig.FromText("ZL_MODE = NO_SKIP");
            List<DS4MapperTest.TriggerCalibrationEventArgs> events = new List<DS4MapperTest.TriggerCalibrationEventArgs>();
            rig.Mapper.TriggerCalibrationChanged += (sender, e) => events.Add(e);
            Assert.IsFalse(rig.Mapper.TriggerCalibrationActive);
            rig.Mapper.StartTriggerCalibration();
            Assert.IsTrue(rig.Mapper.TriggerCalibrationActive);
            rig.Tick(10);
            StringAssert.Contains(rig.Mapper.TriggerCalibrationMessage, "right trigger");
            Assert.IsTrue(events.Count >= 1, "the first prompt was announced");

            rig.Press(DS4MapperTest.Universal.UniversalInputId.DPadDown).Tick(3).Release(DS4MapperTest.Universal.UniversalInputId.DPadDown);
            rig.Press(DS4MapperTest.Universal.UniversalInputId.System).Tick(3);
            Assert.IsFalse(rig.Mapper.TriggerCalibrationActive, "HOME abandons it");
            Assert.IsTrue(events.Last().Message.Contains("abandoned"));
            Assert.IsFalse(events.Last().Completed);
        }

        [TestMethod]
        public void NothingHappensWhenItIsNotStarted()
        {
            JsmTriggerCalibration calibration = new JsmTriggerCalibration();
            calibration.Update(10, 1, 1, true, true, true);
            Assert.IsFalse(calibration.Active);
            Assert.AreEqual(string.Empty, calibration.Message);
        }
    }
}

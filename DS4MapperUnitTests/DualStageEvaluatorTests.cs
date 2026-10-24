using DS4MapperTest.MapperUtil;
using static DS4MapperTest.TriggerActions.TriggerDualStageAction;

namespace DS4MapperUnitTests
{
    // Replaces the five old mode tests by design: the state machine now follows
    // JSM's poll ordering, with held soft in NoSkipExclusive (the README contract).
    [TestClass]
    public class DualStageEvaluatorTests
    {
        private static ActiveZoneButtons Tick(DualStageEvaluatorState state, DualStageMode mode,
            double elapsed, bool soft = true, bool full = false, double delay = 150, bool force = false)
        {
            return DualStageEvaluator.Evaluate(mode, soft, full, force, delay, state, elapsed);
        }

        [TestMethod]
        public void NoSkip_NoneBelowThreshold()
        {
            Assert.AreEqual(ActiveZoneButtons.None, Tick(new DualStageEvaluatorState(), DualStageMode.NoSkip, 0, false));
        }

        [TestMethod]
        public void NoSkip_SoftFirstThenFullOnTheNextPoll()
        {
            DualStageEvaluatorState state = new DualStageEvaluatorState();
            Assert.AreEqual(ActiveZoneButtons.SoftPull, Tick(state, DualStageMode.NoSkip, 0, full: true));
            Assert.AreEqual(ActiveZoneButtons.SoftPull | ActiveZoneButtons.FullPull, Tick(state, DualStageMode.NoSkip, 1, full: true));
            Assert.AreEqual(ActiveZoneButtons.SoftPull, Tick(state, DualStageMode.NoSkip, 2, false));
            Assert.AreEqual(ActiveZoneButtons.None, Tick(state, DualStageMode.NoSkip, 3, false));
        }

        [TestMethod]
        public void NoSkipExclusive_HoldsSoftUntilFullAndRestoresItBelowFull()
        {
            DualStageEvaluatorState state = new DualStageEvaluatorState();
            Assert.AreEqual(ActiveZoneButtons.SoftPull, Tick(state, DualStageMode.NoSkipExclusive, 0));
            Assert.AreEqual(ActiveZoneButtons.SoftPull, Tick(state, DualStageMode.NoSkipExclusive, 1));
            Assert.AreEqual(ActiveZoneButtons.FullPull, Tick(state, DualStageMode.NoSkipExclusive, 2, full: true));
            Assert.AreEqual(ActiveZoneButtons.SoftPull, Tick(state, DualStageMode.NoSkipExclusive, 3));
            Assert.AreEqual(ActiveZoneButtons.None, Tick(state, DualStageMode.NoSkipExclusive, 4, false));
            Assert.AreEqual(ActiveZoneButtons.SoftPull, Tick(state, DualStageMode.NoSkipExclusive, 5));
        }

        [TestMethod]
        [DataRow(DualStageMode.MaySkip)]
        [DataRow(DualStageMode.MustSkip)]
        public void Skip_DecidesOnTheDelayPollAndFullWinsATie(DualStageMode mode)
        {
            DualStageEvaluatorState slow = new DualStageEvaluatorState();
            Assert.AreEqual(ActiveZoneButtons.None, Tick(slow, mode, 0));
            Assert.AreEqual(ActiveZoneButtons.None, Tick(slow, mode, 149));
            Assert.AreEqual(ActiveZoneButtons.SoftPull, Tick(slow, mode, 150));
            Assert.AreEqual(mode == DualStageMode.MaySkip ? ActiveZoneButtons.SoftPull | ActiveZoneButtons.FullPull : ActiveZoneButtons.SoftPull,
                Tick(slow, mode, 151, full: true));
            DualStageEvaluatorState fast = new DualStageEvaluatorState();
            Tick(fast, mode, 0);
            Assert.AreEqual(ActiveZoneButtons.FullPull, Tick(fast, mode, 150, full: true));
            Assert.AreEqual(ActiveZoneButtons.None, Tick(fast, mode, 151));
            Assert.AreEqual(ActiveZoneButtons.None, Tick(fast, mode, 152));
            Assert.AreEqual(ActiveZoneButtons.FullPull, Tick(fast, mode, 153, full: true));
        }

        [TestMethod]
        [DataRow(DualStageMode.MaySkip)]
        [DataRow(DualStageMode.MustSkip)]
        public void QuickSoftTap_PressesOnReleaseForOnePoll(DualStageMode mode)
        {
            DualStageEvaluatorState state = new DualStageEvaluatorState();
            Assert.AreEqual(ActiveZoneButtons.None, Tick(state, mode, 0));
            Assert.AreEqual(ActiveZoneButtons.SoftPull, Tick(state, mode, 60, false));
            Assert.AreEqual(ActiveZoneButtons.None, Tick(state, mode, 61, false));
        }

        [TestMethod]
        [DataRow(DualStageMode.MaySkipR)]
        [DataRow(DualStageMode.MustSkipR)]
        public void ResponsiveSkip_PressesAtOnceAndRetractsForFastFull(DualStageMode mode)
        {
            DualStageEvaluatorState state = new DualStageEvaluatorState();
            Assert.AreEqual(ActiveZoneButtons.SoftPull, Tick(state, mode, 0));
            Assert.AreEqual(ActiveZoneButtons.FullPull, Tick(state, mode, 20, full: true));
            Assert.AreEqual(ActiveZoneButtons.None, Tick(state, mode, 21));
            Assert.AreEqual(ActiveZoneButtons.None, Tick(state, mode, 22, false));
        }

        [TestMethod]
        public void ForceDelay_RemainsAnAppOnlyExtra()
        {
            DualStageEvaluatorState state = new DualStageEvaluatorState();
            Tick(state, DualStageMode.MaySkip, 0, force: true);
            Assert.AreEqual(ActiveZoneButtons.None, Tick(state, DualStageMode.MaySkip, 20, full: true, force: true));
            Assert.AreEqual(ActiveZoneButtons.FullPull, Tick(state, DualStageMode.MaySkip, 150, full: true, force: true));
            state.ResetStageState();
            Assert.AreEqual(ActiveZoneButtons.None, Tick(state, DualStageMode.MaySkip, 0, false));
        }
    }
}
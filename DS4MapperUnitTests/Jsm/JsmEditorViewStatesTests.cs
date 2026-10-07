using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels.Jsm;
using static DS4MapperUnitTests.Jsm.JsmSessionTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // The editor's caret and scroll memory: per profile, bounded, and never holding a view model.
    [TestClass]
    public class JsmEditorViewStatesTests
    {
        [TestMethod]
        public void RemembersPerProfile_AndIgnoresAMissingKey()
        {
            JsmEditorViewStates states = new JsmEditorViewStates();
            states.Remember("a", new JsmEditorViewState(12, 30.5, 4));
            states.Remember("b", new JsmEditorViewState(3, 0, 0));
            states.Remember("a", new JsmEditorViewState(40, 60, 0));
            states.Remember(null, new JsmEditorViewState(1, 1, 1));
            states.Remember(string.Empty, new JsmEditorViewState(1, 1, 1));

            Assert.AreEqual(2, states.Count);
            Assert.IsTrue(states.TryRecall("a", out JsmEditorViewState a));
            Assert.AreEqual(40, a.CaretOffset);
            Assert.AreEqual(60.0, a.VerticalOffset);
            Assert.IsTrue(states.TryRecall("b", out JsmEditorViewState b));
            Assert.AreEqual(3, b.CaretOffset);
            Assert.IsFalse(states.TryRecall("c", out _));
            Assert.IsFalse(states.TryRecall(null, out _));
        }

        [TestMethod]
        public void HoldsAtMostCapacityProfiles_ForgettingTheOneUsedLongestAgo()
        {
            JsmEditorViewStates states = new JsmEditorViewStates();
            for (int i = 0; i < JsmEditorViewStates.Capacity; i++)
            {
                states.Remember("p" + i, new JsmEditorViewState(i, 0, 0));
            }

            Assert.IsTrue(states.TryRecall("p0", out _), "recalling p0 makes it the most recent");
            states.Remember("new", new JsmEditorViewState(99, 0, 0));
            Assert.AreEqual(JsmEditorViewStates.Capacity, states.Count);
            Assert.IsTrue(states.TryRecall("p0", out _));
            Assert.IsFalse(states.TryRecall("p1", out _), "p1 was used longest ago");
            Assert.IsTrue(states.TryRecall("new", out JsmEditorViewState fresh));
            Assert.AreEqual(99, fresh.CaretOffset);
        }

        [TestMethod]
        public void TheViewModelsKey_IsTheProfileId_AndSurvivesAnApply()
        {
            UniversalProfile profile = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "GYRO_SENS = 2\nGYRO_ON = R").Model;
            FakeRuntime runtime = new FakeRuntime(profile);
            using JsmEditorViewModel vm = new JsmEditorViewModel(Session(profile, runtime),
                new JsmEditorViewModelTests.ManualScheduler(), new JsmEditorViewModelTests.FakeDialogs(), new JsmEditorViewModelTests.FakeSettings());
            Assert.AreEqual(profile.ProfileId.ToString(), vm.ViewStateKey);

            vm.DraftText = vm.DraftText.Replace("GYRO_SENS = 2", "GYRO_SENS = 3");
            Assert.IsTrue(vm.Apply(DS4MapperTest.Jsm.Sync.JsmApplyPolicy.Strict).ModelChanged);
            Assert.AreEqual(profile.ProfileId.ToString(), vm.ViewStateKey);
        }
    }
}

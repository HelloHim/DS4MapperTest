using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels.Jsm;
using static DS4MapperUnitTests.Jsm.JsmSessionTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // A brand new text profile from the New Profile panel: valid text is applied
    // onto JsmBaseline at creation; text with errors is still created, stored exactly as given and
    // not applied, so the model is the baseline until the text is fixed and applied.
    [TestClass]
    public class JsmNewTextProfileTests
    {
        private const string Valid = "GYRO_SENS = 2\r\nE = A\r\nREAL_WORLD_CALIBRATION = 5.3333\r\n";
        private const string WithErrors = "# from a file\r\nGYRO_SENS = 2\r\nNOT_A_COMMAND = 1\nE = A\rS = banana   \r\n";
        private const string WarningsOnly = "S = R e\r\nGYRO_SENS = 2\r\n";

        // The baseline as CreateNew made it, without the stored text: what a model "equals the baseline" means.
        private static void AssertIsTheBaseline(UniversalProfile profile)
        {
            UniversalProfile model = profile.Clone();
            model.ExtensionData?.Remove(JsmProfileTextStore.ExtensionKey);
            UniversalProfile baseline = JsmBaseline.CreateNewTextProfile(profile.DisplayName);
            baseline.ProfileId = model.ProfileId;
            baseline.CreatedUtc = model.CreatedUtc;
            baseline.Description = model.Description;
            Assert.IsTrue(Equivalent(baseline, model), "the model is JsmBaseline's");
        }

        private static JsmEditorViewModel Open(UniversalProfile profile)
        {
            JsmProfileSession session = JsmProfileSession.FromProfile(profile, null, null);
            return new JsmEditorViewModel(session, new JsmEditorViewModelTests.ManualScheduler(),
                new JsmEditorViewModelTests.FakeDialogs(), new JsmEditorViewModelTests.FakeSettings());
        }

        [TestMethod]
        public void ValidText_IsAppliedAtCreation()
        {
            JsmNewTextProfile created = JsmNewTextProfile.Create("from text", Valid);
            Assert.IsTrue(created.Applied);
            Assert.AreEqual(0, created.ErrorCount);
            Assert.AreEqual(string.Empty, created.Message);

            UniversalProfile profile = created.Profile;
            Assert.AreEqual("from text", profile.DisplayName);
            Assert.AreEqual("from text", profile.Description);
            JsmStoredText stored = JsmProfileTextStore.Read(profile);
            Assert.AreEqual(JsmTextTidy.Tidy(Valid, null), stored.Text, "laid out as JSM_custom_curve's editor does");
            Assert.AreEqual(JsmProfileTextStore.Hash(JsmTextTidy.Tidy(Valid, null)), stored.AppliedTextHash);
            Assert.AreEqual(5.3333, (double)profile.ProfileSettings["CalibRwc"]);
            Assert.AreEqual("GyroMouseAction", (string)JsmMergeTestKit.PayloadOf(profile, UniversalInputId.Gyroscope)["ActionMode"]);

            // As before: the session's first Apply of the text onto the baseline.
            JsmProfileSession session = JsmProfileSession.CreateNew("from text", Valid, null, null);
            Assert.AreEqual(JsmApplyStatus.Applied, session.Apply(JsmApplyPolicy.Strict, confirmResets: true).Status);
            UniversalProfile expected = session.Baseline.Clone();
            UniversalProfile model = profile.Clone();
            model.ExtensionData.Remove(JsmProfileTextStore.ExtensionKey);
            expected.ProfileId = model.ProfileId;
            expected.CreatedUtc = model.CreatedUtc;
            expected.Description = model.Description;
            Assert.IsTrue(Equivalent(expected, model));

            JsmEditorViewModel vm = Open(profile);
            Assert.IsFalse(vm.HasSomethingToApply);
            Assert.AreEqual(JsmBannerKind.None, vm.Banner.Kind);
        }

        [TestMethod]
        public void TextWithErrors_IsCreated_StoredExactly_AndNotApplied()
        {
            JsmNewTextProfile created = JsmNewTextProfile.Create("broken", WithErrors);
            Assert.IsFalse(created.Applied);
            Assert.AreEqual(JsmEditorAnalysis.Analyze(WithErrors).ErrorCount, created.ErrorCount);
            Assert.IsTrue(created.ErrorCount >= 2, created.ErrorCount.ToString());
            StringAssert.Contains(created.Message, created.ErrorCount + " errors");
            StringAssert.Contains(created.Message, "not applied");

            UniversalProfile profile = created.Profile;
            Assert.AreEqual("broken", profile.DisplayName);
            JsmStoredText stored = JsmProfileTextStore.Read(profile);
            Assert.AreEqual(JsmTextTidy.WithRequiredLines(WithErrors), stored.Text, "as typed, with only the required lines added");
            Assert.IsNull(stored.AppliedTextHash, "nothing was applied");
            AssertIsTheBaseline(profile);

            // What the editor opens on: the diagnostics, the errors banner and the unapplied marker.
            Assert.IsTrue(JsmProfileSession.HasUnappliedText(stored), "the nav marker before the view opens");
            JsmEditorViewModel vm = Open(profile);
            Assert.AreEqual(JsmTextTidy.WithRequiredLines(WithErrors), vm.DraftText);
            Assert.AreEqual(created.ErrorCount, vm.ErrorCount);
            Assert.AreEqual(JsmBannerKind.Errors, vm.Banner.Kind);
            StringAssert.Contains(vm.Banner.Text, "Your running setup is unchanged since");
            Assert.IsTrue(vm.HasUnappliedChanges);
            Assert.IsTrue(vm.HasSomethingToApply, "the nav marker after the view opens");
            Assert.IsTrue(vm.HasText);
            Assert.IsFalse(vm.HasUnsavedChanges, "opening it is not a change");

            // Fixed and applied, it runs and the marker goes.
            const string fixedText = "# from a file\r\nGYRO_SENS = 2\r\nE = A\r\n";
            vm.DraftText = fixedText;
            Assert.AreEqual(JsmApplyStatus.Applied, vm.Apply(JsmApplyPolicy.Strict).Status);
            Assert.IsFalse(vm.HasSomethingToApply);
            Assert.AreEqual(2.0, (double)JsmMergeTestKit.PayloadOf(vm.Session.Baseline, UniversalInputId.Gyroscope)["Settings"]["Sensitivity"]);
        }

        // Saved without being applied, the text stays unapplied and is never lost.
        [TestMethod]
        public void TextWithErrors_SavedAgainUnapplied_KeepsItsText()
        {
            UniversalProfile profile = JsmNewTextProfile.Create("broken", WithErrors).Profile;
            JsmProfileSession session = JsmProfileSession.FromProfile(profile, null, null);
            UniversalProfile saved = session.Baseline.Clone();
            session.StampInto(saved);
            JsmStoredText stored = JsmProfileTextStore.Read(saved);
            Assert.AreEqual(JsmTextTidy.WithRequiredLines(WithErrors), stored.Text);
            Assert.IsNull(stored.AppliedTextHash);
            Assert.IsTrue(JsmProfileSession.HasUnappliedText(stored));
        }

        [TestMethod]
        public void EmptyOrWhitespaceText_StartsFromTheTemplate_Applied()
        {
            foreach (string text in new[] { null, string.Empty, "   ", "\r\n\t \r\n" })
            {
                JsmNewTextProfile created = JsmNewTextProfile.Create("blank", text);
                Assert.IsTrue(created.Applied, "'" + text + "'");
                Assert.AreEqual(string.Empty, created.Message);
                JsmStoredText stored = JsmProfileTextStore.Read(created.Profile);
                Assert.AreEqual(JsmProfileSession.NewProfileTemplate, stored.Text);
                Assert.AreEqual(JsmProfileTextStore.Hash(JsmProfileSession.NewProfileTemplate), stored.AppliedTextHash);
                AssertIsTheBaseline(created.Profile);
            }
        }

        [TestMethod]
        public void TextWithOnlyWarnings_IsApplied()
        {
            JsmEditorAnalysis analysis = JsmEditorAnalysis.Analyze(WarningsOnly);
            Assert.AreEqual(0, analysis.ErrorCount);
            Assert.IsTrue(analysis.WarningCount > 0);

            JsmNewTextProfile created = JsmNewTextProfile.Create("warned", WarningsOnly);
            Assert.IsTrue(created.Applied);
            Assert.AreEqual(0, created.ErrorCount);
            Assert.AreEqual(JsmTextTidy.Tidy(WarningsOnly, null), JsmProfileTextStore.Read(created.Profile).Text);
            Assert.AreEqual(JsmProfileTextStore.Hash(JsmTextTidy.Tidy(WarningsOnly, null)), JsmProfileTextStore.Read(created.Profile).AppliedTextHash);
            Assert.AreEqual(2.0, (double)JsmMergeTestKit.PayloadOf(created.Profile, UniversalInputId.Gyroscope)["Settings"]["Sensitivity"]);
        }

        // The New Profile panel says it before the profile is made.
        [TestMethod]
        public void Notice_CountsTheErrors()
        {
            Assert.AreEqual(string.Empty, JsmNewTextProfile.Notice(Valid));
            Assert.AreEqual(string.Empty, JsmNewTextProfile.Notice(WarningsOnly));
            Assert.AreEqual(string.Empty, JsmNewTextProfile.Notice("  "));
            Assert.AreEqual(JsmNewTextProfile.Create("x", WithErrors).Message, JsmNewTextProfile.Notice(WithErrors));
            StringAssert.Contains(JsmNewTextProfile.Notice("NOT_A_COMMAND = 1\r\n"), "1 error,");
        }
    }
}

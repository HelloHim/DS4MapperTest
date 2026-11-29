using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmSessionTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // JsmProfileSession: making a session only looks; first open generates
    // text without touching the profile; stored text loads exactly; a changed hash is flagged and
    // nothing is applied; brand new text profiles start from the JSM baseline.
    [TestClass]
    public class JsmSessionTests
    {
        private static UniversalProfile UiProfile()
        {
            UniversalProfile profile = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2\nGYRO_ON = R\nE = R E\nS = X_A\nUP = SCROLLUP").Model;
            AddUiGyroResidue(profile);
            return profile;
        }

        // ---- first open ---------------------------------------------------------------------------

        [TestMethod]
        public void FromProfile_WithoutText_GeneratesIt_AndChangesNothing()
        {
            foreach (UniversalProfile profile in new[] { UiProfile() }.Concat(JsmMergeTestKit.Templates().Take(10).Select(t => t.Profile)))
            {
                string before = Text(profile);
                FakeRuntime runtime = new FakeRuntime(profile);
                JsmProfileSession session = Session(profile, runtime);
                int changes = 0;
                session.Changed += (sender, args) => changes++;

                (string expected, JsmGenerationReport report) = JsmExporter.Generate(profile);
                Assert.AreEqual(expected, session.DraftText);
                Assert.AreEqual(expected, session.AppliedText);
                Assert.AreEqual(JsmProfileTextStore.Hash(expected), session.AppliedTextHash);
                Assert.AreEqual(report.Render(), session.Report.Render());
                Assert.IsTrue(session.IsGeneratedUnsaved);
                Assert.IsFalse(session.IsDraftDirty, "just looking never marks anything dirty");
                Assert.IsFalse(session.HasUnappliedChanges);
                Assert.IsFalse(session.CanUndo);
                Assert.IsFalse(session.GenerationFailed);
                Assert.AreEqual(JsmStoredTextStatus.Absent, session.StoredText.Status);
                Assert.IsTrue(Equivalent(profile, session.Baseline));

                Assert.AreEqual(before, Text(profile), "the profile is not changed");
                Assert.IsNull(profile.ExtensionData["jsm"], "nothing is stored until a save stamps it");
                Assert.AreEqual(0, runtime.Switches.Count);
                Assert.AreEqual(0, changes);
            }
        }

        [TestMethod]
        public void FromProfile_WithAMalformedNode_GeneratesText_AndLeavesTheNodeAlone()
        {
            UniversalProfile profile = UiProfile();
            profile.ExtensionData["jsm"] = new JObject { ["text"] = 5, ["includes"] = new JArray("x") };
            string before = Text(profile);
            JsmProfileSession session = Session(profile, new FakeRuntime(profile));
            Assert.AreEqual(JsmStoredTextStatus.Malformed, session.StoredText.Status);
            Assert.AreEqual(JsmExporter.Generate(profile).Text, session.DraftText);
            Assert.AreEqual(before, Text(profile));

            UniversalProfile saved = profile.Clone();
            session.StampInto(saved);
            Assert.AreEqual(session.DraftText, JsmProfileTextStore.Read(saved).Text, "an explicit write replaces it");
            Assert.AreEqual("[\"x\"]", saved.ExtensionData["jsm"]["includes"].ToString(Newtonsoft.Json.Formatting.None));
        }

        // The editor opens on the profile file, but the classic editor may hold unsaved edits. Text
        // generated from the file would undo them on the first Apply of untouched text.
        [TestMethod]
        public void Open_GeneratesFromTheLiveModel_SoUnsavedClassicEditsSurviveTheFirstApply()
        {
            UniversalProfile stored = UiProfile();
            UniversalProfile live = JsmMergeTestKit.Merge(stored,
                "VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 3\nGYRO_ON = R\nE = R E\nS = X_A\nUP = SCROLLUP").Model;
            string storedBefore = Text(stored);
            FakeRuntime runtime = new FakeRuntime(live);

            JsmProfileSession session = JsmProfileSession.Open(stored, runtime, runtime);
            Assert.AreEqual(JsmExporter.GenerateComplete(live).Text, session.DraftText);
            StringAssert.Contains(session.DraftText, "GYRO_SENS = 3");
            Assert.IsTrue(session.IsGeneratedUnsaved);
            Assert.AreEqual(storedBefore, Text(stored), "opening changes nothing");

            JsmApplyOutcome outcome = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            Assert.IsFalse(outcome.ModelChanged, "the first Apply of untouched text is a no op");
            Assert.AreEqual(0, runtime.Switches.Count);
            Assert.IsTrue(Equivalent(live, runtime.Running), "the unsaved edit is still running");
        }

        [TestMethod]
        public void Open_ReadsTheStoredText_FromTheProfileFile()
        {
            const string text = "GYRO_SENS = 2 # stored\r\n";
            UniversalProfile stored = UiProfile();
            JsmProfileTextStore.Write(stored, text, JsmProfileTextStore.Hash(text));
            UniversalProfile live = stored.Clone();
            live.ExtensionData = new Newtonsoft.Json.Linq.JObject();
            FakeRuntime runtime = new FakeRuntime(live);

            JsmProfileSession session = JsmProfileSession.Open(stored, runtime, runtime);
            Assert.AreEqual(JsmStoredTextStatus.Present, session.StoredText.Status);
            Assert.AreEqual(JsmTextTidy.Tidy(JsmTextTidy.Complete(text, stored), stored), session.DraftText, "a text written before gets the lines it lacks");
            Assert.IsFalse(session.IsGeneratedUnsaved);
        }

        [TestMethod]
        public void Open_WithoutALiveModel_UsesTheProfileFile()
        {
            UniversalProfile stored = UiProfile();
            FakeRuntime runtime = new FakeRuntime(null, connected: false);
            JsmProfileSession session = JsmProfileSession.Open(stored, runtime, runtime);
            Assert.AreEqual(JsmExporter.GenerateComplete(stored).Text, session.DraftText);

            JsmProfileSession noSource = JsmProfileSession.Open(stored, null, null);
            Assert.AreEqual(JsmExporter.GenerateComplete(stored).Text, noSource.DraftText);
        }

        // ---- stored text ----------------------------------------------------------------------------

        [TestMethod]
        public void FromProfile_WithText_LoadsItExactly()
        {
            UniversalProfile profile = UiProfile();
            const string text = "# mine\r\nGYRO_SENS = 2   \nE = R E\r\n\r\n";
            JsmProfileTextStore.Write(profile, text, JsmProfileTextStore.Hash(text));
            string before = Text(profile);
            FakeRuntime runtime = new FakeRuntime(profile);

            JsmProfileSession session = Session(profile, runtime);
            Assert.AreEqual(text, session.DraftText);
            Assert.AreEqual(text, session.AppliedText);
            Assert.AreEqual(JsmProfileTextStore.Hash(text), session.AppliedTextHash);
            Assert.IsFalse(session.IsGeneratedUnsaved);
            Assert.IsFalse(session.IsDraftDirty);
            Assert.IsFalse(session.HasUnappliedChanges);
            Assert.AreEqual(before, Text(profile));
            Assert.AreEqual(0, runtime.Switches.Count);
        }

        [TestMethod]
        public void FromProfile_WithAChangedHash_FlagsUnappliedChanges_AndAppliesNothing()
        {
            UniversalProfile profile = UiProfile();
            JsmProfileTextStore.Write(profile, "GYRO_SENS = 3\r\n", JsmProfileTextStore.Hash("GYRO_SENS = 2\r\n"));
            string before = Text(profile);
            FakeRuntime runtime = new FakeRuntime(profile);

            JsmProfileSession session = Session(profile, runtime);
            Assert.IsTrue(session.HasUnappliedChanges);
            Assert.AreEqual("GYRO_SENS = 3\r\n", session.DraftText);
            Assert.AreEqual(JsmProfileTextStore.Hash("GYRO_SENS = 2\r\n"), session.AppliedTextHash, "the stored hash is kept, not recomputed");
            Assert.AreEqual(0, runtime.Switches.Count);
            Assert.AreEqual(0, runtime.LiveReads, "nothing is merged on load");
            Assert.IsTrue(Equivalent(profile, session.Baseline));
            Assert.AreEqual(before, Text(profile));

            // No applied hash at all is unapplied too.
            UniversalProfile never = UiProfile();
            JsmProfileTextStore.Write(never, "GYRO_SENS = 3\r\n", null);
            Assert.IsTrue(Session(never, new FakeRuntime(never)).HasUnappliedChanges);

            // A draft with Error lines is not flagged as unapplied changes (it cannot be applied as it stands).
            UniversalProfile broken = UiProfile();
            JsmProfileTextStore.Write(broken, "GYRO_SENS = abc\r\n", JsmProfileTextStore.Hash("GYRO_SENS = 2\r\n"));
            Assert.IsFalse(Session(broken, new FakeRuntime(broken)).HasUnappliedChanges);

            // Applying clears the flag.
            Assert.AreEqual(JsmApplyStatus.Applied, session.Apply().Status);
            Assert.IsFalse(session.HasUnappliedChanges);
        }

        // ---- the draft --------------------------------------------------------------------------------

        [TestMethod]
        public void SetDraft_Reparses_MarksDirty_AndNeverTouchesTheRuntime()
        {
            UniversalProfile profile = UiProfile();
            FakeRuntime runtime = new FakeRuntime(profile);
            JsmProfileSession session = Session(profile, runtime);
            string generated = session.DraftText;
            int changes = 0;
            session.Changed += (sender, args) => changes++;

            session.SetDraft("E = B\r\nGYRO_SENS = abc");
            Assert.AreEqual("E = B\r\nGYRO_SENS = abc", session.DraftText);
            Assert.AreEqual(2, session.Document.Lines.Count);
            Assert.AreEqual("E = B", session.Document.Lines[0].Raw);
            Assert.IsTrue(session.IsDraftDirty);
            Assert.AreEqual(generated, session.AppliedText);
            Assert.AreEqual(1, changes);
            session.SetDraft("E = B\r\nGYRO_SENS = abc");
            Assert.AreEqual(1, changes, "the same draft changes nothing");

            session.Revert();
            Assert.AreEqual(generated, session.DraftText);
            Assert.IsFalse(session.IsDraftDirty);
            Assert.AreEqual(2, changes);
            Assert.AreEqual(0, runtime.Switches.Count);
            Assert.AreEqual(0, runtime.LiveReads);
        }

        [TestMethod]
        public void SyncFromModel_WithNoAppEdits_ChangesNothing()
        {
            UniversalProfile profile = UiProfile();
            FakeRuntime runtime = new FakeRuntime(profile);
            JsmProfileSession session = Session(profile, runtime);
            Snapshot before = new Snapshot(session, runtime);
            JsmSyncOutcome outcome = session.SyncFromModel(runtime.GetLiveModel());
            Assert.AreEqual(JsmSyncStatus.NoChanges, outcome.Status, outcome.Message);
            Assert.AreEqual(0, outcome.DraftLinesChanged);
            before.AssertUnchanged(session, runtime, "sync");

            // Apply works after it.
            session.SetDraft(session.DraftText + "W = Q\r\n");
            Assert.AreEqual(JsmApplyStatus.Applied, session.Apply().Status);
        }

        [TestMethod]
        public void StampInto_WritesTheDraftExactly_AndOnlyTheJsmNode()
        {
            UniversalProfile profile = UiProfile();
            JsmProfileSession session = Session(profile, new FakeRuntime(profile));
            string applied = session.AppliedText;
            session.SetDraft("E = A \r\n# half finished\nGYRO_SENS = ");

            UniversalProfile target = profile.Clone();
            string before = Text(target);
            session.StampInto(target);
            Assert.IsFalse(session.IsGeneratedUnsaved);

            JsmStoredText stored = JsmProfileTextStore.Read(target);
            Assert.AreEqual(JsmTextTidy.WithRequiredLines("E = A \r\n# half finished\nGYRO_SENS = "), stored.Text, "as typed, with only the required lines added");
            Assert.AreEqual(JsmProfileTextStore.Hash(applied), stored.AppliedTextHash);
            target.ExtensionData.Remove("jsm");
            Assert.AreEqual(before, Text(target), "nothing but ExtensionData[\"jsm\"] is written");
        }

        // ---- brand new text profiles --------------------------------------------------------------

        [TestMethod]
        public void CreateNew_StartsFromTheBaseline_AndTheFirstApplyMergesOntoIt()
        {
            JsmProfileSession template = JsmProfileSession.CreateNew("fresh", null, null, null);
            Assert.AreEqual(JsmProfileSession.NewProfileTemplate, template.DraftText);
            StringAssert.StartsWith(template.DraftText, "# Required Settings\r\nRESET_MAPPINGS\r\nTELEMETRY_ENABLED = ON\r\nTELEMETRY_PORT = 8974\r\n");
            Assert.AreEqual(string.Empty, template.AppliedText);
            Assert.IsTrue(template.IsNewProfile);
            Assert.IsTrue(template.IsDraftDirty, "nothing is applied yet");
            Assert.IsNull(template.AppliedTextHash);
            Assert.AreEqual("fresh", template.Baseline.DisplayName);
            // A brand new text profile has both sticks as JoyShockMapper's default NO_MOUSE stick.
            UniversalProfile baseline = JsmBaseline.CreateNewTextProfile("fresh");
            baseline.ProfileId = template.Baseline.ProfileId;
            baseline.CreatedUtc = template.Baseline.CreatedUtc;
            Assert.IsTrue(Equivalent(baseline, template.Baseline));

            JsmApplyOutcome first = template.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, first.Status, first.Message);
            Assert.IsTrue(first.Summary.NoChanges, "the template says nothing beyond the baseline");
            Assert.IsFalse(template.IsDraftDirty);

            const string text = "GYRO_SENS = 2\r\nE = A\r\nREAL_WORLD_CALIBRATION = 5.3333\r\n";
            JsmProfileSession session = JsmProfileSession.CreateNew("from text", text, null, null);
            JsmApplyOutcome outcome = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            Assert.IsTrue(outcome.ModelChanged);
            Assert.AreEqual("GyroMouseAction", (string)JsmMergeTestKit.PayloadOf(session.Baseline, UniversalInputId.Gyroscope)["ActionMode"]);
            Assert.AreEqual(0.0, (double)JsmMergeTestKit.PayloadOf(session.Baseline, UniversalInputId.Gyroscope)["Settings"]["DeadZone"], "JSM-faithful baseline gyro");
            Assert.AreEqual(5.3333, (double)session.Baseline.ProfileSettings["CalibRwc"]);
            string laidOut = JsmccLayout.Normalise(text);
            Assert.AreEqual(laidOut, session.AppliedText);

            UniversalProfile saved = session.Baseline.Clone();
            session.StampInto(saved);
            JsmProfileSession reopened = JsmProfileSession.FromProfile(saved, null, null);
            Assert.AreEqual(laidOut, reopened.DraftText);
            Assert.IsFalse(reopened.HasUnappliedChanges);
        }
    }
}

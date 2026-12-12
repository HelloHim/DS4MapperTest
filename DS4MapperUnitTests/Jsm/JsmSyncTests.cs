using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels.Jsm;
using Newtonsoft.Json.Linq;
using System.Text;
using static DS4MapperUnitTests.Jsm.JsmSessionTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // UI to text sync in the session and the editor: a change made on the
    // app's other pages reaches the JSM text when the editor is shown, at the start of an Apply and
    // before a save; only the affected lines change; both views changing the same thing leaves the
    // draft as typed (JSM0420); Apply never takes a UI edit back.
    [TestClass]
    public class JsmSyncTests
    {
        public TestContext TestContext { get; set; }

        private const string Setup =
            "# My aim setup\r\n" +
            "RESET_MAPPINGS\r\n" +
            "\r\n" +
            "VIRTUAL_CONTROLLER = XBOX\r\n" +
            "\r\n" +
            "# gyro\r\n" +
            "GYRO_SENS = 2   # aim\r\n" +
            "GYRO_ON = R\r\n" +
            "\r\n" +
            "E = R E\r\n" +
            "S = X_A # jump\r\n" +
            "UP = SCROLLUP\r\n";

        // ---- helpers ------------------------------------------------------------------------------

        // A profile that stores 'text' as applied, with the model the text describes plus UI only gyro
        // settings; the runtime runs it.
        private static (JsmProfileSession Session, FakeRuntime Runtime) Stored(string text = Setup)
        {
            UniversalProfile model = JsmLinePatcherTests.FromText(text);
            if (JsmMergeTestKit.PayloadOf(model, UniversalInputId.Gyroscope) != null) AddUiGyroResidue(model);
            JsmProfileTextStore.Write(model, text, JsmProfileTextStore.Hash(text));
            FakeRuntime runtime = new FakeRuntime(model);
            return (Session(model, runtime), runtime);
        }

        private static JObject Gyro(UniversalProfile model)
        {
            return (JObject)JsmMergeTestKit.PayloadOf(model, UniversalInputId.Gyroscope)["Settings"];
        }

        private static void SetSens(FakeRuntime runtime, double value)
        {
            runtime.Edit(model =>
            {
                Gyro(model)["Sensitivity"] = value;
                Gyro(model)["VerticalSensitivity"] = value;
            });
        }

        // A UI edit of anything JSM can say: the running model with 'text' merged onto it.
        private static void UiEdit(FakeRuntime runtime, string text)
        {
            runtime.Replace(JsmLinePatcherTests.FromText(text, runtime.Running));
        }

        private sealed class Editor
        {
            public readonly FakeRuntime Runtime;
            public readonly JsmProfileSession Session;
            public readonly JsmEditorViewModelTests.ManualScheduler Scheduler = new JsmEditorViewModelTests.ManualScheduler();
            public readonly JsmEditorViewModelTests.FakeDialogs Dialogs = new JsmEditorViewModelTests.FakeDialogs();
            public readonly JsmEditorViewModel Vm;
            public int ModelChanges;

            public Editor(string text = Setup)
            {
                (Session, Runtime) = Stored(text);
                Vm = new JsmEditorViewModel(Session, Scheduler, Dialogs, new JsmEditorViewModelTests.FakeSettings());
                Vm.ModelChanged += (sender, outcome) => ModelChanges++;
            }

            public void Type(string text)
            {
                Vm.DraftText = text;
                Scheduler.Advance(JsmEditorViewModel.AnalysisDelay);
                Scheduler.RunBackground();
            }
        }

        // ---- the acceptance cases of a later step ------------------------------------------------------

        [TestMethod]
        public void AGyroSensitivityChangedInTheApp_ChangesOnlyItsLine()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            int changes = 0;
            session.Changed += (sender, args) => changes++;
            SetSens(runtime, 3);

            JsmSyncOutcome outcome = session.SyncWithApp();
            string expected = Setup.Replace("GYRO_SENS = 2   # aim", "GYRO_SENS = 3   # aim");
            Assert.AreEqual(JsmSyncStatus.Synced, outcome.Status, outcome.Message);
            Assert.AreEqual(1, outcome.DraftLinesChanged);
            Assert.AreEqual(expected, session.DraftText, "every comment, blank line and line ending is byte identical");
            Assert.AreEqual(expected, session.AppliedText);
            Assert.IsFalse(session.IsDraftDirty, "only the sync changed the draft: nothing to apply");
            Assert.IsFalse(session.HasUnappliedChanges);
            Assert.AreEqual(JsmProfileTextStore.Hash(expected), session.AppliedTextHash, "the stored hash follows the applied text");
            Assert.IsTrue(Equivalent(runtime.Running, session.Baseline), "the baseline is the model now");
            Assert.AreEqual(0, runtime.Switches.Count, "a sync never switches the runtime");
            Assert.AreEqual(1, changes);

            // A second sync has nothing to do.
            Assert.AreEqual(JsmSyncStatus.NoChanges, session.SyncWithApp().Status);
            Assert.AreEqual(expected, session.DraftText);
            Assert.AreEqual(1, changes);
        }

        [TestMethod]
        public void ASettingWithNoLine_AppearsInTheGyroGroup()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            UiEdit(runtime, Setup + "GYRO_SPACE = PLAYER_TURN\r\n");
            session.SyncWithApp();
            Assert.AreEqual(Setup.Replace("GYRO_ON = R\r\n", "GYRO_ON = R\r\nGYRO_SPACE = PLAYER_TURN\r\n"), session.DraftText);
            Assert.IsFalse(session.IsDraftDirty);
        }

        [TestMethod]
        public void AUiOnlyWaitOnABoundButton_LeavesTheTextAsItIs_AndTheReportListsIt()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            runtime.Edit(model => ((JArray)JsmMergeTestKit.FuncsOf(model, UniversalInputId.FaceButtonEast)[0]["OutputActions"])
                .Insert(0, new JObject { ["Type"] = "Wait", ["Period"] = 20 }));
            JsmSyncOutcome outcome = session.SyncWithApp();
            Assert.AreEqual(JsmSyncStatus.NoChanges, outcome.Status);
            Assert.AreEqual(Setup, session.DraftText);
            Assert.IsTrue(session.Report.UiOnly.Any(item => item.Feature == "Button E"), session.Report.Render());
        }

        [TestMethod]
        public void TheSameSettingEditedInBothViews_TheDraftWins_WithANote_AndApplyUsesTheText()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            string typed = Setup.Replace("GYRO_SENS = 2   # aim", "GYRO_SENS = 4   # aim");
            session.SetDraft(typed);
            SetSens(runtime, 3);

            JsmSyncOutcome outcome = session.SyncWithApp();
            Assert.AreEqual(typed, session.DraftText, "nothing the user typed is overwritten");
            StringAssert.Contains(session.AppliedText, "GYRO_SENS = 3   # aim", "the applied text describes the model");
            JsmSyncConflict conflict = session.Conflicts.Single();
            Assert.AreEqual("GYRO_SENS", conflict.Projection);
            Assert.AreEqual("3", conflict.UiValues["GYRO_SENS"]);
            CollectionAssert.AreEqual(session.Conflicts.ToList(), outcome.Conflicts.ToList());

            JsmDiagnostic note = JsmSyncCoordinator.ConflictNotes(session.Document, session.Conflicts).Single();
            Assert.AreEqual(JsmDiagnosticCodes.SyncConflict, note.Code);
            Assert.AreEqual(JsmSeverity.Info, note.Severity);
            Assert.AreEqual(7, note.Line);
            Assert.AreEqual("The UI value is 3; Apply will use the text value.", note.Message);

            JsmApplyOutcome applied = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, applied.Status, applied.Message);
            Assert.AreEqual(4.0, (double)Gyro(runtime.Running)["Sensitivity"], "Apply uses the text value");
            Assert.AreEqual(0, session.Conflicts.Count, "the conflict is over once the text is applied");
        }

        [TestMethod]
        public void ApplyRightAfterAUiEdit_DoesNotRevertIt()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            session.SetDraft(Setup + "W = Q\r\n");
            SetSens(runtime, 3);

            JsmApplyOutcome outcome = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            Assert.AreEqual(1, outcome.Sync.DraftLinesChanged);
            Assert.AreEqual(3.0, (double)Gyro(runtime.Running)["Sensitivity"], "the UI edit survives the Apply");
            Assert.AreEqual(3.0, (double)Gyro(runtime.Running)["VerticalSensitivity"]);
            Assert.AreEqual(0.2, (double)Gyro(runtime.Running)["DeadZone"], "UI only settings survive too");
            Assert.AreEqual("ButtonAction", (string)JsmMergeTestKit.PayloadOf(runtime.Running, UniversalInputId.FaceButtonWest)["ActionMode"],
                "the typed line is applied");
            Assert.AreEqual(JsmccLayout.Normalise(Setup.Replace("GYRO_SENS = 2", "GYRO_SENS = 3") + "W = Q\r\n"), session.DraftText);
            Assert.IsFalse(session.IsDraftDirty);
        }

        // ---- the draft and the applied text ---------------------------------------------------------

        [TestMethod]
        public void LinesTheUserInsertedDeletedOrMoved_AreMatchedByKey()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            string draft =
                "# My aim setup\r\nRESET_MAPPINGS\r\nN = F # mine\r\n\r\nVIRTUAL_CONTROLLER = XBOX\r\n\r\nGYRO_ON = R\r\n\r\n" +
                "E = R E\r\nS = X_A # jump\r\nUP = SCROLLUP\r\nGYRO_SENS = 2   # aim\r\n";
            session.SetDraft(draft);
            UiEdit(runtime, Setup.Replace("S = X_A", "S = X_B"));
            SetSens(runtime, 3);

            JsmSyncOutcome outcome = session.SyncWithApp();
            Assert.AreEqual(2, outcome.DraftLinesChanged);
            Assert.AreEqual(draft.Replace("S = X_A # jump", "S = X_B # jump").Replace("GYRO_SENS = 2", "GYRO_SENS = 3"), session.DraftText);
            Assert.AreEqual(Setup.Replace("S = X_A # jump", "S = X_B # jump").Replace("GYRO_SENS = 2", "GYRO_SENS = 3"), session.AppliedText);
            Assert.AreEqual(0, session.Conflicts.Count);
            Assert.IsTrue(session.IsDraftDirty, "the user's own edits are still the only difference");
        }

        [TestMethod]
        public void AUserEditedLine_AndAUiChangeOnAnotherLine_BothSurvive()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            string typed = Setup.Replace("GYRO_SENS = 2", "GYRO_SENS = 4");
            session.SetDraft(typed);
            UiEdit(runtime, Setup.Replace("UP = SCROLLUP", "UP = F5"));

            session.SyncWithApp();
            Assert.AreEqual(typed.Replace("UP = SCROLLUP", "UP = F5"), session.DraftText);
            Assert.AreEqual(Setup.Replace("UP = SCROLLUP", "UP = F5"), session.AppliedText);
            Assert.AreEqual(0, session.Conflicts.Count, "different settings never conflict");

            Assert.AreEqual(JsmApplyStatus.Applied, session.Apply().Status);
            Assert.AreEqual(4.0, (double)Gyro(runtime.Running)["Sensitivity"]);
            StringAssert.Contains(JsmMergeTestKit.Json(runtime.Running).ToString(), "F5");
        }

        [TestMethod]
        public void ALineTheUserTypedForAKeyWithNoLine_IsAConflict()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            string typed = Setup + "GYRO_SPACE = WORLD_TURN\r\n";
            session.SetDraft(typed);
            UiEdit(runtime, Setup + "GYRO_SPACE = PLAYER_TURN\r\n");

            session.SyncWithApp();
            Assert.AreEqual(typed, session.DraftText);
            Assert.AreEqual("PLAYER_TURN", session.Conflicts.Single().UiValues["GYRO_SPACE"]);
            Assert.AreEqual(13, JsmSyncCoordinator.ConflictNotes(session.Document, session.Conflicts).Single().Line);
            Assert.AreEqual(Setup.Replace("GYRO_ON = R\r\n", "GYRO_ON = R\r\nGYRO_SPACE = PLAYER_TURN\r\n"), session.AppliedText);
        }

        [TestMethod]
        public void ConflictsEnd_WithRevert_AndUndo()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            session.SetDraft(Setup.Replace("GYRO_SENS = 2", "GYRO_SENS = 4"));
            SetSens(runtime, 3);
            session.SyncWithApp();
            Assert.AreEqual(1, session.Conflicts.Count);
            session.Revert();
            Assert.AreEqual(0, session.Conflicts.Count);
            Assert.AreEqual(session.AppliedText, session.DraftText);
            StringAssert.Contains(session.DraftText, "GYRO_SENS = 3");
        }

        // ---- when there is nothing to do --------------------------------------------------------------

        [TestMethod]
        public void WithNoController_SyncIsANoOp()
        {
            UniversalProfile model = JsmLinePatcherTests.FromText(Setup);
            JsmProfileTextStore.Write(model, Setup, JsmProfileTextStore.Hash(Setup));
            FakeRuntime runtime = new FakeRuntime(null, connected: false);
            JsmProfileSession session = Session(model, runtime);
            Snapshot before = new Snapshot(session, runtime);
            JsmSyncOutcome outcome = session.SyncWithApp();
            Assert.AreEqual(JsmSyncStatus.NoChanges, outcome.Status);
            before.AssertUnchanged(session, runtime, "sync without a controller");
            Assert.AreEqual(JsmSyncStatus.NoChanges, session.SyncFromModel(null).Status);
        }

        [TestMethod]
        public void ABrokenModel_FailsTheSync_KeepsTheText_AndNeverThrows()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            Snapshot before = new Snapshot(session, runtime);
            UniversalProfile broken = runtime.GetLiveModel();
            broken.ActionSets.Add(null);
            JsmSyncOutcome outcome = session.SyncFromModel(broken);
            Assert.AreEqual(JsmSyncStatus.Failed, outcome.Status, outcome.Message);
            Assert.AreEqual(JsmDiagnosticCodes.InternalError, outcome.Diagnostics.Single().Code);
            before.AssertUnchanged(session, runtime, "a failed sync");
        }

        [TestMethod]
        public void AChangeTheSelfCheckRejects_IsLeftOut_AndTheRestIsWritten()
        {
            // A registry whose GYRO_SENS read writes a value that does not merge back as the model's.
            DS4MapperTest.Jsm.Projection.JsmProjectionRegistry broken = DS4MapperTest.Jsm.Projection.JsmProjectionRegistry.Default.Select(entry =>
                entry.Name != "GYRO_SENS" ? entry : entry.WithRead(model => new DS4MapperTest.Jsm.Projection.JsmProjectionRead(
                    DS4MapperTest.Jsm.Projection.JsmReadKind.Exact,
                    new[] { new DS4MapperTest.Jsm.Projection.JsmSettingLine("GYRO_SENS", ((double)Gyro(model)["Sensitivity"] * 10).ToString(System.Globalization.CultureInfo.InvariantCulture)) },
                    null)));
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            UiEdit(runtime, Setup.Replace("UP = SCROLLUP", "UP = F5"));
            SetSens(runtime, 3);
            JsmSyncResult result = JsmSyncCoordinator.Sync(session.AppliedText, session.DraftText, session.Baseline, runtime.GetLiveModel(), broken);
            Assert.IsFalse(result.Failed);
            Assert.AreEqual(Setup.Replace("UP = SCROLLUP", "UP = F5"), result.AppliedText, "the broken change is left out");
            Assert.IsTrue(result.AppliedPatch.Diagnostics.Any(diagnostic => diagnostic.Code == JsmDiagnosticCodes.InternalError));
        }

        // ---- saving -----------------------------------------------------------------------------------

        [TestMethod]
        public void Save_StoresTextThatDescribesTheSavedModel_AndSaysWhatChanged()
        {
            Editor editor = new Editor();
            SetSens(editor.Runtime, 3);
            UiEdit(editor.Runtime, Setup.Replace("UP = SCROLLUP", "UP = F5").Replace("GYRO_SENS = 2", "GYRO_SENS = 3"));
            UniversalProfile saved = editor.Vm.BuildProfileToSave(true, "My profile", () => editor.Runtime.GetLiveModel());
            string stored = JsmProfileTextStore.Read(saved).Text;
            Assert.AreEqual(JsmccLayout.Normalise(Setup.Replace("UP = SCROLLUP", "UP = F5").Replace("GYRO_SENS = 2", "GYRO_SENS = 3")), stored);
            Assert.IsNull(JsmLinePatcherTests.FirstMismatch(saved, stored), "the stored text describes the saved model");
            Assert.AreEqual(JsmProfileTextStore.Hash(stored), JsmProfileTextStore.Read(saved).AppliedTextHash);

            editor.Vm.MarkSaved(editor.Vm.DraftText);
            Assert.AreEqual(JsmBannerKind.Notice, editor.Vm.Banner.Kind);
            Assert.AreEqual("Updated 2 lines to match changes you made in the app.", editor.Vm.Banner.Text);
            Assert.IsFalse(editor.Vm.HasUnsavedChanges);
            Assert.AreEqual(0, editor.Dialogs.UndoQuestions.Count + editor.Dialogs.ReplaceQuestions + editor.Dialogs.ResetQuestions.Count);
        }

        [TestMethod]
        public void AProfileThatNeverOpenedTheEditor_IsSavedByteIdentically()
        {
            UniversalProfile projected = JsmLinePatcherTests.FromText(Setup);
            string bytes = UniversalProfileSerializer.Serialize(projected);
            UniversalProfile saved = JsmEditorViewModel.ProfileToSave(null, true, "My profile", () => projected);
            Assert.AreSame(projected, saved, "no editor: the classic projection itself");
            Assert.AreEqual(bytes, UniversalProfileSerializer.Serialize(saved));
            Assert.IsNull(saved.ExtensionData?[JsmProfileTextStore.ExtensionKey]);
        }

        [TestMethod]
        public void UntouchedGeneratedText_IsGeneratedAgain_AndTheStoredTextIsDeterministic()
        {
            UniversalProfile profile = JsmLinePatcherTests.FromText(Setup);
            AddUiGyroResidue(profile);
            FakeRuntime runtime = new FakeRuntime(profile);
            JsmProfileSession session = Session(profile, runtime);
            Assert.IsTrue(session.IsGeneratedUnsaved);
            SetSens(runtime, 3);

            JsmSyncOutcome outcome = session.SyncWithApp();
            Assert.AreEqual(JsmSyncStatus.Synced, outcome.Status);
            Assert.AreEqual(JsmExporter.Generate(runtime.GetLiveModel()).Text, session.DraftText);
            Assert.IsTrue(session.IsGeneratedUnsaved, "still generated, never typed into");

            List<string> stored = new List<string>();
            for (int i = 0; i < 2; i++)
            {
                UniversalProfile target = runtime.GetLiveModel();
                session.SyncFromModel(target);
                session.StampInto(target);
                stored.Add(JsmProfileTextStore.Read(target).Text);
                Assert.IsNull(JsmLinePatcherTests.FirstMismatch(target, stored[i]));
            }

            Assert.AreEqual(stored[0], stored[1]);
            Assert.AreEqual(JsmExporter.Generate(runtime.GetLiveModel()).Text, stored[0]);
        }

        // ---- the editor -------------------------------------------------------------------------------

        [TestMethod]
        public void ShowingTheEditor_SyncsAndSaysHowManyLines_WithoutMakingAnythingDirty()
        {
            Editor editor = new Editor();
            Assert.IsNull(editor.Vm.SyncWithApp().Conflicts.FirstOrDefault());
            Assert.AreEqual(JsmBannerKind.None, editor.Vm.Banner.Kind, "no notice when nothing changed");

            SetSens(editor.Runtime, 3);
            JsmSyncOutcome outcome = editor.Vm.SyncWithApp();
            Assert.AreEqual(1, outcome.DraftLinesChanged);
            Assert.AreEqual(JsmBannerKind.Notice, editor.Vm.Banner.Kind);
            Assert.AreEqual("Updated 1 line to match changes you made in the app.", editor.Vm.Banner.Text);
            Assert.IsFalse(editor.Vm.HasUnsavedChanges, "a sync never makes the profile dirty by itself");
            Assert.IsFalse(editor.Vm.HasSomethingToApply, "Apply stays off");
            Assert.IsFalse(editor.Vm.CanApply);
            Assert.AreEqual(string.Empty, editor.Vm.UnappliedStatusText);
            Assert.AreEqual(0, editor.Dialogs.UndoQuestions.Count + editor.Dialogs.ReplaceQuestions + editor.Dialogs.ResetQuestions.Count);
            Assert.IsTrue(editor.Vm.IsAnalysisCurrent, "the diagnostics follow the synced text");

            editor.Scheduler.Advance(JsmEditorViewModel.NoticeBannerTime);
            Assert.AreEqual(JsmBannerKind.None, editor.Vm.Banner.Kind, "the notice goes after 4 seconds");
        }

        [TestMethod]
        public void UnappliedTyping_StaysTheOnlyDifference_AfterASync()
        {
            Editor editor = new Editor();
            editor.Type(Setup + "W = Q\r\n");
            Assert.IsTrue(editor.Vm.HasUnsavedChanges);
            SetSens(editor.Runtime, 3);
            editor.Vm.SyncWithApp();
            Assert.AreEqual(Setup.Replace("GYRO_SENS = 2", "GYRO_SENS = 3") + "W = Q\r\n", editor.Vm.DraftText);
            Assert.IsTrue(editor.Vm.HasSomethingToApply);
            Assert.AreEqual(Setup.Replace("GYRO_SENS = 2", "GYRO_SENS = 3"), editor.Session.AppliedText);
        }

        [TestMethod]
        public void AConflict_ShowsAPlainNoteOnHover()
        {
            Editor editor = new Editor();
            editor.Type(Setup.Replace("GYRO_SENS = 2", "GYRO_SENS = 4"));
            SetSens(editor.Runtime, 3);
            editor.Vm.SyncWithApp();

            JsmDiagnosticRow row = editor.Vm.AllDiagnostics.Single(found => found.Code == JsmDiagnosticCodes.SyncConflict);
            Assert.AreEqual(7, row.Line);
            Assert.AreEqual(JsmMarkLevel.None, JsmEditorText.LevelOf(row), "Info: no mark in the gutter");
            JsmHoverInfo hover = editor.Vm.Hover(7, 1);
            string note = hover.Notes.Single(text => text.Contains("changed in the app"));
            Assert.AreEqual("This was also changed in the app, to 3. Apply will use the value in the text.", note);
            Assert.IsFalse(JsmEditorText.HasBannedTerm(note));
        }

        [TestMethod]
        public void TheApplyBanner_SaysWhatTheSyncWrote()
        {
            Editor editor = new Editor();
            editor.Type(Setup + "W = Q\r\n");
            SetSens(editor.Runtime, 3);
            JsmApplyOutcome outcome = editor.Vm.Apply(JsmApplyPolicy.Strict);
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            StringAssert.EndsWith(editor.Vm.Banner.Text, " Updated 1 line to match changes you made in the app.");
            Assert.AreEqual(3.0, (double)Gyro(editor.Runtime.Running)["Sensitivity"]);
        }

        [TestMethod]
        public void UndoApply_WithNoAppEditsSince_DoesNotAsk()
        {
            Editor editor = new Editor();
            editor.Type(Setup.Replace("GYRO_SENS = 2", "GYRO_SENS = 5"));
            Assert.AreEqual(JsmApplyStatus.Applied, editor.Vm.Apply(JsmApplyPolicy.Strict).Status);
            Assert.IsFalse(editor.Session.HasAppEditsSinceApply());

            JsmApplyOutcome undo = editor.Vm.UndoApply();
            Assert.AreEqual(JsmApplyStatus.Undone, undo.Status);
            Assert.AreEqual(0, editor.Dialogs.UndoQuestions.Count);
            Assert.AreEqual(2.0, (double)Gyro(editor.Runtime.Running)["Sensitivity"]);
        }

        [TestMethod]
        public void UndoApply_AfterAppEdits_AsksFirst()
        {
            Editor editor = new Editor();
            editor.Type(Setup.Replace("GYRO_SENS = 2", "GYRO_SENS = 5"));
            Assert.AreEqual(JsmApplyStatus.Applied, editor.Vm.Apply(JsmApplyPolicy.Strict).Status);
            editor.Runtime.Edit(model => Gyro(model)["DeadZone"] = 0.5);
            Assert.IsTrue(editor.Session.HasAppEditsSinceApply());

            editor.Dialogs.UndoAfterAppEditsAnswer = false;
            string running = Text(editor.Runtime.Running);
            Assert.IsNull(editor.Vm.UndoApply(), "no: nothing happens");
            CollectionAssert.AreEqual(new[] { JsmEditorViewModel.UndoAfterAppEditsQuestion }, editor.Dialogs.UndoQuestions);
            Assert.AreEqual("Undo will also revert changes you made in the app since you applied. Continue?", editor.Dialogs.UndoQuestions[0]);
            Assert.AreEqual(running, Text(editor.Runtime.Running));
            Assert.IsTrue(editor.Vm.CanUndoApply);
            Assert.AreEqual(JsmEditorViewModel.UndoCancelledText, editor.Vm.Banner.Text);

            editor.Dialogs.UndoAfterAppEditsAnswer = true;
            JsmApplyOutcome undo = editor.Vm.UndoApply();
            Assert.AreEqual(JsmApplyStatus.Undone, undo.Status);
            Assert.AreEqual(2, editor.Dialogs.UndoQuestions.Count);
            Assert.AreEqual(2.0, (double)Gyro(editor.Runtime.Running)["Sensitivity"]);
            Assert.AreEqual(0.2, (double)Gyro(editor.Runtime.Running)["DeadZone"], "the app edit is reverted too, as the question said");
        }

        [TestMethod]
        public void NewStrings_AreInPlainWords()
        {
            foreach (string text in new[]
            {
                JsmEditorViewModel.ApplyToolTip, JsmEditorViewModel.UndoAfterAppEditsQuestion, JsmEditorViewModel.UndoCancelledText,
                JsmEditorViewModel.SyncedText(1), JsmEditorViewModel.SyncedText(3),
            })
            {
                Assert.IsFalse(JsmEditorText.HasBannedTerm(text), text);
            }

            Assert.AreEqual("Updated 1 line to match changes you made in the app.", JsmEditorViewModel.SyncedText(1));
            Assert.AreEqual("Updated 3 lines to match changes you made in the app.", JsmEditorViewModel.SyncedText(3));
        }

        // ---- random sequences -------------------------------------------------------------------------

        private static readonly string[] typedLines = { "W = F2", "N = F", "GYRO_SENS = 7", "LEFT = F3", "HOLD_PRESS_TIME = 220", "GYRO_SPACE = WORLD_TURN" };
        private static readonly double[] sensitivities = { 0, 0.5, 1, 2, 3, 4.5, 16 };

        [TestMethod]
        public void Fuzz_RandomEditSequences_NeverThrow_AndNeverLoseTypedLines()
        {
            Random random = new Random(20261014);
            List<string> problems = new List<string>();
            int synced = 0, conflicts = 0, applied = 0, undone = 0;
            for (int sequence = 0; sequence < 2000 && problems.Count < 5; sequence++)
            {
                (JsmProfileSession session, FakeRuntime runtime) = random.Next(4) == 0
                    ? StartGenerated()
                    : Stored();
                int marker = 0;
                List<string> steps = new List<string>();
                try
                {
                    for (int step = random.Next(2, 7); step > 0; step--)
                    {
                        int op = random.Next(7);
                        steps.Add(op.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        switch (op)
                        {
                            case 0:
                            {
                                // Typing: a marked line, or a value changed.
                                // A comment after a value survives an Apply; a comment on its own line does not (JSM_custom_curve's layout drops it).
                                string line = typedLines[random.Next(typedLines.Length)] + " # user " + (++marker);
                                session.SetDraft(session.DraftText + line + "\r\n");
                                break;
                            }

                            case 1:
                                SetSens(runtime, sensitivities[random.Next(sensitivities.Length)]);
                                break;
                            case 2:
                                runtime.Replace(JsmLinePatcherTests.UiEdit(runtime.Running, random, out _));
                                break;
                            case 3:
                            case 4:
                            {
                                List<string> before = Markers(session.DraftText);
                                JsmSyncOutcome outcome = op == 3 ? session.SyncWithApp() : SaveLike(session, runtime);
                                if (outcome.Status == JsmSyncStatus.Failed) problems.Add("#" + sequence + " sync failed: " + outcome.Message);
                                if (outcome.Status == JsmSyncStatus.Synced) synced++;
                                conflicts += outcome.Conflicts.Count;
                                List<string> lost = before.Except(Markers(session.DraftText)).ToList();
                                if (lost.Count > 0) problems.Add("#" + sequence + " the sync lost typed lines " + string.Join(", ", lost));
                                break;
                            }

                            case 5:
                            {
                                List<string> before = Markers(session.DraftText);
                                JsmApplyOutcome outcome = session.Apply(random.Next(2) == 0 ? JsmApplyPolicy.Strict : JsmApplyPolicy.SkipInvalidLines, true);
                                if (outcome.Status == JsmApplyStatus.Applied) applied++;
                                List<string> lost = before.Except(Markers(session.DraftText)).ToList();
                                if (lost.Count > 0) problems.Add("#" + sequence + " Apply lost typed lines " + string.Join(", ", lost));
                                break;
                            }

                            default:
                                if (session.UndoApply().Status == JsmApplyStatus.Undone) undone++;
                                break;
                        }
                    }
                }
                catch (Exception exception)
                {
                    problems.Add("#" + sequence + " (" + string.Join(" ", steps) + "): " + exception);
                }
            }

            TestContext.WriteLine("synced " + synced + ", conflicts " + conflicts + ", applied " + applied + ", undone " + undone);
            Assert.AreEqual(0, problems.Count, string.Join("\n", problems));
            Assert.IsTrue(synced > 200 && applied > 200, "synced " + synced + ", applied " + applied);
        }

        private static (JsmProfileSession, FakeRuntime) StartGenerated()
        {
            UniversalProfile profile = JsmLinePatcherTests.FromText(Setup);
            FakeRuntime runtime = new FakeRuntime(profile);
            return (Session(profile, runtime), runtime);
        }

        // What the save path does to the session: sync onto the model being saved, then stamp it.
        private static JsmSyncOutcome SaveLike(JsmProfileSession session, FakeRuntime runtime)
        {
            UniversalProfile target = runtime.GetLiveModel();
            JsmSyncOutcome outcome = session.SyncFromModel(target);
            session.StampInto(target);
            return outcome;
        }

        private static List<string> Markers(string text)
        {
            return text.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Contains("# user ")).Select(line => line.Substring(line.IndexOf("# user ", StringComparison.Ordinal))).ToList();
        }

        // ---- line level edits for the editor ------------------------------------------------------

        [TestMethod]
        public void TextEdits_TouchOnlyTheChangedLines()
        {
            Assert.AreEqual(0, JsmTextLines.Edits(Setup, Setup).Count);

            string one = Setup.Replace("GYRO_SENS = 2   # aim", "GYRO_SENS = 3   # aim");
            JsmTextEdit edit = JsmTextLines.Edits(Setup, one).Single();
            Assert.AreEqual(Setup.IndexOf("GYRO_SENS", StringComparison.Ordinal), edit.Offset);
            Assert.AreEqual("GYRO_SENS = 2   # aim\r\n".Length, edit.Length);
            Assert.AreEqual("GYRO_SENS = 3   # aim\r\n", edit.Text);

            string two = one.Replace("UP = SCROLLUP", "UP = F5").Replace("GYRO_ON = R\r\n", "GYRO_ON = R\r\nGYRO_SPACE = PLAYER_TURN\r\n");
            IReadOnlyList<JsmTextEdit> edits = JsmTextLines.Edits(Setup, two);
            Assert.AreEqual(3, edits.Count);
            Assert.IsTrue(edits[0].Offset > edits[1].Offset && edits[1].Offset > edits[2].Offset, "from the end to the start");
            Assert.AreEqual(two, JsmTextLines.Apply(Setup, edits));
            Assert.AreEqual(3, JsmTextLines.ChangedLineCount(Setup, two));

            Assert.AreEqual("a\nb", JsmTextLines.Apply("a\nc", JsmTextLines.Edits("a\nc", "a\nb")));
            Assert.AreEqual(string.Empty, JsmTextLines.Apply("x\r\n", JsmTextLines.Edits("x\r\n", string.Empty)));
        }

        [TestMethod]
        public void TextEdits_RandomTexts_GiveTheNewText()
        {
            Random random = new Random(20261015);
            string[] pieces = { "a", "b", "GYRO_SENS = 2", "# c", string.Empty, " \t" };
            string[] endings = { "\r\n", "\n", "\r" };
            string Make()
            {
                StringBuilder builder = new StringBuilder();
                for (int i = random.Next(12); i > 0; i--) builder.Append(pieces[random.Next(pieces.Length)]).Append(endings[random.Next(endings.Length)]);
                if (random.Next(3) == 0) builder.Append(pieces[random.Next(pieces.Length)]);
                return builder.ToString();
            }

            for (int i = 0; i < 2000; i++)
            {
                string before = Make();
                string after = random.Next(4) == 0 ? before : Make();
                IReadOnlyList<JsmTextEdit> edits = JsmTextLines.Edits(before, after);
                Assert.AreEqual(after, JsmTextLines.Apply(before, edits), "#" + i);
                for (int k = 1; k < edits.Count; k++)
                {
                    Assert.IsTrue(edits[k].Offset + edits[k].Length <= edits[k - 1].Offset, "#" + i + ": edits do not overlap");
                }
            }
        }
    }
}

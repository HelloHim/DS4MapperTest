using DS4MapperTest;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Files;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels.Jsm;
using Newtonsoft.Json;
using System.Text;
using static DS4MapperUnitTests.Jsm.JsmSessionTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // JsmEditorViewModel: the session as bindable state. Time and threads
    // come from a manual scheduler, so the 150 ms debounce and the 800 ms auto apply are stepped.
    [TestClass]
    public class JsmEditorViewModelTests
    {
        private static readonly DateTime Start = new DateTime(2026, 10, 7, 9, 30, 0);

        // ---- fakes -----------------------------------------------------------------------------------

        internal sealed class ManualScheduler : IJsmEditorScheduler
        {
            private sealed class Timer : IDisposable
            {
                public DateTime Due;
                public Action Action;
                public bool Cancelled;
                public void Dispose() => Cancelled = true;
            }

            private readonly List<Timer> timers = new List<Timer>();
            private readonly Queue<Action> background = new Queue<Action>();

            public DateTime Now { get; private set; } = Start;

            // False: background work waits for RunBackground, so a test can interleave keystrokes.
            public bool RunBackgroundAtOnce { get; set; } = true;

            public int PendingBackground => background.Count;

            public IDisposable Schedule(TimeSpan delay, Action action)
            {
                Timer timer = new Timer { Due = Now + delay, Action = action };
                timers.Add(timer);
                return timer;
            }

            public void RunInBackground<T>(Func<T> work, Action<T> done)
            {
                Action run = () => done(work());
                if (RunBackgroundAtOnce) run(); else background.Enqueue(run);
            }

            public void Post(Action action) => action();

            public void Advance(TimeSpan by)
            {
                DateTime target = Now + by;
                while (true)
                {
                    Timer next = timers.Where(t => !t.Cancelled && t.Due <= target).OrderBy(t => t.Due).FirstOrDefault();
                    if (next == null) break;
                    timers.Remove(next);
                    Now = next.Due;
                    next.Action();
                }

                timers.RemoveAll(t => t.Cancelled);
                Now = target;
            }

            public void Advance(int milliseconds) => Advance(TimeSpan.FromMilliseconds(milliseconds));

            public void RunBackground()
            {
                while (background.Count > 0) background.Dequeue()();
            }
        }

        internal sealed class FakeDialogs : IJsmEditorDialogs
        {
            public bool ConfirmResetsAnswer { get; set; }
            public bool ReplaceDraftAnswer { get; set; } = true;
            public string ImportPath { get; set; }
            public string ExportPath { get; set; }
            public List<IReadOnlyList<string>> ResetQuestions { get; } = new List<IReadOnlyList<string>>();
            public int ReplaceQuestions { get; private set; }
            public List<string> Errors { get; } = new List<string>();
            public string SuggestedExportName { get; private set; }

            public bool ConfirmResets(string message, IReadOnlyList<string> resets)
            {
                ResetQuestions.Add(resets.ToList());
                return ConfirmResetsAnswer;
            }

            public bool ConfirmReplaceDraft()
            {
                ReplaceQuestions++;
                return ReplaceDraftAnswer;
            }

            public bool UndoAfterAppEditsAnswer { get; set; } = true;
            public List<string> UndoQuestions { get; } = new List<string>();

            public bool ConfirmUndoAfterAppEdits(string message)
            {
                UndoQuestions.Add(message);
                return UndoAfterAppEditsAnswer;
            }

            public string PickImportFile() => ImportPath;

            public string PickExportFile(string suggestedFileName)
            {
                SuggestedExportName = suggestedFileName;
                return ExportPath;
            }

            public void ShowError(string title, string message) => Errors.Add(title + ": " + message);
        }

        internal sealed class FakeSettings : IJsmEditorSettings
        {
            public bool AutoApply { get; set; }
            public int Writes { get; private set; }

            bool IJsmEditorSettings.AutoApply
            {
                get => AutoApply;
                set { AutoApply = value; Writes++; }
            }

            public double EditorFontSize { get; set; }
        }

        private sealed class Rig
        {
            public FakeRuntime Runtime;
            public JsmProfileSession Session;
            public ManualScheduler Scheduler = new ManualScheduler();
            public FakeDialogs Dialogs = new FakeDialogs();
            public FakeSettings Settings = new FakeSettings();
            public JsmEditorViewModel Vm;
            public List<JsmApplyOutcome> ModelChanges = new List<JsmApplyOutcome>();
            public int StateChanges;

            public Rig(UniversalProfile profile, bool autoApply = false)
            {
                Runtime = new FakeRuntime(profile);
                Session = JsmSessionTestKit.Session(profile, Runtime);
                Settings.AutoApply = autoApply;
                Vm = new JsmEditorViewModel(Session, Scheduler, Dialogs, Settings);
                Vm.ModelChanged += (sender, outcome) => ModelChanges.Add(outcome);
                Vm.StateChanged += (sender, args) => StateChanges++;
            }

            // Types the text and lets the debounced analysis finish.
            public void Type(string text)
            {
                Vm.DraftText = text;
                Scheduler.Advance(JsmEditorViewModel.AnalysisDelay);
                Scheduler.RunBackground();
            }
        }

        // ---- Split Axes: a dead zone line that is kept but not active ---------------------------------

        private static Newtonsoft.Json.Linq.JObject LeftStickSettings(UniversalProfile profile) =>
            (Newtonsoft.Json.Linq.JObject)JsmMergeTestKit.PayloadOf(profile, DS4MapperTest.Universal.UniversalInputId.LeftStick)["Settings"];

        private static JsmDiagnosticRow[] Dormant(Rig rig) =>
            rig.Vm.AllDiagnostics.Where(row => row.Code == JsmDiagnosticCodes.DormantDeadZone).ToArray();

        // The warning is judged on the app's profile as it is now: Split Axes turned on or off in the app
        // changes no line, and the warning comes and goes when the editor is shown again. Apply keeps the
        // two sizes and saves the text's value for when Split Axes is off.
        [TestMethod]
        public void SplitAxes_TheDormantDeadZoneWarningFollowsTheApp()
        {
            UniversalProfile profile = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "LUP = W\nLEFT_STICK_DEADZONE_INNER = 0.2").Model;
            Newtonsoft.Json.Linq.JObject settings = LeftStickSettings(profile);
            settings["SeparateAxisDeadZones"] = true;
            settings["DeadZoneX"] = 0.1;
            settings["DeadZoneY"] = 0.3;
            Rig rig = new Rig(profile);
            string draft = rig.Vm.DraftText;
            StringAssert.Contains(draft, "LEFT_STICK_DEADZONE_INNER = 0.2");
            int line = draft.Split("\r\n").ToList().IndexOf("LEFT_STICK_DEADZONE_INNER = 0.2") + 1;

            JsmDiagnosticRow warning = Dormant(rig).Single();
            Assert.AreEqual(line, warning.Line);
            Assert.AreEqual(JsmMarkLevel.Warning, JsmEditorText.LevelOf(warning));
            Assert.AreEqual("Not active right now: the left stick uses separate horizontal and vertical dead zones (Split Axes is on), which takes priority. " +
                "The value is kept and applies again when Split Axes is turned off.", JsmEditorText.Message(warning));
            Assert.IsFalse(JsmEditorText.HasBannedTerm(JsmEditorText.Message(warning)));

            // Off in the app: the same text, no warning.
            rig.Runtime.Edit(running => LeftStickSettings(running)["SeparateAxisDeadZones"] = false);
            rig.Vm.SyncWithApp();
            Assert.AreEqual(draft, rig.Vm.DraftText, "turning Split Axes off writes no line");
            Assert.AreEqual(0, Dormant(rig).Length);

            // On again, with the two sizes equal to the dead zone: the oval is the dead zone's circle, so the line is active.
            rig.Runtime.Edit(running =>
            {
                LeftStickSettings(running)["SeparateAxisDeadZones"] = true;
                LeftStickSettings(running)["DeadZoneX"] = 0.2;
                LeftStickSettings(running)["DeadZoneY"] = 0.2;
            });
            rig.Vm.SyncWithApp();
            Assert.AreEqual(draft, rig.Vm.DraftText);
            Assert.AreEqual(0, Dormant(rig).Length);

            // Different sizes: the warning is back, and editing the sizes changes no line either.
            rig.Runtime.Edit(running => LeftStickSettings(running)["DeadZoneY"] = 0.35);
            rig.Vm.SyncWithApp();
            Assert.AreEqual(draft, rig.Vm.DraftText);
            Assert.AreEqual(line, Dormant(rig).Single().Line);

            // A new value from the text: saved, the sizes untouched, and the summary says it is not active.
            rig.Type(draft.Replace("LEFT_STICK_DEADZONE_INNER = 0.2", "LEFT_STICK_DEADZONE_INNER = 0.25"));
            Assert.AreEqual(1, Dormant(rig).Length);
            JsmApplyOutcome outcome = rig.Vm.Apply(JsmApplyPolicy.Strict);
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            Newtonsoft.Json.Linq.JObject live = LeftStickSettings(rig.Runtime.Running);
            Assert.AreEqual(0.25, (double)live["DeadZone"]);
            Assert.AreEqual(true, (bool)live["SeparateAxisDeadZones"]);
            Assert.AreEqual(0.2, (double)live["DeadZoneX"]);
            Assert.AreEqual(0.35, (double)live["DeadZoneY"]);
            Assert.IsTrue(outcome.Summary.Render().Contains("Left stick: dead zone saved, but not active while Split Axes is on."), outcome.Summary.Render());

            // Split Axes off in the app: the text's value is the one the stick uses, and the warning is gone.
            rig.Runtime.Edit(r => LeftStickSettings(r)["SeparateAxisDeadZones"] = false);
            rig.Vm.SyncWithApp();
            Assert.AreEqual(0, Dormant(rig).Length);
            Assert.AreEqual(0.25, (double)LeftStickSettings(rig.Runtime.Running)["DeadZone"]);
        }

        private static UniversalProfile UiProfile()
        {
            UniversalProfile profile = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2\nGYRO_ON = R\nE = R E\nS = X_A\nUP = SCROLLUP").Model;
            AddUiGyroResidue(profile);
            return profile;
        }

        private static UniversalProfile WithStoredText(string text, string appliedHash)
        {
            UniversalProfile profile = UiProfile();
            JsmProfileTextStore.Write(profile, text, appliedHash);
            return profile;
        }

        private static string Edit(string text, string from, string to)
        {
            Assert.IsTrue(text.Contains(from), "the generated text has '" + from + "':\n" + text);
            return text.Replace(from, to);
        }

        // ---- first open ------------------------------------------------------------------------------

        [TestMethod]
        public void FirstOpen_ShowsGeneratedTextAndTheReport_AndIsNotAChange()
        {
            UniversalProfile profile = UiProfile();
            string before = Text(profile);
            Rig rig = new Rig(profile);

            Assert.AreEqual(JsmExporter.Generate(profile).Text, rig.Vm.DraftText);
            Assert.IsTrue(rig.Vm.IsGeneratedUnsaved);
            Assert.IsFalse(rig.Vm.IsDraftDirty);
            Assert.IsFalse(rig.Vm.HasUnsavedDraft, "just opening the view is not an unsaved change");
            Assert.IsFalse(rig.Vm.HasSomethingToApply);
            Assert.IsFalse(rig.Vm.HasText, "nothing is stored until a save");
            Assert.AreEqual(JsmBannerKind.None, rig.Vm.Banner.Kind);
            Assert.AreEqual("No problems", rig.Vm.StatusText, "generated text is clean");
            Assert.AreEqual("", rig.Vm.UnappliedStatusText);
            Assert.AreEqual(0, rig.Vm.ErrorCount);
            Assert.IsFalse(rig.Vm.CanApply);
            Assert.IsFalse(rig.Vm.CanUndoApply);
            Assert.IsFalse(rig.Vm.CanRevert);
            Assert.AreEqual(0, rig.Runtime.Switches.Count);
            Assert.AreEqual(0, rig.ModelChanges.Count);
            Assert.AreEqual(before, Text(profile));
        }

        [TestMethod]
        public void StoredText_OpensClean()
        {
            string text = "GYRO_SENS = 2\r\n";
            Rig rig = new Rig(WithStoredText(text, JsmProfileTextStore.Hash(text)));
            Assert.IsTrue(rig.Vm.HasText);
            Assert.AreEqual(JsmBannerKind.None, rig.Vm.Banner.Kind);
            Assert.AreEqual("No problems", rig.Vm.StatusText);
        }

        // ---- continuous diagnostics ------------------------------------------------------------------

        [TestMethod]
        public void Typing_UpdatesDiagnosticsAfterTheDebounce_AndNeverTouchesTheRuntime()
        {
            UniversalProfile profile = UiProfile();
            Rig rig = new Rig(profile);
            string running = Text(rig.Runtime.Running);
            string bad = rig.Vm.DraftText + "NOT_A_COMMAND = 1\r\n";

            rig.Vm.DraftText = bad;
            Assert.AreEqual(bad, rig.Session.DraftText, "typing changes the draft at once");
            Assert.AreEqual(0, rig.Vm.ErrorCount, "diagnostics wait for the debounce");
            Assert.IsFalse(rig.Vm.IsAnalysisCurrent);

            rig.Scheduler.Advance(100);
            Assert.AreEqual(0, rig.Vm.ErrorCount);

            // Another keystroke restarts the 150 ms.
            bad += "#";
            rig.Vm.DraftText = bad;
            rig.Scheduler.Advance(100);
            Assert.AreEqual(0, rig.Vm.ErrorCount);
            rig.Scheduler.Advance(49);
            Assert.AreEqual(0, rig.Vm.ErrorCount);
            rig.Scheduler.Advance(1);

            Assert.IsTrue(rig.Vm.IsAnalysisCurrent);
            Assert.AreEqual(1, rig.Vm.ErrorCount);
            Assert.AreEqual(1, rig.Vm.ErrorLineCount);
            JsmDiagnosticRow row = rig.Vm.AllDiagnostics.Single(d => d.IsError);
            Assert.AreEqual(bad.Split('\n').Length - 1, row.Line);
            Assert.AreEqual(1, row.Column);
            Assert.AreEqual(row.Line + ":1", row.Location);
            Assert.AreEqual(JsmMarkLevel.Error, JsmEditorText.LevelOf(row));
            Assert.IsFalse(rig.Vm.CanApply);
            Assert.AreEqual(JsmBannerKind.Errors, rig.Vm.Banner.Kind);

            Assert.AreEqual(0, rig.Runtime.Switches.Count, "diagnostics never switch the runtime");
            Assert.AreEqual(running, Text(rig.Runtime.Running));
            Assert.AreEqual(0, rig.Runtime.LiveReads, "diagnostics never even read the live model");
        }

        [TestMethod]
        public void AnAnalysisOvertakenByALaterKeystroke_IsDropped()
        {
            Rig rig = new Rig(UiProfile());
            rig.Scheduler.RunBackgroundAtOnce = false;
            string first = rig.Vm.DraftText + "NOT_A_COMMAND = 1\r\n";
            string second = rig.Vm.DraftText;

            rig.Vm.DraftText = first;
            rig.Scheduler.Advance(150);
            Assert.AreEqual(1, rig.Scheduler.PendingBackground);
            rig.Vm.DraftText = second + "# typing\r\n";
            rig.Scheduler.Advance(150);
            Assert.AreEqual(2, rig.Scheduler.PendingBackground);

            rig.Scheduler.RunBackground();
            Assert.AreEqual(second + "# typing\r\n", rig.Vm.Analysis.Text);
            Assert.AreEqual(0, rig.Vm.ErrorCount, "the stale analysis of the bad text never shows");
        }

        // ---- status bar --------------------------------------------------------------------------------

        [TestMethod]
        public void StatusBar_SaysNoProblems_ErrorsFirst_ThenWarnings()
        {
            Rig rig = new Rig(UiProfile());
            Assert.AreEqual("No problems", rig.Vm.StatusText);
            Assert.IsTrue(rig.Vm.HasNoProblems && !rig.Vm.HasErrorStatus && !rig.Vm.HasWarningStatus);

            rig.Type("S = R e\r\nGYRO_SENS = 2\r\n");
            Assert.AreEqual("1 warning", rig.Vm.StatusText, "a lower case name is a warning");
            Assert.IsTrue(rig.Vm.HasWarningStatus && !rig.Vm.HasErrorStatus);

            rig.Type("NOT_A_COMMAND = 1\r\nS = R e\r\nGYRO_SENS = 2\r\n");
            Assert.AreEqual("1 error", rig.Vm.StatusText, "warnings are only counted when there are no errors");
            Assert.IsTrue(rig.Vm.HasErrorStatus && !rig.Vm.HasWarningStatus);

            rig.Type("NOT_A_COMMAND = 1\r\nGYRO_SENS = banana\r\nE = A/ B/\r\n");
            Assert.AreEqual("3 errors", rig.Vm.StatusText, "one per line, however many problems a line has");
            Assert.AreEqual(3, rig.Vm.ErrorCount);
        }

        [TestMethod]
        public void StatusBar_ShowsUnappliedChanges_AndTheCaret()
        {
            Rig rig = new Rig(UiProfile());
            Assert.AreEqual("", rig.Vm.UnappliedStatusText);
            Assert.AreEqual("Line 1, column 1", rig.Vm.CaretText);

            rig.Type(rig.Vm.DraftText + "# note\r\n");
            Assert.AreEqual("Unapplied changes", rig.Vm.UnappliedStatusText);
            rig.Vm.SetCaret(12, 5);
            Assert.AreEqual("Line 12, column 5", rig.Vm.CaretText);

            rig.Vm.ApplyCommand.Execute(null);
            Assert.AreEqual("", rig.Vm.UnappliedStatusText);

            string stored = "GYRO_SENS = 3\r\n";
            Rig loaded = new Rig(WithStoredText(stored, JsmProfileTextStore.Hash("GYRO_SENS = 1\r\n")));
            Assert.AreEqual("Unapplied changes", loaded.Vm.UnappliedStatusText, "saved text that was never applied");
        }

        // A value the app limits is a warning, from the merge onto the profile.
        [TestMethod]
        public void StatusBar_CountsTheWarningsOfTheMerge()
        {
            Rig rig = new Rig(UiProfile());
            rig.Type(Edit(rig.Vm.DraftText, "GYRO_SENS = 2", "GYRO_SENS = 150"));
            Assert.AreEqual("1 warning", rig.Vm.StatusText);
            int line = rig.Vm.DraftText.Split('\n').ToList().FindIndex(l => l.StartsWith("GYRO_SENS")) + 1;
            JsmHoverInfo hover = rig.Vm.Hover(line, 1);
            Assert.AreEqual("Applied as 100: this is the highest value the app allows.", hover.Problems.Single().Text);
            Assert.AreEqual(JsmMarkLevel.Warning, hover.Problems.Single().Level);
            StringAssert.StartsWith(hover.Details, "Details: JSM0203");

            // The amber underline goes under the value that was limited.
            JsmDiagnosticRow warning = rig.Vm.AllDiagnostics.Single(row => JsmEditorText.LevelOf(row) == JsmMarkLevel.Warning);
            Assert.AreEqual(line, warning.Line);
            Assert.AreEqual("GYRO_SENS = ".Length + 1, warning.Column, "starts at the value");
            Assert.AreEqual("150".Length, warning.SpanLength, "covers the value");
        }

        // ---- going to errors ---------------------------------------------------------------------------

        private const string ThreeErrors = "GYRO_SENS = 2\r\nNOT_A_COMMAND = 1\r\n# fine\r\nGYRO_SENS = banana\r\nE = R\r\nFOO = 2\r\n";

        [TestMethod]
        public void F8_GoesToTheNextError_AndWrapsAround()
        {
            Rig rig = new Rig(UiProfile());
            List<int> visited = new List<int>();
            rig.Vm.NavigationRequested += (sender, e) => visited.Add(e.Line);
            rig.Type(ThreeErrors);
            CollectionAssert.AreEqual(new[] { 2, 4, 6 }, rig.Vm.Analysis.ErrorStops.Select(stop => stop.Line).ToArray());

            rig.Vm.SetCaret(1, 1);
            for (int i = 0; i < 4; i++) rig.Vm.NextErrorCommand.Execute(null);
            CollectionAssert.AreEqual(new[] { 2, 4, 6, 2 }, visited, "F8 from line 1");

            visited.Clear();
            rig.Vm.SetCaret(5, 3);
            rig.Vm.NextErrorCommand.Execute(null);
            Assert.AreEqual(6, visited.Single(), "F8 from between two errors goes to the one below");

            visited.Clear();
            rig.Vm.SetCaret(5, 3);
            for (int i = 0; i < 4; i++) rig.Vm.PreviousErrorCommand.Execute(null);
            CollectionAssert.AreEqual(new[] { 4, 2, 6, 4 }, visited, "Shift+F8 goes up and wraps to the last");
        }

        [TestMethod]
        public void TheErrorCount_GoesToTheFirstError_ThenTheNextOnEveryClick()
        {
            Rig rig = new Rig(UiProfile());
            List<(int, int)> visited = new List<(int, int)>();
            rig.Vm.NavigationRequested += (sender, e) => visited.Add((e.Line, e.Column));
            rig.Type(ThreeErrors);
            rig.Vm.SetCaret(5, 1);

            for (int i = 0; i < 4; i++) rig.Vm.GoToErrorFromStatusCommand.Execute(null);
            CollectionAssert.AreEqual(new[] { (2, 1), (4, 13), (6, 1), (2, 1) }, visited, "first error whatever the caret, then the next");
            Assert.AreEqual("Line 2, column 1", rig.Vm.CaretText, "the caret follows");

            visited.Clear();
            rig.Type(ThreeErrors + "BAR = 1\r\n");
            rig.Vm.GoToErrorFromStatusCommand.Execute(null);
            Assert.AreEqual((2, 1), visited.Single(), "a new analysis starts from the first error again");

            rig.Type("GYRO_SENS = 2\r\n");
            Assert.IsFalse(rig.Vm.GoToErrorFromStatusCommand.CanExecute(null), "no errors, nothing to go to");
            Assert.IsFalse(rig.Vm.NextErrorCommand.CanExecute(null));
        }

        // ---- apply policy ------------------------------------------------------------------------------

        [TestMethod]
        public void Apply_Strict_RefusesErrors_AndChangesNothing()
        {
            Rig rig = new Rig(UiProfile());
            Snapshot before = null;
            rig.Type(Edit(rig.Vm.DraftText, "GYRO_SENS = 2", "GYRO_SENS = 3") + "NOT_A_COMMAND = 1\r\n");
            before = new Snapshot(rig.Session, rig.Runtime);

            JsmApplyOutcome outcome = rig.Vm.Apply(JsmApplyPolicy.Strict);
            Assert.AreEqual(JsmApplyStatus.Rejected, outcome.Status);
            before.AssertUnchanged(rig.Session, rig.Runtime, "strict apply with an error");
            Assert.AreEqual(0, rig.ModelChanges.Count);
            Assert.AreEqual(JsmBannerKind.Errors, rig.Vm.Banner.Kind);
            Assert.AreEqual("1 error. Your running setup is unchanged since 09:30.", rig.Vm.Banner.Text);
            Assert.IsFalse(rig.Vm.Banner.CanDismiss);

            // Ctrl+Enter straight after a keystroke: Apply parses the draft itself, stale diagnostics or not.
            rig.Vm.DraftText = rig.Vm.DraftText + "ALSO_BAD = 2\r\n";
            Assert.AreEqual(JsmApplyStatus.Rejected, rig.Vm.Apply(JsmApplyPolicy.Strict).Status);
            Assert.AreEqual(0, rig.Runtime.Switches.Count);
        }

        [TestMethod]
        public void Apply_SkippingInvalidLines_AppliesTheRest()
        {
            Rig rig = new Rig(UiProfile());
            rig.Type(Edit(rig.Vm.DraftText, "GYRO_SENS = 2", "GYRO_SENS = 3") + "NOT_A_COMMAND = 1\r\n");
            Assert.IsTrue(rig.Vm.CanApplySkippingInvalid);
            Assert.AreEqual("Apply, skipping 1 invalid line", rig.Vm.ApplySkippingInvalidLabel);

            JsmApplyOutcome outcome = rig.Vm.Apply(JsmApplyPolicy.SkipInvalidLines);
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            Assert.IsTrue(outcome.ModelChanged);
            Assert.AreEqual(1, rig.Runtime.Switches.Count);
            Assert.AreEqual(1, rig.ModelChanges.Count);
            Assert.AreEqual(JsmBannerKind.Applied, rig.Vm.Banner.Kind, "the result of the Apply first");
            Assert.AreEqual("Applied. 1 setting changed. 1 line with an error was left out.", rig.Vm.Banner.Text);

            rig.Scheduler.Advance(JsmEditorViewModel.AppliedBannerTime);
            Assert.AreEqual(JsmBannerKind.Errors, rig.Vm.Banner.Kind, "then the error line that is still there");
            rig.Vm.DismissBanner();
            Assert.AreEqual(JsmBannerKind.Errors, rig.Vm.Banner.Kind, "an error banner cannot be dismissed");
        }

        [TestMethod]
        public void Apply_ValidChange_SwitchesOnce_ShowsTheSummary_AndUndoRestoresEverything()
        {
            UniversalProfile profile = UiProfile();
            Rig rig = new Rig(profile);
            string generated = rig.Vm.DraftText;
            string running = Text(rig.Runtime.Running);
            rig.Type(Edit(generated, "GYRO_SENS = 2", "GYRO_SENS = 3"));
            Assert.AreEqual(JsmBannerKind.None, rig.Vm.Banner.Kind, "typing shows no banner: the status bar says it");
            Assert.AreEqual("Unapplied changes", rig.Vm.UnappliedStatusText);
            Assert.IsTrue(rig.Vm.CanRevert);

            rig.Scheduler.Advance(TimeSpan.FromMinutes(5));
            JsmApplyOutcome outcome = rig.Vm.Apply(JsmApplyPolicy.Strict);
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            Assert.AreEqual(1, rig.Runtime.Switches.Count);
            CollectionAssert.AreEqual(new[] { outcome }, rig.ModelChanges);
            Assert.AreEqual(JsmBannerKind.Applied, rig.Vm.Banner.Kind);
            Assert.AreEqual("Applied. 1 setting changed.", rig.Vm.Banner.Text);
            Assert.IsTrue(rig.Vm.Banner.ShowsUndoApply && rig.Vm.Banner.CanDismiss && rig.Vm.Banner.IsSuccess);
            Assert.AreSame(outcome.Summary, rig.Vm.LastSummary);
            StringAssert.Contains(JsmEditorViewModel.ApplyToolTip, "Changes made on the other pages are written into the text first, so Apply keeps them");
            Assert.IsTrue(rig.Vm.CanUndoApply);
            Assert.IsFalse(rig.Vm.IsDraftDirty);
            Assert.AreEqual("09:35", rig.Vm.RunningSinceText, "the running config dates from the Apply");

            JsmApplyOutcome undo = rig.Vm.UndoApply();
            Assert.AreEqual(JsmApplyStatus.Undone, undo.Status);
            Assert.AreEqual(2, rig.ModelChanges.Count);
            Assert.AreEqual(generated, rig.Vm.DraftText);
            Assert.AreEqual(running, Text(rig.Runtime.Running));
            Assert.IsNull(rig.Vm.LastSummary);
            Assert.AreEqual(JsmBannerKind.Notice, rig.Vm.Banner.Kind);
            Assert.AreEqual("Apply undone.", rig.Vm.Banner.Text);
            Assert.IsFalse(rig.Vm.CanUndoApply);
        }

        [TestMethod]
        public void Apply_ThatChangesNothing_DoesNotSwitchOrRaiseModelChanged()
        {
            Rig rig = new Rig(UiProfile());
            JsmApplyOutcome outcome = rig.Vm.Apply(JsmApplyPolicy.Strict);
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            Assert.IsFalse(outcome.ModelChanged);
            Assert.AreEqual(0, rig.Runtime.Switches.Count);
            Assert.AreEqual(0, rig.ModelChanges.Count);
            Assert.AreEqual("Applied. Nothing changed.", rig.Vm.Banner.Text);
            Assert.IsFalse(rig.Vm.Banner.ShowsUndoApply, "nothing to undo");
            Assert.AreEqual("09:30", rig.Vm.RunningSinceText);
        }

        [TestMethod]
        public void Apply_NeedingConfirmation_AsksWithTheResets_AndOnlyAppliesWhenConfirmed()
        {
            UniversalProfile profile = JsmRemovedLineTests.Rich(JsmMergeTestKit.Baseline());
            Rig rig = new Rig(profile);
            rig.Type(string.Empty);
            Snapshot before = new Snapshot(rig.Session, rig.Runtime);

            rig.Dialogs.ConfirmResetsAnswer = false;
            JsmApplyOutcome declined = rig.Vm.Apply(JsmApplyPolicy.Strict);
            Assert.AreEqual(JsmApplyStatus.NeedsConfirmation, declined.Status);
            Assert.AreEqual(1, rig.Dialogs.ResetQuestions.Count);
            CollectionAssert.AreEqual(declined.Summary.ResetBecauseLineGone.ToList(), rig.Dialogs.ResetQuestions[0].ToList());
            Assert.IsTrue(rig.Dialogs.ResetQuestions[0].Count > JsmApplyCoordinator.ConfirmResetsAbove);
            before.AssertUnchanged(rig.Session, rig.Runtime, "declined");
            Assert.AreEqual(0, rig.ModelChanges.Count);
            Assert.AreEqual("Apply cancelled. Nothing was changed.", rig.Vm.Banner.Text);

            rig.Dialogs.ConfirmResetsAnswer = true;
            JsmApplyOutcome confirmed = rig.Vm.Apply(JsmApplyPolicy.Strict);
            Assert.AreEqual(JsmApplyStatus.Applied, confirmed.Status, confirmed.Message);
            Assert.AreEqual(2, rig.Dialogs.ResetQuestions.Count);
            Assert.AreEqual(1, rig.Runtime.Switches.Count);
            Assert.AreEqual(1, rig.ModelChanges.Count);
            StringAssert.Matches(rig.Vm.Banner.Text, new System.Text.RegularExpressions.Regex(@"\b" + confirmed.Summary.ResetBecauseLineGone.Count +
                @"( settings)? reset to JoyShockMapper defaults because their lines were removed\.$"));
            StringAssert.StartsWith(rig.Vm.Banner.Text, "Applied. ");
        }

        [TestMethod]
        public void Apply_ThatFails_ShowsADismissibleFailure_AndChangesNothing()
        {
            Rig rig = new Rig(UiProfile());
            rig.Type(Edit(rig.Vm.DraftText, "GYRO_SENS = 2", "GYRO_SENS = 3"));
            rig.Runtime.Throw = new InvalidOperationException("controller gone");
            Snapshot before = new Snapshot(rig.Session, rig.Runtime);

            JsmApplyOutcome outcome = rig.Vm.Apply(JsmApplyPolicy.Strict);
            Assert.AreEqual(JsmApplyStatus.Failed, outcome.Status);
            before.AssertUnchanged(rig.Session, rig.Runtime, "failed switch");
            Assert.AreEqual(JsmBannerKind.ApplyFailed, rig.Vm.Banner.Kind);
            Assert.IsTrue(rig.Vm.Banner.IsDanger && rig.Vm.Banner.CanDismiss);
            StringAssert.Contains(rig.Vm.Banner.Text, "controller gone");
            rig.Scheduler.Advance(TimeSpan.FromMinutes(1));
            Assert.AreEqual(JsmBannerKind.ApplyFailed, rig.Vm.Banner.Kind, "a failure stays until it is closed");
            rig.Vm.DismissBanner();
            Assert.AreEqual(JsmBannerKind.None, rig.Vm.Banner.Kind);
        }

        // ---- banners -------------------------------------------------------------------------------

        [TestMethod]
        public void Banners_ShowOneAtATime()
        {
            string stored = "GYRO_SENS = 2\r\nE = R E\r\n";
            Rig rig = new Rig(WithStoredText(stored, JsmProfileTextStore.Hash("an older text")));
            Assert.AreEqual(JsmBannerKind.UnappliedAfterLoad, rig.Vm.Banner.Kind);
            Assert.AreEqual("This profile's saved text has changes that are not running yet. Press Apply to use them.", rig.Vm.Banner.Text);
            Assert.IsTrue(rig.Vm.Banner.IsInfo && rig.Vm.Banner.CanDismiss);

            rig.Type(stored + "S = SPACE\r\nNOT_A_COMMAND = 1\r\n");
            Assert.AreEqual(JsmBannerKind.Errors, rig.Vm.Banner.Kind, "errors beat saved text that was never applied");
            Assert.IsTrue(rig.Vm.Banner.IsDanger);

            rig.Vm.Revert();
            Assert.AreEqual(stored, rig.Vm.DraftText);
            Assert.AreEqual(JsmBannerKind.Notice, rig.Vm.Banner.Kind, "revert says so");
            rig.Scheduler.Advance(JsmEditorViewModel.NoticeBannerTime);
            Assert.AreEqual(JsmBannerKind.UnappliedAfterLoad, rig.Vm.Banner.Kind, "then the saved text again");
            rig.Vm.DismissBanner();
            Assert.AreEqual(JsmBannerKind.None, rig.Vm.Banner.Kind, "dismissed");

            rig.Type(stored + "S = SPACE\r\n");
            Assert.AreEqual(JsmBannerKind.None, rig.Vm.Banner.Kind, "no banner while typing");
            Assert.AreEqual(JsmApplyStatus.Applied, rig.Vm.Apply(JsmApplyPolicy.Strict).Status);
            Assert.AreEqual(JsmBannerKind.Applied, rig.Vm.Banner.Kind);

            rig.Type(stored);
            Assert.AreEqual(JsmBannerKind.None, rig.Vm.Banner.Kind, "typing clears the result of the last Apply");
        }

        [TestMethod]
        public void Banners_Fade_UnlessThePointerIsOverThem()
        {
            Rig rig = new Rig(UiProfile());
            rig.Type(Edit(rig.Vm.DraftText, "GYRO_SENS = 2", "GYRO_SENS = 3"));
            rig.Vm.ApplyCommand.Execute(null);
            rig.Scheduler.Advance(JsmEditorViewModel.AppliedBannerTime - TimeSpan.FromMilliseconds(1));
            Assert.AreEqual(JsmBannerKind.Applied, rig.Vm.Banner.Kind, "still there just before 8 seconds");
            rig.Scheduler.Advance(1);
            Assert.AreEqual(JsmBannerKind.None, rig.Vm.Banner.Kind, "gone after 8 seconds");

            rig.Vm.UndoApplyCommand.Execute(null);
            Assert.AreEqual("Apply undone.", rig.Vm.Banner.Text);
            rig.Vm.IsBannerHovered = true;
            rig.Scheduler.Advance(TimeSpan.FromSeconds(30));
            Assert.AreEqual(JsmBannerKind.Notice, rig.Vm.Banner.Kind, "kept while the pointer is over it");
            rig.Vm.IsBannerHovered = false;
            rig.Scheduler.Advance(JsmEditorViewModel.BannerTimeAfterHover);
            Assert.AreEqual(JsmBannerKind.None, rig.Vm.Banner.Kind, "fades once the pointer leaves");
        }

        [TestMethod]
        public void Banners_AppliedText_SaysWhatChangedAndWhatWasReset()
        {
            Assert.AreEqual("Applied. Nothing changed.", JsmEditorViewModel.AppliedText(null));

            Rig rig = new Rig(UiProfile());
            string generated = rig.Vm.DraftText;
            rig.Type(Edit(Edit(generated, "GYRO_SENS = 2", "GYRO_SENS = 3"), "S = X_A\r\n", "S = Q\r\n"));
            rig.Vm.ApplyCommand.Execute(null);
            Assert.AreEqual("Applied. 2 settings changed.", rig.Vm.Banner.Text);

            rig.Type(Edit(Edit(rig.Vm.DraftText, "GYRO_SENS = 3", "GYRO_SENS = 4"), "S = Q\r\n", ""));
            rig.Vm.ApplyCommand.Execute(null);
            Assert.AreEqual("Applied. 1 setting changed and 1 reset to JoyShockMapper defaults because their lines were removed.", rig.Vm.Banner.Text);
            Assert.IsTrue(rig.Vm.Banner.ShowsUndoApply);
        }

        [TestMethod]
        public void UnappliedAfterLoad_IsShown_ButIsNotAnUnsavedChange()
        {
            string stored = "GYRO_SENS = 2\r\n";
            Rig rig = new Rig(WithStoredText(stored, JsmProfileTextStore.Hash("GYRO_SENS = 1\r\n")));
            Assert.IsTrue(rig.Vm.HasUnappliedChanges);
            Assert.IsTrue(rig.Vm.HasSomethingToApply);
            Assert.IsFalse(rig.Vm.HasUnsavedDraft);
            Assert.IsFalse(rig.Vm.IsDraftDirty);
            Assert.AreEqual(0, rig.Runtime.Switches.Count, "nothing is applied automatically");
        }

        [TestMethod]
        public void ScopeNotice_WhenTheClassicEditorShowsAnotherSetOrLayer()
        {
            Rig rig = new Rig(UiProfile());
            Assert.IsFalse(rig.Vm.HasScopeNotice);
            rig.Vm.SetOpenScope(1, 0);
            Assert.AreEqual("This text sets up the first action set and its default layer only.", rig.Vm.ScopeNotice);
            rig.Vm.SetOpenScope(0, 2);
            Assert.IsTrue(rig.Vm.HasScopeNotice);
            rig.Vm.SetOpenScope(0, 0);
            Assert.IsFalse(rig.Vm.HasScopeNotice);
        }

        // ---- dirty integration ---------------------------------------------------------------------

        [TestMethod]
        public void UnsavedDraft_FollowsTheTextLastSaved()
        {
            Rig rig = new Rig(UiProfile());
            string generated = rig.Vm.DraftText;
            int states = rig.StateChanges;

            rig.Vm.DraftText = generated + "# note\r\n";
            Assert.IsTrue(rig.Vm.HasUnsavedDraft);
            Assert.IsTrue(rig.StateChanges > states, "the host hears about it");
            rig.Vm.DraftText = generated;
            Assert.IsFalse(rig.Vm.HasUnsavedDraft, "typing it back is not a change");

            rig.Vm.DraftText = generated + "NOT_A_COMMAND = 1\r\n";
            UniversalProfile saved = UiProfile();
            rig.Session.StampInto(saved);
            rig.Vm.MarkSaved(rig.Session.DraftText);
            Assert.IsFalse(rig.Vm.HasUnsavedDraft, "a saved draft is not unsaved");
            Assert.IsTrue(rig.Vm.IsDraftDirty, "but it is still not applied");
            Assert.IsTrue(rig.Vm.HasText);
            Assert.IsFalse(rig.Vm.IsGeneratedUnsaved);
            Assert.AreEqual(generated + "NOT_A_COMMAND = 1\r\n", JsmProfileTextStore.Read(saved).Text);
        }

        // The nav entry before and after the view opens: the host uses HasUnappliedText on the loaded
        // file until there is a view model, so both must agree.
        [TestMethod]
        public void NavMarker_AgreesBeforeAndAfterTheViewOpens()
        {
            const string valid = "GYRO_SENS = 3\r\n";
            const string invalid = "NOT_A_COMMAND = 1\r\n";
            var cases = new[]
            {
                (Profile: UiProfile(), HasText: false, Pending: false),
                (Profile: WithStoredText(valid, JsmProfileTextStore.Hash(valid)), HasText: true, Pending: false),
                (Profile: WithStoredText(valid, "sha256:old"), HasText: true, Pending: true),
                (Profile: WithStoredText(invalid, "sha256:old"), HasText: true, Pending: false),
            };

            foreach (var c in cases)
            {
                JsmStoredText stored = JsmProfileTextStore.Read(c.Profile);
                Assert.AreEqual(c.Pending, JsmProfileSession.HasUnappliedText(stored), stored.ToString());
                Rig rig = new Rig(c.Profile);
                Assert.AreEqual(c.HasText, rig.Vm.HasText);
                Assert.AreEqual(c.Pending, rig.Vm.HasSomethingToApply, stored.ToString());
                Assert.AreEqual(rig.Session.HasUnappliedChanges, JsmProfileSession.HasUnappliedText(stored));
            }

            Assert.IsFalse(JsmProfileSession.HasUnappliedText(null));
        }

        // The nav entry is "JSM Editor" with a dot only while some of the text is not running.
        [TestMethod]
        public void NavMarker_IsADotOnlyForUnappliedChanges()
        {
            Assert.AreEqual("JSM Editor", JsmNavMarker.Title);
            Assert.IsFalse(JsmNavMarker.ShowsDot(false));
            Assert.IsTrue(JsmNavMarker.ShowsDot(true));
            Assert.IsNull(JsmNavMarker.ToolTip(false));
            StringAssert.Contains(JsmNavMarker.ToolTip(true), "not applied");
            Assert.AreEqual("JSM Editor", JsmNavMarker.AutomationName(false));
            Assert.AreEqual("JSM Editor, unapplied changes", JsmNavMarker.AutomationName(true));

            Rig rig = new Rig(UiProfile());
            Assert.IsFalse(rig.Vm.HasSomethingToApply, "a freshly generated text has no dot");
            rig.Type(rig.Vm.DraftText + "# note\r\n");
            Assert.IsTrue(rig.Vm.HasSomethingToApply);
            rig.Vm.ApplyCommand.Execute(null);
            Assert.IsFalse(rig.Vm.HasSomethingToApply, "applied: the dot goes");
        }

        // What the host sets ExternalDirty from: a typed draft or a model the text changed, never
        // the generated text on its own.
        [TestMethod]
        public void UnsavedChanges_CountAModelTheTextChanged_UntilTheNextSave()
        {
            Rig rig = new Rig(UiProfile());
            string generated = rig.Vm.DraftText;
            Assert.IsTrue(rig.Vm.IsGeneratedUnsaved);
            Assert.IsFalse(rig.Vm.HasUnsavedChanges, "generated text alone is not a change");

            rig.Vm.Apply(JsmApplyPolicy.Strict);
            Assert.IsFalse(rig.Vm.HasUnsavedModelChange, "an Apply that changes nothing is not a change");
            Assert.IsFalse(rig.Vm.HasUnsavedChanges);

            rig.Type(Edit(generated, "GYRO_SENS = 2", "GYRO_SENS = 3"));
            Assert.IsTrue(rig.Vm.HasUnsavedChanges, "the typed draft");
            Assert.AreEqual(JsmApplyStatus.Applied, rig.Vm.Apply(JsmApplyPolicy.Strict).Status);
            Assert.IsTrue(rig.Vm.HasUnsavedModelChange);
            rig.Vm.MarkSaved(rig.Vm.DraftText);
            Assert.IsFalse(rig.Vm.HasUnsavedModelChange);
            Assert.IsFalse(rig.Vm.HasUnsavedChanges);

            Assert.AreEqual(JsmApplyStatus.Undone, rig.Vm.UndoApply().Status);
            Assert.IsTrue(rig.Vm.HasUnsavedModelChange, "Undo apply changed the model again");
            Assert.IsTrue(rig.Vm.HasUnsavedChanges);
        }

        [TestMethod]
        public void Save_WithNothingApplied_IsTheClassicProjection_PlusOnlyTheJsmNode()
        {
            Rig rig = new Rig(UiProfile());
            UniversalProfile projected = UiProfile();
            string projectedText = Text(projected);
            int projections = 0;

            UniversalProfile saved = rig.Vm.BuildProfileToSave(false, "renamed", () => { projections++; return projected; });
            Assert.AreEqual(1, projections);
            Assert.AreSame(projected, saved);
            Assert.AreEqual(rig.Vm.DraftText, JsmProfileTextStore.Read(saved).Text);
            Assert.AreEqual(JsmProfileTextStore.Hash(rig.Vm.DraftText), JsmProfileTextStore.Read(saved).AppliedTextHash);
            saved.ExtensionData.Remove("jsm");
            Assert.AreEqual(projectedText, Text(saved), "nothing but ExtensionData[\"jsm\"] differs from the classic save");
            Assert.IsFalse(rig.Vm.IsGeneratedUnsaved);
        }

        [TestMethod]
        public void Save_AfterAnApply_WithoutClassicEdits_WritesTheAppliedModelExactly()
        {
            Rig rig = new Rig(UiProfile());
            rig.Type(Edit(rig.Vm.DraftText, "GYRO_SENS = 2", "GYRO_SENS = 3"));
            Assert.IsTrue(rig.Vm.Apply(JsmApplyPolicy.Strict).ModelChanged);

            UniversalProfile saved = rig.Vm.BuildProfileToSave(false, "renamed", () => throw new AssertFailedException("the projector is not used"));
            Assert.AreNotSame(rig.Session.Baseline, saved, "the session keeps its own model");
            Assert.AreEqual("renamed", saved.DisplayName, "a rename since the Apply is kept");
            saved.DisplayName = rig.Session.Baseline.DisplayName;
            UniversalProfile stamped = rig.Session.Baseline.Clone();
            rig.Session.StampInto(stamped);
            Assert.AreEqual(Text(stamped), Text(saved));
            UniversalProfile model = saved.Clone();
            model.ExtensionData.Remove("jsm");
            Assert.IsTrue(Equivalent(rig.Runtime.Running, model), "what is saved is what is running");
            Assert.AreEqual(rig.Session.AppliedTextHash, JsmProfileTextStore.Read(saved).AppliedTextHash);

            UniversalProfile projected = UiProfile();
            Assert.AreSame(projected, rig.Vm.BuildProfileToSave(true, null, () => projected), "classic edits since: the projection");

            rig.Vm.MarkSaved(rig.Vm.DraftText);
            Assert.AreSame(projected, rig.Vm.BuildProfileToSave(false, null, () => projected), "once saved: the projection");
        }

        // Untouched generated text is generated again from the model being saved (classic edits made
        // after the view opened included), and the editor shows it with nothing left unsaved.
        [TestMethod]
        public void Save_OfUntouchedGeneratedText_ShowsTheTextOfTheSavedModel()
        {
            Rig rig = new Rig(UiProfile());
            StringAssert.Contains(rig.Vm.DraftText, "GYRO_SENS = 2\r\n");
            UniversalProfile projected = UiProfile();
            Newtonsoft.Json.Linq.JToken settings = JsmMergeTestKit.PayloadOf(projected, DS4MapperTest.Universal.UniversalInputId.Gyroscope)["Settings"];
            settings["Sensitivity"] = 3.5;
            settings["VerticalSensitivity"] = 3.5;

            UniversalProfile saved = rig.Vm.BuildProfileToSave(true, null, () => projected);
            rig.Vm.MarkSaved(rig.Vm.DraftText);
            StringAssert.Contains(JsmProfileTextStore.Read(saved).Text, "GYRO_SENS = 3.5\r\n");
            Assert.AreEqual(JsmProfileTextStore.Read(saved).Text, rig.Vm.DraftText);
            Assert.IsTrue(rig.Vm.IsAnalysisCurrent);
            Assert.IsFalse(rig.Vm.HasUnsavedChanges);
            Assert.IsFalse(rig.Vm.HasSomethingToApply);
            Assert.IsTrue(rig.Vm.HasText);

            Rig broken = new Rig(UiProfile());
            string generated = broken.Vm.DraftText;
            UniversalProfile unreadable = UiProfile();
            unreadable.Bindings.Add(new UniversalProfileBinding
            {
                Input = DS4MapperTest.Universal.UniversalInputId.FaceButtonWest,
                ValueKind = DS4MapperTest.Universal.UniversalInputValueKind.DigitalButton,
                Action = 999,
            });
            UniversalProfile notStored = broken.Vm.BuildProfileToSave(true, null, () => unreadable);
            broken.Vm.MarkSaved(broken.Vm.DraftText);
            Assert.IsFalse(JsmProfileTextStore.Read(notStored).HasText);
            Assert.AreEqual(generated, broken.Vm.DraftText);
            StringAssert.Contains(broken.Session.Report.Render(), "was not stored");
            Assert.IsFalse(broken.Vm.HasUnsavedChanges);
            Assert.IsFalse(broken.Vm.HasText);
        }

        [TestMethod]
        public void Save_WithAnInvalidOrUnappliedDraft_StoresTheDraftOnly()
        {
            Rig rig = new Rig(UiProfile());
            string appliedHash = rig.Session.AppliedTextHash;
            string bad = rig.Vm.DraftText + "NOT_A_COMMAND = 1\r\n";
            rig.Type(bad);
            Assert.AreEqual(JsmApplyStatus.Rejected, rig.Vm.Apply(JsmApplyPolicy.Strict).Status);

            UniversalProfile projected = UiProfile();
            string projectedText = Text(projected);
            UniversalProfile saved = rig.Vm.BuildProfileToSave(false, null, () => projected);
            Assert.AreEqual(bad, JsmProfileTextStore.Read(saved).Text);
            Assert.AreEqual(appliedHash, JsmProfileTextStore.Read(saved).AppliedTextHash, "the applied hash is not replaced");
            saved.ExtensionData.Remove("jsm");
            Assert.AreEqual(projectedText, Text(saved), "the model is not replaced");
        }

        // ---- import and export -------------------------------------------------------------------

        private const string Mixed = "# café “quoted” €\r\nGYRO_SENS = 2\nE = R E   \r\n\tS = X_A\r";

        private static IEnumerable<(string Name, byte[] Bytes)> EncodedFiles()
        {
            yield return ("UTF-8", new UTF8Encoding(false).GetBytes(Mixed));
            yield return ("UTF-8 BOM", new byte[] { 0xEF, 0xBB, 0xBF }.Concat(new UTF8Encoding(false).GetBytes(Mixed)).ToArray());
            yield return ("UTF-16 LE BOM", new byte[] { 0xFF, 0xFE }.Concat(new UnicodeEncoding(false, false).GetBytes(Mixed)).ToArray());
            yield return ("UTF-16 BE BOM", new byte[] { 0xFE, 0xFF }.Concat(new UnicodeEncoding(true, false).GetBytes(Mixed)).ToArray());
            yield return ("Windows-1252", CodePagesEncodingProvider.Instance.GetEncoding(1252).GetBytes(Mixed));
        }

        [TestMethod]
        public void Import_DecodesEveryEncoding_KeepsTheTextExactly_AndAppliesNothing()
        {
            byte[] cp1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252).GetBytes(Mixed);
            Assert.IsTrue(cp1252.Contains((byte)0x80) && cp1252.Contains((byte)0x93) && cp1252.Contains((byte)0xE9), "the case covers real 1252 bytes");

            using TempDir temp = new TempDir();
            foreach ((string name, byte[] bytes) in EncodedFiles())
            {
                Rig rig = new Rig(UiProfile());
                string path = Path.Combine(temp.Path, name + ".txt");
                File.WriteAllBytes(path, bytes);
                rig.Dialogs.ImportPath = path;

                Assert.IsTrue(rig.Vm.Import(), name);
                Assert.AreEqual(Mixed, rig.Vm.DraftText, name);
                Assert.AreEqual(0, rig.Dialogs.ReplaceQuestions, name + ": a clean draft is replaced without asking");
                Assert.AreEqual(0, rig.Runtime.Switches.Count, name + ": import never applies");
                Assert.IsTrue(rig.Vm.IsDraftDirty, name);
                StringAssert.Contains(rig.Vm.Banner.Text, name.Replace(" BOM", " (BOM)").Replace("UTF-16 LE (BOM)", "UTF-16 LE (BOM)"), name);
                Assert.AreEqual(Mixed, JsmTextFile.Decode(bytes), name);
            }

            Assert.AreEqual(string.Empty, JsmTextFile.Decode(new byte[0]));
            Assert.AreEqual(string.Empty, JsmTextFile.Decode(new byte[] { 0xEF, 0xBB, 0xBF }));
            Assert.AreEqual("﻿A", JsmTextFile.Decode(new byte[] { 0xEF, 0xBB, 0xBF, 0xEF, 0xBB, 0xBF, (byte)'A' }), "only the first BOM is dropped");
        }

        [TestMethod]
        public void Import_OverAnUnappliedDraft_AsksFirst()
        {
            using TempDir temp = new TempDir();
            string path = Path.Combine(temp.Path, "in.txt");
            File.WriteAllText(path, "GYRO_SENS = 4\r\n");
            Rig rig = new Rig(UiProfile());
            string typed = rig.Vm.DraftText + "# mine\r\n";
            rig.Vm.DraftText = typed;
            rig.Dialogs.ImportPath = path;

            rig.Dialogs.ReplaceDraftAnswer = false;
            Assert.IsFalse(rig.Vm.Import());
            Assert.AreEqual(typed, rig.Vm.DraftText);
            Assert.AreEqual(1, rig.Dialogs.ReplaceQuestions);

            rig.Dialogs.ReplaceDraftAnswer = true;
            Assert.IsTrue(rig.Vm.Import());
            Assert.AreEqual("GYRO_SENS = 4\r\n", rig.Vm.DraftText);
            Assert.AreEqual(0, rig.Runtime.Switches.Count);

            rig.Dialogs.ImportPath = null;
            Assert.IsFalse(rig.Vm.Import(), "cancelled");
            rig.Dialogs.ImportPath = Path.Combine(temp.Path, "missing.txt");
            Assert.IsFalse(rig.Vm.Import());
            Assert.AreEqual(1, rig.Dialogs.Errors.Count);
        }

        [TestMethod]
        public void Export_WritesTheDraftByteForByte_WithoutABom_AndLeavesTheProfileAlone()
        {
            using TempDir temp = new TempDir();
            string stored = "GYRO_SENS = 2\r\n";
            UniversalProfile profile = WithStoredText(stored, JsmProfileTextStore.Hash(stored));
            Rig rig = new Rig(profile);
            rig.Vm.ExportFileName = "My profile.txt";
            rig.Vm.DraftText = Mixed;

            string path = Path.Combine(temp.Path, "out.txt");
            rig.Dialogs.ExportPath = path;
            Assert.IsTrue(rig.Vm.Export());
            Assert.AreEqual("My profile.txt", rig.Dialogs.SuggestedExportName);
            CollectionAssert.AreEqual(new UTF8Encoding(false).GetBytes(Mixed), File.ReadAllBytes(path));
            Assert.AreEqual(Mixed, JsmTextFile.Decode(File.ReadAllBytes(path)), "export then import is the identity");
            Assert.AreEqual(stored, JsmProfileTextStore.Read(profile).Text, "the stored text is not touched");
            Assert.AreEqual(stored, rig.Session.AppliedText);
            Assert.AreEqual(0, rig.Runtime.Switches.Count);
        }

        // ---- auto apply ------------------------------------------------------------------------------

        [TestMethod]
        public void AutoApply_IsOffByDefault_InTheAppSettings()
        {
            AppSettingsStore store = new AppSettingsStore();
            Assert.IsFalse(store.JsmAutoApply);
            string json = JsonConvert.SerializeObject(new AppSettingsSerializer(store));
            StringAssert.Contains(json, "\"JsmAutoApply\":false");

            AppSettingsStore loaded = new AppSettingsStore();
            JsonConvert.PopulateObject(json.Replace("\"JsmAutoApply\":false", "\"JsmAutoApply\":true"), new AppSettingsSerializer(loaded));
            Assert.IsTrue(loaded.JsmAutoApply, "the setting is persisted");

            AppSettingsStore old = new AppSettingsStore();
            JsonConvert.PopulateObject("{\"ConfigVersion\":1}", new AppSettingsSerializer(old));
            Assert.IsFalse(old.JsmAutoApply, "a config written before the setting existed keeps it off");
        }

        [TestMethod]
        public void AutoApply_Off_NeverApplies()
        {
            Rig rig = new Rig(UiProfile());
            Assert.IsFalse(rig.Vm.AutoApply);
            rig.Type(Edit(rig.Vm.DraftText, "GYRO_SENS = 2", "GYRO_SENS = 3"));
            rig.Scheduler.Advance(TimeSpan.FromSeconds(10));
            Assert.AreEqual(0, rig.Runtime.Switches.Count);
            Assert.IsTrue(rig.Vm.IsDraftDirty);
        }

        [TestMethod]
        public void AutoApply_On_AppliesOnlyValidText_800msAfterTheLastKeystroke()
        {
            Rig rig = new Rig(UiProfile());
            rig.Vm.AutoApply = true;
            Assert.IsTrue(rig.Settings.AutoApply);
            Assert.AreEqual(1, rig.Settings.Writes, "the toggle is stored");
            string valid = Edit(rig.Vm.DraftText, "GYRO_SENS = 2", "GYRO_SENS = 3");

            rig.Vm.DraftText = valid + "NOT_A_COMMAND = 1\r\n";
            rig.Scheduler.Advance(TimeSpan.FromSeconds(5));
            Assert.AreEqual(0, rig.Runtime.Switches.Count, "never with an Error line");
            Assert.AreEqual(0, rig.Runtime.LiveReads);

            rig.Vm.DraftText = valid;
            rig.Scheduler.Advance(500);
            rig.Vm.DraftText = valid + "# more\r\n";
            rig.Scheduler.Advance(799);
            Assert.AreEqual(0, rig.Runtime.Switches.Count, "the delay restarts on every keystroke");
            rig.Scheduler.Advance(1);
            Assert.AreEqual(1, rig.Runtime.Switches.Count);
            Assert.IsFalse(rig.Vm.IsDraftDirty);
            Assert.AreEqual(1, rig.ModelChanges.Count);

            rig.Vm.AutoApply = false;
            rig.Vm.DraftText = Edit(rig.Vm.DraftText, "GYRO_SENS = 3", "GYRO_SENS = 4");
            rig.Scheduler.Advance(TimeSpan.FromSeconds(5));
            Assert.AreEqual(1, rig.Runtime.Switches.Count, "turned off again");
        }

        [TestMethod]
        public void AutoApply_NeverAnswersAConfirmation()
        {
            Rig rig = new Rig(JsmRemovedLineTests.Rich(JsmMergeTestKit.Baseline()), autoApply: true);
            rig.Vm.DraftText = string.Empty;
            rig.Scheduler.Advance(TimeSpan.FromSeconds(2));
            Assert.AreEqual(0, rig.Dialogs.ResetQuestions.Count);
            Assert.AreEqual(0, rig.Runtime.Switches.Count);
            StringAssert.StartsWith(rig.Vm.Banner.Text, "Auto apply paused: this change would reset ");
        }

        // ---- button states ---------------------------------------------------------------------------

        // The four buttons as one string, from the properties and from the commands, which must agree.
        private static string Buttons(JsmEditorViewModel vm)
        {
            string states = "apply " + On(vm.CanApply) + ", skip " + On(vm.CanApplySkippingInvalid) +
                ", undo " + On(vm.CanUndoApply) + ", revert " + On(vm.CanRevert);
            string commands = "apply " + On(vm.ApplyCommand.CanExecute(null)) + ", skip " + On(vm.ApplySkippingInvalidCommand.CanExecute(null)) +
                ", undo " + On(vm.UndoApplyCommand.CanExecute(null)) + ", revert " + On(vm.RevertCommand.CanExecute(null));
            Assert.AreEqual(states, commands, "the commands follow the properties");
            return states;
        }

        private static string On(bool value) => value ? "on" : "off";

        private const string AllOff = "apply off, skip off, undo off, revert off";

        [TestMethod]
        public void Buttons_AfterOpeningGeneratedOrStoredText_AreAllOff()
        {
            Assert.AreEqual(AllOff, Buttons(new Rig(UiProfile()).Vm), "generated text");
            string stored = "GYRO_SENS = 2\r\n";
            Assert.AreEqual(AllOff, Buttons(new Rig(WithStoredText(stored, JsmProfileTextStore.Hash(stored))).Vm), "stored and applied");
        }

        [TestMethod]
        public void Buttons_UnappliedChangesAfterLoad_EnableApply_UntilApplied()
        {
            string stored = "GYRO_SENS = 3\r\n";
            Rig rig = new Rig(WithStoredText(stored, JsmProfileTextStore.Hash("GYRO_SENS = 1\r\n")));
            Assert.AreEqual("apply on, skip off, undo off, revert off", Buttons(rig.Vm));

            rig.Vm.ApplyCommand.Execute(null);
            Assert.AreEqual(1, rig.Runtime.Switches.Count);
            Assert.AreEqual("apply off, skip off, undo on, revert off", Buttons(rig.Vm));
        }

        [TestMethod]
        public void Buttons_FollowTheDraft_AndAnInFlightAnalysisNeverLeavesApplyOn()
        {
            Rig rig = new Rig(UiProfile());
            string generated = rig.Vm.DraftText;
            string valid = Edit(generated, "GYRO_SENS = 2", "GYRO_SENS = 3");

            rig.Vm.DraftText = valid;
            Assert.AreEqual("apply off, skip off, undo off, revert on", Buttons(rig.Vm), "the analysis is not back yet");
            rig.Scheduler.Advance(JsmEditorViewModel.AnalysisDelay);
            Assert.AreEqual("apply on, skip off, undo off, revert on", Buttons(rig.Vm), "a valid change");

            rig.Vm.DraftText = valid + "NOT_A_COMMAND = 1\r\n";
            Assert.AreEqual("apply off, skip off, undo off, revert on", Buttons(rig.Vm), "the error is not analysed yet: Apply is off at once");
            rig.Scheduler.Advance(JsmEditorViewModel.AnalysisDelay);
            Assert.AreEqual("apply off, skip on, undo off, revert on", Buttons(rig.Vm), "a change with an error");

            rig.Type(generated);
            Assert.AreEqual(AllOff, Buttons(rig.Vm), "typed back to the applied text");
        }

        [TestMethod]
        public void Buttons_AnErrorInTheAppliedText_DoesNotEnableSkipping()
        {
            string stored = "GYRO_SENS = 2\r\nNOT_A_COMMAND = 1\r\n";
            Rig rig = new Rig(WithStoredText(stored, JsmProfileTextStore.Hash(stored)));
            Assert.IsTrue(rig.Vm.ErrorCount > 0);
            Assert.AreEqual(AllOff, Buttons(rig.Vm), "nothing differs from the applied text");
        }

        [TestMethod]
        public void Buttons_ApplyThenUndo()
        {
            Rig rig = new Rig(UiProfile());
            string generated = rig.Vm.DraftText;
            rig.Type(Edit(generated, "GYRO_SENS = 2", "GYRO_SENS = 3"));

            rig.Vm.ApplyCommand.Execute(null);
            Assert.AreEqual(1, rig.ModelChanges.Count);
            Assert.AreEqual("apply off, skip off, undo on, revert off", Buttons(rig.Vm), "after an Apply that changed the model");

            rig.Vm.UndoApplyCommand.Execute(null);
            Assert.AreEqual(generated, rig.Vm.DraftText, "the text from before the Apply");
            Assert.AreEqual(AllOff, Buttons(rig.Vm), "right after Undo");
        }

        [TestMethod]
        public void Buttons_ApplySkippingInvalidLines_ThenNothingIsLeftToApply()
        {
            Rig rig = new Rig(UiProfile());
            rig.Type(Edit(rig.Vm.DraftText, "GYRO_SENS = 2", "GYRO_SENS = 3") + "NOT_A_COMMAND = 1\r\n");
            rig.Vm.ApplySkippingInvalidCommand.Execute(null);
            Assert.AreEqual(1, rig.ModelChanges.Count);
            Assert.AreEqual("apply off, skip off, undo on, revert off", Buttons(rig.Vm));
        }

        [TestMethod]
        public void Buttons_AWhitespaceOrCommentChange_CanBeApplied_ButChangesNothingAndLeavesNothingToUndo()
        {
            Rig rig = new Rig(UiProfile());
            foreach (string edit in new[] { "\r\n", "# a note\r\n", "   \r\n" })
            {
                rig.Type(rig.Vm.DraftText + edit);
                Assert.AreEqual("apply on, skip off, undo off, revert on", Buttons(rig.Vm), "'" + edit + "' is a change");

                rig.Vm.ApplyCommand.Execute(null);
                Assert.AreEqual(0, rig.ModelChanges.Count, "the model is the same");
                Assert.AreEqual(0, rig.Runtime.Switches.Count);
                Assert.AreEqual(AllOff, Buttons(rig.Vm), "'" + edit + "' applied");
            }
        }

        [TestMethod]
        public void Buttons_AnApplyThatChangesNothing_LeavesNothingToUndo_EvenAfterAChange()
        {
            Rig rig = new Rig(UiProfile());
            rig.Type(Edit(rig.Vm.DraftText, "GYRO_SENS = 2", "GYRO_SENS = 3"));
            rig.Vm.ApplyCommand.Execute(null);
            Assert.IsTrue(rig.Vm.CanUndoApply);

            rig.Type(rig.Vm.DraftText + "# only a comment\r\n");
            rig.Vm.ApplyCommand.Execute(null);
            Assert.AreEqual(1, rig.ModelChanges.Count);
            Assert.AreEqual(AllOff, Buttons(rig.Vm));
        }

        [TestMethod]
        public void Buttons_RevertTurnsEverythingOff()
        {
            Rig rig = new Rig(UiProfile());
            rig.Type(rig.Vm.DraftText + "NOT_A_COMMAND = 1\r\n");
            rig.Vm.RevertCommand.Execute(null);
            Assert.AreEqual(AllOff, Buttons(rig.Vm));
        }

        // Ctrl+Enter runs the Apply command. It follows the same rule, on the text as it is now, even
        // when the diagnostics are a keystroke behind.
        [TestMethod]
        public void CtrlEnter_FollowsTheSameRule()
        {
            Rig rig = new Rig(UiProfile());
            string generated = rig.Vm.DraftText;

            rig.Vm.ApplyCommand.Execute(null);
            Assert.AreEqual(JsmBannerKind.None, rig.Vm.Banner.Kind, "nothing to apply: nothing happens");
            Assert.IsNull(rig.Vm.LastSummary);

            rig.Vm.DraftText = generated + "NOT_A_COMMAND = 1\r\n";
            rig.Vm.ApplyCommand.Execute(null);
            Assert.AreEqual(0, rig.Runtime.Switches.Count);
            Assert.AreEqual(1, rig.Vm.ErrorCount, "the shortcut analysed the draft first");
            Assert.AreEqual("apply off, skip on, undo off, revert on", Buttons(rig.Vm));

            string valid = Edit(generated, "GYRO_SENS = 2", "GYRO_SENS = 3");
            rig.Vm.DraftText = valid;
            rig.Vm.ApplyCommand.Execute(null);
            Assert.AreEqual(1, rig.Runtime.Switches.Count, "a valid change typed a moment ago is applied");
            Assert.AreEqual(valid, rig.Session.AppliedText);
        }

        [TestMethod]
        public void Commands_RaiseCanExecuteChanged_WheneverAnInputChanges()
        {
            Rig rig = new Rig(UiProfile());
            Dictionary<string, int> raised = new Dictionary<string, int>();
            void Watch(string name, System.Windows.Input.ICommand command) =>
                command.CanExecuteChanged += (sender, args) => raised[name] = raised.TryGetValue(name, out int n) ? n + 1 : 1;
            Watch("apply", rig.Vm.ApplyCommand);
            Watch("skip", rig.Vm.ApplySkippingInvalidCommand);
            Watch("undo", rig.Vm.UndoApplyCommand);
            Watch("revert", rig.Vm.RevertCommand);

            void Expect(string step, Action action)
            {
                raised.Clear();
                action();
                foreach (string name in new[] { "apply", "skip", "undo", "revert" })
                {
                    Assert.IsTrue(raised.ContainsKey(name), name + " after " + step);
                }
            }

            string generated = rig.Vm.DraftText;
            Expect("a keystroke", () => rig.Vm.DraftText = Edit(generated, "GYRO_SENS = 2", "GYRO_SENS = 3"));
            Expect("the debounced analysis", () => rig.Scheduler.Advance(JsmEditorViewModel.AnalysisDelay));
            Expect("Apply", () => rig.Vm.ApplyCommand.Execute(null));
            Expect("Undo", () => rig.Vm.UndoApplyCommand.Execute(null));
            Expect("another keystroke", () => rig.Vm.DraftText = generated + "# x\r\n");
            Expect("Revert", () => rig.Vm.RevertCommand.Execute(null));
            rig.Vm.AutoApply = true;
            rig.Vm.DraftText = Edit(generated, "GYRO_SENS = 2", "GYRO_SENS = 4");
            Expect("an auto apply", () => rig.Scheduler.Advance(JsmEditorViewModel.AutoApplyDelay));
        }

        [TestMethod]
        public void AutoApply_SettlesTheButtonsLikeAnApply()
        {
            Rig rig = new Rig(UiProfile(), autoApply: true);
            rig.Vm.DraftText = Edit(rig.Vm.DraftText, "GYRO_SENS = 2", "GYRO_SENS = 3");
            rig.Scheduler.Advance(JsmEditorViewModel.AutoApplyDelay);
            Assert.AreEqual(1, rig.Runtime.Switches.Count);
            Assert.AreEqual("apply off, skip off, undo on, revert off", Buttons(rig.Vm));
        }

        [TestMethod]
        public void Messages_ClearWhenTheDraftChanges_OrANewApplyHappens()
        {
            Rig rig = new Rig(UiProfile());
            string generated = rig.Vm.DraftText;
            rig.Type(Edit(generated, "GYRO_SENS = 2", "GYRO_SENS = 3"));
            rig.Vm.ApplyCommand.Execute(null);
            rig.Vm.UndoApplyCommand.Execute(null);
            Assert.AreEqual("Apply undone.", rig.Vm.Banner.Text, "Undo says so");

            rig.Vm.DraftText = generated + "# typing\r\n";
            Assert.AreEqual(JsmBannerKind.None, rig.Vm.Banner.Kind, "typing clears it");

            rig.Type(Edit(generated, "GYRO_SENS = 2", "GYRO_SENS = 3"));
            rig.Vm.ApplyCommand.Execute(null);
            rig.Vm.UndoApplyCommand.Execute(null);
            Assert.AreEqual("Apply undone.", rig.Vm.Banner.Text);
            rig.Type(Edit(generated, "GYRO_SENS = 2", "GYRO_SENS = 5"));
            rig.Vm.ApplyCommand.Execute(null);
            Assert.AreEqual("Applied. 1 setting changed.", rig.Vm.Banner.Text, "a new Apply replaces it");
        }

        // ---- disposal ------------------------------------------------------------------------------

        [TestMethod]
        public void Dispose_StopsPendingWork()
        {
            Rig rig = new Rig(UiProfile(), autoApply: true);
            rig.Vm.DraftText = Edit(rig.Vm.DraftText, "GYRO_SENS = 2", "GYRO_SENS = 3");
            rig.Vm.Dispose();
            rig.Scheduler.Advance(TimeSpan.FromSeconds(5));
            Assert.AreEqual(0, rig.Runtime.Switches.Count);
            Assert.AreEqual(0, rig.Vm.ErrorCount);
        }

        [TestMethod]
        public void Dispose_StopsListeningToTheSession()
        {
            Rig rig = new Rig(UiProfile());
            int properties = 0;
            rig.Vm.PropertyChanged += (sender, args) => properties++;
            int states = rig.StateChanges;
            rig.Vm.Dispose();
            rig.Vm.Dispose();

            rig.Session.SetDraft(rig.Session.DraftText + "# after\r\n");
            rig.Session.StampInto(UiProfile());
            Assert.AreEqual(0, properties, "a disposed view model does not hear the session");
            Assert.AreEqual(states, rig.StateChanges);
            Assert.IsFalse(rig.Vm.CanApply);
            Assert.IsNull(rig.Vm.Apply(JsmApplyPolicy.Strict));
            Assert.AreEqual(0, rig.Runtime.Switches.Count);
        }

        // Opening the view is looking: for every template and the UI profile, the profile, the
        // runtime and the dirty state are untouched until something is typed or applied.
        [TestMethod]
        public void OpeningTheView_NeverChangesTheProfile_OrMarksItDirty()
        {
            foreach (UniversalProfile profile in new[] { UiProfile() }.Concat(JsmMergeTestKit.Templates().Select(t => t.Profile)))
            {
                string before = Text(profile);
                FakeRuntime runtime = new FakeRuntime(profile);
                string running = Text(runtime.Running);
                JsmProfileSession session = JsmProfileSession.Open(profile, runtime, runtime);
                using JsmEditorViewModel vm = new JsmEditorViewModel(session, new ManualScheduler(), new FakeDialogs(), new FakeSettings());
                _ = vm.Hover(1, 1);
                _ = vm.Banner;
                _ = vm.StatusText;

                Assert.AreEqual(before, Text(profile), profile.DisplayName);
                Assert.AreEqual(running, Text(runtime.Running), profile.DisplayName);
                Assert.AreEqual(0, runtime.Switches.Count, profile.DisplayName);
                Assert.IsFalse(vm.HasUnsavedChanges, profile.DisplayName);
                Assert.IsFalse(vm.HasSomethingToApply, profile.DisplayName);
                Assert.IsNull(profile.ExtensionData["jsm"], profile.DisplayName);
            }
        }

        [TestMethod]
        public void DiagnosticRow_CarriesTheSpanLengthAndDetail()
        {
            JsmDiagnostic diagnostic = new JsmDiagnostic("JSM0101", JsmSeverity.Warning, 3, new JsmSpan(4, 7),
                "message", "the longer explanation", null, "inc.txt");
            JsmDiagnosticRow row = new JsmDiagnosticRow(diagnostic);
            Assert.AreEqual(3, row.Line);
            Assert.AreEqual(5, row.Column);
            Assert.AreEqual(7, row.SpanLength);
            Assert.AreEqual("the longer explanation", row.Detail);
            Assert.AreEqual("inc.txt 3:5", row.Location);
            Assert.IsTrue(row.IsWarning);

            Rig rig = new Rig(UiProfile());
            rig.Type(rig.Vm.DraftText + "GYRO_SENS = banana\r\n");
            JsmDiagnosticRow error = rig.Vm.AllDiagnostics.First(r => r.IsError);
            int line = rig.Vm.DraftText.Split('\n').Length - 1;
            Assert.AreEqual(line, error.Line);
            Assert.IsTrue(error.SpanLength > 0, "a squiggle has something to underline");
            Assert.IsNotNull(error.Detail);
        }

        internal sealed class TempDir : IDisposable
        {
            public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jsm-editor-" + Guid.NewGuid().ToString("N"));

            public TempDir()
            {
                Directory.CreateDirectory(Path);
            }

            public void Dispose()
            {
                try { Directory.Delete(Path, true); } catch (IOException) { }
            }
        }
        // ---- the virtual controller chosen in the UI over the text's VIRTUAL_CONTROLLER ---------------------------

        private static Newtonsoft.Json.Linq.JObject OutputOf(UniversalProfile profile) =>
            (Newtonsoft.Json.Linq.JObject)profile.ProfileSettings["OutputGamepadSettings"];

        private static void Settle(Rig rig)
        {
            rig.Scheduler.Advance(JsmEditorViewModel.AnalysisDelay);
            rig.Scheduler.RunBackground();
        }

        // Apply selects Xbox; the UI then chooses the DualSense Edge: the line stays, with a yellow (warning)
        // underline whose hover names the effective controller; Apply stays available and takes the selection
        // back; choosing a controller the text can name in the UI rewrites the line and the warning goes.
        [TestMethod]
        public void VirtualController_UiOverride_WarnsOnTheLine_AndApplyTakesItBack()
        {
            Rig rig = new Rig(JsmMergeTestKit.Baseline());
            rig.Type("VIRTUAL_CONTROLLER = XBOX\nS = X_A\n");
            Assert.AreEqual(JsmApplyStatus.Applied, rig.Vm.Apply(JsmApplyPolicy.Strict).Status);
            Assert.AreEqual("Xbox360", (string)OutputOf(rig.Runtime.Running)["OutputGamepad"]);
            Assert.IsFalse(rig.Vm.CanApply, "nothing left to apply");

            rig.Runtime.Edit(running => OutputOf(running)["OutputGamepad"] = "DualSenseEdge");
            rig.Vm.SyncWithApp();
            Settle(rig);
            StringAssert.Contains(rig.Vm.DraftText, "VIRTUAL_CONTROLLER = XBOX", "the line stays in the document");
            JsmDiagnosticRow warning = rig.Vm.AllDiagnostics.Single(row => row.Code == JsmDiagnosticCodes.VirtualControllerOverridden);
            // The line is where JSM_custom_curve's layout puts it (under "# Virtual Controller"), not on line 1.
            Assert.AreEqual(rig.Vm.DraftText.Split("\r\n").ToList().FindIndex(line => line.StartsWith("VIRTUAL_CONTROLLER", StringComparison.Ordinal)) + 1, warning.Line);
            Assert.AreEqual(JsmMarkLevel.Warning, JsmEditorText.LevelOf(warning), "a yellow warning, not an error");
            Assert.AreEqual("Virtual-controller selection is overridden by the UI. The profile currently outputs as DualSense Edge; this line requests XBOX.",
                JsmEditorText.Message(warning));
            Assert.IsFalse(rig.Vm.Analysis.HasErrors);
            Assert.IsTrue(rig.Vm.CanApply, "Apply of the unchanged text is available");
            Assert.AreEqual("DualSenseEdge", (string)OutputOf(rig.Runtime.Running)["OutputGamepad"], "the warning changes nothing");

            JsmApplyOutcome reclaimed = rig.Vm.Apply(JsmApplyPolicy.Strict);
            Assert.AreEqual(JsmApplyStatus.Applied, reclaimed.Status, reclaimed.Message);
            Assert.AreEqual("Xbox360", (string)OutputOf(rig.Runtime.Running)["OutputGamepad"]);
            Settle(rig);
            Assert.IsFalse(rig.Vm.AllDiagnostics.Any(row => row.Code == JsmDiagnosticCodes.VirtualControllerOverridden), "the warning clears");

            // A controller the text can name, chosen in the UI: the line follows it and nothing is overridden.
            rig.Runtime.Edit(running => OutputOf(running)["OutputGamepad"] = "DualShock4");
            rig.Vm.SyncWithApp();
            Settle(rig);
            StringAssert.Contains(rig.Vm.DraftText, "VIRTUAL_CONTROLLER = DS4");
            Assert.IsFalse(rig.Vm.AllDiagnostics.Any(row => row.Code == JsmDiagnosticCodes.VirtualControllerOverridden));
        }

        // Auto apply after an unrelated edit keeps the UI's controller and the warning.
        [TestMethod]
        public void VirtualController_UiOverride_SurvivesAnAutoApplyOfAnUnrelatedEdit()
        {
            Rig rig = new Rig(JsmMergeTestKit.Baseline(), autoApply: true);
            rig.Type("VIRTUAL_CONTROLLER = XBOX\nS = X_A\n");
            rig.Scheduler.Advance(JsmEditorViewModel.AutoApplyDelay);
            Assert.AreEqual("Xbox360", (string)OutputOf(rig.Runtime.Running)["OutputGamepad"]);

            rig.Runtime.Edit(running => OutputOf(running)["OutputGamepad"] = "DualSenseEdge");
            rig.Vm.SyncWithApp();
            rig.Type(rig.Vm.DraftText + "E = X_B\n");
            rig.Scheduler.Advance(JsmEditorViewModel.AutoApplyDelay);
            Settle(rig);
            Assert.IsFalse(rig.Session.IsDraftDirty, "the edit was applied");
            Assert.AreEqual("DualSenseEdge", (string)OutputOf(rig.Runtime.Running)["OutputGamepad"]);
            Assert.AreEqual(1, rig.Vm.AllDiagnostics.Count(row => row.Code == JsmDiagnosticCodes.VirtualControllerOverridden));
        }

        // Text selects Xbox, the UI the DualSense Edge, then a binding is edited in the UI: its X_ text follows,
        // the controller line and its warning stay, the output stays the DualSense Edge, and save and reload keep it.
        [TestMethod]
        public void VirtualController_UiOverride_BindingEditsStillReachTheText()
        {
            Rig rig = new Rig(JsmMergeTestKit.Baseline());
            rig.Type("VIRTUAL_CONTROLLER = XBOX\nS = X_A\nUP = X_UP\n");
            Assert.AreEqual(JsmApplyStatus.Applied, rig.Vm.Apply(JsmApplyPolicy.Strict).Status);
            rig.Runtime.Edit(running => OutputOf(running)["OutputGamepad"] = "DualSenseEdge");
            rig.Vm.SyncWithApp();
            Settle(rig);

            // A UI edit of the binding, as the classic editor makes it (the controller stays the UI's).
            rig.Runtime.Replace(DS4MapperTest.Jsm.Translation.JsmMergeCompiler.Merge(rig.Runtime.Running,
                JsmMergeTestKit.State("VIRTUAL_CONTROLLER = XBOX\nS = X_B\nUP = X_LEFT\n"),
                DS4MapperTest.Jsm.Translation.JsmMergeOptions.KeepUiController).Model);
            rig.Vm.SyncWithApp();
            Settle(rig);

            StringAssert.Contains(rig.Vm.DraftText, "VIRTUAL_CONTROLLER = XBOX");
            StringAssert.Contains(rig.Vm.DraftText, "S = X_B");
            StringAssert.Contains(rig.Vm.DraftText, "UP = X_LEFT");
            Assert.AreEqual(1, rig.Vm.AllDiagnostics.Count(row => row.Code == JsmDiagnosticCodes.VirtualControllerOverridden));
            Assert.AreEqual("DualSenseEdge", (string)OutputOf(rig.Runtime.Running)["OutputGamepad"]);

            UniversalProfile saved = rig.Runtime.Running.Clone();
            rig.Session.StampInto(saved);
            UniversalProfile reloaded = UniversalProfileSerializer.Deserialize(UniversalProfileSerializer.Serialize(saved));
            FakeRuntime reopenedRuntime = new FakeRuntime(reloaded);
            JsmProfileSession reopened = JsmProfileSession.Open(reloaded, reopenedRuntime, reopenedRuntime);
            StringAssert.Contains(reopened.DraftText, "S = X_B");
            StringAssert.Contains(reopened.DraftText, "VIRTUAL_CONTROLLER = XBOX");
            Assert.AreEqual("DualSenseEdge", (string)OutputOf(reopenedRuntime.Running)["OutputGamepad"]);
            Assert.AreEqual(0, reopenedRuntime.Switches.Count);
        }

    }
}

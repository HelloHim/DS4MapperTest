using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels.Jsm;
using System.Text.RegularExpressions;
using static DS4MapperUnitTests.Jsm.JsmEditorViewModelTests;
using static DS4MapperUnitTests.Jsm.JsmSessionTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // What the JSM Editor says, in words a player reads: no internal terms anywhere outside the
    // muted Details line of an error or a warning, the editor's own name everywhere, and hovers that
    // explain a line without jargon.
    [TestClass]
    public class JsmEditorTextTests
    {
        public TestContext TestContext { get; set; }

        private static UniversalProfile Profile()
        {
            UniversalProfile profile = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2\nGYRO_ON = R\nE = R E\nS = X_A\nUP = SCROLLUP").Model;
            AddUiGyroResidue(profile);
            return profile;
        }

        private sealed class Editor
        {
            public readonly FakeRuntime Runtime;
            public readonly ManualScheduler Scheduler = new ManualScheduler();
            public readonly FakeDialogs Dialogs = new FakeDialogs();
            public readonly FakeSettings Settings = new FakeSettings();
            public readonly JsmEditorViewModel Vm;

            public Editor(UniversalProfile profile)
            {
                Runtime = new FakeRuntime(profile);
                Vm = new JsmEditorViewModel(Session(profile, Runtime), Scheduler, Dialogs, Settings);
            }

            public void Type(string text)
            {
                Vm.DraftText = text;
                Scheduler.Advance(JsmEditorViewModel.AnalysisDelay);
                Scheduler.RunBackground();
            }
        }

        // Every string the view model can show for the current draft: status bar, banner, labels and
        // the hover of every line (all but the Details line, which may name codes).
        private static IEnumerable<string> Visible(JsmEditorViewModel vm)
        {
            yield return vm.StatusText;
            yield return vm.UnappliedStatusText;
            yield return vm.CaretText;
            yield return vm.Banner.Text;
            yield return vm.ApplySkippingInvalidLabel;
            yield return vm.ScopeNotice;
            int lines = vm.Session.Document.Lines.Count;
            for (int line = 1; line <= lines; line++)
            {
                JsmHoverInfo hover = vm.Hover(line, 1);
                if (hover == null) continue;
                foreach (string text in hover.Lines().Where(text => !ReferenceEquals(text, hover.Details)))
                {
                    yield return text;
                }
            }
        }

        private static void AssertPlain(IEnumerable<string> texts, string where)
        {
            foreach (string text in texts.Where(text => !string.IsNullOrEmpty(text)))
            {
                Assert.IsFalse(JsmEditorText.HasBannedTerm(text), where + ": '" + text + "'");
                Assert.IsFalse(text.Contains("JSM Text") || text.Contains("JSM text"), where + ": '" + text + "'");
            }
        }

        [TestMethod]
        public void BannedTerms_AreFound()
        {
            foreach (string text in new[] { "3 pending", "Preserved line", "no projection", "UI residue", "spike 7", "planned for step 11", "JSM0501 x", "Step 5" })
            {
                Assert.IsTrue(JsmEditorText.HasBannedTerm(text), text);
            }

            foreach (string text in new[] { "No problems", "1 error", "Applied. 3 settings changed.", "Line 12, column 5", "stepped" })
            {
                Assert.IsFalse(JsmEditorText.HasBannedTerm(text), text);
            }
        }

        // The shipped JoyShockMapper configs and the README snippets cover nearly every diagnostic the
        // engine can raise; each one, its hover and the status bar must be plain.
        [TestMethod]
        public void NoInternalTerms_ForAnyCorpusText()
        {
            Editor editor = new Editor(Profile());
            int hovers = 0;
            foreach (JsmCorpusFile file in JsmCorpus.All)
            {
                editor.Type(file.Text);
                AssertPlain(Visible(editor.Vm), file.Name);
                hovers += editor.Vm.Session.Document.Lines.Count;
                foreach (JsmDiagnosticRow row in editor.Vm.AllDiagnostics)
                {
                    AssertPlain(new[] { JsmEditorText.Message(row), JsmEditorText.Suggestion(row) }, file.Name + " " + row.Code);
                }
            }

            TestContext.WriteLine(JsmCorpus.All.Count + " corpus files, " + hovers + " lines hovered");
        }

        [TestMethod]
        public void NoInternalTerms_ForEveryDiagnosticTheEditorCanShow()
        {
            string[] lines =
            {
                "NOT_A_COMMAND = 1", "GYRO_SENSE = 2", "gyro_sens = 2", "GYRO_SENS = banana", "GYRO_SENS = 2 abc", "GYRO_SENS = 150",
                "E = A/", "E = QQQ", "E = !", "E = R E F G", "E = \"cmd\"", "E = R E # x", "L,E = X", "UP*RIGHT = X", "E,E = Q",
                "L+R = Q", "S = SPACE+", "SL + SR = GYRO_OFF GYRO_INVERT", "LSL = X", "TOUCH = X", "ZLF = X", "MIC = X",
                "LRING = X", "MUP = X", "T7 = X", "TUP = X", "RUMBLE = ON", "TICK_TIME = 3", "MOTION_STICK_MODE = AIM",
                "LEFT_STICK_MODE = AIM\r\nLUP = X", "S = X_A", "GYRO_ON = TOUCH", "GYRO_SPACE = YAW_PLUS_ROLL",
                "ZL,REAL_WORLD_CALIBRATION = 3", "STICK_AXIS_X = INVERTED", "HOLD_PRESS_TIME = 10", "LIGHT_BAR = 300 0 0",
                "TRIGGER_THRESHOLD = 2", "GYRO_SENS = 1e40", "RESET_MAPPINGS", "NO_GYRO_BUTTON", "E = R E", "E = NONE",
            };

            Editor editor = new Editor(Profile());
            HashSet<string> codes = new HashSet<string>();
            foreach (string line in lines)
            {
                editor.Type("GYRO_SENS = 2\r\n" + line + "\r\n" + line + "\r\n");
                AssertPlain(Visible(editor.Vm), line);
                codes.UnionWith(editor.Vm.AllDiagnostics.Select(row => row.Code));
            }

            TestContext.WriteLine("codes seen: " + string.Join(", ", codes.OrderBy(code => code)));
            foreach (string code in new[] { JsmDiagnosticCodes.UnknownCommand, JsmDiagnosticCodes.Pending, JsmDiagnosticCodes.Preserved,
                JsmDiagnosticCodes.Ignored, JsmDiagnosticCodes.Overridden, JsmDiagnosticCodes.MergedWithDifference, JsmDiagnosticCodes.OutOfRange,
                JsmDiagnosticCodes.Inert, JsmDiagnosticCodes.NameNotUpperCase, JsmDiagnosticCodes.NeedsVirtualController })
            {
                Assert.IsTrue(codes.Contains(code), "the samples raise " + code);
            }
        }

        [TestMethod]
        public void NoInternalTerms_InTheHelpOfAnyCommand()
        {
            foreach (JsmCommand command in JsmCommandTable.Default.All)
            {
                AssertPlain(new[] { JsmEditorText.Description(command.Info), JsmEditorText.Syntax(command.Info), JsmEditorText.Default(command.Info) },
                    command.Info.Name);
            }
        }

        // Banners, labels and tooltips through a whole session: errors, apply, undo, revert, import,
        // export, a failure, saved text never applied, auto apply paused, another layer open.
        [TestMethod]
        public void NoInternalTerms_InBannersAndTooltips()
        {
            List<string> seen = new List<string>
            {
                JsmEditorViewModel.ApplyToolTip, JsmEditorViewModel.ApplySkippingInvalidToolTip, JsmEditorViewModel.UndoApplyToolTip,
                JsmEditorViewModel.RevertToolTip, JsmEditorViewModel.ImportToolTip, JsmEditorViewModel.ExportToolTip,
                JsmEditorViewModel.ErrorStatusToolTip, JsmEditorViewModel.AutoApplyToolTip, JsmNavMarker.ToolTip(true),
                JsmNavMarker.AutomationName(true), JsmNavMarker.Title,
                JsmEditorViewModel.UndoAfterAppEditsQuestion, JsmEditorViewModel.UndoCancelledText,
                JsmEditorViewModel.SyncedText(1), JsmEditorViewModel.SyncedText(2),
            };

            Editor editor = new Editor(Profile());
            string generated = editor.Vm.DraftText;
            void Look() => seen.AddRange(Visible(editor.Vm));

            Look();
            editor.Type(generated.Replace("GYRO_SENS = 2", "GYRO_SENS = 5") + "NOT_A_COMMAND = 1\r\n");
            Look();
            editor.Vm.ApplySkippingInvalidCommand.Execute(null);
            Look();
            editor.Vm.UndoApplyCommand.Execute(null);
            Look();
            editor.Type(generated.Replace("GYRO_SENS = 2", "GYRO_SENS = 3"));
            editor.Vm.RevertCommand.Execute(null);
            Look();
            editor.Type(generated.Replace("GYRO_SENS = 2", "GYRO_SENS = 3"));
            editor.Runtime.Throw = new InvalidOperationException("controller gone");
            editor.Vm.ApplyCommand.Execute(null);
            Look();
            editor.Runtime.Throw = null;
            editor.Vm.SetOpenScope(1, 0);
            Look();

            using (TempDir temp = new TempDir())
            {
                string path = Path.Combine(temp.Path, "in.txt");
                File.WriteAllText(path, "GYRO_SENS = 4\r\n");
                editor.Dialogs.ImportPath = path;
                editor.Vm.Import();
                Look();
                editor.Dialogs.ExportPath = Path.Combine(temp.Path, "out.txt");
                editor.Vm.Export();
                Look();
            }

            Editor rich = new Editor(JsmRemovedLineTests.Rich(JsmMergeTestKit.Baseline()));
            rich.Vm.AutoApply = true;
            rich.Vm.DraftText = string.Empty;
            rich.Scheduler.Advance(JsmEditorViewModel.AutoApplyDelay);
            seen.AddRange(Visible(rich.Vm));
            rich.Vm.AutoApply = false;
            rich.Dialogs.ConfirmResetsAnswer = true;
            rich.Vm.ApplyCommand.Execute(null);
            seen.AddRange(Visible(rich.Vm));

            Editor loaded = new Editor(WithStored("GYRO_SENS = 3\r\n", "sha256:old"));
            seen.AddRange(Visible(loaded.Vm));

            AssertPlain(seen, "session");
            CollectionAssert.Contains(seen, "Apply undone.");
            CollectionAssert.Contains(seen, "This profile's saved text has changes that are not running yet. Press Apply to use them.");
            Assert.IsTrue(seen.Any(text => text.StartsWith("Auto apply paused: ")));
            Assert.IsTrue(seen.Any(text => text.StartsWith("Apply did not work: ")));
            Assert.IsTrue(seen.Any(text => text.StartsWith("Applied. ") && text.Contains("reset to JoyShockMapper defaults because their lines were removed.")));
            Assert.IsTrue(seen.Any(text => text.StartsWith("1 error. Your running setup is unchanged since ")));
        }

        private static UniversalProfile WithStored(string text, string hash)
        {
            UniversalProfile profile = Profile();
            JsmProfileTextStore.Write(profile, text, hash);
            return profile;
        }

        // ---- hovers --------------------------------------------------------------------------------

        [TestMethod]
        public void Hover_OfAValidCommand_ShowsWhatItIs_AndNoStatus()
        {
            Editor editor = new Editor(Profile());
            editor.Type("GYRO_SENS = 2\r\nHOLD_PRESS_TIME = 200\r\nE = R\r\n# a comment\r\n\r\n");

            JsmHoverInfo gyro = editor.Vm.Hover(1, 3);
            Assert.AreEqual("GYRO_SENS", gyro.Title);
            Assert.AreEqual("Sets a gyro sensitivity to use.", gyro.Description);
            Assert.AreEqual("GYRO_SENS = x [y]", gyro.Syntax);
            Assert.AreEqual("Default: 0", gyro.Default);
            Assert.AreEqual(0, gyro.Problems.Count);
            Assert.AreEqual(0, gyro.Notes.Count);
            Assert.AreEqual("", gyro.Details, "no codes for a valid line");

            Assert.AreEqual("Default: 150 ms", editor.Vm.Hover(2, 1).Default);
            Assert.AreEqual("E = keys or actions", editor.Vm.Hover(3, 1).Syntax);
            Assert.IsNull(editor.Vm.Hover(4, 1), "a comment has no hover");
            Assert.IsNull(editor.Vm.Hover(5, 1), "nor a blank line");
            Assert.IsNull(editor.Vm.Hover(99, 1));
        }

        [TestMethod]
        public void Hover_OfAnError_ExplainsIt_WithDidYouMean_AndTheCodeOnlyInDetails()
        {
            Editor editor = new Editor(Profile());
            editor.Type("GYRO_SENSE = 2\r\n");
            JsmHoverInfo hover = editor.Vm.Hover(1, 1);
            (JsmMarkLevel level, string text) = hover.Problems.Single();
            Assert.AreEqual(JsmMarkLevel.Error, level);
            StringAssert.StartsWith(text, "Unknown command 'GYRO_SENSE'.");
            StringAssert.Contains(text, "Did you mean GYRO_SENS");
            StringAssert.StartsWith(hover.Details, "Details: JSM0101 at 1:1");
            Assert.IsFalse(hover.Lines().Where(line => line != hover.Details).Any(line => line.Contains("JSM0")));
        }

        [TestMethod]
        public void Hover_OfALineTheAppDoesNotRun_IsAQuietNote()
        {
            Editor editor = new Editor(Profile());
            editor.Type("T7 = X\r\nTICK_TIME = 3\r\nZLF,GYRO_SENS = 2\r\nL,UP = X\r\nL,E = X\r\n");
            Assert.AreEqual("No problems", editor.Vm.StatusText, "nothing is marked");

            JsmHoverInfo pending = editor.Vm.Hover(1, 1);
            Assert.AreEqual(0, pending.Problems.Count);
            Assert.AreEqual("The app does not support this command yet, so this line has no effect.", pending.Notes.Single());
            Assert.AreEqual("", pending.Details, "no codes for a quiet note");
            Assert.AreEqual("The app handles this setting itself, so this line has no effect here.", editor.Vm.Hover(2, 1).Notes.Single());
            Assert.AreEqual("Mode shifts (a chord on a setting) are not supported in the app yet, so this line has no effect.", editor.Vm.Hover(3, 1).Notes.Distinct().Single());
            Assert.AreEqual("A chord on this button is not supported in the app yet, so this line has no effect.", editor.Vm.Hover(4, 1).Notes.Single());

            // A chord line runs now (Step 11a): its quiet note is how a held button behaves when the chord changes.
            JsmHoverInfo chord = editor.Vm.Hover(5, 1);
            Assert.AreEqual(0, chord.Problems.Count);
            Assert.AreEqual("If E is held when L is pressed or let go, the app switches E to its other binding straight away. " +
                "JoyShockMapper keeps the binding E had when it was pressed until it is released.", chord.Notes.Single());
        }

        [TestMethod]
        public void MarkLevels_OnlyErrorsAndRealWarningsAreMarked()
        {
            JsmDiagnosticRow Row(string code, JsmSeverity severity) =>
                new JsmDiagnosticRow(new JsmDiagnostic(code, severity, 1, new JsmSpan(0, 1), "m", null, null));
            Assert.AreEqual(JsmMarkLevel.Error, JsmEditorText.LevelOf(Row(JsmDiagnosticCodes.UnknownCommand, JsmSeverity.Error)));
            Assert.AreEqual(JsmMarkLevel.Warning, JsmEditorText.LevelOf(Row(JsmDiagnosticCodes.OutOfRange, JsmSeverity.Warning)));
            Assert.AreEqual(JsmMarkLevel.None, JsmEditorText.LevelOf(Row(JsmDiagnosticCodes.Preserved, JsmSeverity.Warning)), "kept as written: quiet");
            Assert.AreEqual(JsmMarkLevel.None, JsmEditorText.LevelOf(Row(JsmDiagnosticCodes.Pending, JsmSeverity.Info)));
            Assert.AreEqual(JsmMarkLevel.None, JsmEditorText.LevelOf(Row(JsmDiagnosticCodes.Ignored, JsmSeverity.Info)));
            Assert.AreEqual(JsmMarkLevel.None, JsmEditorText.LevelOf(Row(JsmDiagnosticCodes.MergedWithDifference, JsmSeverity.Info)));
        }

        // ---- text size ---------------------------------------------------------------------------------

        [TestMethod]
        public void Zoom_ChangesTheFontSize_WithinLimits_AndRemembersIt()
        {
            Editor editor = new Editor(Profile());
            Assert.AreEqual(JsmEditorViewModel.DefaultFontSize, editor.Vm.EditorFontSize);
            editor.Vm.ZoomIn();
            Assert.AreEqual(15, editor.Vm.EditorFontSize);
            Assert.AreEqual(15, editor.Settings.EditorFontSize, "remembered in the settings");
            for (int i = 0; i < 40; i++) editor.Vm.ZoomIn();
            Assert.AreEqual(JsmEditorViewModel.MaximumFontSize, editor.Vm.EditorFontSize);
            for (int i = 0; i < 40; i++) editor.Vm.ZoomOut();
            Assert.AreEqual(JsmEditorViewModel.MinimumFontSize, editor.Vm.EditorFontSize);
            editor.Vm.ResetZoom();
            Assert.AreEqual(JsmEditorViewModel.DefaultFontSize, editor.Vm.EditorFontSize);

            DS4MapperTest.AppSettingsStore store = new DS4MapperTest.AppSettingsStore();
            Assert.AreEqual(0, store.JsmEditorFontSize, "default");
            store.JsmEditorFontSize = 18;
            string json = Newtonsoft.Json.JsonConvert.SerializeObject(new DS4MapperTest.AppSettingsSerializer(store));
            DS4MapperTest.AppSettingsStore loaded = new DS4MapperTest.AppSettingsStore();
            Newtonsoft.Json.JsonConvert.PopulateObject(json, new DS4MapperTest.AppSettingsSerializer(loaded));
            Assert.AreEqual(18, loaded.JsmEditorFontSize, "persisted");
        }

        [TestMethod]
        public void ExportFileName_IsTheProfileName_MadeSafe()
        {
            Editor editor = new Editor(Profile());
            editor.Vm.ExportFileName = "My: profile?.txt";
            Assert.AreEqual("My_ profile_.txt", editor.Vm.ExportFileName);
        }

        // ---- naming --------------------------------------------------------------------------------

        // The feature is the "JSM Editor" wherever the user reads it: the strings of the editor's view
        // model and view, the New Profile panel and the dialogs.
        [TestMethod]
        public void TheEditorIsCalledJsmEditor_Everywhere()
        {
            string app = Path.Combine(RepoRoot(), "DS4MapperTest");
            List<string> files = Directory.GetFiles(Path.Combine(app, "ViewModels", "Jsm"), "*.cs")
                .Concat(Directory.GetFiles(Path.Combine(app, "Views", "Jsm"), "*.*"))
                .Concat(new[]
                {
                    Path.Combine(app, "MainWindow.xaml"), Path.Combine(app, "MainWindow.xaml.cs"),
                    Path.Combine(app, "ViewModels", "NewProfileCreateViewModel.cs"), Path.Combine(app, "Jsm", "Sync", "JsmNewTextProfile.cs"),
                })
                .ToList();

            Regex literal = new Regex("\"[^\"\\r\\n]*\"");
            List<string> found = new List<string>();
            foreach (string file in files)
            {
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string code = lines[i].TrimStart();
                    if (code.StartsWith("//")) continue;
                    foreach (Match match in literal.Matches(lines[i]))
                    {
                        if (match.Value.Contains("JSM Text") || match.Value.Contains("JSM text"))
                        {
                            found.Add(Path.GetFileName(file) + ":" + (i + 1) + " " + match.Value);
                        }
                    }
                }
            }

            Assert.AreEqual(0, found.Count, string.Join("; ", found));
            StringAssert.Contains(File.ReadAllText(Path.Combine(app, "MainWindow.xaml")), "<TextBlock Text=\"JSM Editor\"");
            StringAssert.Contains(File.ReadAllText(Path.Combine(app, "Views", "Jsm", "JsmEditorServices.cs")), "\"Export from JSM Editor\"");
            StringAssert.Contains(File.ReadAllText(Path.Combine(app, "Views", "Jsm", "JsmEditorServices.cs")), "\"Import into JSM Editor\"");
        }

        private static string RepoRoot()
        {
            string directory = AppContext.BaseDirectory;
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory, "DS4MapperTest.sln")))
                {
                    return directory;
                }

                directory = Path.GetDirectoryName(directory);
            }

            Assert.Fail("DS4MapperTest.sln was not found above " + AppContext.BaseDirectory);
            return null;
        }
    }
}

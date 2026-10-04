namespace DS4MapperUnitTests
{
    [TestClass]
    public class FlickTurnEditorStabilityTests
    {
        // HandyControl's NumericUpDown writes its Minimum into the binding while it initialises,
        // before the real number arrives. For Duration that Minimum is 1, so reopening the
        // editor after a save showed the Flick Turn at 1 ms and then stored it. Every number
        // bound into the Flick Turn panel has to ignore that write.
        [TestMethod]
        public void FlickTurnFieldsIgnoreTheNumericUpDownInitialisationWrite()
        {
            string source = ReadSourceFile("DS4MapperTest", "ViewModels", "ButtonActionEditViewModel.cs");

            foreach (string property in new[]
            {
                "public double CameraTurnAngle",
                "public double CameraTurnDurationMs",
                "public double CameraTurnAccelerationMultiplier",
            })
            {
                StringAssert.Contains(ExtractBlock(source, property), "if (!_cameraTurnReady) return;",
                    $"{property} is bound to a NumericUpDown and must ignore its init write.");
            }
        }

        // Saving rebuilds the editor from the stored profile. Without remembering the view,
        // the window jumped back to the top on every save.
        [TestMethod]
        public void SavingKeepsTheEditorScrollPositionAndTabs()
        {
            string window = ReadSourceFile("DS4MapperTest", "MainWindow.xaml.cs");
            string rebind = ExtractBlock(window, "private void RebindEditorToLiveProfile()");

            StringAssert.Contains(rebind, "EditorViewState.Capture(this)");
            StringAssert.Contains(rebind, "viewState.RestoreWhenReady(this, Dispatcher");
            StringAssert.Contains(rebind, "InlineBindingEditorService.GetOpenQuickBindIndex(this)",
                "The inline editor opened from a binding's settings cog has to be remembered.");
            StringAssert.Contains(rebind, "InlineBindingEditorService.ReopenQuickBindEditor(this, reopenInlineEditorIndex)",
                "...and reopened on the rebuilt editor instead of being left closed.");
            Assert.IsTrue(rebind.IndexOf("EditorViewState.Capture", StringComparison.Ordinal) <
                rebind.IndexOf("DataContext = null", StringComparison.Ordinal),
                "The view has to be captured before the editor is torn down.");
        }

        private static string ExtractBlock(string source, string declaration)
        {
            int start = source.IndexOf(declaration, StringComparison.Ordinal);
            Assert.IsTrue(start >= 0, $"Could not find '{declaration}' in the source.");

            int depth = 0;
            bool opened = false;
            for (int i = start; i < source.Length; i++)
            {
                if (source[i] == '{')
                {
                    depth++;
                    opened = true;
                }
                else if (source[i] == '}')
                {
                    depth--;
                    if (opened && depth == 0) return source.Substring(start, i - start + 1);
                }
            }

            Assert.Fail($"Unbalanced braces after '{declaration}'.");
            return null;
        }

        private static string ReadSourceFile(params string[] relativeSegments)
        {
            string directory = AppDomain.CurrentDomain.BaseDirectory;
            while (directory != null && !File.Exists(Path.Combine(directory, "DS4MapperTest.sln")))
            {
                directory = Path.GetDirectoryName(directory);
            }

            Assert.IsNotNull(directory, "Could not locate the repository root (DS4MapperTest.sln).");

            string path = Path.Combine(new[] { directory }.Concat(relativeSegments).ToArray());
            Assert.IsTrue(File.Exists(path), $"Expected source file not found: {path}");
            return File.ReadAllText(path);
        }
    }
}

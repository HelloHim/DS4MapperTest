namespace DS4MapperUnitTests
{
    [TestClass]
    public class KeyboardKeyListOrderTests
    {
        // Escape is the key people look for first, so it leads the keyboard key list instead of
        // sitting after the digits. Items take their index from the order they are listed, and
        // profiles store the key code rather than the index, so reordering is safe.
        [TestMethod]
        public void EscapeIsTheFirstKeyboardKey()
        {
            string source = ReadSourceFile("DS4MapperTest", "ViewModels", "ButtonActionEditViewModel.cs");

            int list = source.IndexOf("keyboardComboItems.AddRange(new KeyboardCodeItem[]", StringComparison.Ordinal);
            Assert.IsTrue(list >= 0, "Could not find the keyboard key list.");

            int firstItem = source.IndexOf("new KeyboardCodeItem(", list, StringComparison.Ordinal);
            string firstLine = source.Substring(firstItem, source.IndexOf('\n', firstItem) - firstItem);

            StringAssert.Contains(firstLine, "\"Escape\"");
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(source,
                "new KeyboardCodeItem\\(\"Escape\"").Count, "Escape must be listed exactly once.");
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

using DS4MapperTest.Jsm.Commands;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmCompatibilityDocsTests
    {
        [TestMethod]
        public void Docs_ListsEveryCommandOnce_GroupedByCategory()
        {
            string text = JsmCompatibilityDocs.Generate(JsmCommandTable.Default);

            Assert.IsTrue(text.StartsWith("# JoyShockMapper compatibility\n"));
            Assert.IsTrue(text.EndsWith("|\n"));
            Assert.IsFalse(text.Contains("\r"));
            foreach (JsmCommand command in JsmCommandTable.Default.All)
            {
                string cell = "| `" + command.Info.Name + "` |";
                int first = text.IndexOf(cell, StringComparison.Ordinal);
                Assert.IsTrue(first >= 0, command.Info.Name);
                Assert.AreEqual(-1, text.IndexOf(cell, first + 1, StringComparison.Ordinal), "listed twice: " + command.Info.Name);
            }

            StringAssert.Contains(text, "## Gyro (");
            StringAssert.Contains(text, "## JSM-CC (");
            StringAssert.Contains(text, "| `GYRO_SENS` | Setting | Implemented |  | 0 |  |");
            StringAssert.Contains(text, "| `HOLD_PRESS_TIME` | Setting | Implemented |  | 150 | ms |");
            StringAssert.Contains(text, "| `TRACKBALL_DECAY` | Setting | Implemented |");
            StringAssert.Contains(text, "| **Total** | " + JsmCommandTable.Default.Count + " |");
        }

        // docs/jsm-compatibility.md is generated: this fails when it differs from the command table. To rewrite
        // it, set JSM_UPDATE_DOCS=1 and run this test.
        [TestMethod]
        public void Docs_CompatibilityMatrix_IsUpToDate()
        {
            string expected = JsmCompatibilityDocs.Generate(JsmCommandTable.Default);
            string folder = AppContext.BaseDirectory;
            while (folder != null && !File.Exists(Path.Combine(folder, "DS4MapperTest.sln")))
            {
                folder = Path.GetDirectoryName(folder);
            }

            Assert.IsNotNull(folder, "DS4MapperTest.sln not found above " + AppContext.BaseDirectory);
            string path = Path.Combine(folder, "docs", "jsm-compatibility.md");
            if (Environment.GetEnvironmentVariable("JSM_UPDATE_DOCS") == "1")
            {
                File.WriteAllText(path, expected, new System.Text.UTF8Encoding(false));
            }

            // The file is a private note and is not tracked (.gitignore), so a fresh clone such as CI does not have it.
            if (!File.Exists(path))
            {
                Assert.Inconclusive("docs/jsm-compatibility.md is not here (it is not tracked); run with JSM_UPDATE_DOCS=1 to write it");
            }

            Assert.AreEqual(expected, File.ReadAllText(path).Replace("\r\n", "\n"), "docs/jsm-compatibility.md is out of date; run with JSM_UPDATE_DOCS=1");
        }
    }
}

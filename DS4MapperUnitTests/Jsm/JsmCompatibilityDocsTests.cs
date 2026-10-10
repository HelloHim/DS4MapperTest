using DS4MapperTest.Jsm.Commands;
using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmCompatibilityDocsTests
    {
        private const string UpdateVariable = "JSM_UPDATE_DOCS";

        // The repository root is the folder with the solution file.
        private static string FindDocsPath()
        {
            string directory = AppContext.BaseDirectory;
            while (!string.IsNullOrEmpty(directory))
            {
                if (File.Exists(Path.Combine(directory, "DS4MapperTest.sln")))
                {
                    return Path.Combine(directory, "docs", "jsm-compatibility.md");
                }

                directory = Path.GetDirectoryName(directory.TrimEnd(Path.DirectorySeparatorChar));
            }

            Assert.Fail("DS4MapperTest.sln was not found above " + AppContext.BaseDirectory);
            return null;
        }

        private static string Normalise(string text)
        {
            return text.Replace("\r\n", "\n");
        }

        [TestMethod]
        public void Docs_CompatibilityMatrix_IsUpToDate()
        {
            string generated = JsmCompatibilityDocs.Generate(JsmCommandTable.Default);
            string path = FindDocsPath();

            if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
            {
                File.WriteAllText(path, generated.Replace("\n", "\r\n"), new UTF8Encoding(false));
            }

            Assert.IsTrue(File.Exists(path), "docs/jsm-compatibility.md is missing. Regenerate it: set " + UpdateVariable +
                "=1 and run this test (dotnet test DS4MapperUnitTests/DS4MapperUnitTests.csproj -c \"Debug Tests\" -p:Platform=x64 --filter FullyQualifiedName~Docs_CompatibilityMatrix_IsUpToDate).");
            string checkedIn = Normalise(File.ReadAllText(path, Encoding.UTF8));
            Assert.AreEqual(generated, checkedIn,
                "docs/jsm-compatibility.md differs from the command table. Regenerate it: set " + UpdateVariable +
                "=1 and run this test (PowerShell: $env:" + UpdateVariable + "='1'; dotnet test DS4MapperUnitTests/DS4MapperUnitTests.csproj -c \"Debug Tests\" -p:Platform=x64 --filter FullyQualifiedName~Docs_CompatibilityMatrix_IsUpToDate), then commit the file.");
        }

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
            StringAssert.Contains(text, "| `LRING` | Button | Pending | Step 12 |");
            StringAssert.Contains(text, "| **Total** | " + JsmCommandTable.Default.Count + " |");
        }
    }
}

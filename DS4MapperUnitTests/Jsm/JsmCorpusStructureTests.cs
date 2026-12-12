using DS4MapperTest.Jsm.Document;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmCorpusStructureTests
    {
        private static readonly string[] ConfigNames =
        {
            "GyroConfigs/Desktop.txt", "GyroConfigs/_2Dcalibrate.txt", "GyroConfigs/_2Dmouse.txt", "GyroConfigs/_2Dtemplate.txt",
            "GyroConfigs/_3Dcalibrate.txt", "GyroConfigs/_3Dmouse.txt", "GyroConfigs/_3Dtemplate.txt", "GyroConfigs/ds4.txt",
            "GyroConfigs/xbox.txt", "GyroConfigs/xbox_joycons.txt", "OnReset.txt", "OnStartup.txt", "OnReconnect.txt",
        };

        private static string Errors(JsmDocument document)
        {
            return string.Join("; ", document.Diagnostics.Where(item => item.Severity == JsmSeverity.Error)
                .Select(item => $"{item.Line}:{item.Span.Start} {item.Code}"));
        }

        [TestMethod]
        public void AllThirteenShippedFilesArePresent()
        {
            foreach (string name in ConfigNames)
            {
                Assert.IsTrue(JsmCorpus.Configs.Any(file => file.Name == name), name);
                Assert.IsTrue(JsmCorpus.Get(name).Text.Length > 0, name);
            }
        }

        [TestMethod]
        public void ShippedConfigs_AreLosslessAndHaveNoStructuralErrors()
        {
            foreach (JsmCorpusFile file in JsmCorpus.Configs)
            {
                JsmDocument document = JsmDocument.Parse(file.Text);

                JsmTestHelpers.AssertWellFormed(document, file.Text);
                Assert.AreEqual("", Errors(document), file.Name);
            }
        }

        [TestMethod]
        public void Desktop_IncludesItsConfigFiles()
        {
            JsmDocument document = JsmDocument.Parse(JsmCorpus.Get("GyroConfigs/Desktop.txt").Text);
            string[] includes = document.Lines.Where(line => line.Form == JsmLineForm.Include)
                .Select(line => line.IncludePath).ToArray();

            Assert.IsTrue(includes.Length >= 1, string.Join(",", includes));
            CollectionAssert.Contains(includes, "GyroConfigs/_2Dmouse.txt");
        }

        [TestMethod]
        public void EverySnippetIsClassified()
        {
            Assert.AreEqual(55, JsmCorpus.Snippets.Count());
            foreach (JsmCorpusFile snippet in JsmCorpus.Snippets)
            {
                Assert.IsTrue(JsmCorpus.SnippetClassification.ContainsKey(snippet.Name), snippet.Name);
            }
        }

        [TestMethod]
        public void ConfigSnippets_HaveNoStructuralErrors_AndProseOnlyJsm0205()
        {
            foreach (JsmCorpusFile snippet in JsmCorpus.Snippets)
            {
                JsmDocument document = JsmDocument.Parse(snippet.Text);
                JsmTestHelpers.AssertWellFormed(document, snippet.Text);
                bool isConfig = JsmCorpus.SnippetClassification[snippet.Name] == "config";

                if (isConfig)
                {
                    Assert.AreEqual("", Errors(document), snippet.Name);
                }
                else
                {
                    foreach (JsmDiagnostic diagnostic in document.Diagnostics.Where(item => item.Severity == JsmSeverity.Error))
                    {
                        Assert.AreEqual(JsmDiagnosticCodes.ExpectedEquals, diagnostic.Code, snippet.Name);
                    }
                }
            }
        }
    }
}

using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;

namespace DS4MapperUnitTests.Jsm
{
    // Every real JoyShockMapper config and README snippet, resolved against the command table.
    [TestClass]
    public class JsmCorpusCommandTests
    {
        private static JsmCommandTable Table => JsmCommandTable.Default;

        private static IEnumerable<JsmCorpusFile> ConfigLikeFiles()
        {
            return JsmCorpus.Configs.Concat(JsmCorpus.Snippets.Where(snippet => JsmCorpus.SnippetClassification[snippet.Name] == "config"));
        }

        private static string Where(string file, JsmDocument document, JsmDiagnostic diagnostic)
        {
            return file + ":" + diagnostic.Line + " " + diagnostic.Code + " [" + document.Lines[diagnostic.Line - 1].Raw + "]";
        }

        [TestMethod]
        public void NoShippedConfigOrConfigSnippetHasAnUnknownCommand()
        {
            List<string> unknown = new List<string>();
            foreach (JsmCorpusFile file in ConfigLikeFiles())
            {
                JsmDocument document = JsmDocument.Parse(file.Text, Table);
                foreach (JsmDiagnostic diagnostic in document.Diagnostics.Where(item => item.Code == JsmDiagnosticCodes.UnknownCommand))
                {
                    unknown.Add(Where(file.Name, document, diagnostic));
                }
            }

            Assert.AreEqual(0, unknown.Count, "JSM0101 on: " + string.Join("; ", unknown));
        }

        [TestMethod]
        public void NoShippedConfigOrConfigSnippetHasAnError()
        {
            List<string> errors = new List<string>();
            foreach (JsmCorpusFile file in ConfigLikeFiles())
            {
                JsmDocument document = JsmDocument.Parse(file.Text, Table);
                foreach (JsmDiagnostic diagnostic in document.Diagnostics.Where(item => item.Severity == JsmSeverity.Error))
                {
                    errors.Add(Where(file.Name, document, diagnostic));
                }
            }

            Assert.AreEqual(0, errors.Count, string.Join("; ", errors));
        }

        [TestMethod]
        public void EveryCorpusLineHasAStatus_AndParsingStaysLossless()
        {
            foreach (JsmCorpusFile file in JsmCorpus.All)
            {
                JsmDocument document = JsmDocument.Parse(file.Text, Table);

                JsmTestHelpers.AssertWellFormed(document, file.Text);
                foreach (JsmLine line in document.Lines)
                {
                    bool hasError = line.Diagnostics.Any(item => item.Severity == JsmSeverity.Error);
                    Assert.AreEqual(hasError, line.Status == JsmLineStatus.Error, file.Name + " [" + line.Raw + "]");
                    if (line.Kind == JsmLineKind.Command && line.Form != JsmLineForm.Include && !hasError)
                    {
                        Assert.IsNotNull(line.Command, file.Name + " [" + line.Raw + "]");
                    }
                }
            }
        }

        [TestMethod]
        public void ShippedConfigs_AreClassifiedLineByLine()
        {
            Dictionary<JsmLineStatus, int> counts = new Dictionary<JsmLineStatus, int>();
            foreach (JsmCorpusFile file in JsmCorpus.Configs)
            {
                foreach (JsmLine line in JsmDocument.Parse(file.Text, Table).Lines.Where(item => item.Kind == JsmLineKind.Command))
                {
                    counts.TryGetValue(line.Status, out int count);
                    counts[line.Status] = count + 1;
                }
            }

            Assert.IsFalse(counts.ContainsKey(JsmLineStatus.Error));
            Assert.IsTrue(counts[JsmLineStatus.Ok] > 100, "most shipped lines are valid and run: " + counts[JsmLineStatus.Ok]);
            Assert.IsTrue(counts[JsmLineStatus.Ok] > counts[JsmLineStatus.Pending], "more shipped lines run than wait for a later step: " + counts[JsmLineStatus.Pending]);
            Assert.IsTrue(counts[JsmLineStatus.Pending] > 0, "stick and trigger settings still wait for Steps 12 and 13");
            Assert.IsTrue(counts.ContainsKey(JsmLineStatus.Ignored), "OnStartup, xbox_joycons and the like use console commands");
        }

        [TestMethod]
        public void KnownShippedLines_ResolveToTheExpectedCommands()
        {
            JsmDocument desktop = JsmDocument.Parse(JsmCorpus.Get("GyroConfigs/Desktop.txt").Text, Table);
            JsmLine plus = desktop.Lines.First(line => line.Raw.StartsWith("+ = "));
            Assert.AreEqual("+", plus.Command.Name);
            Assert.AreEqual(JsmCommandKind.Button, plus.Command.Kind);

            JsmDocument template = JsmDocument.Parse(JsmCorpus.Get("GyroConfigs/_3Dtemplate.txt").Text, Table);
            Assert.IsTrue(template.Lines.Any(line => line.Command != null && line.Command.Name == "GYRO_SENS"
                || line.Command != null && line.Command.Name == "REAL_WORLD_CALIBRATION"), "a gyro setting is present");

            JsmDocument joycons = JsmDocument.Parse(JsmCorpus.Get("GyroConfigs/xbox_joycons.txt").Text, Table);
            JsmLine reconnect = joycons.Lines.First(line => line.Raw.StartsWith("RECONNECT_CONTROLLERS"));
            Assert.AreEqual(JsmLineStatus.Ignored, reconnect.Status);
        }

        [TestMethod]
        public void ProseSnippets_StillOnlyReportExpectedEquals_OrUnknownCommands()
        {
            foreach (JsmCorpusFile snippet in JsmCorpus.Snippets.Where(item => JsmCorpus.SnippetClassification[item.Name] == "prose"))
            {
                JsmDocument document = JsmDocument.Parse(snippet.Text, Table);

                JsmTestHelpers.AssertWellFormed(document, snippet.Text);
                foreach (JsmDiagnostic diagnostic in document.Diagnostics.Where(item => item.Severity == JsmSeverity.Error))
                {
                    CollectionAssert.Contains(new[] { JsmDiagnosticCodes.ExpectedEquals, JsmDiagnosticCodes.UnknownCommand }, diagnostic.Code,
                        Where(snippet.Name, document, diagnostic));
                }
            }
        }
    }
}

using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // The text a profile opens with lists every setting the app and the text share, also at the default value, the way JSM_custom_curve's
    // editor lists them: a default line says what its absence says, so it changes nothing about the profile.
    [TestClass]
    public class JsmCompleteTextTests
    {
        private static JObject Json(UniversalProfile model) => UniversalProfileSerializer.ToJObject(model);

        [TestMethod]
        public void EveryTemplate_CompleteTextListsMoreSettings_AndMergesBackUnchanged()
        {
            int richer = 0, total = 0;
            foreach ((string name, UniversalProfile profile) in JsmMergeTestKit.Templates())
            {
                (string plain, _) = JsmExporter.Generate(profile);
                (string complete, JsmGenerationReport report) = JsmExporter.GenerateComplete(profile);
                Assert.IsTrue(report.Succeeded, name);
                UniversalProfile merged = JsmMergeTestKit.Merge(profile, complete).Model;
                Assert.IsTrue(JToken.DeepEquals(Json(profile), Json(merged)), name + ": the complete text says the same as the profile");
                int plainLines = plain.Split('\n').Length, completeLines = complete.Split('\n').Length;
                Assert.IsTrue(completeLines >= plainLines, name);
                richer += completeLines > plainLines + 20 ? 1 : 0;
                total++;
            }

            Assert.AreEqual(total, richer, "every template lists far more than the buttons and the sensitivity");
        }

        [TestMethod]
        public void TheDefaultLines_AreTheCommandsDefaults()
        {
            foreach ((string name, UniversalProfile profile) in JsmMergeTestKit.Templates().Take(6))
            {
                (string plain, _) = JsmExporter.Generate(profile);
                JsmDocument written = JsmDocument.Parse(plain, JsmCommandTable.Default);
                HashSet<string> keys = written.Lines.Select(line => line.CommandKey).Where(key => key != null).ToHashSet(StringComparer.OrdinalIgnoreCase);
                JsmDocument all = JsmDocument.Parse(JsmExporter.GenerateComplete(profile).Text, JsmCommandTable.Default);
                foreach (JsmLine line in all.Lines.Where(line => line.CommandKey != null && !keys.Contains(line.CommandKey)))
                {
                    JsmCommand command = line.CommandHandler;
                    Assert.IsNotNull(command, name + ": " + line.Raw);
                    Assert.AreEqual(command.Info.DefaultText, line.Raw.Substring(line.Raw.IndexOf('=') + 1).Trim(), name + ": " + line.Raw);
                }
            }
        }

        [TestMethod]
        public void ATextWrittenBefore_GetsTheLinesItLacks_WhenTheEditorOpens_AndKeepsItsOwnLines()
        {
            const string text = "# my aim\r\nRESET_MAPPINGS\r\nGYRO_SENS = 2 # aim\r\nE = R E\r\n";
            UniversalProfile profile = JsmMergeTestKit.Merge(JsmBaseline.CreateNewTextProfile("older"), text).Model;
            JsmProfileTextStore.Write(profile, text, JsmProfileTextStore.Hash(text));

            JsmProfileSession plain = JsmProfileSession.FromProfile(profile, null, null);
            Assert.AreEqual(text, plain.DraftText, "a session made from a profile loads the text as it is");

            JsmProfileSession opened = JsmProfileSession.Open(profile, null, null);
            StringAssert.StartsWith(opened.DraftText, "# Required Settings\r\nRESET_MAPPINGS\r\nTELEMETRY_ENABLED = ON\r\nTELEMETRY_PORT = 8974\r\n", "the text opens laid out, with the required lines first");
            StringAssert.Contains(opened.DraftText, "GYRO_SENS = 2 # aim");
            StringAssert.Contains(opened.DraftText, "E = R E");
            Assert.IsTrue(opened.DraftText.Length > text.Length + 500, "the lines it lacked are listed");
            Assert.IsFalse(opened.IsDraftDirty);
            Assert.IsFalse(opened.HasUnappliedChanges);
            Assert.IsTrue(JToken.DeepEquals(Json(profile), Json(JsmMergeTestKit.Merge(profile, opened.DraftText).Model)), "the profile is the same");
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(opened.DraftText, @"(?m)^GYRO_SENS\b").Count, "GYRO_SENS is listed once, as the user wrote it");

            // Saving lays the text out as the editor lays it out; the lines are kept.
            UniversalProfile saved = profile.Clone();
            opened.StampInto(saved);
            string stored = JsmProfileTextStore.Read(saved).Text;
            StringAssert.Contains(stored, "GYRO_SENS = 2 # aim");
            StringAssert.StartsWith(stored, "# Required Settings\r\nRESET_MAPPINGS\r\n");
            Assert.IsTrue(stored.Length > text.Length + 500);
        }

        [TestMethod]
        public void ATextWithUnappliedTyping_IsLeftAsItIs_WhenTheEditorOpens()
        {
            const string applied = "GYRO_SENS = 2\r\n";
            const string typed = "GYRO_SENS = 3\r\n";
            UniversalProfile profile = JsmMergeTestKit.Merge(JsmBaseline.CreateNewTextProfile("typed"), applied).Model;
            JsmProfileTextStore.Write(profile, typed, JsmProfileTextStore.Hash(applied));
            JsmProfileSession opened = JsmProfileSession.Open(profile, null, null);
            Assert.AreEqual(typed, opened.DraftText);
        }
    }
}

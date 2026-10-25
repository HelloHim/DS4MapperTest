using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    // The shipped JSM configs merged into the JSM baseline: the result validates, compiles,
    // loads in the real mapper, and survives both the universal and the legacy save. The base
    // layer and the merge report are pinned by golden files (golden/<name>.buttons.json);
    // rewrite them with JSM_UPDATE_GOLDEN=1 after reviewing a change.
    [TestClass]
    public class JsmMergeCorpusTests
    {
        private const string UpdateVariable = "JSM_UPDATE_GOLDEN";

        private static readonly string[] Configs = { "GyroConfigs/Desktop.txt", "GyroConfigs/_3Dtemplate.txt" };

        private static JsmMergeResult MergeConfig(string name)
        {
            JsmScriptState state = JsmMergeTestKit.State(JsmCorpus.Get(name).Text, JsmInterpreterTestKit.CorpusResolver());
            JsmMergeResult result = JsmMergeCompiler.Merge(JsmBaseline.CreateProfile(Path.GetFileNameWithoutExtension(name)), state);
            Assert.IsTrue(result.Succeeded, name + ": " + string.Join("; ", result.Diagnostics.Select(d => d.Code + " " + d.Message)));
            return result;
        }

        // The base layer's actions and bindings, the report and the diagnostics, in a stable order.
        internal static string Golden(JsmMergeResult result)
        {
            JObject profile = JsmMergeTestKit.Json(result.Model);
            JObject layer = (JObject)profile["actionSets"].Single(set => (int)set["index"] == 0)["layers"].Single(l => (int)l["index"] == 0);
            JObject golden = new JObject
            {
                ["actions"] = new JArray(layer["actions"].OrderBy(a => (int)a["id"])),
                ["bindings"] = new JArray(result.Model.Bindings.Where(b => b.ActionSet == 0 && b.ActionLayer == 0)
                    .OrderBy(b => b.Input.ToString(), StringComparer.Ordinal)
                    .Select(b => b.Input + " -> " + b.Action)),
                ["report"] = new JArray(result.Report.Entries.Select(entry => entry.ToString())),
                ["diagnostics"] = new JArray(result.Diagnostics
                    .OrderBy(d => d.Line).ThenBy(d => d.Code, StringComparer.Ordinal).ThenBy(d => d.Message, StringComparer.Ordinal)
                    .Select(d => d.Code + " line " + d.Line + ": " + d.Message)),
            };
            return golden.ToString(Formatting.Indented).Replace("\r\n", "\n") + "\n";
        }

        [TestMethod]
        public void Configs_MergeValidateAndLoad()
        {
            foreach (string name in Configs)
            {
                JsmMergeResult result = MergeConfig(name);
                Assert.IsTrue(UniversalProfileValidator.Validate(result.Model).IsValid, name);
                Assert.IsFalse(result.Report.NoChanges, name + " binds buttons");

                UniversalCompiledProfile compiled = UniversalProfileRuntimeCompiler.Compile(result.Model, JsmRig.Capabilities());
                Assert.IsTrue(compiled.UnsupportedBindings.All(b => !JsmButtonMap.HasRuntimeBinding(b.Input)), name + ": only side buttons may be dropped");

                // Loads through Mapper.LoadProfileFromJson and runs a few reports.
                JsmRig.FromModel(result.Model).Tick(5);
            }
        }

        [TestMethod]
        public void Configs_SurviveTheUniversalAndTheLegacySave()
        {
            foreach (string name in Configs)
            {
                JsmMergeResult result = MergeConfig(name);
                string json = UniversalProfileSerializer.Serialize(result.Model);
                UniversalProfile reloaded = UniversalProfileSerializer.Deserialize(json);
                Assert.AreEqual(json, UniversalProfileSerializer.Serialize(reloaded), name + ": universal round trip");
                Assert.IsTrue(UniversalProfileValidator.Validate(reloaded).IsValid);

                // The legacy JSON the mapper loads, saved by the app: no button action loses data.
                JObject legacy = JObject.Parse(UniversalProfileRuntimeCompiler.Compile(result.Model, JsmRig.Capabilities()).LegacyJson);
                JObject saved = TemplateProfileRoundTripTests.Save(legacy.ToString(Formatting.None));
                int checkedActions = 0;
                foreach (JObject action in legacy["ActionSets"][0]["ActionLayers"][0]["MappedActions"].OfType<JObject>())
                {
                    int id = (int)action["Id"];
                    JObject savedAction = saved["ActionSets"][0]["ActionLayers"][0]["MappedActions"].OfType<JObject>().SingleOrDefault(a => (int)a["Id"] == id);
                    Assert.IsNotNull(savedAction, name + " action " + id);
                    string loss = JsmModelEquivalence.FirstLoss(savedAction, action);
                    Assert.IsNull(loss, name + " action " + id + ": " + loss);
                    checkedActions++;
                }

                Assert.IsTrue(checkedActions > 0, name);
            }
        }

        [TestMethod]
        public void Configs_MatchTheirGoldenMerges()
        {
            string directory = JsmInterpreterTestKit.GoldenDirectory();
            bool update = Environment.GetEnvironmentVariable(UpdateVariable) == "1";
            List<string> different = new List<string>();
            foreach (string name in Configs)
            {
                string golden = Golden(MergeConfig(name));
                Assert.AreEqual(golden, Golden(MergeConfig(name)), name + ": the merge is deterministic");
                string path = Path.Combine(directory, Path.GetFileNameWithoutExtension(name) + ".buttons.json");
                JsmGoldenPreview.Write(path, golden);
                if (update)
                {
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(path, golden, new UTF8Encoding(false));
                }

                if (!File.Exists(path) || File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n") != golden)
                {
                    different.Add(Path.GetFileName(path));
                }
            }

            Assert.AreEqual(0, different.Count, "Golden merges differ or are missing: " + string.Join(", ", different) +
                ". Review the change, then regenerate with " + UpdateVariable + "=1.");
        }
    }
}

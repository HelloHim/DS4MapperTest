using DS4MapperTest;
using DS4MapperTest.Jsm.Projection;
using DS4MapperUnitTests.Jsm;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests
{
    // Every profile shipped in template_profiles/ survives the app's own load
    // and save: saving what was loaded is stable, and every action that holds
    // button funcs keeps all of its data.
    //
    // The whole file is not compared with the template: a save without a live
    // mapper writes no input bindings, writes enum values by their first name
    // ("X360_LT" comes back as "Axis5") and leaves out values at their
    // defaults. Those differences are the serializer's and are not data loss.
    [TestClass]
    public class TemplateProfileRoundTripTests
    {
        private static readonly HashSet<string> ButtonModes = new HashSet<string>(StringComparer.Ordinal)
        {
            "ButtonAction", "ButtonNoAction", "TriggerButtonAction", "TriggerDualStageAction", "DPadAction", "StickPadAction",
        };

        internal static IEnumerable<string> TemplateFiles()
        {
            return Directory.GetFiles(JsmSlotCorpus.TemplateFolder, "*.json", SearchOption.AllDirectories)
                .OrderBy(file => file, StringComparer.Ordinal);
        }

        internal static JObject Save(string json)
        {
            ProfileSerializer.EventInputMapper = new SendInputMapping();
            Profile profile = new Profile();
            profile.ActionSets.Clear();
            ProfileSerializer serializer = new ProfileSerializer(profile);
            JsonConvert.PopulateObject(json, serializer);
            serializer.PopulateProfile();
            return JObject.Parse(JsonConvert.SerializeObject(new ProfileSerializer(profile), Formatting.None));
        }

        [TestMethod]
        public void EveryTemplate_SavesTheSameJsonTwice()
        {
            List<string> failures = new List<string>();
            foreach (string file in TemplateFiles())
            {
                JObject saved = Save(File.ReadAllText(file));
                JObject savedAgain = Save(saved.ToString(Formatting.None));
                if (!JToken.DeepEquals(saved, savedAgain))
                {
                    failures.Add(Name(file) + ": " + JsmModelEquivalence.FirstDifference(saved, savedAgain));
                }
            }

            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures));
        }

        [TestMethod]
        public void EveryTemplate_KeepsEveryButtonActionWhole()
        {
            List<string> failures = new List<string>();
            int actions = 0;
            foreach (string file in TemplateFiles())
            {
                JObject original = JObject.Parse(File.ReadAllText(file));
                JObject saved = Save(original.ToString(Formatting.None));
                JArray originalSets = (JArray)original["ActionSets"];
                for (int set = 0; set < originalSets.Count; set++)
                {
                    JArray layers = (JArray)originalSets[set]["ActionLayers"];
                    for (int layer = 0; layer < layers.Count; layer++)
                    {
                        JArray savedActions = (JArray)saved["ActionSets"][set]["ActionLayers"][layer]["MappedActions"];
                        foreach (JObject action in ((JArray)layers[layer]["MappedActions"]).OfType<JObject>())
                        {
                            if (!ButtonModes.Contains(action["ActionMode"]?.ToString() ?? string.Empty)) continue;
                            actions++;
                            int id = int.Parse(action["Id"].ToString());
                            JObject savedAction = savedActions.OfType<JObject>().SingleOrDefault(candidate => (int)candidate["Id"] == id);
                            JObject expected = (JObject)action.DeepClone();
                            if ((string)expected["ActionMode"] == "TriggerDualStageAction" &&
                                expected["Settings"]?["DualStageMode"] is JValue oldMode)
                            {
                                string renamed = (string)oldMode == "HipFireExclusiveButtons" ? "MustSkip" : (string)oldMode;
                                oldMode.Value = renamed;
                            }
                            string loss = savedAction == null ? "the action is gone" : JsmModelEquivalence.FirstLoss(savedAction, expected);
                            if (loss != null) failures.Add(Name(file) + " action " + id + ": " + loss);
                        }
                    }
                }
            }

            Assert.IsTrue(actions >= 400, "button actions checked: " + actions);
            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures));
        }

        private static string Name(string file) => Path.GetRelativePath(JsmSlotCorpus.TemplateFolder, file);
    }
}

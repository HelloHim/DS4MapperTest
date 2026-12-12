using DS4MapperTest;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.TriggerActions;
using DS4MapperTest.Universal.Mapping;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static DS4MapperTest.TriggerActions.TriggerDualStageAction;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmTriggerModelTests
    {
        [TestMethod]
        [DataRow("Threshold", DualStageMode.NoSkip)]
        [DataRow("ExclusiveButtons", DualStageMode.NoSkipExclusive)]
        [DataRow("HipFire", DualStageMode.MaySkip)]
        [DataRow("HipFireExclusiveButtons", DualStageMode.MustSkip)]
        [DataRow("HairTrigger", DualStageMode.NoSkip)]
        public void OldSavedNames_LoadAsTheirReplacement(string oldName, DualStageMode expected)
        {
            string json = "{'Id':0,'ActionMode':'TriggerDualStageAction','Settings':{'DualStageMode':'" + oldName + "','HipFireDelay':75}}";
            TriggerDualStageActionSerializer serializer = JsonConvert.DeserializeObject<TriggerDualStageActionSerializer>(json);
            TriggerDualStageAction action = (TriggerDualStageAction)serializer.MapAction;
            Assert.AreEqual(expected, action.TriggerStateMode);
            Assert.AreEqual(75.0, action.TriggerSkipDelay);
            Assert.IsFalse(action.HairTrigger, "The removed mode is not the new hair-trigger option.");
            JObject saved = JObject.Parse(JsonConvert.SerializeObject(new TriggerDualStageActionSerializer(null, action)));
            Assert.AreEqual(expected.ToString(), (string)saved["Settings"]["DualStageMode"]);
            Assert.AreEqual(75.0, (double)saved["Settings"]["HipFireDelay"]);
        }

        [TestMethod]
        public void EveryNewMode_AndHairFlag_RoundTrip()
        {
            foreach (DualStageMode mode in Enum.GetValues<DualStageMode>())
            foreach (bool hair in new[] { false, true })
            {
                TriggerDualStageAction original = new TriggerDualStageAction { TriggerStateMode = mode, HairTrigger = hair, TriggerSkipDelay = 150.5 };
                string json = JsonConvert.SerializeObject(new TriggerDualStageActionSerializer(null, original));
                TriggerDualStageAction copy = (TriggerDualStageAction)JsonConvert.DeserializeObject<TriggerDualStageActionSerializer>(json).MapAction;
                Assert.AreEqual(mode, copy.TriggerStateMode);
                Assert.AreEqual(hair, copy.HairTrigger);
                Assert.AreEqual(150.5, copy.TriggerSkipDelay);
                TriggerButtonAction button = new TriggerButtonAction { HairTrigger = hair };
                json = JsonConvert.SerializeObject(new TriggerButtonActionSerializer(null, button));
                Assert.AreEqual(hair, ((TriggerButtonAction)JsonConvert.DeserializeObject<TriggerButtonActionSerializer>(json).MapAction).HairTrigger);
            }
        }

        [TestMethod]
        public void HairFlag_InheritsAndCanBeOverriddenOrSavedFalse()
        {
            TestMapper mapper = new TestMapper();
            TriggerDefinition definition = UniversalLegacyBindingMap.CreateTriggerDefinitions()["LeftTrigger"];
            TriggerButtonAction parent = new TriggerButtonAction { HairTrigger = true, TriggerDef = definition };
            parent.EventButton.ActionFuncs.Add(new NormalPressFunc());
            TriggerButtonAction child = new TriggerButtonAction();
            child.SoftCopyFromParent(parent);
            Assert.IsTrue(child.HairTrigger);
            Assert.AreNotSame(parent.EventButton, child.EventButton);
            Assert.AreNotSame(parent.EventButton.ActionFuncs[0], child.EventButton.ActionFuncs[0]);
            parent.HairTrigger = false;
            parent.RaiseNotifyPropertyChange(mapper, TriggerButtonAction.PropertyKeyStrings.HAIR_TRIGGER);
            Assert.IsFalse(child.HairTrigger);
            child.ChangedProperties.Add(TriggerButtonAction.PropertyKeyStrings.HAIR_TRIGGER);
            parent.HairTrigger = true;
            parent.RaiseNotifyPropertyChange(mapper, TriggerButtonAction.PropertyKeyStrings.HAIR_TRIGGER);
            Assert.IsFalse(child.HairTrigger);
            JObject saved = JObject.Parse(JsonConvert.SerializeObject(new TriggerButtonActionSerializer(null, child)));
            Assert.AreEqual(false, (bool)saved["Settings"]["HairTrigger"]);

            TriggerDualStageAction dualParent = new TriggerDualStageAction
            {
                HairTrigger = true, TriggerSkipDelay = 77.5, TriggerStateMode = DualStageMode.MustSkipR, TriggerDef = definition,
            };
            dualParent.SoftPullActButton.ActionFuncs.Add(new NormalPressFunc());
            dualParent.FullPullActButton.ActionFuncs.Add(new NormalPressFunc());
            TriggerDualStageAction dualChild = new TriggerDualStageAction();
            dualChild.SoftCopyFromParent(dualParent);
            Assert.IsTrue(dualChild.HairTrigger);
            Assert.AreEqual(77.5, dualChild.TriggerSkipDelay);
            Assert.AreEqual(DualStageMode.MustSkipR, dualChild.TriggerStateMode);
            Assert.AreNotSame(dualParent.SoftPullActButton.ActionFuncs[0], dualChild.SoftPullActButton.ActionFuncs[0]);
            Assert.AreNotSame(dualParent.FullPullActButton.ActionFuncs[0], dualChild.FullPullActButton.ActionFuncs[0]);
            dualParent.HairTrigger = false;
            dualParent.RaiseNotifyPropertyChange(mapper, PropertyKeyStrings.HAIR_TRIGGER);
            Assert.IsFalse(dualChild.HairTrigger);
            dualChild.ChangedProperties.Add(PropertyKeyStrings.HAIR_TRIGGER);
            dualParent.HairTrigger = true;
            dualParent.RaiseNotifyPropertyChange(mapper, PropertyKeyStrings.HAIR_TRIGGER);
            Assert.IsFalse(dualChild.HairTrigger);
            saved = JObject.Parse(JsonConvert.SerializeObject(new TriggerDualStageActionSerializer(null, dualChild)));
            Assert.AreEqual(false, (bool)saved["Settings"]["HairTrigger"]);
        }

        public TestContext TestContext { get; set; }

        // Captured by loading and saving every template trigger with commit ca359a0
        // in an isolated scratch build. This pins all pre-existing serializer aliases
        // and omissions; only the intentional mode rename/default may differ.
        [TestMethod]
        public void EveryTemplateTriggerSettings_SaveWithOnlyTheExpectedModeRename()
        {
            ProfileSerializer.EventInputMapper = new SendInputMapping();
            using Stream stream = typeof(JsmTriggerModelTests).Assembly.GetManifestResourceStream("TriggerTemplateBaseline.json");
            using StreamReader reader = new StreamReader(stream);
            JArray baseline = JArray.Parse(reader.ReadToEnd());
            Dictionary<string, string> names = new Dictionary<string, string>
            {
                ["Threshold"] = "NoSkip", ["ExclusiveButtons"] = "NoSkipExclusive", ["HipFire"] = "MaySkip",
                ["HipFireExclusiveButtons"] = "MustSkip", ["HairTrigger"] = "NoSkip",
            };
            Dictionary<string, JObject> current = new Dictionary<string, JObject>();
            string[] files = Directory.GetFiles(JsmSlotCorpus.TemplateFolder, "*.json", SearchOption.AllDirectories);
            foreach (string file in files)
            {
                JObject root = JObject.Parse(File.ReadAllText(file));
                foreach (JObject payload in root.Descendants().OfType<JObject>().Where(p => ((string)p["ActionMode"])?.StartsWith("Trigger", StringComparison.Ordinal) == true))
                {
                    current.Add(Path.GetRelativePath(JsmSlotCorpus.TemplateFolder, file).Replace('\\', '/') + " " + payload.Path, payload);
                }
            }
            foreach (JObject record in baseline)
            {
                string source = (string)record["source"];
                Assert.IsTrue(JToken.DeepEquals(record["raw"], current[source]), source + " template changed since the baseline");
                JObject expected = (JObject)record["saved"].DeepClone();
                if ((string)expected["ActionMode"] == "TriggerDualStageAction")
                {
                    string old = (string)expected["Settings"]["DualStageMode"];
                    expected["Settings"]["DualStageMode"] = names[old];
                    TestContext.WriteLine(source + ": DualStageMode " + old + " -> " + names[old]);
                    if (record["raw"]["Settings"]?["HipFireDelay"] == null)
                    {
                        expected["Settings"]["HipFireDelay"] = 150;
                        TestContext.WriteLine(source + ": missing HipFireDelay default 100 -> 150");
                    }
                }
                MapActionSerializer loaded = JsonConvert.DeserializeObject<MapActionSerializer>(current[source].ToString());
                loaded.PopulateMap();
                JObject saved = JObject.Parse(JsonConvert.SerializeObject(MapActionSerializerFactory.CreateSerializer(null, loaded.MapAction)));
                Assert.AreEqual(expected.ToString(), saved.ToString(), source);
                MapActionSerializer reloaded = JsonConvert.DeserializeObject<MapActionSerializer>(saved.ToString());
                reloaded.PopulateMap();
                Assert.AreEqual(saved.ToString(), JObject.Parse(JsonConvert.SerializeObject(MapActionSerializerFactory.CreateSerializer(null, reloaded.MapAction))).ToString(), source + " stable save");
            }
            Assert.AreEqual(34, files.Length);
            Assert.AreEqual(baseline.Count, current.Count);
            TestContext.WriteLine($"{files.Length} templates, {baseline.Count} trigger actions; no template was skipped.");
        }
        [TestMethod]
        public void UiDefaults_KeepThresholdsAndUse150Milliseconds()
        {
            Assert.AreEqual(30 / 255.0, new TriggerButtonAction().DeadZone.DeadZone);
            Assert.AreEqual(0.0, new TriggerDualStageAction().DeadMod.DeadZone);
            Assert.AreEqual(150.0, new TriggerDualStageAction().TriggerSkipDelay);
            Assert.IsFalse(new TriggerButtonAction().HairTrigger);
            Assert.IsFalse(new TriggerDualStageAction().HairTrigger);
            Assert.AreEqual(6, Enum.GetValues<DualStageMode>().Length);
        }
    }
}
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;

namespace DS4MapperUnitTests.Jsm
{
    // JsmLayerPlanner (JSM_PLAN.md 7.4, 8.6(c)(d), Step 11a): which chord layers a script needs on
    // a profile, their indexes, the bindings they hold, the hold funcs, and what happens to
    // registered layers whose chord is gone. The plans of representative scripts are golden files
    // (golden/chords/<case>.plan.json; rewrite with JSM_UPDATE_GOLDEN=1 after reviewing a change).
    [TestClass]
    public class JsmLayerPlannerTests
    {
        private const string UpdateVariable = "JSM_UPDATE_GOLDEN";

        private static JsmLayerPlan Plan(string text, UniversalProfile model = null)
        {
            return JsmLayerPlanner.Plan(JsmMergeTestKit.State(text), model ?? JsmMergeTestKit.Baseline());
        }

        private static string Layers(JsmLayerPlan plan)
        {
            return string.Join("; ", plan.Layers.Select(layer => JsmButtons.NameOf(layer.Chord) + "@" + layer.Index + " " + layer.Fate + " [" +
                string.Join(",", layer.Bindings.Select(binding => JsmButtons.NameOf(binding.Target))) + "]"));
        }

        private static string Holds(JsmLayerPlan plan)
        {
            return string.Join("; ", plan.Holds.Select(hold => hold.Layer + ":" + JsmButtons.NameOf(hold.Button) + "->" + hold.Holds));
        }

        private static string Retired(JsmLayerPlan plan)
        {
            return string.Join("; ", plan.Retired.Select(layer => JsmButtons.NameOf(layer.Chord) + "@" + layer.Index + " " + layer.Fate));
        }

        // A profile with the given set 0 layers above the base and a registry of (chord, layer).
        private static UniversalProfile Profile(string baseText, (int Index, string Name)[] layers, params (JsmButton Chord, int Layer)[] registered)
        {
            UniversalProfile model = JsmLayerKit.Base(baseText);
            foreach ((int index, string name) in layers)
            {
                JsmLayerKit.AddLayer(model, index, name);
            }

            model.ExtensionData["jsm"] = new JObject { ["version"] = 1, ["text"] = string.Empty };
            JsmProfileTextStore.WriteChordLayers(model, registered.Select(item =>
                new JsmChordLayerEntry(0, item.Layer, JsmLayerKit.Layer(model, item.Layer).Name, item.Chord)));
            return model;
        }

        // ---- golden plans --------------------------------------------------------------------------

        private static readonly (string Name, string Text)[] Cases =
        {
            ("l4d2", "W = R E # Reload / Use\nS = SPACE # Jump\nE = CONTROL # Crouch\nN = T # Voice Chat\n\n" +
                "L = Q NONE # Other weapon, hold to select with face button.\nL,W = 3 # Explosives\nL,S = 4 # Pills\nL,E = 5 # Medpack\nL,N = F # Flashlight\n"),
            ("trigger-chord", "ZL = RMOUSE\nE = C\nZL,E = X\n"),
            ("two-chords", "E = C\nW = Q\nL,E = X\nL,W = Z\nR,E = Y\n"),
            ("bound-chord-button", "L = Y\nL,E = X\n"),
            ("chord-button-in-another-chord", "L,E = X\nR,L = K\nR,E = Y\n"),
            ("stick-dpad-and-full-pull", "LUP,E = X\nUP,W = Z\nZLF,S = Q\n"),
            ("refused", "LSL,E = X\nL,UP = X\nL,ZR = X\nT1,E = X\nL,E = GYRO_OFF\nLEFT_STICK_MODE = AIM\nLUP,W = Z\nR,N = A\n"),
        };

        [TestMethod]
        public void Plans_MatchTheirGoldenFiles()
        {
            string directory = Path.Combine(JsmInterpreterTestKit.GoldenDirectory(), "chords");
            bool update = Environment.GetEnvironmentVariable(UpdateVariable) == "1";
            List<string> different = new List<string>();
            foreach ((string name, string text) in Cases)
            {
                string golden = Plan(text).ToJson().ToString(Formatting.Indented).Replace("\r\n", "\n") + "\n";
                Assert.AreEqual(golden, Plan(text).ToJson().ToString(Formatting.Indented).Replace("\r\n", "\n") + "\n", name + ": deterministic");
                string path = Path.Combine(directory, name + ".plan.json");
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

            Assert.AreEqual(0, different.Count, "Golden plans differ or are missing: " + string.Join(", ", different) +
                ". Review the change, then regenerate with " + UpdateVariable + "=1.");
        }

        [TestMethod]
        public void L4D2_OneLayerForL_HoldingTheFourChordBindings()
        {
            JsmLayerPlan plan = Plan(Cases[0].Text);
            Assert.AreEqual("L@1 Create [E,S,N,W]", Layers(plan), "targets in button order");
            Assert.AreEqual("0:L->1", Holds(plan));
            Assert.AreEqual("JSM chord L", plan.Layers[0].Name);
            Assert.IsTrue(plan.Layers[0].Bindings.Single(binding => binding.Target == JsmButton.W).Value.TryFormatBase(out string w));
            Assert.AreEqual("3", w);
            Assert.AreEqual("ButtonAction", (string)plan.Layers[0].Bindings[0].Payload["ActionMode"]);
            Assert.AreEqual("L -> set 0, layer 1 \"JSM chord L\"", string.Join("; ", plan.Registry));
            CollectionAssert.AreEqual(new[] { 1 }, plan.ManagedLayers.ToList());
            Assert.AreEqual(0, plan.Refused.Count);
        }

        [TestMethod]
        public void TwoChords_InButtonOrder_EachHeldFromTheBase()
        {
            JsmLayerPlan plan = Plan(Cases[2].Text);
            Assert.AreEqual("L@1 Create [E,W]; R@2 Create [E]", Layers(plan));
            Assert.AreEqual("0:L->1; 0:R->2", Holds(plan));

            // Button order, not text order: R's lines first still give L the lower index.
            Assert.AreEqual("L@1 Create [E]; R@2 Create [E]", Layers(Plan("R,E = Y\nL,E = X")));
        }

        [TestMethod]
        public void AChordButtonThatIsAlsoATarget_CarriesItsHoldFuncInTheOtherLayer()
        {
            JsmLayerPlan plan = Plan(Cases[4].Text);
            Assert.AreEqual("L@1 Create [E]; R@2 Create [L,E]", Layers(plan), "targets in button order: L comes before E");
            Assert.AreEqual("0:L->1; 0:R->2; 2:L->1", Holds(plan));
            JsmPlannedChordBinding inR = plan.Layers[1].Bindings.Single(binding => binding.Target == JsmButton.L);
            CollectionAssert.AreEqual(new[] { 1 }, inR.HoldLayers.ToList());
            Assert.AreEqual("[" + F("NormalPress", K("K"), "{\"Interruptable\":false}") + "," + JsmLayerKit.CompilerHold(1) + "]",
                inR.Payload["Functions"].ToString(Formatting.None));
        }

        [TestMethod]
        public void DoublePress_IsNotAChord()
        {
            JsmLayerPlan plan = Plan("N,N = X\nL,L = Y");
            Assert.AreEqual(0, plan.Layers.Count);
            Assert.AreEqual(0, plan.Refused.Count);
        }

        [TestMethod]
        public void ChordButtonsAndTargetsTheAppCannotUse_AreRefusedWithAReason()
        {
            JsmLayerPlan plan = Plan(Cases[6].Text);
            Assert.AreEqual("R@1 Create [N]", Layers(plan), "only the usable chord is planned");
            string refused = string.Join("\n", plan.Refused.Select(item => item.Subject + " " + item.Kind + " " + item.Step + ": " + item.Reason));
            StringAssert.Contains(refused, "LSL,E ChordButton 0: LSL cannot be used as a chord button: the app cannot read LeftSidePrimary yet");
            StringAssert.Contains(refused, "L,UP Target 12: a chord on a D-pad or stick direction (UP) arrives with Step 12");
            StringAssert.Contains(refused, "L,ZR Target 13: a chord on a trigger (ZR) arrives with Step 13");
            StringAssert.Contains(refused, "T1,E ChordButton 15: T1 cannot be used as a chord button yet: touch grid buttons arrive with the touchpad projection (Step 15)");
            StringAssert.Contains(refused, "L,E Value 0:");
            StringAssert.Contains(refused, "LUP,W ChordButton 12: LUP only works as a chord button while LEFT_STICK_MODE is NO_MOUSE");
            Assert.AreEqual(6, plan.Refused.Count, refused);
            Assert.IsTrue(plan.Refused.All(item => item.Line > 0), "every refusal names its line");
        }

        [TestMethod]
        public void AChordButtonWhoseSlotHoldsAnotherActionKind_IsRefused()
        {
            UniversalProfile model = JsmLayerKit.Base("E = C");
            JsmLayerKit.Bind(model, 0, UniversalInputId.LeftTrigger, JObject.Parse("{\"ActionMode\":\"TriggerTranslateAction\"}"));
            JsmLayerPlan plan = Plan("ZL,E = X", model);
            Assert.AreEqual(0, plan.Layers.Count);
            StringAssert.Contains(plan.Refused.Single().Reason, "ZL cannot be used as a chord button while the left trigger is a TriggerTranslateAction");
        }

        // ---- indexes and the registry ----------------------------------------------------------------

        [TestMethod]
        public void ANewChord_GetsMaxPlusOne_AndExistingIndexesNeverChange()
        {
            UniversalProfile model = Profile("E = C", new[] { (1, "Layer 2"), (2, "Layer 3") });
            string before = JsmMergeTestKit.Json(model).ToString(Formatting.None);
            JsmLayerPlan plan = Plan("L,E = X\nR,E = Y", model);
            Assert.AreEqual("L@3 Create [E]; R@4 Create [E]", Layers(plan));
            Assert.AreEqual(before, JsmMergeTestKit.Json(model).ToString(Formatting.None), "the planner never changes its input");
            Assert.AreEqual("L -> set 0, layer 3 \"JSM chord L\"; R -> set 0, layer 4 \"JSM chord R\"", string.Join("; ", plan.Registry));
        }

        [TestMethod]
        public void ARegisteredLayer_IsReused()
        {
            UniversalProfile model = Profile("E = C", new[] { (1, "Layer 2"), (2, "JSM chord L") }, (JsmButton.L, 2));
            JsmLayerPlan plan = Plan("L,E = X\nR,E = Y", model);
            Assert.AreEqual("L@2 Keep [E]; R@3 Create [E]", Layers(plan));
            CollectionAssert.AreEqual(new[] { 2, 3 }, plan.ManagedLayers.ToList());
        }

        [TestMethod]
        public void AStaleEntry_IsIgnored_AndANewLayerIsCreated()
        {
            UniversalProfile model = Profile("E = C", new[] { (1, "JSM chord L") }, (JsmButton.L, 1));
            JsmLayerKit.Layer(model, 1).Name = "My aim layer";
            JsmLayerPlan plan = Plan("L,E = X", model);
            Assert.AreEqual("L@2 Create [E]", Layers(plan), "the renamed layer is a UI layer now");
            Assert.AreEqual(0, plan.Retired.Count);
            CollectionAssert.AreEqual(new[] { 2 }, plan.ManagedLayers.ToList(), "its hold funcs are the user's");
        }

        // ---- removal (8.6(c)) ------------------------------------------------------------------------

        [TestMethod]
        public void LastLinesGone_TheTopLayerIsDeleted()
        {
            UniversalProfile model = Profile("E = C", new[] { (1, "JSM chord L") }, (JsmButton.L, 1));
            JsmLayerKit.Bind(model, 1, UniversalInputId.FaceButtonEast, P(F("NormalPress", K("X"), "{\"Interruptable\":false}")));
            JsmLayerPlan plan = Plan("E = C", model);
            Assert.AreEqual("L@1 Delete", Retired(plan));
            Assert.AreEqual(0, plan.Registry.Count);
            CollectionAssert.AreEqual(new[] { 1 }, plan.ManagedLayers.ToList(), "its hold funcs go");
        }

        [TestMethod]
        public void LastLinesGone_ALayerBelowAnotherIsEmptiedAndKept()
        {
            UniversalProfile model = Profile("E = C", new[] { (1, "JSM chord L"), (2, "My layer") }, (JsmButton.L, 1));
            JsmLayerPlan plan = Plan("E = C", model);
            Assert.AreEqual("L@1 KeepEmpty", Retired(plan));
            Assert.AreEqual("L -> set 0, layer 1 \"JSM chord L\"", string.Join("; ", plan.Registry), "kept for the chord");
            Assert.AreEqual(string.Empty, Holds(plan));

            // Lines for L later come back to the same layer.
            Assert.AreEqual("L@1 Keep [E]", Layers(Plan("L,E = X", model)));
        }

        [TestMethod]
        public void LastLinesGone_ALayerWithTheUsersContentIsUnregisteredAndKept()
        {
            UniversalProfile withWait = Profile("E = C", new[] { (1, "JSM chord L") }, (JsmButton.L, 1));
            JsmLayerKit.Bind(withWait, 1, UniversalInputId.FaceButtonEast, P(F("NormalPress", K("X") + ",{\"Type\":\"Wait\",\"Period\":50}")));
            JsmLayerPlan plan = Plan("E = C", withWait);
            Assert.AreEqual("L@1 Unregister", Retired(plan));
            StringAssert.Contains(plan.Retired[0].Reason, "UI only content");
            Assert.AreEqual(0, plan.Registry.Count);
            Assert.AreEqual(0, plan.ManagedLayers.Count, "its hold func on L becomes the user's");

            UniversalProfile withGyro = Profile("GYRO_SENS = 1", new[] { (1, "JSM chord L") }, (JsmButton.L, 1));
            JsmLayerKit.Bind(withGyro, 1, UniversalInputId.Gyroscope, JObject.Parse("{\"ActionMode\":\"GyroMouseAction\",\"Settings\":{\"Sensitivity\":2}}"));
            StringAssert.Contains(Plan("E = C", withGyro).Retired.Single().Reason, "Gyroscope is bound in it");

            UniversalProfile named = Profile("E = C", new[] { (1, "JSM chord L") }, (JsmButton.L, 1));
            JsmLayerKit.Bind(named, 0, UniversalInputId.FaceButtonWest, P(F("NormalPress", "{\"Type\":\"ApplyActionLayer\",\"Layer\":1}")));
            StringAssert.Contains(Plan("E = C", named).Retired.Single().Reason, "ApplyActionLayer output names it");
        }

        // Regression (found in Step 11a commit 3): the compiler's own hold func on the chord button is
        // not a reference of the user's to the layer, so it does not keep an empty layer alive.
        [TestMethod]
        public void TheCompilersOwnHoldFunc_IsNotTheUsersReferenceToTheLayer()
        {
            UniversalProfile model = Profile("E = C", new[] { (1, "JSM chord L") }, (JsmButton.L, 1));
            JsmLayerKit.AddFunc(model, 0, UniversalInputId.LeftShoulder, JsmLayerKit.CompilerHold(1));
            Assert.AreEqual("L@1 Delete", Retired(Plan("E = C", model)));

            JsmLayerKit.AddFunc(model, 0, UniversalInputId.RightShoulder, F("NormalPress", "{\"Type\":\"HoldActionLayer\",\"Layer\":1}," + K("A")));
            Assert.AreEqual("L@1 Unregister", Retired(Plan("E = C", model)), "a hold output the user made is a reference");
        }

        [TestMethod]
        public void ADeletedLayersIndex_GoesToTheNextNewChord()
        {
            UniversalProfile model = Profile("E = C", new[] { (1, "JSM chord L") }, (JsmButton.L, 1));
            JsmLayerPlan plan = Plan("R,E = Y", model);
            Assert.AreEqual("L@1 Delete", Retired(plan));
            Assert.AreEqual("R@1 Create [E]", Layers(plan));
            Assert.AreEqual("R -> set 0, layer 1 \"JSM chord R\"", string.Join("; ", plan.Registry));
        }

        [TestMethod]
        public void OneChordLineGone_OnlyThatBindingLeavesThePlan()
        {
            UniversalProfile model = Profile("E = C", new[] { (1, "JSM chord L") }, (JsmButton.L, 1));
            Assert.AreEqual("L@1 Keep [E]", Layers(Plan("L,E = X", model)));
            Assert.AreEqual(0, Plan("L,E = X", model).Retired.Count);
        }

        [TestMethod]
        public void AUserSlotForAChordButtonInAnotherChordLayer_GetsTheHoldFunc()
        {
            UniversalProfile model = Profile("E = C", new[] { (1, "JSM chord L"), (2, "JSM chord R") }, (JsmButton.L, 1), (JsmButton.R, 2));
            JsmLayerKit.Bind(model, 2, UniversalInputId.LeftShoulder, P(F("NormalPress", K("K") + ",{\"Type\":\"Wait\",\"Period\":5}")));
            JsmLayerPlan plan = Plan("L,E = X\nR,E = Y", model);
            Assert.AreEqual("0:L->1; 0:R->2; 2:L->1", Holds(plan));
        }

        // ---- determinism and fuzz ----------------------------------------------------------------------

        [TestMethod]
        public void PlanningTwice_GivesTheSamePlan()
        {
            UniversalProfile model = Profile("E = C", new[] { (1, "JSM chord L"), (2, "My layer") }, (JsmButton.L, 1));
            foreach ((string _, string text) in Cases)
            {
                JsmScriptState state = JsmMergeTestKit.State(text);
                Assert.AreEqual(JsmLayerPlanner.Plan(state, model).ToJson().ToString(), JsmLayerPlanner.Plan(state, model).ToJson().ToString(), text);
            }
        }

        // A random profile: a template or the baseline, random UI layers, random registered chord
        // layers (some with user content), random registry noise.
        internal static UniversalProfile RandomProfile(Random random, List<(string Name, UniversalProfile Profile)> templates)
        {
            int pick = random.Next(templates.Count + 1);
            UniversalProfile model = pick == templates.Count ? JsmMergeTestKit.Baseline() : templates[pick].Profile.Clone();
            UniversalProfileActionSet set = model.ActionSets.FirstOrDefault(item => item.Index == 0);
            if (set == null || !set.Layers.Any(layer => layer.Index == 0))
            {
                return model;
            }

            JsmButton[] chords = { JsmButton.L, JsmButton.R, JsmButton.ZL, JsmButton.ZR, JsmButton.E, JsmButton.N };
            List<JsmChordLayerEntry> entries = new List<JsmChordLayerEntry>();
            int next = set.Layers.Max(layer => layer.Index) + 1;
            for (int count = random.Next(4); count > 0; count--, next++)
            {
                JsmButton chord = chords[random.Next(chords.Length)];
                bool registered = random.Next(3) > 0 && !entries.Any(entry => entry.Chord == chord);
                string name = registered ? JsmChordLayerRegistry.LayerName(chord) : "Layer " + next;
                JsmLayerKit.AddLayer(model, next, name);
                if (random.Next(2) == 0)
                {
                    JsmLayerKit.Bind(model, next, UniversalInputId.FaceButtonEast, P(F("NormalPress", K("X"))));
                }

                if (random.Next(4) == 0)
                {
                    JsmLayerKit.Bind(model, next, UniversalInputId.FaceButtonSouth, P(F("NormalPress", K("Z") + ",{\"Type\":\"Wait\",\"Period\":5}")));
                }

                if (registered)
                {
                    entries.Add(new JsmChordLayerEntry(0, next, name, chord));
                }
            }

            if (random.Next(5) == 0)
            {
                entries.Add(new JsmChordLayerEntry(0, next + 3, "JSM chord W", JsmButton.W));
            }

            JsmProfileTextStore.WriteChordLayers(model, entries);
            if (random.Next(10) == 0 && model.ExtensionData["jsm"] is JObject jsm)
            {
                jsm["chordLayers"] = new JArray(5, "x", new JObject { ["layer"] = "1" });
            }

            return model;
        }

        [TestMethod]
        public void RandomScriptsAndProfiles_NeverThrow_AndKeepTheInvariants()
        {
            Random random = new Random(11_11);
            List<(string Name, UniversalProfile Profile)> templates = JsmMergeTestKit.Templates().ToList();
            List<string> failures = new List<string>();
            for (int i = 0; i < 2000 && failures.Count < 5; i++)
            {
                string script = JsmMergeFuzzTests.Script(random);
                UniversalProfile model = RandomProfile(random, templates);
                string before = JsmMergeTestKit.Json(model).ToString(Formatting.None);
                try
                {
                    JsmLayerPlan plan = JsmLayerPlanner.Plan(JsmMergeTestKit.State(script), model);
                    string problem = Invariants(plan, model);
                    if (problem == null && JsmMergeTestKit.Json(model).ToString(Formatting.None) != before) problem = "the profile changed";
                    if (problem == null)
                    {
                        // The registry and empty planned layers written into the profile keep it valid.
                        UniversalProfile written = model.Clone();
                        written.ActionSets.First(set => set.Index == 0).Layers.RemoveAll(layer => plan.Retired.Any(retired => retired.Fate == JsmChordLayerFate.Delete && retired.Index == layer.Index));
                        written.Bindings.RemoveAll(binding => binding.ActionSet == 0 && plan.Retired.Any(retired => retired.Fate == JsmChordLayerFate.Delete && retired.Index == binding.ActionLayer));
                        foreach (JsmPlannedChordLayer layer in plan.Layers.Where(layer => layer.Fate == JsmChordLayerFate.Create))
                        {
                            JsmLayerKit.AddLayer(written, layer.Index, layer.Name);
                        }
                        JsmProfileTextStore.WriteChordLayers(written, plan.Registry);
                        if (!UniversalProfileValidator.Validate(written).IsValid) problem = "the planned layers do not validate";
                        else if (!JsmChordLayerRegistry.Read(written).Entries.SequenceEqual(plan.Registry)) problem = "the planned registry is not valid on the planned profile";
                    }

                    if (problem != null) failures.Add("#" + i + ": " + problem + " <<" + script + ">>");
                }
                catch (Exception exception)
                {
                    failures.Add("#" + i + ": " + exception.GetType().Name + " " + exception.Message + " <<" + script + ">>");
                }
            }

            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures));
        }

        private static string Invariants(JsmLayerPlan plan, UniversalProfile model)
        {
            List<int> existing = model.ActionSets.First(set => set.Index == 0).Layers.Select(layer => layer.Index).ToList();
            List<int> deleted = plan.Retired.Where(layer => layer.Fate == JsmChordLayerFate.Delete).Select(layer => layer.Index).ToList();
            if (plan.Layers.Select(layer => layer.Index).Distinct().Count() != plan.Layers.Count) return "two chords share a layer";
            if (plan.Layers.Any(layer => layer.Index == 0)) return "a chord on the base layer";
            if (!plan.Layers.Select(layer => layer.Chord).SequenceEqual(plan.Layers.Select(layer => layer.Chord).OrderBy(chord => chord))) return "not in button order";
            int top = existing.Where(index => !deleted.Contains(index)).Max();
            if (plan.Layers.Any(layer => layer.Fate == JsmChordLayerFate.Create && (layer.Index <= top || existing.Contains(layer.Index) && !deleted.Contains(layer.Index))))
                return "a new layer takes an existing index";
            if (plan.Layers.Any(layer => layer.Fate == JsmChordLayerFate.Keep && !existing.Contains(layer.Index))) return "a kept layer does not exist";
            foreach (int index in deleted)
            {
                if (existing.Any(other => other > index && !deleted.Contains(other))) return "layer " + index + " is deleted below another layer";
            }

            if (plan.Holds.Any(hold => !plan.Layers.Any(layer => layer.Index == hold.Holds))) return "a hold func for an unplanned layer";
            if (plan.Holds.Any(hold => hold.Layer != 0 && !plan.Layers.Any(layer => layer.Index == hold.Layer))) return "a hold func in an unplanned layer";
            if (plan.Layers.Any(layer => !plan.Holds.Any(hold => hold.Layer == 0 && hold.Button == layer.Chord && hold.Holds == layer.Index))) return "a chord without its base hold func";
            if (plan.Registry.Select(entry => entry.Layer).Distinct().Count() != plan.Registry.Count) return "a registry layer twice";
            if (plan.Layers.Any(layer => !plan.ManagedLayers.Contains(layer.Index))) return "a planned layer is not managed";
            return null;
        }
    }
}

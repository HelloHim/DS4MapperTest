using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;

namespace DS4MapperUnitTests.Jsm
{
    // ExtensionData["jsm"].chordLayers (JSM_PLAN.md 8.1, 8.6(d)): typed read and write in
    // JsmProfileTextStore, validity against the profile's layers in JsmChordLayerRegistry, and the
    // compiler's hold funcs (JsmChordHolds).
    [TestClass]
    public class JsmChordLayerRegistryTests
    {
        private static UniversalProfile WithLayers(params (int Index, string Name)[] layers)
        {
            UniversalProfile model = JsmMergeTestKit.Baseline();
            foreach ((int index, string name) in layers)
            {
                JsmLayerKit.AddLayer(model, index, name);
            }

            return model;
        }

        private static void Store(UniversalProfile model, string chordLayersJson)
        {
            model.ExtensionData["jsm"] = new JObject { ["version"] = 1, ["text"] = "L,E = X", ["chordLayers"] = JToken.Parse(chordLayersJson) };
        }

        [TestMethod]
        public void WriteThenRead_RoundTrips_AndKeepsOtherKeys()
        {
            UniversalProfile model = WithLayers((1, "JSM chord L"), (2, "JSM chord R"));
            model.ExtensionData["jsm"] = new JObject { ["version"] = 1, ["text"] = "R,E = Y", ["future"] = new JObject { ["x"] = 1 } };
            JsmChordLayerEntry[] entries = { new JsmChordLayerEntry(0, 1, "JSM chord L", JsmButton.L), new JsmChordLayerEntry(0, 2, "JSM chord R", JsmButton.R) };
            JsmProfileTextStore.WriteChordLayers(model, entries);

            Assert.AreEqual("[{\"set\":0,\"layer\":1,\"name\":\"JSM chord L\",\"chord\":\"L\"},{\"set\":0,\"layer\":2,\"name\":\"JSM chord R\",\"chord\":\"R\"}]",
                model.ExtensionData["jsm"]["chordLayers"].ToString(Formatting.None));
            Assert.AreEqual("{\"x\":1}", model.ExtensionData["jsm"]["future"].ToString(Formatting.None));
            Assert.AreEqual("R,E = Y", JsmProfileTextStore.Read(model).Text);
            CollectionAssert.AreEqual(entries, JsmProfileTextStore.ReadChordLayers(model, out IReadOnlyList<string> problems).ToList());
            Assert.AreEqual(0, problems.Count);
            CollectionAssert.AreEqual(entries, JsmChordLayerRegistry.Read(model).Entries.ToList());

            // The text store's own write keeps the registry.
            JsmProfileTextStore.Write(model, "L,E = X", JsmProfileTextStore.Hash("L,E = X"));
            Assert.AreEqual(2, JsmChordLayerRegistry.Read(model).Entries.Count);

            // It survives the universal serializer.
            UniversalProfile reloaded = UniversalProfileSerializer.Deserialize(UniversalProfileSerializer.Serialize(model));
            CollectionAssert.AreEqual(entries, JsmChordLayerRegistry.Read(reloaded).Entries.ToList());
        }

        [TestMethod]
        public void WritingNothing_RemovesTheList_AndCreatesNoNode()
        {
            UniversalProfile none = WithLayers();
            JsmProfileTextStore.WriteChordLayers(none, Array.Empty<JsmChordLayerEntry>());
            Assert.IsNull(none.ExtensionData["jsm"], "no node is created for an empty registry");

            UniversalProfile stored = WithLayers((1, "JSM chord L"));
            Store(stored, "[{\"set\":0,\"layer\":1,\"name\":\"JSM chord L\",\"chord\":\"L\"}]");
            JsmProfileTextStore.WriteChordLayers(stored, null);
            Assert.IsNull(stored.ExtensionData["jsm"]["chordLayers"]);
            Assert.AreEqual("L,E = X", (string)stored.ExtensionData["jsm"]["text"]);

            UniversalProfile fresh = WithLayers((1, "JSM chord L"));
            JsmProfileTextStore.WriteChordLayers(fresh, new[] { new JsmChordLayerEntry(0, 1, "JSM chord L", JsmButton.L) });
            Assert.AreEqual(1, JsmChordLayerRegistry.Read(fresh).Entries.Count);
        }

        [TestMethod]
        [DataRow("5", "not an array")]
        [DataRow("{}", "not an array")]
        [DataRow("[3]", "not an object")]
        [DataRow("[{\"set\":\"0\",\"layer\":1,\"name\":\"JSM chord L\",\"chord\":\"L\"}]", "integer")]
        [DataRow("[{\"set\":0,\"layer\":1.5,\"name\":\"JSM chord L\",\"chord\":\"L\"}]", "integer")]
        [DataRow("[{\"set\":0,\"layer\":1,\"name\":5,\"chord\":\"L\"}]", "string")]
        [DataRow("[{\"set\":0,\"layer\":1,\"name\":\"JSM chord L\"}]", "string")]
        [DataRow("[{\"set\":0,\"layer\":1,\"name\":\"JSM chord L\",\"chord\":\"LL\"}]", "unknown chord")]
        [DataRow("[{\"set\":0,\"layer\":1,\"name\":\"JSM chord L\",\"chord\":\"NONE\"}]", "unknown chord")]
        [DataRow("[{\"set\":-1,\"layer\":1,\"name\":\"JSM chord L\",\"chord\":\"L\"}]", "out of range")]
        [DataRow("[{\"set\":0,\"layer\":99999999999,\"name\":\"JSM chord L\",\"chord\":\"L\"}]", "out of range")]
        public void MalformedEntries_AreSkippedWithAReason_NeverThrown(string chordLayers, string problem)
        {
            UniversalProfile model = WithLayers((1, "JSM chord L"));
            Store(model, chordLayers);
            Assert.AreEqual(0, JsmProfileTextStore.ReadChordLayers(model, out IReadOnlyList<string> problems).Count);
            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains(problems[0], problem);
            JsmChordLayerRegistry registry = JsmChordLayerRegistry.Read(model);
            Assert.AreEqual(0, registry.Entries.Count);
            Assert.AreEqual(1, registry.Problems.Count);
            Assert.AreEqual(JsmStoredTextStatus.Present, JsmProfileTextStore.Read(model).Status, "a bad registry does not hide the text");
        }

        [TestMethod]
        public void AnEntry_IsValidOnlyWhileItsLayerHasThatIndexAndName()
        {
            const string Entry = "[{\"set\":0,\"layer\":1,\"name\":\"JSM chord L\",\"chord\":\"L\"}]";
            UniversalProfile model = WithLayers((1, "JSM chord L"), (2, "My layer"));
            Store(model, Entry);
            Assert.IsTrue(JsmChordLayerRegistry.Read(model).TryGet(JsmButton.L, out JsmChordLayerEntry entry));
            Assert.AreEqual(1, entry.Layer);

            UniversalProfile renamed = model.Clone();
            JsmLayerKit.Layer(renamed, 1).Name = "Aim layer";
            JsmChordLayerRegistry afterRename = JsmChordLayerRegistry.Read(renamed);
            Assert.AreEqual(0, afterRename.Entries.Count, "renamed in the UI: an ordinary UI layer now");
            Assert.AreEqual(1, afterRename.Stale.Count);

            UniversalProfile deleted = model.Clone();
            deleted.ActionSets[0].Layers.RemoveAll(layer => layer.Index == 1);
            Assert.AreEqual(0, JsmChordLayerRegistry.Read(deleted).Entries.Count, "deleted in the UI");

            UniversalProfile moved = WithLayers((1, "My layer"), (2, "JSM chord L"));
            Store(moved, Entry);
            Assert.AreEqual(0, JsmChordLayerRegistry.Read(moved).Entries.Count, "the name is at another index");

            UniversalProfile otherSet = WithLayers((1, "JSM chord L"));
            Store(otherSet, "[{\"set\":1,\"layer\":1,\"name\":\"JSM chord L\",\"chord\":\"L\"},{\"set\":0,\"layer\":0,\"name\":\"Default\",\"chord\":\"R\"}]");
            Assert.AreEqual(0, JsmChordLayerRegistry.Read(otherSet).Entries.Count, "only layers above 0 of set 0");

            UniversalProfile duplicated = WithLayers((1, "JSM chord L"), (2, "JSM chord R"));
            Store(duplicated, "[{\"set\":0,\"layer\":1,\"name\":\"JSM chord L\",\"chord\":\"L\"},{\"set\":0,\"layer\":1,\"name\":\"JSM chord L\",\"chord\":\"R\"}," +
                "{\"set\":0,\"layer\":2,\"name\":\"JSM chord R\",\"chord\":\"L\"}]");
            JsmChordLayerRegistry duplicates = JsmChordLayerRegistry.Read(duplicated);
            Assert.AreEqual("L -> set 0, layer 1 \"JSM chord L\"", string.Join("; ", duplicates.Entries));
            Assert.AreEqual(2, duplicates.Stale.Count, "one entry per layer and per chord");
        }

        [TestMethod]
        public void RandomNodes_NeverThrow()
        {
            Random random = new Random(11_01);
            string[] values = { "0", "1", "2", "-3", "1.5", "\"L\"", "\"ZLF\"", "\"x\"", "null", "true", "[]", "{}", "\"JSM chord L\"" };
            string[] keys = { "set", "layer", "name", "chord", "other" };
            for (int i = 0; i < 2000; i++)
            {
                UniversalProfile model = WithLayers((1, "JSM chord L"), (2, "JSM chord ZLF"));
                JArray list = new JArray();
                for (int item = random.Next(4); item > 0; item--)
                {
                    if (random.Next(5) == 0)
                    {
                        list.Add(JToken.Parse(values[random.Next(values.Length)]));
                        continue;
                    }

                    JObject entry = new JObject();
                    foreach (string key in keys.Where(_ => random.Next(4) > 0))
                    {
                        entry[key] = JToken.Parse(values[random.Next(values.Length)]);
                    }

                    list.Add(entry);
                }

                model.ExtensionData["jsm"] = random.Next(10) == 0 ? JToken.Parse(values[random.Next(values.Length)]) : new JObject { ["chordLayers"] = list };
                JsmChordLayerRegistry registry = JsmChordLayerRegistry.Read(model);
                Assert.IsTrue(registry.Entries.All(entry => entry.Set == 0 && entry.Layer > 0), model.ExtensionData.ToString());
            }
        }

        // ---- hold funcs --------------------------------------------------------------------------

        [TestMethod]
        public void HoldFunc_OnlyTheCompilersExactShapeCounts()
        {
            Assert.AreEqual("{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"HoldActionLayer\",\"Layer\":3}],\"Settings\":{\"Interruptable\":false}}",
                JsmChordHolds.Func(3).ToString(Formatting.None));
            Assert.AreEqual(JsmLayerKit.CompilerHold(3), JsmChordHolds.Func(3).ToString(Formatting.None));
            Assert.AreEqual(3, JsmChordHolds.HeldLayer(JsmChordHolds.Func(3)));
            Assert.IsNull(JsmChordHolds.HeldLayer(JObject.Parse(JsmLayerKit.HoldLayer(3))), "a UI hold func (Interruptable at its default) is the user's");
            Assert.IsNull(JsmChordHolds.HeldLayer(JObject.Parse(F("NormalPress", "{\"Type\":\"HoldActionLayer\",\"Layer\":3}", "{\"Interruptable\":true}"))));
            Assert.AreEqual(3, JsmChordHolds.HeldLayer(JObject.Parse(F("NormalPress", "{\"Type\":\"HoldActionLayer\",\"Layer\":3}",
                "{\"Interruptable\":false,\"FireDelayMs\":0,\"ShouldSerializeFireDelayMs\":false}"))), "as the classic save writes it");
            Assert.IsNull(JsmChordHolds.HeldLayer(JObject.Parse(F("NormalPress", "{\"Type\":\"HoldActionLayer\",\"Layer\":3}",
                "{\"Interruptable\":false,\"FireDelayMs\":30,\"ShouldSerializeFireDelayMs\":true}"))), "a real fire delay is the user's");
            Assert.IsNull(JsmChordHolds.HeldLayer(JObject.Parse(F("NormalPress", "{\"Type\":\"HoldActionLayer\",\"Layer\":3}," + K("A")))), "another output");
            Assert.IsNull(JsmChordHolds.HeldLayer(JObject.Parse(F("NormalPress", "{\"Type\":\"HoldActionLayer\",\"Layer\":3}", "{}"))), "settings");
            Assert.IsNull(JsmChordHolds.HeldLayer(JObject.Parse(F("HoldPress", "{\"Type\":\"HoldActionLayer\",\"Layer\":3}"))), "another func");
            Assert.IsNull(JsmChordHolds.HeldLayer(JObject.Parse(F("NormalPress", "{\"Type\":\"ApplyActionLayer\",\"Layer\":3}"))), "another layer output");
            Assert.IsNull(JsmChordHolds.HeldLayer(JObject.Parse(F("NormalPress", "{\"Type\":\"HoldActionLayer\",\"Layer\":\"3\"}"))), "a string index");
            Assert.IsNull(JsmChordHolds.HeldLayer(JValue.CreateNull()));
        }

        [TestMethod]
        public void Strip_RemovesOnlyTheGivenLayers_AndNeverChangesItsInput()
        {
            JObject slot = P(F("NormalPress", K("Y")), JsmLayerKit.CompilerHold(1), JsmLayerKit.CompilerHold(2));
            string before = slot.ToString(Formatting.None);
            JObject stripped = JsmChordHolds.Strip(slot, new[] { 1 });
            Assert.AreEqual(P(F("NormalPress", K("Y")), JsmLayerKit.CompilerHold(2)).ToString(Formatting.None), stripped.ToString(Formatting.None));
            Assert.AreEqual(before, slot.ToString(Formatting.None));
            Assert.AreSame(slot, JsmChordHolds.Strip(slot, new[] { 5 }), "nothing to strip: the slot itself");
            Assert.IsNull(JsmChordHolds.Strip(null, new[] { 1 }));
        }

        [TestMethod]
        public void Reconcile_KeepsWantedFuncsInPlace_AppendsMissing_AndLeavesOtherLayersAlone()
        {
            JObject slot = P(JsmLayerKit.CompilerHold(2), F("NormalPress", K("Y")), JsmLayerKit.CompilerHold(1), JsmLayerKit.CompilerHold(7), JsmLayerKit.CompilerHold(2));
            Assert.IsTrue(JsmChordHolds.Reconcile(slot, new[] { 1, 2, 3 }, new[] { 2, 3 }));
            Assert.AreEqual(P(JsmLayerKit.CompilerHold(2), F("NormalPress", K("Y")), JsmLayerKit.CompilerHold(7), JsmLayerKit.CompilerHold(3)).ToString(Formatting.None),
                slot.ToString(Formatting.None), "2 stays first, its duplicate and 1 go, 7 is not managed, 3 is appended");
            Assert.IsFalse(JsmChordHolds.Reconcile(slot, new[] { 1, 2, 3 }, new[] { 2, 3 }), "a second run changes nothing");

            JObject empty = JObject.Parse("{\"Id\":4,\"ActionMode\":\"ButtonNoAction\"}");
            Assert.IsFalse(JsmChordHolds.Reconcile(empty, new[] { 1 }, Array.Empty<int>()));
            Assert.AreEqual("{\"Id\":4,\"ActionMode\":\"ButtonNoAction\"}", empty.ToString(Formatting.None));
        }
    }
}

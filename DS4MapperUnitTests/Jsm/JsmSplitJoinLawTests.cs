using DS4MapperTest.Jsm.Projection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // The Split/Join laws of JSM_PLAN.md 8.6(b), over every slot in
    // template_profiles/ and JsmSlotCorpus.GeneratedCount seeded generated
    // payloads (all func kinds, outputs of every type, residue keys, odd
    // timings).
    //
    // Law 2 is stated in two parts. For a value and residue split from the
    // same payload, Split(Join(v, r)) == (v, r) exactly. For a value and a
    // residue from different payloads the value always comes back, and so does
    // every part of the residue that does not belong to a role: what belongs
    // to a role the value drops goes with it (rule 8.6(b)1), and a role the
    // residue lacks is created with the JSM baseline (Interruptable false on a
    // regular press), so those parts of the residue legitimately change.
    [TestClass]
    public class JsmSplitJoinLawTests
    {
        private const int CrossPairs = 5000;

        private static List<JsmSlotCorpus.Slot> templates;
        private static List<JsmSlotCorpus.Slot> generated;

        public TestContext TestContext { get; set; }

        [ClassInitialize]
        public static void Load(TestContext context)
        {
            templates = JsmSlotCorpus.TemplateSlots();
            generated = JsmSlotCorpus.Generated();
        }

        private static IEnumerable<JsmSlotCorpus.Slot> All => templates.Concat(generated);

        private static readonly JsmTimingSettings OddTiming = new JsmTimingSettings(200, 50, 30, 100);

        private static void AssertNoFailures(List<string> failures, string law)
        {
            Assert.AreEqual(0, failures.Count, law + " failed " + failures.Count + " times. First: " + string.Join(" || ", failures.Take(5)));
        }

        [TestMethod]
        public void Corpus_IsLargeEnough()
        {
            Assert.IsTrue(templates.Count >= 400, "template slots: " + templates.Count);
            Assert.IsTrue(templates.Count(slot => slot.Json["ActionMode"]?.ToString() == "ButtonAction") >= 400);
            Assert.AreEqual(JsmSlotCorpus.GeneratedCount, generated.Count);

            // Generator coverage: every func kind and output type appears.
            string all = string.Join("\n", generated.Select(slot => slot.Json.ToString(Formatting.None)));
            foreach (string needle in new[] { "NormalPress", "HoldPress", "\"Release\"", "MaxHoldTimeEnabled", "StartPress", "DoublePress",
                "SimultaneousPress", "ChordedPress", "Distance", "Analog", "FooPress", "Keyboard", "MouseButton", "MouseWheel",
                "GamepadControl", "Wait", "CameraTurn", "SwitchSet", "HoldActionLayer", "RelativeMouse", "Empty", "Teleport",
                "ButtonNoAction", "TriggerButtonAction", "FireDelayMs", "Interruptable", "UnknownSetting", "\"Note\"", "\"Extra\"",
                "TickTime", "Negative", "Counts360" })
            {
                StringAssert.Contains(all, needle);
            }

            TestContext.WriteLine("template slots: " + templates.Count + ", generated: " + generated.Count +
                " (serializer safe: " + generated.Count(slot => slot.SerializerSafe) + ")");
        }

        [TestMethod]
        public void Law1_JoinOfSplit_GivesTheSamePayload()
        {
            List<string> failures = new List<string>();
            int count = 0;
            foreach (JsmSlotCorpus.Slot slot in All)
            {
                foreach (JsmTimingSettings timing in new[] { JsmTimingSettings.JsmDefaults, OddTiming })
                {
                    JsmButtonSplit split = JsmButtonSlot.Split(slot.Json, timing);
                    JObject joined = JsmButtonSlot.Join(split.Value, split.Residue, timing);
                    count++;
                    if (!JsmModelEquivalence.AreEquivalent(joined, slot.Json))
                    {
                        failures.Add(slot + ": " + JsmModelEquivalence.FirstDifference(joined, slot.Json));
                    }
                    else if (!JToken.DeepEquals(joined, slot.Json) && !IsEmptyButtonAction(slot.Json))
                    {
                        // Equivalence ignores defaults; Join should not even need that.
                        failures.Add(slot + ": not raw equal: " + joined.ToString(Formatting.None));
                    }
                }
            }

            AssertNoFailures(failures, "Join(Split(a)) == a");
            TestContext.WriteLine("checked " + count);
        }

        private static bool IsEmptyButtonAction(JObject json)
        {
            return json["ActionMode"]?.ToString() == "ButtonAction" && (json["Functions"] as JArray)?.Count == 0;
        }

        [TestMethod]
        public void Law2_SplitOfJoin_SameSource_GivesTheValueAndResidueBack()
        {
            List<string> failures = new List<string>();
            foreach (JsmSlotCorpus.Slot slot in All)
            {
                JsmButtonSplit split = JsmButtonSlot.Split(slot.Json);
                JsmButtonSplit again = JsmButtonSlot.Split(JsmButtonSlot.Join(split.Value, split.Residue));
                if (!again.Value.Equals(split.Value)) failures.Add(slot + ": value " + again.Value + " vs " + split.Value);
                if (!again.Residue.Equals(split.Residue)) failures.Add(slot + ": residue " + again.Residue + " vs " + split.Residue);
                if (again.Read.Kind != split.Read.Kind || again.Read.Value?.Text != split.Read.Value?.Text) failures.Add(slot + ": read " + again.Read + " vs " + split.Read);
            }

            AssertNoFailures(failures, "Split(Join(v, r)) == (v, r)");
        }

        [TestMethod]
        public void Law2_SplitOfJoin_CrossPairs_KeepTheValueAndTheResidue()
        {
            List<JsmSlotCorpus.Slot> pool = All.ToList();
            Random random = new Random(JsmSlotCorpus.GeneratorSeed + 1);
            List<string> failures = new List<string>();
            for (int i = 0; i < CrossPairs; i++)
            {
                JsmSlotCorpus.Slot from = pool[random.Next(pool.Count)];
                JsmSlotCorpus.Slot into = pool[random.Next(pool.Count)];
                JsmButtonSlot value = JsmButtonSlot.Split(from.Json).Value;
                JsmButtonResidue residue = JsmButtonSlot.Split(into.Json).Residue;
                JsmButtonSplit again = JsmButtonSlot.Split(JsmButtonSlot.Join(value, residue));
                string pair = from + " into " + into;

                if (!again.Value.Equals(value)) failures.Add(pair + ": value " + again.Value + " vs " + value);
                if (!JToken.DeepEquals(again.Residue.PayloadKeys, residue.PayloadKeys)) failures.Add(pair + ": payload keys");
                if (!again.Residue.ResidueFuncs.SequenceEqual(residue.ResidueFuncs, JTokenEqualityComparer)) failures.Add(pair + ": residue funcs");
                foreach (JsmFuncRole role in residue.Roles.Where(value.Has))
                {
                    // A func that had no Settings gets one when the value needs a
                    // key written; "no Settings" and "no residue keys" are then the same.
                    // A turbo hold's period and a double press's First Press Limit are
                    // the value's while it uses them (JsmSlotItem.PeriodMs, LimitMs).
                    JToken before = RoleResidueKeys(residue.RoleResidueJson(role), value.Item(role));
                    JToken after = RoleResidueKeys(again.Residue.RoleResidueJson(role), value.Item(role));
                    if (!JToken.DeepEquals(before, after))
                    {
                        failures.Add(pair + ": residue of " + role + ": " + before.ToString(Formatting.None) + " vs " + after.ToString(Formatting.None));
                    }
                }
            }

            AssertNoFailures(failures, "Split(Join(v, r)) for cross pairs");
        }

        private static readonly JTokenEqualityComparer JTokenEqualityComparer = new JTokenEqualityComparer();

        // A role's residue keys: the func's other keys and its non-JSM settings.
        private static JToken RoleResidueKeys(JObject roleResidue, JsmSlotItem item = null)
        {
            JObject template = (JObject)roleResidue["template"].DeepClone();
            template.Remove("Settings");
            JObject settings = (JObject)(roleResidue["settings"] as JObject ?? new JObject()).DeepClone();
            if (item?.PeriodMs != null) settings.Remove("TurboDurationMs");
            if (item?.LimitMs != null) settings.Remove("FirstPressLimitMs");
            return new JObject { ["template"] = template, ["settings"] = settings };
        }

        [TestMethod]
        public void Law3_JoinNeverChangesTheResidueOrTheValue()
        {
            List<JsmSlotCorpus.Slot> pool = All.ToList();
            Random random = new Random(JsmSlotCorpus.GeneratorSeed + 2);
            List<string> failures = new List<string>();
            for (int i = 0; i < CrossPairs; i++)
            {
                JsmSlotCorpus.Slot from = pool[random.Next(pool.Count)];
                JsmSlotCorpus.Slot into = random.Next(2) == 0 ? from : pool[random.Next(pool.Count)];
                JsmButtonSlot value = JsmButtonSlot.Split(from.Json).Value;
                JsmButtonResidue residue = JsmButtonSlot.Split(into.Json).Residue;
                string residueBefore = residue.ToString();
                string valueBefore = value.ToString();
                string intoBefore = into.Json.ToString(Formatting.None);

                JObject joined = JsmButtonSlot.Join(value, residue, OddTiming);

                // Nothing in the result may be shared with the residue.
                foreach (JValue token in joined.DescendantsAndSelf().OfType<JValue>().ToList())
                {
                    if (token.Type == JTokenType.String) token.Value = "changed";
                }

                if (residue.ToString() != residueBefore) failures.Add(from + " into " + into + ": residue changed");
                if (value.ToString() != valueBefore) failures.Add(from + " into " + into + ": value changed");
                if (into.Json.ToString(Formatting.None) != intoBefore) failures.Add(into + ": source payload changed");
            }

            AssertNoFailures(failures, "Join never changes r");
        }

        [TestMethod]
        public void Law4_JoinIsDeterministicAndIdempotent()
        {
            List<JsmSlotCorpus.Slot> pool = All.ToList();
            Random random = new Random(JsmSlotCorpus.GeneratorSeed + 3);
            List<string> failures = new List<string>();
            for (int i = 0; i < CrossPairs; i++)
            {
                JsmSlotCorpus.Slot from = pool[random.Next(pool.Count)];
                JsmSlotCorpus.Slot into = random.Next(2) == 0 ? from : pool[random.Next(pool.Count)];
                JsmButtonSlot value = JsmButtonSlot.Split(from.Json).Value;
                JsmButtonResidue residue = JsmButtonSlot.Split(into.Json).Residue;

                string first = JsmButtonSlot.Join(value, residue).ToString(Formatting.None);
                string second = JsmButtonSlot.Join(value, residue).ToString(Formatting.None);
                JsmButtonSplit split = JsmButtonSlot.Split(JObject.Parse(first));
                string third = JsmButtonSlot.Join(split.Value, split.Residue).ToString(Formatting.None);

                if (first != second) failures.Add(from + " into " + into + ": not deterministic");
                if (first != third) failures.Add(from + " into " + into + ": Join(Split(Join(v, r))) " + third + " vs " + first);
            }

            AssertNoFailures(failures, "Join deterministic and idempotent");
        }

        [TestMethod]
        public void Law5_TheSerializerKeepsEverythingJoinWrites()
        {
            List<JsmSlotCorpus.Slot> safe = templates.Concat(generated).Where(slot => slot.IsPayload && slot.SerializerSafe).ToList();
            Random random = new Random(JsmSlotCorpus.GeneratorSeed + 4);
            List<string> failures = new List<string>();
            int checkedCount = 0;

            foreach (JsmSlotCorpus.Slot slot in safe)
            {
                JsmButtonSplit split = JsmButtonSlot.Split(slot.Json);
                CheckRoundTrip(slot.ToString(), JsmButtonSlot.Join(split.Value, split.Residue), failures);
                checkedCount++;
            }

            for (int i = 0; i < CrossPairs; i++)
            {
                JsmSlotCorpus.Slot from = safe[random.Next(safe.Count)];
                JsmSlotCorpus.Slot into = safe[random.Next(safe.Count)];
                JObject joined = JsmButtonSlot.Join(JsmButtonSlot.Split(from.Json).Value, JsmButtonSlot.Split(into.Json).Residue, OddTiming);
                CheckRoundTrip(from + " into " + into, joined, failures);
                checkedCount++;
            }

            AssertNoFailures(failures, "serializer round trip of Join output");
            TestContext.WriteLine("round trips: " + checkedCount);
        }

        private static void CheckRoundTrip(string label, JObject joined, List<string> failures)
        {
            JObject saved = JsmSerializerRoundTrip.RoundTrip(joined);
            string loss = JsmModelEquivalence.FirstLoss(saved, joined);
            if (loss != null)
            {
                failures.Add(label + ": " + loss + " in " + joined.ToString(Formatting.None));
            }
        }

        // For payloads the serializer does not keep whole (unknown keys, the
        // losses JsmSpikeTests.Spike2_SerializerLosses pins), Join adds no loss
        // of its own: saving Join(Split(a)) gives what saving a gives.
        [TestMethod]
        public void Law5_JoinAddsNoSerializerLossOfItsOwn()
        {
            List<string> failures = new List<string>();
            int bothThrew = 0;
            foreach (JsmSlotCorpus.Slot slot in All.Where(slot => slot.IsPayload))
            {
                JsmButtonSplit split = JsmButtonSlot.Split(slot.Json);
                JObject joined = JsmButtonSlot.Join(split.Value, split.Residue);
                JObject savedOriginal = TryRoundTrip(slot.Json, out Exception originalError);
                JObject savedJoined = TryRoundTrip(joined, out Exception joinedError);
                if ((originalError == null) != (joinedError == null))
                {
                    failures.Add(slot + ": only one side failed to load: " + (originalError ?? joinedError).Message);
                }
                else if (originalError != null)
                {
                    bothThrew++;
                }
                else if (!JsmModelEquivalence.AreEquivalent(savedOriginal, savedJoined))
                {
                    failures.Add(slot + ": " + JsmModelEquivalence.FirstDifference(savedOriginal, savedJoined));
                }
            }

            AssertNoFailures(failures, "no extra serializer loss");
            TestContext.WriteLine("payloads the loader rejects either way: " + bothThrew);
        }

        private static JObject TryRoundTrip(JObject payload, out Exception error)
        {
            try
            {
                error = null;
                return JsmSerializerRoundTrip.RoundTrip(payload);
            }
            catch (Exception e)
            {
                error = e;
                return null;
            }
        }
    }
}

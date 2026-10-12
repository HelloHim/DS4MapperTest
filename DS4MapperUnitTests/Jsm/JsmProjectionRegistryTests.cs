using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // The one list of projections (JsmProjectionRegistry) the generator and the sync both walk: what
    // it holds, and that a projection registered later is generated with no other change.
    [TestClass]
    public class JsmProjectionRegistryTests
    {
        // A projection no step has: GYRO_CUTOFF_SPEED (a command the app does not run yet) read from a
        // ProfileSettings key that nothing else uses. The merge leaves the key alone, so the text
        // round trips.
        internal const string FakeKey = "TestFakeCutoffSpeed";

        internal static JsmProjectionEntry FakeProjection()
        {
            return new JsmProjectionEntry("FAKE_CUTOFF", "Fake cutoff", "ProfileSettings." + FakeKey, JsmProjectionSection.Gyro,
                new[] { new JsmEntryKey("GYRO_CUTOFF_SPEED") },
                (model, context) =>
                {
                    JToken value = model.ProfileSettings?[FakeKey];
                    if (value == null) return new JsmProjectionRead(JsmReadKind.Default, null, null);
                    return new JsmProjectionRead(JsmReadKind.Exact,
                        new[] { new JsmSettingLine("GYRO_CUTOFF_SPEED", JsmFormat.Number(value.Value<double>())) }, null);
                },
                model => model.ProfileSettings?[FakeKey]?.DeepClone() ?? JValue.CreateNull());
        }

        internal static UniversalProfile WithFakeValue(UniversalProfile profile, double value)
        {
            UniversalProfile copy = profile.Clone();
            copy.ProfileSettings ??= new JObject();
            copy.ProfileSettings[FakeKey] = value;
            return copy;
        }

        [TestMethod]
        public void EveryKey_IsAnImplementedCommand_AndBelongsToOneProjection()
        {
            Dictionary<string, string> owners = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (JsmProjectionEntry entry in JsmProjectionRegistry.Default.Entries)
            {
                Assert.IsTrue(entry.Keys.Count > 0, entry.Name + " has no keys");
                foreach (JsmEntryKey key in entry.Keys)
                {
                    Assert.IsTrue(JsmCommandTable.Default.TryGet(key.Command, out JsmCommand command), key.CommandKey);
                    Assert.AreEqual(JsmSupport.Implemented, command.Info.Support, key.CommandKey);
                    Assert.IsTrue(JsmProjectionEntry.CategoryOf(key).Length > 0, key.CommandKey);
                    Assert.IsNotNull(JsmProjectionEntry.NeutralText(key), key.CommandKey);
                    Assert.IsFalse(owners.ContainsKey(key.CommandKey), key.CommandKey + " is in " + owners.GetValueOrDefault(key.CommandKey) + " and " + entry.Name);
                    owners[key.CommandKey] = entry.Name;
                }
            }

            Assert.AreEqual("GYRO_SENS", owners["MIN_GYRO_THRESHOLD"]);
            Assert.AreEqual("GYRO_ON", owners["GYRO_OFF"]);
            Assert.AreEqual("REAL_WORLD_CALIBRATION", owners["IN_GAME_SENS"]);
            Assert.AreEqual("E", owners["E,E"]);
            Assert.AreEqual("HOLD_PRESS_TIME", owners["HOLD_PRESS_TIME"]);
        }

        [TestMethod]
        public void EveryLineARead_Writes_IsOneOfItsKeys()
        {
            foreach ((string name, UniversalProfile profile) in JsmMergeTestKit.Templates())
            {
                JsmProjectionContext context = new JsmProjectionContext(profile);
                foreach (JsmProjectionEntry entry in JsmProjectionRegistry.Default.Entries)
                {
                    JsmProjectionRead read = JsmProjectionRegistry.SafeRead(entry, profile, context);
                    foreach (JsmSettingLine line in read.Lines)
                    {
                        Assert.IsTrue(entry.Owns(line.Command), name + ": " + entry.Name + " writes " + line.Command);
                    }
                }
            }
        }

        [TestMethod]
        public void EntryKey_CommandKey_MatchesTheParser()
        {
            Assert.AreEqual("GYRO_SENS", new JsmEntryKey("GYRO_SENS").CommandKey);
            Assert.AreEqual("N,N", new JsmEntryKey("N", new JsmChord(JsmChordKind.Chord, JsmButton.N)).CommandKey);
            Assert.AreEqual("ZLF,GYRO_SENS", new JsmEntryKey("GYRO_SENS", new JsmChord(JsmChordKind.Chord, JsmButton.ZLF)).CommandKey);
            Assert.AreEqual("L+R", new JsmEntryKey("R", new JsmChord(JsmChordKind.Simultaneous, JsmButton.L)).CommandKey);
            foreach (string text in new[] { "N,N = X", "ZLF,GYRO_SENS = 1", "L+R = Q", "GYRO_SENS = 1" })
            {
                string key = DS4MapperTest.Jsm.Document.JsmDocument.Parse(text, JsmCommandTable.Default).Lines[0].CommandKey;
                Assert.IsTrue(new[] { "N,N", "ZLF,GYRO_SENS", "L+R", "GYRO_SENS" }.Contains(key), text);
            }
        }

        [TestMethod]
        public void TheDefaultRegistry_GeneratesWhatGenerateDoes()
        {
            foreach ((string name, UniversalProfile profile) in JsmMergeTestKit.Templates())
            {
                (string text, JsmGenerationReport report) = JsmExporter.Generate(profile);
                (string viaRegistry, JsmGenerationReport registryReport) = JsmExporter.Generate(profile, JsmProjectionRegistry.Default);
                Assert.AreEqual(text, viaRegistry, name);
                Assert.AreEqual(report.Render(), registryReport.Render(), name);
            }
        }

        [TestMethod]
        public void AProjectionRegisteredLater_IsGenerated_WithNoOtherChange()
        {
            UniversalProfile profile = JsmMergeTestKit.Templates().First(template => template.Name.Contains("Desktop")).Profile;
            UniversalProfile model = WithFakeValue(profile, 2.5);
            JsmProjectionRegistry registry = JsmProjectionRegistry.Default.With(FakeProjection());

            (string plain, JsmGenerationReport plainReport) = JsmExporter.Generate(model);
            (string text, JsmGenerationReport report) = JsmExporter.Generate(model, registry);

            Assert.IsTrue(plainReport.Succeeded, plainReport.Render());
            Assert.IsTrue(report.Succeeded, report.Render());
            Assert.IsFalse(plain.Contains("GYRO_CUTOFF_SPEED"), plain);
            StringAssert.Contains(text, "\r\nGYRO_CUTOFF_SPEED = 2.5\r\n");
            Assert.AreEqual(0, report.Demoted.Count, report.Render());
            Assert.AreEqual(plainReport.LinesWritten + 1, report.LinesWritten);

            // Without the value the fake reads Default and writes nothing.
            Assert.AreEqual(JsmExporter.Generate(profile).Text, JsmExporter.Generate(profile, registry).Text);
        }

        [TestMethod]
        public void AProjectionRegisteredLater_IsSynced_WithNoOtherChange()
        {
            UniversalProfile profile = JsmMergeTestKit.Templates().First(template => template.Name.Contains("Desktop")).Profile;
            UniversalProfile before = WithFakeValue(profile, 2.5);
            JsmProjectionRegistry registry = JsmProjectionRegistry.Default.With(FakeProjection());
            string text = JsmExporter.Generate(before, registry).Text;
            DS4MapperTest.Jsm.Document.JsmDocument document = DS4MapperTest.Jsm.Document.JsmDocument.Parse(text, JsmCommandTable.Default);

            // A changed value is written into its line.
            JsmPatchSet changed = JsmLinePatcher.Patch(document, before, WithFakeValue(profile, 4), registry, null);
            Assert.IsFalse(changed.Failed, changed.Render());
            Assert.AreEqual(text.Replace("GYRO_CUTOFF_SPEED = 2.5", "GYRO_CUTOFF_SPEED = 4"), changed.Document.Text, changed.Render());
            CollectionAssert.AreEqual(new[] { "FAKE_CUTOFF" }, changed.PatchedProjections.ToList());

            // A value with no line yet gets one.
            string withoutLine = JsmExporter.Generate(profile, registry).Text;
            JsmPatchSet inserted = JsmLinePatcher.Patch(DS4MapperTest.Jsm.Document.JsmDocument.Parse(withoutLine, JsmCommandTable.Default),
                profile, WithFakeValue(profile, 7), registry, null);
            Assert.IsFalse(inserted.Failed, inserted.Render());
            StringAssert.Contains(inserted.Document.Text, "GYRO_CUTOFF_SPEED = 7");
            JsmLinePatcherTests.AssertOnlyPatchedLinesChanged(inserted);

            // The built in list does not know it, so the line is left alone.
            Assert.IsFalse(JsmLinePatcher.Patch(document, before, WithFakeValue(profile, 4)).HasChanges);
        }
    }
}

using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmSessionTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // Saving and loading the JSM view: StampInto writes
    // the draft exactly as typed with the hash of the applied text; the model saved is the session's
    // last valid one; reloading gives the same text and an equivalent model.
    [TestClass]
    public class JsmPersistenceTests
    {
        private static UniversalProfile UiProfile()
        {
            UniversalProfile profile = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2\nGYRO_ON = R\nE = R E\nS = X_A\nUP = SCROLLUP").Model;
            AddUiGyroResidue(profile);
            return profile;
        }

        // What the save path does (a later step wires it): the session's model with the JSM node stamped in.
        private static UniversalProfile SaveAndReload(UniversalProfileStore store, JsmProfileSession session)
        {
            UniversalProfile saved = session.Baseline.Clone();
            session.StampInto(saved);
            store.Save(saved);
            return store.LoadFromPath(store.GetProfilePath(saved.ProfileId));
        }

        [TestMethod]
        public void Generate_ApplyUnchanged_Stamp_Save_Reload_GivesTheSameTextAndAnEquivalentModel()
        {
            List<UniversalProfile> profiles = new List<UniversalProfile> { UiProfile(), JsmRemovedLineTests.Rich(JsmMergeTestKit.Baseline()) };
            profiles.AddRange(JsmMergeTestKit.Templates().Select(t => t.Profile));
            using (JsmProfileTextStoreTests.TempDirectory temp = new JsmProfileTextStoreTests.TempDirectory())
            {
                UniversalProfileStore store = new UniversalProfileStore(temp.Path);
                foreach (UniversalProfile profile in profiles)
                {
                    FakeRuntime runtime = new FakeRuntime(profile);
                    JsmProfileSession session = Session(profile, runtime);
                    string text = session.DraftText;
                    Assert.AreEqual(JsmApplyStatus.Applied, session.Apply().Status);

                    UniversalProfile reloaded = SaveAndReload(store, session);
                    JsmStoredText stored = JsmProfileTextStore.Read(reloaded);
                    Assert.AreEqual(text, stored.Text);
                    Assert.AreEqual(JsmProfileTextStore.Hash(text), stored.AppliedTextHash);
                    Assert.IsFalse(stored.TextDiffersFromApplied);

                    UniversalProfile withoutNode = reloaded.Clone();
                    withoutNode.ExtensionData.Remove("jsm");
                    Assert.IsTrue(Equivalent(profile, withoutNode));

                    JsmProfileSession reopened = Session(reloaded, new FakeRuntime(reloaded));
                    Assert.AreEqual(text, reopened.DraftText);
                    Assert.IsFalse(reopened.HasUnappliedChanges);
                    Assert.IsFalse(reopened.IsGeneratedUnsaved);
                    Assert.IsFalse(reopened.IsDraftDirty);
                }
            }
        }

        [TestMethod]
        public void SaveWhileTheTextIsInvalid_StoresTheDraftAsTyped_AndTheOldModel()
        {
            UniversalProfile profile = UiProfile();
            FakeRuntime runtime = new FakeRuntime(profile);
            JsmProfileSession session = Session(profile, runtime);
            string valid = session.DraftText.Replace("GYRO_SENS = 2", "GYRO_SENS = 3");
            session.SetDraft(valid);
            Assert.AreEqual(JsmApplyStatus.Applied, session.Apply().Status);
            UniversalProfile appliedModel = session.Baseline.Clone();

            const string invalid = "GYRO_SENS = 9 \r\nGYRO_SPACE = FOO\n# half typed\r\nE = ";
            session.SetDraft(invalid);
            Assert.AreEqual(JsmApplyStatus.Rejected, session.Apply().Status);

            using (JsmProfileTextStoreTests.TempDirectory temp = new JsmProfileTextStoreTests.TempDirectory())
            {
                UniversalProfile reloaded = SaveAndReload(new UniversalProfileStore(temp.Path), session);
                JsmStoredText stored = JsmProfileTextStore.Read(reloaded);
                Assert.AreEqual(JsmTextTidy.WithRequiredLines(invalid), stored.Text, "the draft as typed, with the required lines added");
                Assert.AreEqual(JsmProfileTextStore.Hash(valid), stored.AppliedTextHash, "the applied hash is not replaced");
                Assert.AreEqual(3.0, (double)((JObject)JsmMergeTestKit.PayloadOf(reloaded, UniversalInputId.Gyroscope)["Settings"])["Sensitivity"], "the last valid model");
                UniversalProfile withoutNode = reloaded.Clone();
                withoutNode.ExtensionData.Remove("jsm");
                Assert.IsTrue(Equivalent(appliedModel, withoutNode));

                JsmProfileSession reopened = Session(reloaded, new FakeRuntime(reloaded));
                Assert.AreEqual(JsmTextTidy.WithRequiredLines(invalid), reopened.DraftText);
                Assert.IsFalse(reopened.HasUnappliedChanges, "a draft with Error lines is not offered as unapplied changes");
                Assert.AreEqual(JsmApplyStatus.Rejected, reopened.Apply().Status);
            }
        }

        [TestMethod]
        public void SaveWithAnUnappliedValidDraft_KeepsTheOldHash_AndReloadFlagsIt()
        {
            UniversalProfile profile = UiProfile();
            FakeRuntime runtime = new FakeRuntime(profile);
            JsmProfileSession session = Session(profile, runtime);
            string generated = session.DraftText;
            string draft = generated.Replace("GYRO_SENS = 2", "GYRO_SENS = 6");
            session.SetDraft(draft);

            using (JsmProfileTextStoreTests.TempDirectory temp = new JsmProfileTextStoreTests.TempDirectory())
            {
                UniversalProfile reloaded = SaveAndReload(new UniversalProfileStore(temp.Path), session);
                Assert.AreEqual(JsmProfileTextStore.Hash(generated), JsmProfileTextStore.Read(reloaded).AppliedTextHash);
                Assert.AreEqual(2.0, (double)((JObject)JsmMergeTestKit.PayloadOf(reloaded, UniversalInputId.Gyroscope)["Settings"])["Sensitivity"]);

                FakeRuntime reloadedRuntime = new FakeRuntime(reloaded);
                JsmProfileSession reopened = Session(reloaded, reloadedRuntime);
                Assert.IsTrue(reopened.HasUnappliedChanges);
                Assert.AreEqual(draft, reopened.DraftText);
                Assert.AreEqual(0, reloadedRuntime.Switches.Count, "nothing is applied on load");
                Assert.AreEqual(2.0, (double)((JObject)JsmMergeTestKit.PayloadOf(reopened.Baseline, UniversalInputId.Gyroscope)["Settings"])["Sensitivity"]);

                // Saving again without applying keeps the old hash: the flag survives every save.
                UniversalProfile again = SaveAndReload(new UniversalProfileStore(temp.Path), reopened);
                Assert.AreEqual(JsmProfileTextStore.Hash(generated), JsmProfileTextStore.Read(again).AppliedTextHash);
                Assert.IsTrue(Session(again, new FakeRuntime(again)).HasUnappliedChanges);
            }
        }

        [TestMethod]
        public void StampInto_KeepsTheKeysItDoesNotOwn()
        {
            UniversalProfile profile = UiProfile();
            profile.ExtensionData["jsm"] = new JObject
            {
                ["version"] = 1,
                ["text"] = "GYRO_SENS = 2\r\n",
                ["chordLayers"] = new JArray(new JObject { ["set"] = 0, ["layer"] = 3 }),
                ["applied"] = new JObject { ["textHash"] = JsmProfileTextStore.Hash("GYRO_SENS = 2\r\n"), ["compilerVersion"] = 1 },
            };
            JsmProfileSession session = Session(profile, new FakeRuntime(profile));
            session.SetDraft("GYRO_SENS = 2\r\nE = A\r\n");
            Assert.AreEqual(JsmApplyStatus.Applied, session.Apply().Status);

            using (JsmProfileTextStoreTests.TempDirectory temp = new JsmProfileTextStoreTests.TempDirectory())
            {
                UniversalProfile reloaded = SaveAndReload(new UniversalProfileStore(temp.Path), session);
                Assert.AreEqual("[{\"set\":0,\"layer\":3}]", reloaded.ExtensionData["jsm"]["chordLayers"].ToString(Newtonsoft.Json.Formatting.None));
                Assert.AreEqual(JsmccLayout.Normalise("GYRO_SENS = 2\r\nE = A\r\n"), JsmProfileTextStore.Read(reloaded).Text);
            }
        }
    }
}

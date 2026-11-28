using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmSessionTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // Saving text that first open generated and nobody touched: it describes the
    // model as it was when the view opened, so the save generates it again from the model being
    // saved. Text that was typed, applied or loaded is stored exactly as it is.
    [TestClass]
    public class JsmSaveRegenerationTests
    {
        private static UniversalProfile UiProfile()
        {
            UniversalProfile profile = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2\nGYRO_ON = R\nE = R E\nS = X_A\nUP = SCROLLUP").Model;
            AddUiGyroResidue(profile);
            return profile;
        }

        // The classic editor changed the gyro sensitivity after the view opened.
        private static UniversalProfile WithGyroSens(UniversalProfile profile, double sens)
        {
            UniversalProfile changed = profile.Clone();
            JObject settings = (JObject)JsmMergeTestKit.PayloadOf(changed, UniversalInputId.Gyroscope)["Settings"];
            settings["Sensitivity"] = sens;
            settings["VerticalSensitivity"] = sens;
            return changed;
        }

        // A binding to an action that does not exist: the generator cannot read the model.
        private static UniversalProfile Broken(UniversalProfile profile)
        {
            UniversalProfile broken = profile.Clone();
            broken.Bindings.Add(new UniversalProfileBinding
            {
                Input = UniversalInputId.FaceButtonWest,
                ValueKind = UniversalInputValueKind.DigitalButton,
                Action = 999,
            });
            return broken;
        }

        [TestMethod]
        public void UntouchedGeneratedText_IsGeneratedAgainFromTheSavedModel()
        {
            UniversalProfile profile = UiProfile();
            JsmProfileSession session = Session(profile, new FakeRuntime(profile));
            StringAssert.Contains(session.DraftText, "GYRO_SENS = 2\r\n");
            int changes = 0;
            session.Changed += (sender, args) => changes++;

            UniversalProfile saved = WithGyroSens(profile, 3.5);
            session.StampInto(saved);

            (string expected, _) = JsmExporter.Generate(saved);
            JsmStoredText stored = JsmProfileTextStore.Read(saved);
            Assert.AreEqual(expected, stored.Text);
            StringAssert.Contains(stored.Text, "GYRO_SENS = 3.5\r\n");
            Assert.IsFalse(stored.Text.Contains("GYRO_SENS = 2\r\n"), stored.Text);
            Assert.AreEqual(JsmProfileTextStore.Hash(expected), stored.AppliedTextHash);

            // The session follows the save, so the editor shows the stored text and nothing is unsaved.
            Assert.AreEqual(expected, session.DraftText);
            Assert.AreEqual(expected, session.AppliedText);
            Assert.AreEqual(stored.AppliedTextHash, session.AppliedTextHash);
            Assert.IsFalse(session.IsDraftDirty);
            Assert.IsFalse(session.IsGeneratedUnsaved);
            UniversalProfile model = saved.Clone();
            model.ExtensionData.Remove("jsm");
            Assert.IsTrue(Equivalent(model, session.Baseline), "the text's model is the saved model");
            Assert.IsTrue(changes > 0);

            JsmProfileSession reopened = JsmProfileSession.FromProfile(saved, null, null);
            Assert.AreEqual(expected, reopened.DraftText);
            Assert.IsFalse(reopened.HasUnappliedChanges);
            Assert.IsTrue(reopened.Apply().Summary.NoChanges, "applying the stored text changes nothing");
        }

        [TestMethod]
        public void UntouchedGeneratedText_OfAnUnchangedModel_IsStoredAsGenerated()
        {
            UniversalProfile profile = UiProfile();
            JsmProfileSession session = Session(profile, new FakeRuntime(profile));
            string generated = session.DraftText;

            UniversalProfile saved = profile.Clone();
            session.StampInto(saved);
            Assert.AreEqual(generated, JsmProfileTextStore.Read(saved).Text);
            Assert.AreEqual(JsmProfileTextStore.Hash(generated), JsmProfileTextStore.Read(saved).AppliedTextHash);
            Assert.AreEqual(generated, session.DraftText);
        }

        [TestMethod]
        public void AnEditedDraft_IsStoredAsTyped()
        {
            UniversalProfile profile = UiProfile();
            JsmProfileSession session = Session(profile, new FakeRuntime(profile));
            string generated = session.DraftText;
            string typed = generated + "# mine\r\n";
            session.SetDraft(typed);

            UniversalProfile saved = WithGyroSens(profile, 3.5);
            session.StampInto(saved);
            Assert.AreEqual(JsmccLayout.Normalise(typed), JsmProfileTextStore.Read(saved).Text, "a save lays the text out, and a full line comment does not survive it");
            Assert.AreEqual(JsmProfileTextStore.Hash(generated), JsmProfileTextStore.Read(saved).AppliedTextHash);
            Assert.AreEqual(JsmccLayout.Normalise(typed), session.DraftText);
        }

        // Typing and then typing it back is still an edit: only text nobody touched is generated again.
        [TestMethod]
        public void ADraftEditedBackToTheGeneratedText_IsStoredAsTyped()
        {
            UniversalProfile profile = UiProfile();
            JsmProfileSession session = Session(profile, new FakeRuntime(profile));
            string generated = session.DraftText;
            session.SetDraft(generated + "# mine\r\n");
            session.SetDraft(generated);

            UniversalProfile saved = WithGyroSens(profile, 3.5);
            session.StampInto(saved);
            Assert.AreEqual(generated, JsmProfileTextStore.Read(saved).Text);
        }

        [TestMethod]
        public void AppliedText_IsStoredAsTyped()
        {
            UniversalProfile profile = UiProfile();
            JsmProfileSession session = Session(profile, new FakeRuntime(profile));
            string generated = session.DraftText;
            Assert.AreEqual(JsmApplyStatus.Applied, session.Apply().Status);
            Assert.AreEqual(generated, session.DraftText, "applying the generated text as it is");

            UniversalProfile saved = WithGyroSens(profile, 3.5);
            session.StampInto(saved);
            Assert.AreEqual(generated, JsmProfileTextStore.Read(saved).Text);
            Assert.AreEqual(JsmProfileTextStore.Hash(generated), JsmProfileTextStore.Read(saved).AppliedTextHash);
            Assert.AreEqual(generated, session.DraftText);
        }

        [TestMethod]
        public void StoredText_IsStoredAsLoaded()
        {
            const string text = "GYRO_SENS = 2\r\n# kept\r\n";
            UniversalProfile profile = UiProfile();
            JsmProfileTextStore.Write(profile, text, "sha256:old");
            JsmProfileSession session = JsmProfileSession.FromProfile(profile, null, null);

            UniversalProfile saved = WithGyroSens(profile, 3.5);
            session.StampInto(saved);
            Assert.AreEqual(JsmTextTidy.Tidy(text, profile), JsmProfileTextStore.Read(saved).Text);
            Assert.AreEqual("sha256:old", JsmProfileTextStore.Read(saved).AppliedTextHash);
            Assert.AreEqual(JsmTextTidy.Tidy(text, profile), session.DraftText);
        }

        // Stale text is worse than none: a failed generation stores nothing and says why.
        [TestMethod]
        public void AFailedRegeneration_StoresNoText_AndSaysWhy()
        {
            UniversalProfile profile = UiProfile();
            JsmProfileSession session = Session(profile, new FakeRuntime(profile));
            string generated = session.DraftText;

            UniversalProfile saved = Broken(WithGyroSens(profile, 3.5));
            Assert.IsFalse(JsmExporter.Generate(saved).Report.Succeeded, "the broken model cannot be generated");
            session.StampInto(saved);

            Assert.IsFalse(JsmProfileTextStore.Read(saved).HasText);
            Assert.IsNull(saved.ExtensionData?["jsm"], "nothing is written");
            Assert.IsFalse(session.Report.Succeeded);
            StringAssert.Contains(session.Report.Render(), "was not stored");
            Assert.AreEqual(generated, session.DraftText, "the editor keeps what it shows");
            Assert.IsTrue(session.IsGeneratedUnsaved, "still not stored: the next save tries again");

            UniversalProfile fixedModel = WithGyroSens(profile, 3.5);
            session.StampInto(fixedModel);
            StringAssert.Contains(JsmProfileTextStore.Read(fixedModel).Text, "GYRO_SENS = 3.5\r\n");
        }

        // An unreadable "jsm" node is kept as it was when the text cannot be generated.
        [TestMethod]
        public void AFailedRegeneration_KeepsAnUnreadableJsmNode()
        {
            UniversalProfile profile = UiProfile();
            profile.ExtensionData = new JObject { ["jsm"] = new JObject { ["version"] = 99 } };
            JsmProfileSession session = Session(profile, new FakeRuntime(profile));
            Assert.IsTrue(session.IsGeneratedUnsaved);

            UniversalProfile saved = Broken(profile);
            session.StampInto(saved);
            Assert.AreEqual(99, (int)saved.ExtensionData["jsm"]["version"]);
            Assert.IsNull(saved.ExtensionData["jsm"]["text"]);
        }

        [TestMethod]
        public void OpeningAndClosingWithoutSaving_WritesNothing()
        {
            foreach (UniversalProfile profile in new[] { UiProfile() }.Concat(JsmMergeTestKit.Templates().Take(5).Select(t => t.Profile)))
            {
                string before = Text(profile);
                JsmProfileSession session = Session(profile, new FakeRuntime(profile));
                _ = session.Report.Render();
                _ = session.Document;
                Assert.AreEqual(before, Text(profile));
                Assert.IsFalse(JsmProfileTextStore.Read(profile).HasText);
                Assert.IsTrue(session.IsGeneratedUnsaved);
            }
        }
    }
}

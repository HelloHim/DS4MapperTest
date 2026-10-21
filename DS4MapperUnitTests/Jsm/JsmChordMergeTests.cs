using DS4MapperTest;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;
using static DS4MapperUnitTests.Jsm.JsmMergeTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // Button chords merged into chord layers (JSM_PLAN.md 7.4, 8.6(c)(d), Step 11a): what the merge
    // writes, what it never touches, removal, the registry, the generator and the patcher next to
    // chord layers, and the save paths. Runtime behaviour is in JsmRuntimeChordTests.
    [TestClass]
    public class JsmChordMergeTests
    {
        private const string L4D2 = "W = R E # Reload / Use\nS = SPACE # Jump\nE = CONTROL # Crouch\nN = T # Voice Chat\n\n" +
            "L = Q NONE # Other weapon, hold to select with face button.\nL,W = 3 # Explosives\nL,S = 4 # Pills\nL,E = 5 # Medpack\nL,N = F # Flashlight\n";

        private static string WithoutChordLines(string text)
        {
            return string.Join("\n", text.Split('\n').Where(line => !System.Text.RegularExpressions.Regex.IsMatch(line, @"^\s*[A-Z0-9+\-]+,[A-Z]")));
        }

        private static JArray Funcs(UniversalProfile model, int layer, UniversalInputId input)
        {
            return (JArray)JsmLayerKit.PayloadIn(model, layer, input)?["Functions"];
        }

        private static string Layers(UniversalProfile model)
        {
            return string.Join("; ", model.ActionSets.Single(set => set.Index == 0).Layers.OrderBy(layer => layer.Index).Select(layer => layer.Index + ":" + layer.Name));
        }

        // Chord lines change layer 0 only by the hold funcs on the chord buttons: every other base
        // binding and action is byte equal to the merge of the same text without its chord lines.
        private static void AssertBaseLayerOnlyGainsHoldFuncs(UniversalProfile withChords, UniversalProfile withoutChords, params (UniversalInputId Input, int Layer)[] holds)
        {
            List<UniversalProfileBinding> chordBindings = withChords.Bindings.Where(binding => binding.ActionSet == 0 && binding.ActionLayer == 0).ToList();
            foreach (UniversalProfileBinding binding in chordBindings)
            {
                JObject payload = PayloadOf(withChords, binding.Input);
                JObject plain = PayloadOf(withoutChords, binding.Input);
                (UniversalInputId Input, int Layer)[] mine = holds.Where(hold => hold.Input == binding.Input).ToArray();
                if (mine.Length == 0)
                {
                    Assert.IsTrue(JToken.DeepEquals(payload, plain), binding.Input + " changed: " + payload + " vs " + plain);
                    continue;
                }

                bool unbound = plain == null || (string)plain["ActionMode"] == "ButtonNoAction";
                JArray expected = unbound ? new JArray() : (JArray)plain["Functions"].DeepClone();
                foreach ((UniversalInputId _, int layer) in mine) expected.Add(JsmChordHolds.Func(layer));
                Assert.AreEqual(expected.ToString(Formatting.None), payload["Functions"].ToString(Formatting.None), binding.Input.ToString());
                Assert.AreEqual(unbound ? "ButtonAction" : (string)plain["ActionMode"], (string)payload["ActionMode"], binding.Input.ToString());
            }

            Assert.AreEqual(withoutChords.Bindings.Count(binding => binding.ActionSet == 0 && binding.ActionLayer == 0) +
                holds.Select(hold => hold.Input).Distinct().Count(input => PayloadOf(withoutChords, input) == null),
                chordBindings.Count, "only chord buttons that had no binding gain one");
        }

        // ---- what the merge writes ---------------------------------------------------------------

        [TestMethod]
        public void L4D2_OneChordLayer_AndOnlyTheHoldFuncInTheBase()
        {
            JsmMergeResult chords = Merge(Baseline(), L4D2);
            JsmMergeResult plain = Merge(Baseline(), WithoutChordLines(L4D2));
            Assert.AreEqual("0:Default; 1:JSM chord L", Layers(chords.Model));
            AssertBaseLayerOnlyGainsHoldFuncs(chords.Model, plain.Model, (UniversalInputId.LeftShoulder, 1));

            foreach (UniversalInputId input in new[] { UniversalInputId.FaceButtonWest, UniversalInputId.FaceButtonSouth, UniversalInputId.FaceButtonEast, UniversalInputId.FaceButtonNorth })
            {
                JObject payload = JsmLayerKit.PayloadIn(chords.Model, 1, input);
                Assert.AreEqual("ButtonAction", (string)payload["ActionMode"], input.ToString());
                Assert.AreEqual(1, payload["Functions"].Count(), input.ToString());
                Assert.AreEqual("NormalPress", (string)payload["Functions"][0]["Type"], input.ToString());
                StringAssert.Contains(payload["Functions"][0]["OutputActions"].ToString(Formatting.None), "\"Type\":\"Keyboard\"");
            }

            Assert.AreEqual(4, chords.Model.Bindings.Count(binding => binding.ActionLayer == 1), "nothing else in the layer");
            Assert.AreEqual("L -> set 0, layer 1 \"JSM chord L\"", string.Join("; ", JsmChordLayerRegistry.Read(chords.Model).Entries));
            Assert.AreEqual("\"JSM chord L\" (layer 1, chord L): created", chords.Report.ChordLayers.Single().ToString());
            Assert.IsTrue(UniversalProfileValidator.Validate(chords.Model).IsValid);
            Assert.IsFalse(chords.Report.Of(JsmMergeEntryKind.NotMerged).Any(), chords.Report.Render());
        }

        [TestMethod]
        public void Merging_IsPure_Deterministic_AndASecondMergeChangesNothing()
        {
            UniversalProfile start = Baseline();
            string before = JsmSessionTestKit.Text(start);
            JsmMergeResult first = Merge(start, L4D2 + "R,E = Y\nZL,W = Z\n");
            Assert.AreEqual(before, JsmSessionTestKit.Text(start), "the input is never changed");
            Assert.AreEqual(JsmSessionTestKit.Text(first.Model), JsmSessionTestKit.Text(Merge(start, L4D2 + "R,E = Y\nZL,W = Z\n").Model), "deterministic");

            JsmMergeResult second = Merge(first.Model, L4D2 + "R,E = Y\nZL,W = Z\n");
            Assert.IsTrue(second.Report.NoChanges, second.Report.Render());
            Assert.AreEqual(JsmSessionTestKit.Text(first.Model), JsmSessionTestKit.Text(second.Model));
            Assert.IsTrue(second.Report.ChordLayers.All(change => change.Outcome == JsmChordLayerOutcome.Unchanged));
        }

        [TestMethod]
        public void ABoundChordButton_KeepsItsBindingAndGainsTheHoldFunc()
        {
            JsmMergeResult result = Merge(Baseline(), "L = Y\nL,E = X");
            Assert.AreEqual("[" + F("NormalPress", K("Y"), "{\"Interruptable\":false}") + "," + JsmLayerKit.CompilerHold(1) + "]",
                Funcs(result.Model, 0, UniversalInputId.LeftShoulder).ToString(Formatting.None));
            AssertBaseLayerOnlyGainsHoldFuncs(result.Model, Merge(Baseline(), "L = Y").Model, (UniversalInputId.LeftShoulder, 1));

            // Changing L's own binding keeps the hold func; the generator still reads "L = Z".
            JsmMergeResult changed = Merge(result.Model, "L = Z\nL,E = X");
            Assert.AreEqual("[" + F("NormalPress", K("Z"), "{\"Interruptable\":false}") + "," + JsmLayerKit.CompilerHold(1) + "]",
                Funcs(changed.Model, 0, UniversalInputId.LeftShoulder).ToString(Formatting.None));
            Assert.AreEqual("Z", JsmMergeCompiler.Read(changed.Model, JsmButton.L).BaseText);
        }

        [TestMethod]
        public void ATriggerChord_PutsTheHoldFuncOnTheSoftPull()
        {
            JsmMergeResult bound = Merge(Baseline(), "ZL = RMOUSE\nE = C\nZL,E = X");
            JObject trigger = PayloadOf(bound.Model, UniversalInputId.LeftTrigger);
            Assert.AreEqual("TriggerButtonAction", (string)trigger["ActionMode"]);
            Assert.AreEqual(JsmLayerKit.CompilerHold(1), trigger["Functions"].Last.ToString(Formatting.None));
            AssertBaseLayerOnlyGainsHoldFuncs(bound.Model, Merge(Baseline(), "ZL = RMOUSE\nE = C").Model, (UniversalInputId.LeftTrigger, 1));

            JsmMergeResult alone = Merge(Baseline(), "ZL,E = X");
            Assert.AreEqual("[" + JsmLayerKit.CompilerHold(1) + "]", PayloadOf(alone.Model, UniversalInputId.LeftTrigger)["Functions"].ToString(Formatting.None));

            JsmMergeResult full = Merge(Baseline(), "ZLF,E = X");
            Assert.AreEqual("[" + JsmLayerKit.CompilerHold(1) + "]", Funcs(full.Model, 0, UniversalInputId.LeftTriggerFullPull).ToString(Formatting.None));
            Assert.IsTrue(full.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.MergedWithDifference && d.Message.Contains("NO_FULL")), "JSM never fires ZLF in NO_FULL");
        }

        [TestMethod]
        public void TwoChords_EachHeldFromTheBase_AndAChordButtonTargetCarriesItsFuncInTheOtherLayer()
        {
            JsmMergeResult result = Merge(Baseline(), "E = C\nL,E = X\nR,E = Y\nR,L = K");
            Assert.AreEqual("0:Default; 1:JSM chord L; 2:JSM chord R", Layers(result.Model));
            Assert.AreEqual("[" + JsmLayerKit.CompilerHold(1) + "]", Funcs(result.Model, 0, UniversalInputId.LeftShoulder).ToString(Formatting.None));
            Assert.AreEqual("[" + JsmLayerKit.CompilerHold(2) + "]", Funcs(result.Model, 0, UniversalInputId.RightShoulder).ToString(Formatting.None));
            Assert.AreEqual("[" + F("NormalPress", K("K"), "{\"Interruptable\":false}") + "," + JsmLayerKit.CompilerHold(1) + "]",
                Funcs(result.Model, 2, UniversalInputId.LeftShoulder).ToString(Formatting.None));

            // Two chord buttons: the same-report limit of the app (deviation D7) is noted once per layer.
            Assert.AreEqual(2, result.Diagnostics.Count(d => d.Code == JsmDiagnosticCodes.MergedWithDifference && d.Message.Contains("same controller report")));
            Assert.IsFalse(Merge(Baseline(), "L,E = X\nL,W = Z").Diagnostics.Any(d => d.Message.Contains("same controller report")), "one chord: no note");
        }

        [TestMethod]
        public void EveryMergedChordLine_SaysHowAHeldButtonBehaves_Jsm0409()
        {
            JsmMergeResult result = Merge(Baseline(), "E = C\nL,E = X\nL,W = Z");
            List<JsmDiagnostic> notes = result.Diagnostics.Where(d => d.Code == JsmDiagnosticCodes.HeldButtonRebinds).ToList();
            CollectionAssert.AreEqual(new[] { 2, 3 }, notes.Select(d => d.Line).ToList());
            Assert.IsTrue(notes.All(d => d.Severity == JsmSeverity.Info));
            Assert.AreEqual("If E is held when L is pressed or let go, the app switches E to its other binding straight away. " +
                "JoyShockMapper keeps the binding E had when it was pressed until it is released.", notes[0].Message);
            Assert.IsFalse(JsmEditorHasInternalWords(notes[0].Message));
        }

        private static bool JsmEditorHasInternalWords(string text) => DS4MapperTest.ViewModels.Jsm.JsmEditorText.HasBannedTerm(text);

        [TestMethod]
        public void ChordLinesTheAppCannotRun_AreReportedOnTheirLine_NeverDropped()
        {
            string text = "LSL,E = X\nL,UP = X\nL,ZR = X\nT1,E = X\nL,E = GYRO_OFF\nLEFT_STICK_MODE = AIM\nLUP,W = Z\nZLF,GYRO_SENS = 0.5\nUP*RIGHT = 2\n";
            UniversalProfile start = Baseline();
            JsmMergeResult result = Merge(start, text);
            foreach (int line in new[] { 1, 2, 3, 4, 5, 7, 8, 9 })
            {
                Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.NotMerged).Any(entry => entry.Line == line), "line " + line + ": " + result.Report.Render());
                Assert.IsTrue(result.Diagnostics.Any(d => d.Line == line), "line " + line + " has a diagnostic");
            }

            Assert.AreEqual("0:Default", Layers(result.Model), "nothing was planned");
            Assert.AreEqual(JsmSessionTestKit.Text(Merge(start, "LEFT_STICK_MODE = AIM").Model), JsmSessionTestKit.Text(result.Model), "and nothing written");
            Assert.IsTrue(result.Diagnostics.Where(d => d.Line == 1 || d.Line == 4 || d.Line == 7).All(d => d.Code == JsmDiagnosticCodes.Inert && d.Severity == JsmSeverity.Warning));
            Assert.IsTrue(result.Diagnostics.Where(d => d.Line == 2 || d.Line == 3).All(d => d.Code == JsmDiagnosticCodes.Pending));
            Assert.IsTrue(result.Diagnostics.Where(d => d.Line == 5).All(d => d.Code == JsmDiagnosticCodes.Preserved));
            Assert.IsFalse(result.Diagnostics.Any(d => JsmEditorHasInternalWords(DS4MapperTest.ViewModels.Jsm.JsmEditorText.Message(new DS4MapperTest.ViewModels.Jsm.JsmDiagnosticRow(d)))));
        }

        [TestMethod]
        public void ChordedSettingLines_StillNeverChangeTheModel()
        {
            UniversalProfile start = Merge(Baseline(), "GYRO_SENS = 1\nE = C").Model;
            JsmMergeResult result = Merge(start, "GYRO_SENS = 1\nE = C\nZLF,GYRO_SENS = 0.5\nL,GYRO_OFF = R");
            Assert.AreEqual(JsmSessionTestKit.Text(start), JsmSessionTestKit.Text(result.Model));
            Assert.AreEqual("0:Default", Layers(result.Model), "a setting modeshift creates no layer in Step 11a");
        }

        // ---- removal (8.6(c)) ----------------------------------------------------------------------

        [TestMethod]
        public void RemovingOneChordLine_RemovesOnlyThatOverride()
        {
            UniversalProfile model = Merge(Baseline(), "E = C\nL,E = X\nL,W = Z").Model;
            JsmMergeResult result = Merge(model, "E = C\nL,E = X");
            Assert.IsNull(JsmLayerKit.PayloadIn(result.Model, 1, UniversalInputId.FaceButtonWest), "the W override is gone, so W falls back to the base");
            Assert.IsNotNull(JsmLayerKit.PayloadIn(result.Model, 1, UniversalInputId.FaceButtonEast));
            CollectionAssert.AreEqual(new[] { "L,W" }, result.Report.ResetBecauseLineGone.ToList());
            Assert.AreEqual(JsmChordLayerOutcome.Changed, result.Report.ChordLayers.Single().Outcome);
        }

        [TestMethod]
        public void RemovingTheLastLine_DeletesTheTopLayer_AndTheHoldFunc()
        {
            UniversalProfile start = Baseline();
            UniversalProfile model = Merge(start, "L = Y\nL,E = X").Model;
            JsmMergeResult result = Merge(model, "L = Y");
            Assert.AreEqual("0:Default", Layers(result.Model));
            Assert.AreEqual("[" + F("NormalPress", K("Y"), "{\"Interruptable\":false}") + "]", Funcs(result.Model, 0, UniversalInputId.LeftShoulder).ToString(Formatting.None));
            Assert.AreEqual(0, JsmChordLayerRegistry.Read(result.Model).Entries.Count);
            Assert.IsNull(result.Model.ExtensionData["jsm"]?["chordLayers"]);
            Assert.AreEqual(JsmSessionTestKit.Text(Merge(start, "L = Y").Model), JsmSessionTestKit.Text(result.Model), "back to the model without the chord");
        }

        [TestMethod]
        public void RemovingTheLastLine_KeepsALayerWithTheUsersContent_AsAUiLayer()
        {
            UniversalProfile model = Merge(Baseline(), "E = C\nL,E = X\nL,W = Z").Model;
            JsmLayerKit.Bind(model, 1, UniversalInputId.FaceButtonSouth, P(F("NormalPress", K("V") + ",{\"Type\":\"Wait\",\"Period\":20}")));
            JsmMergeResult result = Merge(model, "E = C");
            Assert.AreEqual("0:Default; 1:JSM chord L", Layers(result.Model), "kept");
            Assert.IsNull(JsmLayerKit.PayloadIn(result.Model, 1, UniversalInputId.FaceButtonEast), "the text's overrides are gone");
            Assert.IsNull(JsmLayerKit.PayloadIn(result.Model, 1, UniversalInputId.FaceButtonWest));
            Assert.IsNotNull(JsmLayerKit.PayloadIn(result.Model, 1, UniversalInputId.FaceButtonSouth), "the user's action stays");
            Assert.AreEqual("[" + JsmLayerKit.CompilerHold(1) + "]", Funcs(result.Model, 0, UniversalInputId.LeftShoulder).ToString(Formatting.None),
                "the hold func stays, so the UI layer still works");
            Assert.AreEqual(0, JsmChordLayerRegistry.Read(result.Model).Entries.Count, "no longer the text's");
            StringAssert.StartsWith(result.Report.ChordLayers.Single().ToString(), "\"JSM chord L\" (layer 1, chord L): kept as a UI layer");

            // From now on it is an ordinary UI layer: a later Apply never touches it, and new L lines get a new layer.
            JsmMergeResult again = Merge(result.Model, "E = C\nL,E = X");
            Assert.AreEqual("0:Default; 1:JSM chord L; 2:JSM chord L", Layers(again.Model));
            Assert.IsTrue(JToken.DeepEquals(JsmLayerKit.Layer(result.Model, 1).Actions[0], JsmLayerKit.Layer(again.Model, 1).Actions[0]));
            Assert.AreEqual("[" + JsmLayerKit.CompilerHold(1) + "," + JsmLayerKit.CompilerHold(2) + "]", Funcs(again.Model, 0, UniversalInputId.LeftShoulder).ToString(Formatting.None));
        }

        [TestMethod]
        public void RemovingTheLastLine_OfALayerBelowAUiLayer_EmptiesItAndKeepsTheIndexes()
        {
            UniversalProfile model = Merge(Baseline(), "E = C\nL,E = X").Model;
            JsmLayerKit.AddLayer(model, 2, "My layer");
            JsmLayerKit.Bind(model, 2, UniversalInputId.FaceButtonWest, P(F("NormalPress", K("Z"))));
            JsmLayerKit.AddFunc(model, 0, UniversalInputId.RightShoulder, JsmLayerKit.HoldLayer(2));
            string uiLayer = JsmLayerKit.Layer(model, 2).Actions[0].ToString(Formatting.None);

            JsmMergeResult result = Merge(model, "E = C");
            Assert.AreEqual("0:Default; 1:JSM chord L; 2:My layer", Layers(result.Model), "no index moves");
            Assert.AreEqual(0, JsmLayerKit.Layer(result.Model, 1).Actions.Count);
            Assert.IsFalse(result.Model.Bindings.Any(binding => binding.ActionLayer == 1));
            Assert.AreEqual("ButtonNoAction", (string)PayloadOf(result.Model, UniversalInputId.LeftShoulder)["ActionMode"]);
            Assert.AreEqual(uiLayer, JsmLayerKit.Layer(result.Model, 2).Actions[0].ToString(Formatting.None));
            Assert.AreEqual("[" + JsmLayerKit.HoldLayer(2) + "]", Funcs(result.Model, 0, UniversalInputId.RightShoulder).ToString(Formatting.None), "the UI's hold func is untouched");
            Assert.AreEqual("L -> set 0, layer 1 \"JSM chord L\"", string.Join("; ", JsmChordLayerRegistry.Read(result.Model).Entries));

            // The chord comes back to the same layer.
            Assert.AreEqual("0:Default; 1:JSM chord L; 2:My layer", Layers(Merge(result.Model, "E = C\nL,E = X").Model));
        }

        // ---- UI layers and the registry ----------------------------------------------------------------

        [TestMethod]
        public void AUiOnlyLayer_IsNeverReadWrittenRenumberedOrDeleted()
        {
            UniversalProfile model = Merge(Baseline(), "E = C\nW = Q").Model;
            JsmLayerKit.AddLayer(model, 1, "My layer");
            JsmLayerKit.Bind(model, 1, UniversalInputId.FaceButtonEast, P(F("NormalPress", K("U") + ",{\"Type\":\"Wait\",\"Period\":5}")));
            JsmLayerKit.Bind(model, 1, UniversalInputId.FaceButtonWest, P(F("NormalPress", K("V"), "{\"Interruptable\":false}")));
            JsmLayerKit.AddFunc(model, 0, UniversalInputId.RightShoulder, JsmLayerKit.HoldLayer(1));
            string Ui(UniversalProfile m) => JsmLayerKit.Layer(m, 1).Index + JsmLayerKit.Layer(m, 1).Name + JsonConvert.SerializeObject(JsmLayerKit.Layer(m, 1).Actions) +
                string.Join(",", m.Bindings.Where(b => b.ActionLayer == 1).Select(b => b.Input + ">" + b.Action));
            string before = Ui(model);

            JsmMergeResult chord = Merge(model, "E = C\nW = Q\nL,E = X\nR,W = Z");
            Assert.AreEqual(before, Ui(chord.Model), "the UI layer is untouched");
            Assert.AreEqual("0:Default; 1:My layer; 2:JSM chord L; 3:JSM chord R", Layers(chord.Model));
            Assert.AreEqual("[" + JsmLayerKit.HoldLayer(1) + "," + JsmLayerKit.CompilerHold(3) + "]", Funcs(chord.Model, 0, UniversalInputId.RightShoulder).ToString(Formatting.None),
                "R's UI hold func stays first; the chord's is added");

            JsmMergeResult removed = Merge(chord.Model, "E = C\nW = Q");
            Assert.AreEqual(before, Ui(removed.Model));
            Assert.AreEqual("0:Default; 1:My layer", Layers(removed.Model));
            Assert.AreEqual("[" + JsmLayerKit.HoldLayer(1) + "]", Funcs(removed.Model, 0, UniversalInputId.RightShoulder).ToString(Formatting.None));

            JsmMergeResult empty = Merge(removed.Model, "");
            Assert.AreEqual(before, Ui(empty.Model), "even an empty text");
            Assert.AreEqual("[" + JsmLayerKit.HoldLayer(1) + "]", Funcs(empty.Model, 0, UniversalInputId.RightShoulder).ToString(Formatting.None));
        }

        [TestMethod]
        public void ALayerRenamedInTheUi_BecomesAUiLayer_AndANewChordLayerIsMade()
        {
            UniversalProfile model = Merge(Baseline(), "E = C\nL,E = X").Model;
            JsmLayerKit.Layer(model, 1).Name = "Medkit";
            JsmMergeResult result = Merge(model, "E = C\nL,E = X");
            Assert.AreEqual("0:Default; 1:Medkit; 2:JSM chord L", Layers(result.Model));
            Assert.IsNotNull(JsmLayerKit.PayloadIn(result.Model, 1, UniversalInputId.FaceButtonEast), "the renamed layer keeps its content");
            Assert.AreEqual("[" + JsmLayerKit.CompilerHold(1) + "," + JsmLayerKit.CompilerHold(2) + "]", Funcs(result.Model, 0, UniversalInputId.LeftShoulder).ToString(Formatting.None),
                "its hold func is the user's now; the new layer gets its own");
            Assert.AreEqual("L -> set 0, layer 2 \"JSM chord L\"", string.Join("; ", JsmChordLayerRegistry.Read(result.Model).Entries));
        }

        [TestMethod]
        public void ALayerDeletedInTheUi_IsMadeAgainAtTheTop()
        {
            UniversalProfile model = Merge(Baseline(), "E = C\nL,E = X").Model;
            model.ActionSets[0].Layers.RemoveAll(layer => layer.Index == 1);
            model.Bindings.RemoveAll(binding => binding.ActionLayer == 1);
            JsmMergeResult result = Merge(model, "E = C\nL,E = X");
            Assert.AreEqual("0:Default; 1:JSM chord L", Layers(result.Model));
            Assert.AreEqual("[" + JsmLayerKit.CompilerHold(1) + "]", Funcs(result.Model, 0, UniversalInputId.LeftShoulder).ToString(Formatting.None), "one func, not two");
        }

        [TestMethod]
        public void AStoredButMalformedRegistry_IsLeftAloneUntilItChanges()
        {
            UniversalProfile model = Merge(Baseline(), "E = C").Model;
            model.ExtensionData["jsm"] = new JObject { ["version"] = 1, ["text"] = "E = C", ["chordLayers"] = new JArray(5, new JObject { ["layer"] = "x" }) };
            JsmMergeResult same = Merge(model, "E = C");
            Assert.AreEqual("[5,{\"layer\":\"x\"}]", same.Model.ExtensionData["jsm"]["chordLayers"].ToString(Formatting.None));
            JsmMergeResult chord = Merge(model, "E = C\nL,E = X");
            Assert.AreEqual("[{\"set\":0,\"layer\":1,\"name\":\"JSM chord L\",\"chord\":\"L\"}]", chord.Model.ExtensionData["jsm"]["chordLayers"].ToString(Formatting.None));
            Assert.AreEqual("E = C", (string)chord.Model.ExtensionData["jsm"]["text"]);
        }

        // ---- the generator and the patcher next to chord layers (Step 11b writes chord lines) ----------

        [TestMethod]
        public void AProfileWithChordLayers_StillGenerates_EverythingButItsChords()
        {
            UniversalProfile model = Merge(Baseline(), L4D2 + "GYRO_SENS = 2\n").Model;
            (string text, JsmGenerationReport report) = JsmExporter.Generate(model);
            Assert.IsTrue(report.Succeeded, report.Render());
            Assert.AreEqual(0, report.Demoted.Count, report.Render());
            StringAssert.Contains(text, "\r\nL = Q NONE\r\n", "the chord button's own binding is read without its hold func");
            StringAssert.Contains(text, "\r\nW = R E\r\n");
            Assert.IsFalse(text.Contains("L,"), "no chord lines yet");
            JsmUiOnlyItem layer = report.NotExportedYet.Single(item => item.Feature == "Chord layer \"JSM chord L\"");
            Assert.AreEqual("set 0, layer 1", layer.Location);
            Assert.AreEqual(11, layer.Step);
            Assert.IsFalse(report.UiOnly.Any(item => item.Feature.Contains("JSM chord")), "not listed as another layer");
            Assert.IsFalse(report.NotExportedYet.Any(item => item.Feature == "Chords and modeshifts"), "the compiler's hold func is not a UI hold output");
            Assert.AreEqual(text, JsmExporter.Generate(model).Text, "deterministic");
        }

        [TestMethod]
        public void AProfileWithChordLayers_IsPatched_AndTheChordLinesAreNeverTouched()
        {
            string text = "GYRO_SENS = 2\r\nE = C\r\nL = Q NONE # hold\r\nL,E = X # medkit\r\nL,W = 3\r\n";
            UniversalProfile before = Merge(Baseline(), text).Model;
            UniversalProfile after = before.Clone();
            ((JObject)PayloadOf(after, UniversalInputId.Gyroscope)["Settings"])["Sensitivity"] = 3.0;
            ((JObject)PayloadOf(after, UniversalInputId.Gyroscope)["Settings"])["VerticalSensitivity"] = 3.0;
            JsmLayerKit.PayloadIn(after, 0, UniversalInputId.FaceButtonEast)["Functions"][0]["OutputActions"][0]["Code"] = "V";

            JsmPatchSet patched = JsmLinePatcher.Patch(JsmDocument.Parse(text, JsmCommandTable.Default), before, after);
            Assert.IsFalse(patched.Failed, string.Join("; ", patched.Diagnostics.Select(d => d.Message)));
            Assert.AreEqual("GYRO_SENS = 3\r\nE = V\r\nL = Q NONE # hold\r\nL,E = X # medkit\r\nL,W = 3\r\n", patched.Document.Text);

            // The patched text merged onto the edited model keeps the chord layer exactly.
            JsmMergeResult merged = Merge(after, patched.Document.Text);
            Assert.IsTrue(merged.Report.NoChanges, merged.Report.Render());
        }

        [TestMethod]
        public void TheSession_AppliesChords_SyncsAUiEdit_AndStoresTheText()
        {
            UniversalProfile profile = Merge(Baseline(), "E = C").Model;
            JsmSessionTestKit.FakeRuntime runtime = new JsmSessionTestKit.FakeRuntime(profile);
            JsmProfileSession session = JsmSessionTestKit.Session(profile, runtime);
            session.SetDraft(session.DraftText + "L,E = X\r\n");
            JsmApplyOutcome applied = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, applied.Status, applied.Message);
            Assert.AreEqual("0:Default; 1:JSM chord L", Layers(runtime.Running));
            StringAssert.Contains(applied.Summary.Render(), "Chord layers (1)\r\n  \"JSM chord L\" (layer 1, chord L): created");

            runtime.Edit(model => JsmLayerKit.PayloadIn(model, 0, UniversalInputId.FaceButtonEast)["Functions"][0]["OutputActions"][0]["Code"] = "V");
            JsmApplyOutcome again = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, again.Status, again.Message);
            StringAssert.Contains(session.AppliedText, "E = V");
            StringAssert.Contains(session.AppliedText, "L,E = X");
            Assert.AreEqual("0:Default; 1:JSM chord L", Layers(runtime.Running));

            UniversalProfile saved = runtime.Running.Clone();
            session.StampInto(saved);
            Assert.AreEqual(1, JsmChordLayerRegistry.Read(saved).Entries.Count, "the registry is stored with the text");
            Assert.AreEqual(session.DraftText, JsmProfileTextStore.Read(saved).Text);
        }

        // ---- save and reload -------------------------------------------------------------------------

        [TestMethod]
        public void AMergedChordProfile_SurvivesTheStore_TheClassicSave_AndTheLegacySerializer()
        {
            UniversalProfile model = Merge(Baseline(), L4D2 + "R,E = Y\n").Model;
            JsmProfileTextStore.Write(model, L4D2 + "R,E = Y\n", JsmProfileTextStore.Hash(L4D2 + "R,E = Y\n"));
            JsmLayerKit.AddLayer(model, 3, "My layer");
            JsmLayerKit.Bind(model, 3, UniversalInputId.FaceButtonEast, P(F("NormalPress", K("U"))));

            string directory = Path.Combine(Path.GetTempPath(), "jsm-chord-save-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                UniversalProfileStore store = new UniversalProfileStore(directory);
                store.Save(model);
                UniversalProfile loaded = store.LoadFromPath(store.GetProfilePath(model.ProfileId));
                Assert.AreEqual(Layers(model), Layers(loaded));

                JsmRig rig = JsmRig.FromModel(loaded);
                CollectionAssert.AreEqual(new[] { "Default", "JSM chord L", "JSM chord R", "My layer" },
                    rig.Mapper.ActionProfile.ActionSets[0].ActionLayers.Select(layer => layer.Name).ToList(), "what the classic editor's layer picker lists");
                UniversalProfile projected = UniversalClassicProfileProjector.BuildUpdatedProfile(rig.Mapper, rig.Mapper.ActionProfile, loaded);
                Assert.AreEqual("0:Default; 1:JSM chord L; 2:JSM chord R; 3:My layer", Layers(projected));
                CollectionAssert.AreEqual(JsmChordLayerRegistry.Read(model).Entries.ToList(), JsmChordLayerRegistry.Read(projected).Entries.ToList());
                // The legacy serializer writes the hold func's settings in its normal form
                // ("FireDelayMs":0,"ShouldSerializeFireDelayMs":false); it is still the compiler's func.
                Assert.AreEqual(1, JsmChordHolds.HeldLayer(Funcs(projected, 0, UniversalInputId.LeftShoulder).Last));
                StringAssert.Contains(Funcs(projected, 0, UniversalInputId.LeftShoulder).Last.ToString(Formatting.None), "\"ShouldSerializeFireDelayMs\":false");

                store.Save(projected);
                UniversalProfile reloaded = store.LoadFromPath(store.GetProfilePath(model.ProfileId));
                Assert.AreEqual(2, JsmChordLayerRegistry.Read(reloaded).Entries.Count);
                JsmMergeResult reapplied = Merge(reloaded, L4D2 + "R,E = Y\n");
                Assert.IsTrue(reapplied.Report.ChordLayers.All(change => change.Outcome == JsmChordLayerOutcome.Unchanged), reapplied.Report.Render());
                // Nothing about the chords changes (the classic save's own normal forms elsewhere, such
                // as the light bar it writes out, are Step 8's known differences).
                Assert.IsFalse(reapplied.Report.Entries.Any(entry => entry.Kind != JsmMergeEntryKind.Note &&
                    (entry.Subject.Contains(",") || entry.Subject == "L" || entry.Subject == "R")), reapplied.Report.Render());
                Assert.AreEqual("0:Default; 1:JSM chord L; 2:JSM chord R; 3:My layer", Layers(reapplied.Model));
                Assert.AreEqual(1, Funcs(reapplied.Model, 0, UniversalInputId.LeftShoulder).Count(func => JsmChordHolds.HeldLayer(func) == 1), "no second func after a save");

                // After a save, removing the lines still removes the overrides: the saved actions are
                // the text's, not the user's (R's layer is emptied and kept, layer 3 sits above it).
                JsmMergeResult removed = Merge(reloaded, WithoutChordLines(L4D2));
                Assert.AreEqual("0:Default; 1:JSM chord L; 2:JSM chord R; 3:My layer", Layers(removed.Model));
                CollectionAssert.AreEqual(new[] { JsmChordLayerOutcome.Emptied, JsmChordLayerOutcome.Emptied },
                    removed.Report.ChordLayers.Select(change => change.Outcome).ToList(), removed.Report.Render());
                Assert.IsFalse(removed.Model.Bindings.Any(binding => binding.ActionLayer == 1 || binding.ActionLayer == 2));
                Assert.IsTrue(removed.Model.Bindings.Any(binding => binding.ActionLayer == 3), "the UI layer keeps its binding");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        // ---- fuzz --------------------------------------------------------------------------------------

        // The layers above the base, their bindings, the registry, and the compiler hold funcs of every
        // base binding, as one string.
        private static string ChordState(UniversalProfile model)
        {
            UniversalProfileActionSet set = model.ActionSets.First(item => item.Index == 0);
            UniversalProfileActionLayer baseLayer = set.Layers.First(layer => layer.Index == 0);
            IEnumerable<string> holds = model.Bindings.Where(binding => binding.ActionSet == 0 && binding.ActionLayer == 0).OrderBy(binding => binding.Input)
                .Select(binding => binding.Input + ":" + string.Join("/", (baseLayer.Actions.FirstOrDefault(action => (int)action["id"] == binding.Action)?["payload"] as JObject)
                    ?.DescendantsAndSelf().OfType<JObject>().Where(obj => obj["Functions"] is JArray)
                    .SelectMany(obj => JsmChordHolds.HeldLayers(obj)) ?? Enumerable.Empty<int>()));
            return JsonConvert.SerializeObject(set.Layers.Where(layer => layer.Index != 0).OrderBy(layer => layer.Index)
                    .Select(layer => new { layer.Index, layer.Name, layer.Actions })) +
                string.Join(",", model.Bindings.Where(binding => binding.ActionSet == 0 && binding.ActionLayer != 0)
                    .OrderBy(binding => binding.ActionLayer).ThenBy(binding => binding.Input).Select(binding => binding.ActionLayer + ":" + binding.Input + ">" + binding.Action)) +
                "|" + string.Join(";", JsmChordLayerRegistry.Read(model).Entries) + "|" + string.Join(",", holds);
        }

        [TestMethod]
        public void RandomChordScripts_IntoRandomLayeredProfiles_MergeValidAndSettle()
        {
            Random random = new Random(11_03);
            List<(string Name, UniversalProfile Profile)> templates = Templates().ToList();
            string[] chords = { "L", "R", "ZL", "ZLF", "N", "E", "LUP", "UP", "CAPTURE", "LSL", "MIC" };
            string[] targets = { "E", "S", "N", "W", "L", "R", "UP", "ZR", "CAPTURE", "L3", "T1" };
            string[] values = { "A", "B C", "^D", "!E\\", "F+", "NONE", "X_A", "GYRO_OFF", "NONE  # x" };
            List<string> failures = new List<string>();
            for (int i = 0; i < 500 && failures.Count < 5; i++)
            {
                UniversalProfile model = JsmLayerPlannerTests.RandomProfile(random, templates);
                string script = string.Join("\n", Enumerable.Range(0, random.Next(1, 8)).Select(_ =>
                    random.Next(4) == 0 ? JsmMergeFuzzTests.Script(random).TrimEnd('\n')
                        : chords[random.Next(chords.Length)] + "," + targets[random.Next(targets.Length)] + " = " + values[random.Next(values.Length)]));
                try
                {
                    JsmScriptState state = State(script);
                    JsmMergeResult first = JsmMergeCompiler.Merge(model, state);
                    if (!first.Succeeded || !UniversalProfileValidator.Validate(first.Model).IsValid)
                    {
                        failures.Add("#" + i + " invalid: " + string.Join("; ", first.Diagnostics.Select(d => d.Message)) + " <<" + script + ">>");
                        continue;
                    }

                    // What this step owns settles after one merge: the chord layers, their bindings, the
                    // registry and every compiler hold func. (The base merge itself is not always settled:
                    // a VIRTUAL_CONTROLLER line that enables the pad turns UI only pad outputs into exact
                    // ones, which the next merge then resets. That predates Step 11a and is reported.)
                    JsmMergeResult second = JsmMergeCompiler.Merge(first.Model, state);
                    if (ChordState(second.Model) != ChordState(first.Model))
                    {
                        failures.Add("#" + i + " a second merge changed the chord layers:\n" + ChordState(first.Model) + "\n" + ChordState(second.Model) + " <<" + script + ">>");
                        continue;
                    }

                    List<int> indexes = first.Model.ActionSets.First(set => set.Index == 0).Layers.Select(layer => layer.Index).ToList();
                    List<int> original = model.ActionSets.FirstOrDefault(set => set.Index == 0)?.Layers.Select(layer => layer.Index).ToList() ?? new List<int>();
                    if (indexes.Distinct().Count() != indexes.Count) failures.Add("#" + i + " duplicate layer index <<" + script + ">>");
                    if (JsmChordLayerRegistry.Read(first.Model).Entries.Count != JsmLayerPlanner.Plan(state, model).Registry.Count) failures.Add("#" + i + " the registry is not valid <<" + script + ">>");
                    JsmRig.FromModel(first.Model).Tick(3);
                }
                catch (Exception exception)
                {
                    failures.Add("#" + i + " " + exception.GetType().Name + ": " + exception.Message + " <<" + script + ">>");
                }
            }

            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures));
        }
    }
}

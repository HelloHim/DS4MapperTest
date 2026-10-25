using DS4MapperTest;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels.Jsm;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;
using static DS4MapperUnitTests.Jsm.JsmMergeTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // Button chords "A,B = keys" as the app's Chorded press (JSM_PLAN.md, Step 11, lightweight chords):
    // the merge, the read, the generator and the sync. One chord per button; the text's Chorded press
    // is the first one of exactly its shape on B's slot; every other one is UI only and never touched.
    [TestClass]
    public class JsmChordMergeTests
    {
        public TestContext TestContext { get; set; }

        private const string UpdateVariable = "JSM_UPDATE_GOLDEN";
        private const UniversalInputId L = UniversalInputId.LeftShoulder;
        private const UniversalInputId R = UniversalInputId.RightShoulder;
        private const UniversalInputId E = UniversalInputId.FaceButtonEast;

        private const string OneChordMessage = "Only one chord per button is supported at the moment. This line is not applied.";
        private const string TapHoldMessage = "This chord uses tap or hold items, which the app cannot run yet.";
        private const string ChordButtonMessage = "This button cannot start a chord in the app.";

        private static string Chorded(string trigger, string key) => F("ChordedPress", K(key), "{\"Trigger\":\"" + trigger + "\"}");

        private static UniversalProfile WithFuncs(string text, UniversalInputId input, params string[] funcs)
        {
            UniversalProfile model = Merge(Baseline(), text).Model;
            foreach (string func in funcs)
            {
                JsmLayerKit.AddFunc(model, 0, input, func);
            }

            return model;
        }

        private static List<JObject> ChordedFuncs(UniversalProfile model, UniversalInputId input)
        {
            JArray funcs = FuncsOf(model, input);
            return funcs == null ? new List<JObject>() : funcs.OfType<JObject>().Where(func => (string)func["Type"] == "ChordedPress").ToList();
        }

        private static List<string> MessagesOn(JsmMergeResult result, int line)
        {
            return result.Diagnostics.Where(diagnostic => diagnostic.Line == line).Select(diagnostic => diagnostic.Message).ToList();
        }

        // ---- merge goldens ----------------------------------------------------------------------------

        private static IEnumerable<(string Name, Func<UniversalProfile> Start, string Text)> GoldenCases()
        {
            yield return ("l-e", Baseline, "E = Y\nL,E = X");
            yield return ("zl-e", Baseline, "E = Y\nZL,E = X");
            yield return ("bound-target-and-chord-button", Baseline, "E = Y D\nL = Q NONE\nL,E = X");
            yield return ("two-chords-one-target", Baseline, "E = Y\nL,E = X\nR,E = Z");
            yield return ("two-keys-together", Baseline, "L,E = X\\ Y\\");
            yield return ("tap-hold-and-release-not-merged", Baseline, "L,E = X Y\nL,S = X\\ !Y/\nL,N = ^X\\");
            yield return ("same-trigger-different-targets", Baseline, "L,E = X\nL,S = Z\nL,UP = U\nL,ZL = V\nL,LUP = W\nL,ZRF = T");
            yield return ("refused-chord-buttons", Baseline, "UP,E = X\nLUP,S = X\nMIC,N = X\nTOUCH,W = X");
            yield return ("unbound-residue-untouched", () => WithFuncs("E = Y", E, F("ChordedPress", K("Q"))), "E = Y\nL,E = X");
        }

        [TestMethod]
        public void Chords_MatchTheirGoldenMerges()
        {
            string directory = Path.Combine(JsmInterpreterTestKit.GoldenDirectory(), "chords");
            bool update = Environment.GetEnvironmentVariable(UpdateVariable) == "1";
            List<string> different = new List<string>();
            foreach ((string name, Func<UniversalProfile> start, string text) in GoldenCases())
            {
                string golden = JsmMergeCorpusTests.Golden(Merge(start(), text));
                Assert.AreEqual(golden, JsmMergeCorpusTests.Golden(Merge(start(), text)), name + ": the merge is deterministic");
                string path = Path.Combine(directory, name + ".merge.json");
                JsmGoldenPreview.Write(path, golden);
                if (update)
                {
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(path, golden.Replace("\n", "\r\n"), new UTF8Encoding(false));
                }

                if (!File.Exists(path) || File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n") != golden)
                {
                    different.Add(name);
                }
            }

            Assert.AreEqual(0, different.Count, "Golden chord merges differ or are missing: " + string.Join(", ", different) +
                ". Review the change, then regenerate with " + UpdateVariable + "=1.");
        }

        // ---- merge rules ------------------------------------------------------------------------------

        [TestMethod]
        public void AChord_IsAChordedPressOnTheTarget_NextToItsOwnBinding()
        {
            JsmMergeResult result = Merge(Baseline(), "E = Y\nL,E = X");
            Assert.AreEqual("[" + F("NormalPress", K("Y"), "{\"Interruptable\":false}") + "," + Chorded("X360_LB", "X") + "]",
                Show(FuncsOf(result.Model, E)));
            Assert.AreEqual(0, MessagesOn(result, 2).Count);
            Assert.IsTrue(Merge(result.Model, "E = Y\nL,E = X").Report.NoChanges, "settled");

            Assert.AreEqual("[" + Chorded("Axis5", "X") + "]", Show(FuncsOf(Merge(Baseline(), "ZL,E = X").Model, E)), "ZL is any pull of the trigger");
            Assert.AreEqual("[" + F("ChordedPress", K("X") + "," + K("Y"), "{\"Trigger\":\"X360_LB\"}") + "]",
                Show(FuncsOf(Merge(Baseline(), "L,E = X\\ Y\\").Model, E)), "two keys sent together");
        }

        [TestMethod]
        public void AChangedChord_IsUpdatedInPlace_AndARemovedLineRemovesOnlyItsFunc()
        {
            UniversalProfile model = WithFuncs("E = Y", E, F("Analog", ""));
            UniversalProfile chorded = Merge(model, "E = Y\nL,E = X").Model;
            Assert.AreEqual(3, FuncsOf(chorded, E).Count);

            JsmMergeResult changed = Merge(chorded, "E = Y\nR,E = Z");
            Assert.AreEqual(Chorded("BtnRShoulder", "Z"), FuncsOf(changed.Model, E)[2].ToString(Formatting.None), "the same place, the new chord");
            StringAssert.Contains(changed.Report.Render(), "Changed R,E [FaceButtonEast]: now a Chorded press on R sending Z");

            JsmMergeResult removed = Merge(chorded, "E = Y");
            CollectionAssert.AreEqual(new[] { "L,E" }, removed.Report.ResetBecauseLineGone.ToArray(), removed.Report.Render());
            Assert.AreEqual("[" + F("NormalPress", K("Y"), "{\"Interruptable\":false}") + "," + F("Analog", "") + "]", Show(FuncsOf(removed.Model, E)));

            JsmMergeResult empty = Merge(Merge(Baseline(), "L,E = X").Model, "");
            Assert.AreEqual("ButtonNoAction", (string)PayloadOf(empty.Model, E)["ActionMode"], "nothing left: ButtonNoAction");
        }

        [TestMethod]
        public void OneChordPerButton_TheFirstLineWins_TheOthersAreReported()
        {
            JsmMergeResult result = Merge(Baseline(), "E = Y\nR,E = Z\nL,E = X\nN,E = W");
            Assert.AreEqual("[" + F("NormalPress", K("Y"), "{\"Interruptable\":false}") + "," + Chorded("BtnRShoulder", "Z") + "]", Show(FuncsOf(result.Model, E)));
            CollectionAssert.AreEqual(new[] { OneChordMessage }, MessagesOn(result, 3));
            CollectionAssert.AreEqual(new[] { OneChordMessage }, MessagesOn(result, 4));
            Assert.AreEqual(0, MessagesOn(result, 2).Count);
            Assert.AreEqual(JsmDiagnosticCodes.Inert, result.Diagnostics.Single(d => d.Line == 3).Code, "a normal warning, never silent");
            Assert.AreEqual(2, result.Report.Of(JsmMergeEntryKind.NotMerged).Count(entry => entry.Subject.EndsWith(",E", StringComparison.Ordinal)));

            // The same chord button on different targets is fine.
            JsmMergeResult spread = Merge(Baseline(), "L,E = X\nL,S = Z\nL,N = W");
            Assert.AreEqual(0, spread.Diagnostics.Count, string.Join("; ", spread.Diagnostics.Select(d => d.Message)));
            foreach (UniversalInputId input in new[] { E, UniversalInputId.FaceButtonSouth, UniversalInputId.FaceButtonNorth })
            {
                Assert.AreEqual(1, ChordedFuncs(spread.Model, input).Count, input.ToString());
            }

            // The same (A,B) twice: the later line wins, the earlier one is overridden (the interpreter's rule).
            JsmMergeResult twice = Merge(Baseline(), "L,E = X\nL,E = Z");
            Assert.AreEqual("[" + Chorded("X360_LB", "Z") + "]", Show(FuncsOf(twice.Model, E)));
        }

        [TestMethod]
        public void LinesTheAppCannotRun_AreReported_AndLeaveTheSlotAlone()
        {
            UniversalProfile start = Merge(Baseline(), "E = Y\nL,E = X").Model;
            string before = Show(PayloadOf(start, E));
            foreach (string line in new[] { "L,E = X Y", "L,E = X\\ !Y/", "L,E = !X\\", "L,E = X_", "L,E = X'" })
            {
                JsmMergeResult result = Merge(start, "E = Y\n" + line);
                CollectionAssert.AreEqual(new[] { TapHoldMessage }, MessagesOn(result, 2), line);
                Assert.AreEqual(before, Show(PayloadOf(result.Model, E)), line + ": the slot keeps its chord");
            }

            CollectionAssert.AreEqual(new[] { "This chord uses a toggle or turbo, which the app cannot run yet." },
                MessagesOn(Merge(Baseline(), "L,E = ^X\\"), 1));
            CollectionAssert.AreEqual(new[] { "This chord uses an action the app cannot run in a chord yet, so it is not applied." },
                MessagesOn(Merge(Baseline(), "L,E = GYRO_OFF"), 1));

            foreach (string chord in new[] { "UP", "LUP", "MIC", "TOUCH" })
            {
                JsmMergeResult refused = Merge(Baseline(), chord + ",E = X");
                CollectionAssert.AreEqual(new[] { ChordButtonMessage }, MessagesOn(refused, 1), chord);
                Assert.AreEqual(0, ChordedFuncs(refused.Model, E).Count, chord);
            }

            CollectionAssert.AreEqual(new[] { "This button cannot be used in the app yet, so this chord has no effect." },
                MessagesOn(Merge(Baseline(), "L,T1 = X"), 1));
            CollectionAssert.AreEqual(new[] { "This chord has no effect while LEFT_STICK_MODE is AIM." },
                MessagesOn(Merge(Baseline(), "LEFT_STICK_MODE = AIM\nL,LUP = X"), 2));
        }

        [TestMethod]
        public void EveryChordTarget_TakesTheChordedPress()
        {
            JsmMergeResult result = Merge(Baseline(), "ZR_MODE = NO_SKIP\nL,UP = U\nL,ZL = V\nL,ZRF = T\nL,LUP = W\nL,CAPTURE = Q\nL,R3 = P");
            Assert.AreEqual(0, result.Diagnostics.Count(d => d.Severity != JsmSeverity.Info), string.Join("; ", result.Diagnostics.Select(d => d.Message)));
            foreach (JsmButton button in new[] { JsmButton.UP, JsmButton.ZL, JsmButton.ZRF, JsmButton.LUP, JsmButton.CAPTURE, JsmButton.R3 })
            {
                JsmChordRead read = JsmMergeCompiler.ReadChord(result.Model, button);
                Assert.AreEqual(JsmReadKind.Exact, read.Kind, button + " " + read);
                Assert.AreEqual(JsmButton.L, read.Chord.Chord.Button);
            }

            // CAPTURE writes both of its inputs.
            Assert.AreEqual(1, ChordedFuncs(result.Model, UniversalInputId.Capture).Count);
            Assert.AreEqual(1, ChordedFuncs(result.Model, UniversalInputId.PrimaryTouchSurfaceClick).Count);
        }

        // ---- ownership --------------------------------------------------------------------------------

        [TestMethod]
        public void OnlyTheExactShapeIsTheTexts_EverythingElseIsUiOnlyAndUntouched()
        {
            string[] residue =
            {
                F("ChordedPress", K("Q")),                                                          // Unbound (Always On)
                F("ChordedPress", K("Q"), "{\"Trigger\":\"BtnLGrip\"}"),                           // a paddle: no JSM name
                F("ChordedPress", K("Q"), "{\"Trigger\":\"BtnEast\"}"),                            // its own button (E,E is a double press)
                F("ChordedPress", K("Q"), "{\"Trigger\":\"BtnLShoulder\",\"Extra\":1}"),           // an extra setting
                "{\"Type\":\"ChordedPress\",\"Name\":\"mine\",\"OutputActions\":[" + K("Q") + "],\"Settings\":{\"Trigger\":\"BtnLShoulder\"}}",
                F("ChordedPress", K("Q") + ",{\"Type\":\"CameraTurn\",\"Angle\":90,\"Duration\":50}", "{\"Trigger\":\"BtnLShoulder\"}"),
                F("ChordedPress", "", "{\"Trigger\":\"BtnLShoulder\"}"),                            // sends nothing
            };

            foreach (string func in residue)
            {
                UniversalProfile model = WithFuncs("E = Y", E, func);
                Assert.AreEqual(JsmReadKind.Default, JsmMergeCompiler.ReadChord(model, JsmButton.E).Kind, func);
                Assert.AreEqual(JsmReadKind.Exact, JsmMergeCompiler.Read(model, JsmButton.E).Kind, func + ": E = Y stays exact, the func is kept next to it");
                (string text, JsmGenerationReport report) = JsmExporter.Generate(model);
                Assert.IsTrue(report.Succeeded, report.Render());
                Assert.IsFalse(text.Contains(",E ="), func + ": no chord line\n" + text);

                foreach (string script in new[] { "", "E = Y", "E = Y\nL,E = X", "L,E = X\nR,E = Z" })
                {
                    JsmMergeResult result = Merge(model, script);
                    Assert.IsTrue(ChordedFuncs(result.Model, E).Any(found => JToken.DeepEquals(found, JObject.Parse(func))), func + " after '" + script + "'");
                }
            }
        }

        [TestMethod]
        public void AHandWrittenSecondChord_IsUiOnly_AndLeftAlone()
        {
            UniversalProfile model = WithFuncs("E = Y", E, Chorded("BtnLShoulder", "X"), Chorded("BtnRShoulder", "Z"));
            JsmChordRead read = JsmMergeCompiler.ReadChord(model, JsmButton.E);
            Assert.AreEqual("L X", read.Chord.ToString(), "the first one is the text's");
            (string text, _) = JsmExporter.Generate(model);
            StringAssert.Contains(text, "L,E = X");
            Assert.IsFalse(text.Contains("R,E"), text);

            JObject second = JObject.Parse(Chorded("BtnRShoulder", "Z"));
            foreach (string script in new[] { text, "E = Y", "", "E = Y\nN,E = W" })
            {
                JsmMergeResult result = Merge(model, script);
                Assert.AreEqual(1, ChordedFuncs(result.Model, E).Count(found => JToken.DeepEquals(found, second)), "after '" + script + "'");
            }

            // Removing L's line removes L's func only; R's then becomes the first of the shape.
            UniversalProfile without = Merge(model, "E = Y").Model;
            Assert.AreEqual("[" + F("NormalPress", K("Y"), "{\"Interruptable\":false}") + "," + Chorded("BtnRShoulder", "Z") + "]", Show(FuncsOf(without, E)));
        }

        [TestMethod]
        public void ATargetWithOnlyAChord_ReadsAsTheChordLineAlone()
        {
            UniversalProfile model = Merge(Baseline(), "L,E = X").Model;
            Assert.AreEqual(JsmReadKind.Default, JsmMergeCompiler.Read(model, JsmButton.E).Kind);
            (string text, JsmGenerationReport report) = JsmExporter.Generate(model);
            Assert.IsTrue(report.Succeeded, report.Render());
            StringAssert.Contains(text, "\r\nL,E = X\r\n");
            Assert.IsFalse(text.Contains("\r\nE = "), text);
        }

        // ---- runtime, from text -----------------------------------------------------------------------

        private static string Run(string text, int endMs, params (UniversalInputId, int, int)[] presses)
        {
            return JsmRig.FromText(text).Run(endMs, presses).Describe();
        }

        [TestMethod]
        public void Runtime_TheChordReplacesTheTargetsBinding_LikeJoyShockMapper()
        {
            const string Text = "E = Y\nL,E = X";
            Assert.AreEqual("X down@50, X up@60, Y down@250, Y up@260", Run(Text, 300, (L, 10, 200), (E, 50, 60), (E, 250, 260)));
            Assert.AreEqual("Y down@40, Y up@100", Run(Text, 300, (L, 50, 200), (E, 40, 100)), "E before L keeps its binding");
            Assert.AreEqual("X down@50, X up@200", Run(Text, 300, (L, 10, 100), (E, 50, 200)), "the chord lasts until E is released");
            Assert.AreEqual("X down@50, X up@60", Run("E = Y D\nL,E = X", 600, (L, 10, 500), (E, 50, 60)), "E's tap is held back too");
            Assert.AreEqual("Q down@10, X down@50, X up@60, Q up@200", Run("E = Y\nL = Q\nL,E = X", 300, (L, 10, 200), (E, 50, 60)), "L keeps its own binding");
            Assert.AreEqual("X down@50, Y down@50, X up@60, Y up@60", Run("L,E = X\\ Y\\", 300, (L, 10, 200), (E, 50, 60)), "two keys together");
            Assert.AreEqual("X down@50, X up@60", Run("E = Y\nZL,E = X", 300, (UniversalInputId.LeftTrigger, 10, 200), (E, 50, 60)));
        }

        [TestMethod]
        public void Runtime_TheSecondChordOnATarget_IsNotApplied()
        {
            const string Text = "E = Y\nL,E = X\nR,E = Z";
            Assert.AreEqual("X down@50, X up@60", Run(Text, 300, (L, 10, 200), (E, 50, 60)));
            Assert.AreEqual("Y down@50, Y up@60", Run(Text, 300, (R, 10, 200), (E, 50, 60)), "R,E is reported and not applied");
        }

        // ---- the classic editor ----------------------------------------------------------------------

        [TestMethod]
        public void TheClassicSaveAndTheProfileSerializer_KeepTheChord()
        {
            UniversalProfile model = Merge(Baseline(), "E = Y\nL,E = X").Model;
            JsmRig rig = JsmRig.FromModel(model);
            UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(rig.Mapper, rig.Mapper.ActionProfile, model);
            Assert.AreEqual("Exact L X", JsmMergeCompiler.ReadChord(saved, JsmButton.E).Kind + " " + JsmMergeCompiler.ReadChord(saved, JsmButton.E).Chord);
            // (The save fills in light bar settings of its own; only the chord is looked at here.)
            JsmMergeResult again = Merge(saved, "E = Y\nL,E = X");
            Assert.IsFalse(again.Report.Entries.Any(entry => entry.Subject.Contains(",")), again.Report.Render());
            Assert.IsTrue(JToken.DeepEquals(JsmMergeCompiler.ChordSnapshot(saved, JsmButton.E), JsmMergeCompiler.ChordSnapshot(again.Model, JsmButton.E)));
            StringAssert.Contains(JsmExporter.Generate(saved).Text, "\r\nE = Y\r\nL,E = X\r\n");

            // The legacy JSON the mapper loads, saved and loaded again by ProfileSerializer.
            JObject legacy = JObject.Parse(UniversalProfileRuntimeCompiler.Compile(model, JsmRig.Capabilities()).LegacyJson);
            JObject savedLegacy = TemplateProfileRoundTripTests.Save(legacy.ToString(Formatting.None));
            JObject action = legacy["ActionSets"][0]["ActionLayers"][0]["MappedActions"].OfType<JObject>()
                .Single(found => found.ToString(Formatting.None).Contains("ChordedPress"));
            JObject savedAction = savedLegacy["ActionSets"][0]["ActionLayers"][0]["MappedActions"].OfType<JObject>().Single(found => (int)found["Id"] == (int)action["Id"]);
            Assert.IsNull(JsmModelEquivalence.FirstLoss(savedAction, action), JsmModelEquivalence.FirstLoss(savedAction, action));
            Assert.IsTrue(JToken.DeepEquals(savedLegacy, TemplateProfileRoundTripTests.Save(savedLegacy.ToString(Formatting.None))), "stable");
            Assert.AreEqual("X down@50, X up@60", JsmRig.FromModel(saved).Run(300, (L, 10, 200), (E, 50, 60)).Describe());
        }

        // ---- generator and sync -----------------------------------------------------------------------

        [TestMethod]
        public void TheGenerator_WritesTheChordAfterTheTargetsLine()
        {
            UniversalProfile model = Merge(Baseline(), "S = A\nE = Y\nW = B\nL,E = X\nZR,W = C").Model;
            JsmExportTestKit.RoundTrip check = JsmExportTestKit.Check(model);
            Assert.IsNull(check.Problem, check.Problem + "\n" + check.Text);
            List<string> lines = check.Text.Split("\r\n").ToList();
            Assert.AreEqual(lines.IndexOf("E = Y") + 1, lines.IndexOf("L,E = X"), check.Text);
            Assert.AreEqual(lines.IndexOf("W = B") + 1, lines.IndexOf("ZR,W = C"), check.Text);
            Assert.IsTrue(lines.IndexOf("L,E = X") < lines.IndexOf("S = A"), check.Text);
        }

        private JsmPatchSet AssertPatched(string text, UniversalProfile before, UniversalProfile after, string expected)
        {
            JsmPatchSet result = JsmLinePatcherTests.Patch(text, before, after);
            TestContext.WriteLine(result.Render());
            Assert.IsFalse(result.Failed, result.Render());
            Assert.AreEqual(expected, result.Document.Text, result.Render());
            Assert.IsNull(JsmLinePatcherTests.FirstMismatch(after, result.Document.Text));
            JsmLinePatcherTests.AssertOnlyPatchedLinesChanged(result);
            Assert.AreEqual(result.Document.Text, JsmLinePatcher.Patch(result.Document, before, after).Document.Text, "patching twice");
            return result;
        }

        private static UniversalProfile EditChord(UniversalProfile before, Action<JArray> edit)
        {
            UniversalProfile after = before.Clone();
            edit((JArray)JsmLayerKit.PayloadIn(after, 0, E)["Functions"]);
            return after;
        }

        [TestMethod]
        public void Sync_AUiEditOfTheChord_PatchesTheValueOnly()
        {
            const string Text = "E = Y\r\n  L,E\t=  X   # mine\r\nS = A\r\n";
            UniversalProfile before = JsmLinePatcherTests.FromText(Text);
            UniversalProfile after = EditChord(before, funcs => funcs[1]["OutputActions"] = new JArray(JObject.Parse(K("Z"))));
            AssertPatched(Text, before, after, "E = Y\r\n  L,E\t=  Z   # mine\r\nS = A\r\n");

            UniversalProfile retriggered = EditChord(before, funcs => funcs[1]["Settings"]["Trigger"] = "BtnRShoulder");
            AssertPatched(Text, before, retriggered, "E = Y\r\n  L,E\t=  NONE# mine\r\nS = A\r\nR,E = X\r\n");
        }

        [TestMethod]
        public void Sync_TheUiRemovesTheChord_TheLineIsDeleted_OrSaysNoneWhenItHasAComment()
        {
            UniversalProfile before = JsmLinePatcherTests.FromText("E = Y\nL,E = X\nS = A");
            UniversalProfile after = EditChord(before, funcs => funcs.RemoveAt(1));

            JsmPatchSet deleted = AssertPatched("E = Y\r\nL,E = X\r\nS = A\r\n", before, after, "E = Y\r\nS = A\r\n");
            Assert.AreEqual(JsmPatchKind.Delete, deleted.Patches.Single().Kind);
            Assert.AreEqual("L,E = X", deleted.Patches.Single().OldRaw);
            Assert.AreEqual(0, deleted.ValueLines.Count());

            AssertPatched("E = Y\r\nL,E = X # crouch\r\nS = A\r\n", before, after, "E = Y\r\nL,E = NONE# crouch\r\nS = A\r\n");

            UniversalProfile first = JsmLinePatcherTests.FromText("L,E = X\nE = Y");
            AssertPatched("L,E = X\r\nE = Y", first, EditChord(first, funcs => funcs.RemoveAt(1)), "E = Y");

            // A base line is never deleted: removing E's own binding writes NONE.
            AssertPatched("E = Y\r\nL,E = X\r\nS = A\r\n", before, EditChord(before, funcs => funcs.RemoveAt(0)), "E = NONE\r\nL,E = X\r\nS = A\r\n");
        }

        [TestMethod]
        public void Sync_TheUiAddsAChord_TheLineGoesAfterTheLastButtonLine()
        {
            UniversalProfile before = JsmLinePatcherTests.FromText("GYRO_SENS = 2\nE = Y\nS = A");
            UniversalProfile after = EditChord(before, funcs => funcs.Add(JObject.Parse(Chorded("BtnLShoulder", "X"))));
            JsmPatchSet result = AssertPatched("GYRO_SENS = 2\r\nE = Y\r\nS = A\r\n# end\r\n", before, after, "GYRO_SENS = 2\r\nE = Y\r\nS = A\r\nL,E = X\r\n# end\r\n");
            Assert.AreEqual(JsmPatchKind.Insert, result.Patches.Single().Kind);
        }

        // ---- properties -------------------------------------------------------------------------------

        // A random profile with a chorded press or two on random button slots: some of the text's shape,
        // some UI only.
        private static UniversalProfile WithRandomChords(Random random, UniversalProfile profile)
        {
            string[] triggers = { "BtnLShoulder", "X360_RB", "AxisLTrigger", "BtnSouth", "BtnNorth", "BtnSelect", "LTFullPull", "BtnLGrip", "BtnDPadUp" };
            string[] keys = { "X", "SPACE", "F1", "LMOUSE", "SCROLLUP" };
            List<JsmButtonTarget> targets = JsmButtonMap.Targets.Where(target => target.Kind == JsmSlotKind.Button && target.Inputs.Count == 1).ToList();
            for (int i = random.Next(4); i > 0; i--)
            {
                JsmButtonTarget target = targets[random.Next(targets.Count)];
                string outputs = string.Join(",", Enumerable.Range(0, random.Next(1, 3)).Select(_ => JsmOutputNameMap.TryCreateFragment(keys[random.Next(keys.Length)], out JObject fragment)
                    ? fragment.ToString(Formatting.None) : K("X")));
                string settings = random.Next(6) switch
                {
                    0 => null,
                    1 => "{\"Trigger\":\"" + triggers[random.Next(triggers.Length)] + "\",\"Extra\":true}",
                    _ => "{\"Trigger\":\"" + triggers[random.Next(triggers.Length)] + "\"}",
                };
                JObject payload = PayloadOf(profile, target.Inputs[0]);
                if (payload != null && (string)payload["ActionMode"] != "ButtonAction" && (string)payload["ActionMode"] != "ButtonNoAction") continue;
                JsmLayerKit.AddFunc(profile, 0, target.Inputs[0], F("ChordedPress", outputs, settings));
            }

            return profile;
        }

        private static List<(UniversalInputId Input, int Index, JObject Func)> Residue(UniversalProfile model)
        {
            List<(UniversalInputId, int, JObject)> found = new List<(UniversalInputId, int, JObject)>();
            foreach (JsmButtonTarget target in JsmButtonMap.Targets.Where(target => target.Kind == JsmSlotKind.Button))
            {
                foreach (UniversalInputId input in target.Inputs)
                {
                    JObject payload = PayloadOf(model, input);
                    if (!(payload?["Functions"] is JArray funcs)) continue;
                    int owned = JsmChordProjection.OwnedIndex(payload, target.Button, out _);
                    for (int i = 0; i < funcs.Count; i++)
                    {
                        if (i != owned && (string)funcs[i]["Type"] == "ChordedPress") found.Add((input, i, (JObject)funcs[i].DeepClone()));
                    }
                }
            }

            return found;
        }

        [TestMethod]
        public void Property_GeneratedProfiles_ExactChordsAreWritten_UiOnlyOnesNeverAppearAndAreNeverTouched()
        {
            Random random = new Random(20261021);
            List<(string Name, UniversalProfile Profile)> templates = Templates().ToList();
            List<JsmSlotCorpus.Slot> slots = JsmSlotCorpus.Generated(300, JsmExportTestKit.GeneratedSeed + 21);
            List<string> failures = new List<string>();
            int exactChords = 0, residueChords = 0;
            for (int i = 0; i < 400 && failures.Count < 5; i++)
            {
                UniversalProfile profile = WithRandomChords(random, JsmExportTestKit.RandomProfile(random, templates, slots));
                JsmExportTestKit.RoundTrip check = JsmExportTestKit.Check(profile);
                if (check.Problem != null)
                {
                    failures.Add("#" + i + ": " + check.Problem);
                    continue;
                }

                foreach (JsmButtonTarget target in JsmButtonMap.Targets)
                {
                    JsmChordRead read = JsmMergeCompiler.ReadChord(profile, target.Button);
                    string line = read.Kind == JsmReadKind.Exact ? read.Chord.Chord.Name + "," + target.Name + " = " + read.Chord.Text : null;
                    List<string> chordLines = check.Text.Split("\r\n").Where(l => l.Contains(" = ")).Select(l => l.Substring(0, l.IndexOf(" = ", StringComparison.Ordinal)))
                        .Where(head => head.EndsWith("," + target.Name, StringComparison.Ordinal) && head != target.Name + "," + target.Name).ToList();
                    if (line != null) exactChords++;
                    if (line != null && !check.Text.Contains("\r\n" + line + "\r\n")) failures.Add("#" + i + ": " + line + " is not written");
                    if (chordLines.Count != (line == null ? 0 : 1)) failures.Add("#" + i + ": chord lines for " + target.Name + ": " + string.Join(" | ", chordLines));
                }

                List<(UniversalInputId Input, int Index, JObject Func)> residue = Residue(profile);
                residueChords += residue.Count;
                foreach (string script in new[] { check.Text, "", "L,E = X\nR,S = Y\nZL,N = Z" })
                {
                    JsmMergeResult merged = JsmMergeCompiler.Merge(profile, State(script));
                    foreach ((UniversalInputId input, int _, JObject func) in residue)
                    {
                        if (!ChordedFuncs(merged.Model, input).Any(found => JToken.DeepEquals(found, func)))
                        {
                            failures.Add("#" + i + ": the UI only " + func.ToString(Formatting.None) + " on " + input + " was touched by '" + script.Split('\n')[0] + "...'");
                        }
                    }
                }
            }

            TestContext.WriteLine("exact chords " + exactChords + ", UI only chorded presses " + residueChords);
            Assert.AreEqual(0, failures.Count, string.Join("\n", failures));
            Assert.IsTrue(exactChords > 50 && residueChords > 50, exactChords + " / " + residueChords);
        }

        [TestMethod]
        public void Fuzz_ChordScripts_NeverThrow_AlwaysValidate_AndSettle()
        {
            Random random = new Random(20261022);
            List<(string Name, UniversalProfile Profile)> templates = Templates().ToList();
            string[] chords = { "L", "R", "ZL", "ZR", "ZLF", "ZRF", "N", "E", "S", "W", "-", "+", "HOME", "CAPTURE", "L3", "R3", "UP", "LUP", "MIC", "TOUCH", "SL", "LSL", "T1" };
            string[] targets = { "E", "S", "N", "W", "L", "R", "ZL", "ZRF", "UP", "LEFT", "LUP", "RRIGHT", "CAPTURE", "L3", "-", "SR", "MIC", "T7" };
            string[] values = { "X", "X\\ Y\\", "SPACE", "X Y", "X_", "!X\\", "^X\\", "X\\ Y/", "NONE", "LMOUSE", "X_A", "GYRO_OFF", "Q E", "X+" };
            List<string> failures = new List<string>();
            for (int i = 0; i < 2000 && failures.Count < 5; i++)
            {
                UniversalProfile start = random.Next(3) == 0 ? Baseline() : templates[random.Next(templates.Count)].Profile.Clone();
                List<string> lines = new List<string>();
                if (random.Next(3) == 0) lines.Add("VIRTUAL_CONTROLLER = XBOX");
                for (int n = random.Next(1, 8); n > 0; n--)
                {
                    string target = targets[random.Next(targets.Length)];
                    lines.Add(random.Next(4) == 0
                        ? target + " = " + values[random.Next(values.Length)]
                        : chords[random.Next(chords.Length)] + "," + target + " = " + values[random.Next(values.Length)]);
                }

                string script = string.Join("\n", lines);
                try
                {
                    JsmMergeResult result = Merge(start, script);
                    if (!result.Succeeded || !UniversalProfileValidator.Validate(result.Model).IsValid)
                    {
                        failures.Add(script + ": does not validate");
                        continue;
                    }

                    JsmMergeResult again = Merge(result.Model, script);
                    foreach (JsmButtonTarget target in JsmButtonMap.Targets)
                    {
                        if (!JToken.DeepEquals(JsmMergeCompiler.ChordSnapshot(result.Model, target.Button), JsmMergeCompiler.ChordSnapshot(again.Model, target.Button)))
                        {
                            failures.Add(script + ": the chord of " + target.Name + " changes on a second merge: " + Show(JsmMergeCompiler.ChordSnapshot(result.Model, target.Button)) + " -> " + Show(JsmMergeCompiler.ChordSnapshot(again.Model, target.Button)));
                        }
                    }

                    foreach (JsmDiagnostic diagnostic in result.Diagnostics)
                    {
                        if (JsmEditorText.HasBannedTerm(JsmEditorText.Message(new JsmDiagnosticRow(diagnostic))))
                        {
                            failures.Add(script + ": not plain: " + diagnostic.Message);
                        }
                    }

                    JsmExporter.Generate(result.Model);
                }
                catch (Exception exception)
                {
                    failures.Add(script + ": threw " + exception);
                }
            }

            Assert.AreEqual(0, failures.Count, string.Join("\n", failures));
        }

        [TestMethod]
        public void TheNewMessages_ArePlain()
        {
            foreach (string message in new[]
            {
                OneChordMessage, TapHoldMessage, ChordButtonMessage,
                "This chord uses a toggle or turbo, which the app cannot run yet.",
                "This chord uses an action the app cannot run in a chord yet, so it is not applied.",
                "This chord sends nothing, so it is not applied.",
                "This button cannot be used in the app yet, so this chord has no effect.",
                "This chord has no effect, because this control is set up differently on the app's other pages.",
                "This chord has no effect while LEFT_STICK_MODE is AIM.",
            })
            {
                Assert.IsFalse(JsmEditorText.HasBannedTerm(message), message);
                JsmDiagnosticRow row = new JsmDiagnosticRow(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Inert, new JsmSpan(0, 1), message).WithLine(1));
                Assert.AreEqual(message, JsmEditorText.Message(row), "shown as written");
                Assert.AreEqual(JsmMarkLevel.Warning, JsmEditorText.LevelOf(row), "marked, never silent");
            }
        }

        private static string Show(JToken token) => token == null ? "missing" : token.ToString(Formatting.None);
    }
}

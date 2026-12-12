using DS4MapperTest;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NLog;
using NLog.Config;
using NLog.Targets;
using static DS4MapperUnitTests.Jsm.JsmSessionTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // Apply: the policy, the merge onto the
    // live model, the resets caused by missing lines and their confirmation, the runtime switch only
    // after everything succeeded, Undo, JSM0700, and the merged model surviving the legacy loader.
    [TestClass]
    public class JsmApplyTests
    {
        public TestContext TestContext { get; set; }

        private static string F(string type, string outputs, string settings = null) => JsmButtonSlotTests.F(type, outputs, settings);
        private static string K(string code) => JsmButtonSlotTests.K(code);

        private static JObject Gyro(UniversalProfile profile) => (JObject)JsmMergeTestKit.PayloadOf(profile, UniversalInputId.Gyroscope)["Settings"];

        private static string Show(JToken token) => token?.ToString(Formatting.None) ?? "missing";

        private static UniversalProfile UiProfile()
        {
            UniversalProfile profile = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2\nGYRO_ON = R\nE = R E\nS = X_A\nUP = SCROLLUP").Model;
            AddUiGyroResidue(profile);
            return profile;
        }

        private static void SetButton(UniversalProfile profile, UniversalInputId input, string functions)
        {
            JsmExportTestKit.SetPayload(profile, input, JObject.Parse("{\"ActionMode\":\"ButtonAction\",\"Functions\":[" + functions + "]}"));
        }

        private static (JsmProfileSession Session, FakeRuntime Runtime) Open(UniversalProfile profile, bool connected = true)
        {
            FakeRuntime runtime = new FakeRuntime(profile, connected);
            return (Session(profile, runtime), runtime);
        }

        // ---- the first Apply of generated text is a no op -------------------------------------------

        [TestMethod]
        public void FirstApplyOfGeneratedText_IsANoOp()
        {
            List<UniversalProfile> profiles = new List<UniversalProfile> { UiProfile(), JsmRemovedLineTests.Rich(JsmMergeTestKit.Baseline()) };
            profiles.AddRange(JsmMergeTestKit.Templates().Select(t => t.Profile));
            foreach (UniversalProfile profile in profiles)
            {
                (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
                JsmApplyOutcome outcome = session.Apply();
                Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
                Assert.IsTrue(outcome.Summary.NoChanges, outcome.Summary.Render());
                Assert.IsFalse(outcome.ModelChanged);
                Assert.AreEqual(0, outcome.Summary.Changed.Count, outcome.Summary.Render());
                Assert.AreEqual(0, outcome.Summary.ResetBecauseLineGone.Count, outcome.Summary.Render());
                Assert.AreEqual(0, runtime.Switches.Count, "nothing to switch to");
                Assert.AreEqual(Text(profile), Text(runtime.Running));
                Assert.AreEqual(Text(profile), Text(session.Baseline), "the session keeps the live model");
            }
        }

        // ---- the merge table --------------------------------------------------------------

        [TestMethod]
        public void Row_ExactAndEqual_TheActionIsNotRewritten()
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            SetButton(profile, UniversalInputId.FaceButtonEast, "{\"Type\":\"NormalPress\",\"OutputActions\":[" + K("A") + ",{\"Type\":\"Wait\",\"Period\":5}],\"Settings\":{\"Toggle\":false}}");
            (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
            Assert.AreEqual("E = A", session.DraftText.Split("\r\n").Single(line => line.StartsWith("E ", StringComparison.Ordinal)));
            session.SetDraft(session.DraftText + "W = B\r\n");

            JsmApplyOutcome outcome = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status);
            Assert.AreEqual(Show(JsmMergeTestKit.PayloadOf(profile, UniversalInputId.FaceButtonEast)),
                Show(JsmMergeTestKit.PayloadOf(runtime.Running, UniversalInputId.FaceButtonEast)), "byte equal");
        }

        [TestMethod]
        public void Row_ExactOrDefaultAndDifferent_IsWrittenKeepingTheResidue()
        {
            UniversalProfile profile = UiProfile();
            (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
            session.SetDraft(session.DraftText.Replace("GYRO_SENS = 2", "GYRO_SENS = 3") + "W = B\r\n");
            JsmApplyOutcome outcome = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            Assert.AreEqual(3.0, (double)Gyro(runtime.Running)["Sensitivity"], "Exact and different: written");
            Assert.AreEqual(0.2, (double)Gyro(runtime.Running)["DeadZone"], "residue kept");
            JObject west = (JObject)JsmMergeTestKit.FuncsOf(runtime.Running, UniversalInputId.FaceButtonWest).Single();
            Assert.AreEqual("NormalPress", (string)west["Type"], "Default and different: written");
            Assert.AreEqual(Show(JArray.Parse("[" + K("B") + "]")), Show(west["OutputActions"]));
            Assert.IsTrue(outcome.Summary.Changed.Any(item => item.StartsWith("GYRO_SENS", StringComparison.Ordinal)), outcome.Summary.Render());
            Assert.IsTrue(outcome.Summary.Changed.Any(item => item.StartsWith("W ", StringComparison.Ordinal)), outcome.Summary.Render());
        }

        [TestMethod]
        public void Row_ExactAndNoLine_IsReset()
        {
            UniversalProfile profile = UiProfile();
            (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
            session.SetDraft(string.Join("\r\n", session.DraftText.Split("\r\n").Where(line => !line.StartsWith("UP ", StringComparison.Ordinal))));
            JsmApplyOutcome outcome = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            CollectionAssert.AreEqual(new[] { "UP" }, outcome.Summary.ResetBecauseLineGone.ToArray());
            StringAssert.Contains(outcome.Summary.Render(), "Reset to defaults because their lines are gone: UP");
            Assert.AreEqual(0, ((JArray)JsmMergeTestKit.PayloadOf(runtime.Running, UniversalInputId.DPadUp)["Bindings"]["Up"]["Functions"]).Count);
        }

        [TestMethod]
        public void Row_UiOnlyAndNoLine_IsLeftAlone_UiOnlyAndALine_KeepsTheResidue()
        {
            UniversalProfile profile = UiProfile();
            SetButton(profile, UniversalInputId.FaceButtonWest, F("HoldPress", K("A"), "{\"HoldTime\":150,\"TurboEnabled\":true,\"TurboDurationMs\":30}"));
            SetButton(profile, UniversalInputId.FaceButtonNorth, F("NormalPress", K("N"), "{\"FireDelayMs\":20}") + "," + F("HoldPress", K("M"), "{\"HoldTime\":150}"));
            string west = Show(JsmMergeTestKit.PayloadOf(profile, UniversalInputId.FaceButtonWest));
            (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
            Assert.IsFalse(session.DraftText.Contains("\r\nW ") || session.DraftText.Contains("\r\nN "), session.DraftText);

            session.SetDraft(session.DraftText + "N = B\r\n");
            JsmApplyOutcome outcome = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            Assert.AreEqual(west, Show(JsmMergeTestKit.PayloadOf(runtime.Running, UniversalInputId.FaceButtonWest)), "UiOnly, no line: untouched");
            JArray north = JsmMergeTestKit.FuncsOf(runtime.Running, UniversalInputId.FaceButtonNorth);
            Assert.AreEqual(20, (int)north.Single()["Settings"]["FireDelayMs"], "UiOnly with a line: residue kept");
            Assert.IsTrue(outcome.Summary.KeptUiOnly.Any(item => item.StartsWith("N ", StringComparison.Ordinal)), outcome.Summary.Render());
        }

        // ---- the policy ---------------------------------------------------------------------------

        [TestMethod]
        public void InvalidText_UnderStrict_ChangesNothing()
        {
            UniversalProfile profile = UiProfile();
            (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
            session.SetDraft("E = A\r\nGYRO_SPACE = FOO\r\nS = B\r\nNOT_A_COMMAND = 1\r\n");
            int changes = 0;
            session.Changed += (sender, args) => changes++;
            Snapshot before = new Snapshot(session, runtime);

            JsmApplyOutcome outcome = session.Apply(JsmApplyPolicy.Strict);
            Assert.AreEqual(JsmApplyStatus.Rejected, outcome.Status);
            Assert.IsFalse(outcome.Succeeded);
            StringAssert.StartsWith(outcome.Message, "2 errors, first at line 2: ");
            Assert.IsTrue(outcome.Diagnostics.All(d => d.Severity == JsmSeverity.Error) && outcome.Diagnostics.Count >= 2);
            Assert.AreEqual(2, outcome.Diagnostics.First().Line);
            Assert.IsNull(outcome.Summary);
            before.AssertUnchanged(session, runtime, "strict rejection");
            Assert.AreEqual(0, runtime.LiveReads, "the live model is not even read");
            Assert.AreEqual(0, changes);
        }

        [TestMethod]
        public void SkipInvalidLines_AppliesTheValidLines_AndCountsTheSkippedOnes()
        {
            UniversalProfile profile = UiProfile();
            (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
            string text = session.DraftText + "W = A\r\nGYRO_SPACE = FOO\r\nN = B\r\nNOT_A_COMMAND = 1\r\n";
            session.SetDraft(text);
            int lines = text.Split("\r\n").Length;

            JsmApplyOutcome outcome = session.Apply(JsmApplyPolicy.SkipInvalidLines);
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            Assert.AreEqual(2, outcome.Summary.SkippedLineCount);
            CollectionAssert.AreEqual(new[] { lines - 3, lines - 1 }, outcome.Summary.SkippedLines.ToArray());
            StringAssert.Contains(outcome.Message, "2 invalid lines were skipped");
            Assert.AreEqual("LocalSpace", (string)Gyro(runtime.Running)["GyroSpace"] ?? "LocalSpace", "the errored line changed nothing");
            Assert.AreEqual("A", (string)JsmMergeTestKit.FuncsOf(runtime.Running, UniversalInputId.FaceButtonWest).Single()["OutputActions"][0]["Code"]);
            Assert.AreEqual("B", (string)JsmMergeTestKit.FuncsOf(runtime.Running, UniversalInputId.FaceButtonNorth).Single()["OutputActions"][0]["Code"]);
            Assert.AreEqual(text, session.AppliedText);
            Assert.AreEqual(1, runtime.Switches.Count);
        }

        // ---- the live model ------------------------------------------------------------------------

        [TestMethod]
        public void UnsavedUiEdits_InTheLiveModel_SurviveApply()
        {
            UniversalProfile profile = UiProfile();
            (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
            string residueFunc = F("ChordedPress", K("C"), "{\"Trigger\":\"BtnSouth\"}");

            // UI edits after the session was opened, not saved: a dead zone and a residue func.
            runtime.Edit(model =>
            {
                Gyro(model)["DeadZone"] = 0.35;
                JArray funcs = JsmMergeTestKit.FuncsOf(model, UniversalInputId.FaceButtonEast);
                funcs.Add(JObject.Parse(residueFunc));
            });

            session.SetDraft(session.DraftText.Replace("GYRO_SENS = 2", "GYRO_SENS = 4"));
            JsmApplyOutcome outcome = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            Assert.AreEqual(1, runtime.Switches.Count);
            UniversalProfile switched = runtime.Switches.Single();
            Assert.AreEqual(4.0, (double)Gyro(switched)["Sensitivity"]);
            Assert.AreEqual(0.35, (double)Gyro(switched)["DeadZone"], "the unsaved dead zone survives");
            Assert.AreEqual(residueFunc, Show(JsmMergeTestKit.FuncsOf(switched, UniversalInputId.FaceButtonEast).Last()), "the unsaved residue func survives");
            Assert.IsTrue(Equivalent(switched, session.Baseline));
        }

        [TestMethod]
        public void NoController_MergesOntoTheSessionModel_AndSwitchesNothing()
        {
            UniversalProfile profile = UiProfile();
            FakeRuntime runtime = new FakeRuntime(null, connected: false);
            JsmProfileSession session = Session(profile, runtime);
            session.SetDraft(session.DraftText.Replace("GYRO_SENS = 2", "GYRO_SENS = 5"));
            JsmApplyOutcome outcome = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            Assert.AreEqual(0, runtime.Switches.Count);
            Assert.AreEqual(5.0, (double)Gyro(session.Baseline)["Sensitivity"]);
            Assert.AreEqual(0.2, (double)Gyro(session.Baseline)["DeadZone"]);
        }

        // ---- removed lines -----------------------------------------------------------------------

        [TestMethod]
        public void DeletingOneLine_ResetsOnlyThatProjection_AndKeepsTheDeadZone()
        {
            UniversalProfile profile = UiProfile();
            (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
            StringAssert.Contains(session.DraftText, "GYRO_SENS = 2\r\n");
            session.SetDraft(session.DraftText.Replace("GYRO_SENS = 2\r\n", string.Empty));

            JsmApplyOutcome outcome = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            CollectionAssert.AreEqual(new[] { "GYRO_SENS" }, outcome.Summary.ResetBecauseLineGone.ToArray(), outcome.Summary.Render());
            JObject before = Gyro(profile);
            JObject after = Gyro(runtime.Running);
            Assert.AreEqual(0.0, (double)after["Sensitivity"]);
            Assert.AreEqual("GyroMouseAction", (string)JsmMergeTestKit.PayloadOf(runtime.Running, UniversalInputId.Gyroscope)["ActionMode"]);
            foreach (JProperty property in before.Properties().Where(p => p.Name != "Sensitivity" && p.Name != "VerticalSensitivity"))
            {
                Assert.IsTrue(JToken.DeepEquals(property.Value, after[property.Name]), property.Name);
            }

            UniversalProfile expected = profile.Clone();
            Gyro(expected)["Sensitivity"] = 0.0;
            Gyro(expected)["VerticalSensitivity"] = 0.0;
            Assert.IsTrue(Equivalent(expected, runtime.Running), JsmModelEquivalence.FirstDifference(JsmMergeTestKit.Json(runtime.Running), JsmMergeTestKit.Json(expected)));
        }

        [TestMethod]
        public void EmptyText_ResetsEveryExpressibleProjection_KeepsUiOnly_AndNeedsConfirmation()
        {
            UniversalProfile profile = JsmRemovedLineTests.Rich(JsmMergeTestKit.Baseline());
            (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
            session.SetDraft(string.Empty);
            Snapshot before = new Snapshot(session, runtime);

            JsmApplyOutcome ask = session.Apply();
            Assert.AreEqual(JsmApplyStatus.NeedsConfirmation, ask.Status);
            Assert.IsTrue(ask.Summary.ResetBecauseLineGone.Count > JsmApplyCoordinator.ConfirmResetsAbove, ask.Summary.Render());
            StringAssert.Contains(ask.Message, "Apply again to confirm");
            before.AssertUnchanged(session, runtime, "confirmation asked");

            JsmApplyOutcome confirmed = session.Apply(confirmResets: true);
            Assert.AreEqual(JsmApplyStatus.Applied, confirmed.Status, confirmed.Message);
            CollectionAssert.AreEqual(ask.Summary.ResetBecauseLineGone.ToArray(), confirmed.Summary.ResetBecauseLineGone.ToArray());
            var resetText = JsmExporter.Generate(runtime.Running);
            Assert.AreEqual(2, resetText.Report.LinesWritten, "the existing light press trigger writes its explicit safe defaults");
            StringAssert.Contains(resetText.Text, "ZL_MODE = NO_FULL");
            StringAssert.Contains(resetText.Text, "TRIGGER_THRESHOLD = 0.02");
            foreach (string key in JsmRemovedLineTests.GyroResidueKeys)
            {
                Assert.IsTrue(JToken.DeepEquals(Gyro(profile)[key], Gyro(runtime.Running)[key]), key);
            }

            Assert.AreEqual(Show(JsmMergeTestKit.PayloadOf(profile, UniversalInputId.FaceButtonWest)), Show(JsmMergeTestKit.PayloadOf(runtime.Running, UniversalInputId.FaceButtonWest)));
            Assert.AreEqual(Show(JsmMergeTestKit.Json(profile)["actionSets"][0]["layers"][1]), Show(JsmMergeTestKit.Json(runtime.Running)["actionSets"][0]["layers"][1]));
            Assert.IsTrue(JToken.DeepEquals(profile.ExtensionData["mine"], runtime.Running.ExtensionData["mine"]));
        }

        [TestMethod]
        public void TenResetsOrFewer_NeedNoConfirmation()
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            string text = string.Join("\n", new[] { "E", "S", "W", "N", "L", "R", "ZL", "ZR", "UP", "DOWN" }.Select((b, i) => b + " = " + (char)('A' + i)));
            profile = JsmMergeTestKit.Merge(profile, text).Model;
            (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
            session.SetDraft(string.Empty);
            JsmApplyOutcome outcome = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
            Assert.AreEqual(10, outcome.Summary.ResetBecauseLineGone.Count);

            JsmProfileSession eleven = Open(JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text + "\nLEFT = K").Model).Session;
            eleven.SetDraft(string.Empty);
            Assert.AreEqual(JsmApplyStatus.NeedsConfirmation, eleven.Apply().Status);
        }

        // ---- undo ------------------------------------------------------------------------------------

        [TestMethod]
        public void UndoApply_RestoresTheModelAndTheTextExactly_Once()
        {
            UniversalProfile profile = UiProfile();
            (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
            string generated = session.DraftText;
            string runningBefore = Text(runtime.Running);
            Assert.AreEqual(JsmApplyStatus.NothingToUndo, session.UndoApply().Status);

            session.SetDraft(generated.Replace("GYRO_SENS = 2", "GYRO_SENS = 7") + "W = Q\r\n");
            Assert.AreEqual(JsmApplyStatus.Applied, session.Apply().Status);
            Assert.IsTrue(session.CanUndo);
            Assert.AreEqual(generated, session.UndoText);
            Assert.AreEqual(runningBefore, Text(session.UndoModel));

            JsmApplyOutcome undone = session.UndoApply();
            Assert.AreEqual(JsmApplyStatus.Undone, undone.Status);
            Assert.IsTrue(undone.ModelChanged);
            Assert.AreEqual(2, runtime.Switches.Count, "switched back through the same interface");
            Assert.AreEqual(runningBefore, Text(runtime.Running), "the model is restored exactly");
            Assert.AreEqual(runningBefore, Text(session.Baseline));
            Assert.AreEqual(generated, session.DraftText);
            Assert.AreEqual(generated, session.AppliedText);
            Assert.AreEqual(JsmProfileTextStore.Hash(generated), session.AppliedTextHash);
            Assert.IsFalse(session.CanUndo);

            JsmApplyOutcome again = session.UndoApply();
            Assert.AreEqual(JsmApplyStatus.NothingToUndo, again.Status);
            Assert.AreEqual(2, runtime.Switches.Count);
        }

        [TestMethod]
        public void UndoApply_RestoresAnUnappliedFlagAndItsStoredHash()
        {
            UniversalProfile profile = UiProfile();
            JsmProfileTextStore.Write(profile, "GYRO_SENS = 3\r\n", "sha256:00");
            (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
            Assert.IsTrue(session.HasUnappliedChanges);
            Assert.AreEqual(JsmApplyStatus.Applied, session.Apply().Status);
            Assert.IsFalse(session.HasUnappliedChanges);
            Assert.AreEqual(JsmApplyStatus.Undone, session.UndoApply().Status);
            Assert.IsTrue(session.HasUnappliedChanges);
            Assert.AreEqual("sha256:00", session.AppliedTextHash);
        }

        // ---- failures --------------------------------------------------------------------------------

        [TestMethod]
        public void BrokenMerge_IsJsm0700_AndChangesNothing()
        {
            UniversalProfile profile = UiProfile();
            List<Func<UniversalProfile, JsmScriptState, JsmMergeResult>> seams = new List<Func<UniversalProfile, JsmScriptState, JsmMergeResult>>
            {
                // A merge that produces a profile the validator rejects (a binding to an action that does not exist).
                (model, state) =>
                {
                    JsmMergeResult real = JsmMergeCompiler.Merge(model, state);
                    real.Model.Bindings.Add(new UniversalProfileBinding { Input = UniversalInputId.FaceButtonWest, ValueKind = UniversalInputValueKind.DigitalButton, Action = 999 });
                    return real;
                },
                (model, state) => throw new InvalidOperationException("broken on purpose"),
                (model, state) => null,
            };

            foreach (Func<UniversalProfile, JsmScriptState, JsmMergeResult> seam in seams)
            {
                FakeRuntime runtime = new FakeRuntime(profile);
                JsmProfileSession session = JsmProfileSession.FromProfile(profile, new JsmApplyCoordinator(runtime, runtime, seam));
                session.SetDraft(session.DraftText + "W = A\r\n");
                Snapshot before = new Snapshot(session, runtime);

                JsmApplyOutcome outcome = session.Apply();
                Assert.AreEqual(JsmApplyStatus.Failed, outcome.Status);
                Assert.AreEqual(JsmDiagnosticCodes.InternalError, outcome.Diagnostics.First().Code);
                StringAssert.StartsWith(outcome.Message, "JSM0700: ");
                before.AssertUnchanged(session, runtime, outcome.Message);
            }
        }

        [TestMethod]
        public void RuntimeSwitchFailure_ChangesNothing()
        {
            UniversalProfile profile = UiProfile();
            (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
            session.SetDraft(session.DraftText + "W = A\r\n");
            runtime.Throw = new InvalidOperationException("controller gone");
            Snapshot before = new Snapshot(session, runtime);

            JsmApplyOutcome outcome = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Failed, outcome.Status);
            StringAssert.Contains(outcome.Message, "controller gone");
            before.AssertUnchanged(session, runtime, "switch failed");

            runtime.Throw = null;
            Assert.AreEqual(JsmApplyStatus.Applied, session.Apply().Status);
            runtime.Throw = new InvalidOperationException("controller gone");
            Snapshot applied = new Snapshot(session, runtime);
            Assert.AreEqual(JsmApplyStatus.Failed, session.UndoApply().Status);
            applied.AssertUnchanged(session, runtime, "undo switch failed");
        }

        [TestMethod]
        public void Rejection_WritesOneNLogLine()
        {
            LoggingConfiguration previous = LogManager.Configuration;
            MemoryTarget memory = new MemoryTarget("jsm-apply") { Layout = "${level}|${logger}|${message}" };
            LoggingConfiguration configuration = new LoggingConfiguration();
            configuration.AddRule(LogLevel.Trace, LogLevel.Fatal, memory, "DS4MapperTest.Jsm.*");
            LogManager.Configuration = configuration;
            try
            {
                UniversalProfile profile = UiProfile();
                (JsmProfileSession session, _) = Open(profile);
                session.SetDraft("E = A\r\nGYRO_SENS = abc\r\nGYRO_SPACE = FOO\r\n");
                Assert.AreEqual(JsmApplyStatus.Rejected, session.Apply().Status);
                LogManager.Flush();

                Assert.AreEqual(1, memory.Logs.Count, string.Join(" | ", memory.Logs));
                string line = memory.Logs[0];
                StringAssert.StartsWith(line, "Warn|DS4MapperTest.Jsm.Sync.JsmApplyCoordinator|JSM apply rejected: 2 errors, first at line 2: JSM0201 ");
                TestContext.WriteLine(line);

                memory.Logs.Clear();
                FakeRuntime runtime = new FakeRuntime(profile);
                JsmProfileSession broken = JsmProfileSession.FromProfile(profile, new JsmApplyCoordinator(runtime, runtime, (m, s) => throw new InvalidOperationException("x")));
                broken.SetDraft("E = A");
                Assert.AreEqual(JsmApplyStatus.Failed, broken.Apply().Status);
                LogManager.Flush();
                Assert.AreEqual(1, memory.Logs.Count, string.Join(" | ", memory.Logs));
                StringAssert.StartsWith(memory.Logs[0], "Error|DS4MapperTest.Jsm.Sync.JsmApplyCoordinator|JSM apply rejected: JSM0700 ");
            }
            finally
            {
                LogManager.Configuration = previous;
            }
        }

        // ---- fuzz ------------------------------------------------------------------------------------

        [TestMethod]
        public void RandomDrafts_NeverThrow_AndARefusedApplyChangesNothing()
        {
            Random random = new Random(JsmExportTestKit.GeneratedSeed + 80);
            List<UniversalProfile> starts = new List<UniversalProfile> { UiProfile(), JsmRemovedLineTests.Rich(JsmMergeTestKit.Baseline()) };
            starts.AddRange(JsmMergeTestKit.Templates().Take(6).Select(t => t.Profile));
            int applied = 0, rejected = 0, confirm = 0;
            for (int i = 0; i < 2000; i++)
            {
                UniversalProfile profile = starts[random.Next(starts.Count)];
                (JsmProfileSession session, FakeRuntime runtime) = Open(profile);
                string generated = session.DraftText;
                string draft;
                switch (random.Next(4))
                {
                    case 0: draft = JsmTestHelpers.RandomText(random, 120); break;
                    case 1: draft = JsmMergeFuzzTests.Script(random); break;
                    case 2: draft = JsmProfileTextStoreTests.RandomText(random); break;
                    default:
                        List<string> lines = generated.Split("\r\n").Where(_ => random.Next(4) != 0).ToList();
                        lines.Insert(random.Next(lines.Count + 1), JsmMergeFuzzTests.Script(random).TrimEnd('\n'));
                        draft = string.Join(random.Next(2) == 0 ? "\r\n" : "\n", lines);
                        break;
                }

                session.SetDraft(draft);
                Snapshot before = new Snapshot(session, runtime);
                JsmApplyPolicy policy = random.Next(3) == 0 ? JsmApplyPolicy.SkipInvalidLines : JsmApplyPolicy.Strict;
                JsmApplyOutcome outcome = session.Apply(policy, confirmResets: random.Next(2) == 0);
                switch (outcome.Status)
                {
                    case JsmApplyStatus.Applied:
                        applied++;
                        StringAssert.Contains(session.AppliedText.ToUpperInvariant(), "TELEMETRY_PORT", "#" + i + ": the required lines are in every text");
                        Assert.IsTrue(UniversalProfileValidator.Validate(session.Baseline).IsValid, "#" + i);
                        break;
                    case JsmApplyStatus.Rejected:
                    case JsmApplyStatus.NeedsConfirmation:
                        if (outcome.Status == JsmApplyStatus.Rejected) rejected++; else confirm++;
                        before.AssertUnchanged(session, runtime, "#" + i + " " + outcome.Status);
                        break;
                    default:
                        Assert.Fail("#" + i + ": " + outcome + " for <<" + draft + ">>");
                        break;
                }
            }

            TestContext.WriteLine("applied " + applied + ", rejected " + rejected + ", needed confirmation " + confirm);
            Assert.IsTrue(applied > 100 && rejected > 100, "applied " + applied + ", rejected " + rejected);
        }

        // ---- 8.6(e)(3): the merged JSON survives the legacy loader and serializer ------------------

        private static UniversalMapper Mapper(UniversalProfile profile)
        {
            ControllerCapabilities all = new ControllerCapabilities(ControllerDisplayInfo.Unknown(),
                UniversalInputCatalog.All.Select(metadata => new ControllerInputDescriptor(metadata.Id, metadata.ValueKind, isSupported: true)));
            UniversalDeviceIdentity device = new UniversalDeviceIdentity("jsm-apply-test", Guid.NewGuid().ToString("N"));
            UniversalControllerIdentity identity = new UniversalControllerIdentity(Guid.NewGuid(), "jsm-apply-test", device.BackendSessionId, device, DateTimeOffset.UtcNow);
            return new UniversalMapper(new UniversalController(identity, all, UniversalControllerStateSnapshot.Disconnected()), profile.Clone());
        }

        // A random edit of a generated text: lines dropped, random script lines added.
        private static string RandomEdit(Random random, string text)
        {
            List<string> lines = text.Split("\r\n").Where(_ => random.Next(5) != 0).ToList();
            int additions = random.Next(3);
            for (int i = 0; i < additions; i++)
            {
                lines.Insert(random.Next(lines.Count + 1), JsmMergeFuzzTests.Script(random).TrimEnd('\n'));
            }

            return string.Join("\r\n", lines);
        }

        // Merge, load through Mapper.LoadProfileFromJson (UniversalMapper.ActivateProfile), save through
        // ProfileSerializer (UniversalClassicProfileProjector.BuildUpdatedProfile, the classic save),
        // and compare with the merge result (JsmModelEquivalence).
        //
        // The profiles are first put through that same classic save once (P0). The random profiles
        // carry synthetic residue the app never writes (unknown keys such as "Extra", "Note" and
        // "UnknownSetting", X360_LT spelled where the serializer writes Axis5), which the legacy
        // save drops whether or not a merge happened; P0 is the profile as a classic save already
        // stores it, so what is checked is exactly what the merge adds. P0 must itself survive a
        // second classic save unchanged.
        //
        // Known, justified differences (LegacyNormalForm, applied to both sides, each counted): the
        // legacy serializer writes its own normal form for content the merge created or emptied.
        // None changes what the loader builds.
        [TestMethod]
        public void Merge_ThenLoadAndSerialise_PreservesEverything()
        {
            ProfileSerializer.EventInputMapper = new SendInputMapping();
            Random random = new Random(JsmExportTestKit.GeneratedSeed + 86);
            List<(string Name, UniversalProfile Profile)> templates = JsmMergeTestKit.Templates().ToList();
            List<JsmSlotCorpus.Slot> slots = JsmSlotCorpus.Generated(500, JsmExportTestKit.GeneratedSeed + 86);
            IEnumerable<(string Name, UniversalProfile Profile)> profiles = templates
                .Concat(Enumerable.Range(0, 1000).Select(i => ("generated #" + i, JsmExportTestKit.RandomProfile(random, templates, slots))));

            UniversalMapper mapper = Mapper(JsmMergeTestKit.Baseline());
            UniversalProfile ClassicSave(UniversalProfile model)
            {
                mapper.ActivateProfile(model);
                return UniversalClassicProfileProjector.BuildUpdatedProfile(mapper, mapper.ActionProfile, model);
            }

            LegacyNormalForm normalForm = new LegacyNormalForm();
            List<string> failures = new List<string>();
            List<string> unstable = new List<string>();
            int merges = 0, changed = 0;
            try
            {
                foreach ((string name, UniversalProfile profile) in profiles)
                {
                    UniversalProfile p0 = ClassicSave(profile);
                    JObject p0Json = JsmMergeTestKit.Json(p0);
                    JObject p0Again = JsmMergeTestKit.Json(ClassicSave(p0));
                    string again = JsmModelEquivalence.FirstLoss(p0Again, p0Json) ?? JsmModelEquivalence.FirstDifference(p0Again, p0Json);
                    if (again != null)
                    {
                        unstable.Add(name + ": " + again);
                        continue;
                    }

                    string generated = JsmExporter.Generate(p0).Text;
                    foreach ((string kind, string text) in new[] { ("generated", generated), ("edited", RandomEdit(random, generated)) })
                    {
                        JsmMergeResult merged = JsmMergeCompiler.Merge(p0, JsmMergeTestKit.State(text));
                        Assert.IsTrue(merged.Succeeded, name + " " + kind);
                        merges++;
                        if (!merged.Report.NoChanges) changed++;

                        JObject expected = normalForm.Apply(JsmMergeTestKit.Json(merged.Model));
                        JObject actual = normalForm.Apply(JsmMergeTestKit.Json(ClassicSave(merged.Model)));
                        string loss = JsmModelEquivalence.FirstLoss(actual, expected) ?? JsmModelEquivalence.FirstDifference(actual, expected);
                        if (loss != null)
                        {
                            failures.Add(name + " (" + kind + "): " + loss + " <<" + text.Replace("\r\n", " / ") + ">>");
                        }
                    }
                }
            }
            finally
            {
                mapper.Stop(finalSync: false);
            }

            foreach (KeyValuePair<string, int> pair in normalForm.Counts) TestContext.WriteLine("known difference: " + pair.Key + " x" + pair.Value);
            TestContext.WriteLine(merges + " merges loaded and saved, " + changed + " of them changed the profile");
            Assert.AreEqual(0, unstable.Count, "the classic save is not idempotent: " + string.Join(" || ", unstable.Take(5)));
            Assert.AreEqual(0, failures.Count, failures.Count + " differences: " + string.Join(" || ", failures.Take(5)));
            Assert.IsTrue(merges >= 2000, "merges: " + merges);
        }

        // The forms the legacy serializer writes for content a merge created or emptied, each one
        // rewritten to a single spelling on both sides of the comparison (and counted when it
        // applied). Each is equal for the loader:
        //  1. OutputGamepadSettings.ForceFeedbackEnabled false on an enabled pad: the serializer
        //     writes it whenever the pad is enabled (ShouldSerializeForceFeedbackEnabled); false is
        //     the field's default. The merge enables the pad without it.
        //  2. GyroMouseAction UseForXAxis, InvertX, InvertY equal to HorizontalControl,
        //     HorizontalInvert and VerticalInvert: legacy mirrors the serializer always writes; the
        //     loader reads them only when the new keys are missing. A created gyro action has only
        //     the new keys.
        //  3. A DPadAction or StickPadAction direction with no funcs and nothing else, and an empty
        //     "Settings": the serializer writes all four directions and the Settings object; the
        //     merge creates only the directions that have lines.
        //  4. A TriggerDualStageAction SoftPull or FullPull with no funcs: the serializer omits an
        //     empty stage (ShouldSerializeSoftPull), its default stage name with it. A removed ZL or
        //     ZLF line empties the stage.
        //  5. TriggerButtonAction Settings.DeadZone 30/255: the app's default trigger threshold, which
        //     the serializer writes on a TriggerButtonAction the merge created without it.
        //  6. The four D-pad inputs bound to one shared DPadAction (legacy binding "DPad"): the
        //     classic save keeps the one legacy binding as d-pad-up; the merge binds all four inputs.
        //  7. OutputGamepad and ForceFeedbackEnabled of a disabled pad: the serializer omits both
        //     while the pad is disabled (ShouldSerializeOutputGamepad, ShouldSerializeForceFeedbackEnabled).
        //     VIRTUAL_CONTROLLER = NONE (or a removed line) disables the pad and keeps them as residue;
        //     the classic save then drops them, exactly as it does when the pad is disabled in the UI.
        //     This one is a loss in the legacy save (the remembered pad type and force feedback come
        //     back as Xbox360 and off when the pad is enabled again), not in the merge.
        private sealed class LegacyNormalForm
        {
            private const double TriggerDeadZoneDefault = 30 / 255.0;

            public SortedDictionary<string, int> Counts { get; } = new SortedDictionary<string, int>(StringComparer.Ordinal);

            private void Count(string what) => Counts[what] = Counts.TryGetValue(what, out int count) ? count + 1 : 1;

            public JObject Apply(JObject profile)
            {
                JObject json = (JObject)profile.DeepClone();
                if (json["profileSettings"]?["OutputGamepadSettings"] is JObject output &&
                    (output.Value<bool?>("Enabled") ?? true) && output["ForceFeedbackEnabled"]?.Type == JTokenType.Boolean &&
                    !output.Value<bool>("ForceFeedbackEnabled"))
                {
                    output.Remove("ForceFeedbackEnabled");
                    Count("1 ForceFeedbackEnabled false on an enabled pad");
                }

                if (json["profileSettings"]?["OutputGamepadSettings"] is JObject disabled && disabled["Enabled"]?.Type == JTokenType.Boolean &&
                    !disabled.Value<bool>("Enabled") && (disabled["OutputGamepad"] != null || disabled["ForceFeedbackEnabled"] != null))
                {
                    disabled.Remove("OutputGamepad");
                    disabled.Remove("ForceFeedbackEnabled");
                    Count("7 OutputGamepad and ForceFeedbackEnabled of a disabled pad");
                }

                foreach (JObject payload in json["actionSets"].SelectMany(set => set["layers"]).SelectMany(layer => layer["actions"])
                    .Select(action => action["payload"]).OfType<JObject>())
                {
                    switch (payload.Value<string>("ActionMode"))
                    {
                        case "GyroMouseAction":
                            if (payload["Settings"] is JObject gyro)
                            {
                                RemoveMirror(gyro, "UseForXAxis", "HorizontalControl");
                                RemoveMirror(gyro, "InvertX", "HorizontalInvert");
                                RemoveMirror(gyro, "InvertY", "VerticalInvert");
                            }

                            break;
                        case "DPadAction":
                        case "StickPadAction":
                            if (payload["Bindings"] is JObject directions)
                            {
                                foreach (JProperty direction in directions.Properties().ToList())
                                {
                                    if (direction.Value is JObject slot && slot.Count == 1 && slot["Functions"] is JArray funcs && funcs.Count == 0)
                                    {
                                        direction.Remove();
                                        Count("3 an empty direction");
                                    }
                                }
                            }

                            if (payload["Settings"] is JObject padSettings && padSettings.Count == 0)
                            {
                                payload.Remove("Settings");
                                Count("3 an empty pad Settings object");
                            }

                            break;
                        case "TriggerDualStageAction":
                            foreach (string stage in new[] { "SoftPull", "FullPull" })
                            {
                                if (payload[stage] is JObject pull && pull["Functions"] is JArray funcs && funcs.Count == 0)
                                {
                                    payload.Remove(stage);
                                    Count("4 an empty dual stage " + stage);
                                }
                            }

                            break;
                        case "TriggerButtonAction":
                            if (payload["Settings"] is JObject trigger)
                            {
                                if (trigger["DeadZone"] != null && Math.Abs(trigger.Value<double>("DeadZone") - TriggerDeadZoneDefault) < 1e-12)
                                {
                                    trigger.Remove("DeadZone");
                                    Count("5 TriggerButtonAction DeadZone 30/255");
                                }

                                if (trigger.Count == 0) payload.Remove("Settings");
                            }

                            break;
                    }
                }

                // 6: one legacy "DPad" binding.
                JArray bindings = (JArray)json["bindings"];
                string[] dpad = { "d-pad-up", "d-pad-down", "d-pad-left", "d-pad-right" };
                List<JObject> shared = bindings.OfType<JObject>()
                    .Where(binding => dpad.Contains(binding.Value<string>("input")) && binding.Value<string>("legacyInput") == "DPad")
                    .ToList();
                if (shared.Count > 1 && shared.Select(binding => (binding.Value<int>("actionSet"), binding.Value<int>("actionLayer"), binding.Value<int>("action"))).Distinct().Count() == 1 &&
                    shared.Any(binding => binding.Value<string>("input") == "d-pad-up"))
                {
                    foreach (JObject binding in shared.Where(binding => binding.Value<string>("input") != "d-pad-up"))
                    {
                        binding.Remove();
                    }

                    Count("6 four D-pad bindings to one DPadAction");
                }

                return json;
            }

            private void RemoveMirror(JObject settings, string legacy, string current)
            {
                if (settings[legacy] != null && settings[current] != null && JToken.DeepEquals(settings[legacy], settings[current]))
                {
                    settings.Remove(legacy);
                    Count("2 gyro legacy mirror " + legacy);
                }
            }
        }
    }
}

using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmTriggerRuntimeTests
    {
        public TestContext TestContext { get; set; }
        private const UniversalInputId Axis = UniversalInputId.LeftTrigger;
        private const UniversalInputId Click = UniversalInputId.LeftTriggerFullPull;

        private sealed class Runtime : IJsmLiveModelSource, IJsmRuntimeSwitch
        {
            public Guid? LogicalControllerId { get; } = Guid.NewGuid();
            public JsmRig Rig { get; }
            public Runtime(bool click)
            {
                Rig = JsmRig.FromModel(JsmBaseline.CreateNewTextProfile("trigger proof"), JsmTriggerInputTests.Capabilities(click));
            }
            public UniversalProfile GetLiveModel() => Rig.Model.Clone();
            public void SwitchProfile(Guid logicalControllerId, UniversalProfile model)
            {
                Assert.AreEqual(LogicalControllerId.Value, logicalControllerId);
                Rig.ActivateProfile(model);
            }
        }

        private static (JsmRig Rig, JsmProfileSession Session) Apply(string text, bool click)
        {
            Runtime runtime = new Runtime(click);
            JsmProfileSession session = JsmProfileSession.FromProfile(runtime.Rig.Model, runtime, runtime);
            session.SetDraft(text);
            JsmApplyOutcome result = session.Apply(confirmResets: true);
            Assert.AreEqual(JsmApplyStatus.Applied, result.Status, result.Message);
            Assert.AreEqual(JsmccLayout.Normalise(text), session.AppliedText, "an Apply lays the text out as JSM_custom_curve's editor does");
            return (runtime.Rig, session);
        }

        private static string Script(string mode, string threshold = "0.1", int delay = 150) =>
            "ZL_MODE = " + mode + "\nTRIGGER_THRESHOLD = " + threshold + "\nTRIGGER_SKIP_DELAY = " + delay +
            "\nZL = Q\n" + (mode == "NO_FULL" ? string.Empty : "ZLF = F\n");

        private static void Position(JsmRig rig, UniversalInputId axis, short raw, bool click, bool fullClick)
        {
            rig.SetTrigger(axis, raw / 255.0);
            UniversalInputId full = axis == Axis ? Click : UniversalInputId.RightTriggerFullPull;
            if (click && fullClick) rig.Press(full);
            else rig.Release(full);
        }

        [TestMethod]
        [DataRow("NO_FULL", false)]
        [DataRow("NO_FULL", true)]
        [DataRow("NO_SKIP", false)]
        [DataRow("NO_SKIP", true)]
        [DataRow("NO_SKIP_EXCLUSIVE", false)]
        [DataRow("NO_SKIP_EXCLUSIVE", true)]
        [DataRow("MAY_SKIP", false)]
        [DataRow("MAY_SKIP", true)]
        [DataRow("MUST_SKIP", false)]
        [DataRow("MUST_SKIP", true)]
        [DataRow("MAY_SKIP_R", false)]
        [DataRow("MAY_SKIP_R", true)]
        [DataRow("MUST_SKIP_R", false)]
        [DataRow("MUST_SKIP_R", true)]
        public void TextApply_EveryModeMatchesReferenceAtEveryPoll(string mode, bool click)
        {
            foreach (bool hair in new[] { false, true })
            foreach (int curve in new[] { 0, 1, 3, 4, 5, 6 })
            {
                var applied = Apply(Script(mode, hair ? "-1" : "0.1"), click);
                JsmRig rig = applied.Rig;
                JsmDualStageReference reference = new JsmDualStageReference { Mode = mode, Threshold = hair ? -1 : 0.1f };
                for (int t = 0; t <= 900; t++)
                {
                    short raw = JsmTriggerParityTests.Raw(curve, t);
                    bool full = raw == 255 && JsmTriggerParityTests.Raw(curve, t - 1) == 255;
                    Position(rig, Axis, raw, click, full);
                    rig.Tick();
                    reference.Tick(t, raw / 255f, click ? full : null);
                    Assert.AreEqual(reference.Soft, rig.IsDown("Q"), $"{mode} click={click} hair={hair} curve={curve} soft at {t}");
                    Assert.AreEqual(reference.Full, rig.IsDown("F"), $"{mode} click={click} hair={hair} curve={curve} full at {t}");
                }
                TestContext.WriteLine($"{mode} click={click} hair={hair} curve={curve}: {rig.Describe()}");
                rig.Mapper.Stop(finalSync: false);
            }
        }

        private static void SlowPull(JsmRig rig, bool click)
        {
            for (int t = 0; t < 450; t++)
            {
                short raw = (short)(t < 10 || t >= 410 ? 0 : t >= 210 && t < 310 ? 255 : 180);
                Position(rig, Axis, raw, click, raw == 255);
                rig.Tick();
            }
        }

        private static void FastPull(JsmRig rig, bool click)
        {
            for (int t = 0; t < 170; t++)
            {
                short raw = (short)(t < 10 || t >= 140 ? 0 : t >= 30 && t < 100 ? 255 : 180);
                Position(rig, Axis, raw, click, raw == 255);
                rig.Tick();
            }
        }

        [TestMethod]
        [DataRow("NO_SKIP", "Q down@10, F down@210, F up@310, Q up@410", "Q down@10, F down@30, F up@100, Q up@140")]
        [DataRow("NO_SKIP_EXCLUSIVE", "Q down@10, F down@210, Q up@210, Q down@310, F up@310, Q up@410", "Q down@10, F down@30, Q up@30, Q down@100, F up@100, Q up@140")]
        [DataRow("MAY_SKIP", "Q down@60, F down@210, F up@310, Q up@410", "F down@30, F up@100")]
        [DataRow("MUST_SKIP", "Q down@60, Q up@410", "F down@30, F up@100")]
        [DataRow("MAY_SKIP_R", "Q down@10, F down@210, F up@310, Q up@410", "Q down@10, F down@30, Q up@30, F up@100")]
        [DataRow("MUST_SKIP_R", "Q down@10, Q up@410", "Q down@10, F down@30, Q up@30, F up@100")]
        public void SlowAndFastPulls_HaveExplicitDownAndUpTimes(string mode, string slow, string fast)
        {
            foreach (bool click in new[] { false, true })
            {
                JsmRig rig = Apply(Script(mode, delay: 50), click).Rig;
                SlowPull(rig, click);
                Assert.AreEqual(slow, rig.Describe(), mode + " slow click=" + click);
                rig.Mapper.Stop(finalSync: false);
                rig = Apply(Script(mode, delay: 50), click).Rig;
                FastPull(rig, click);
                Assert.AreEqual(fast, rig.Describe(), mode + " fast click=" + click);
                TestContext.WriteLine($"{mode} click={click} | slow {slow} | fast {fast}");
                rig.Mapper.Stop(finalSync: false);
            }
        }

        [TestMethod]
        public void Readme_AdsAndHoldBreath_AndResponsiveHipFire()
        {
            string ads = JsmCorpus.Get("readme-snippets/19_s2.2.txt").Text;
            foreach (bool click in new[] { false, true })
            {
                JsmRig rig = Apply(ads, click).Rig;
                SlowPull(rig, click);
                Assert.AreEqual("Mouse3 down@10, LeftShift down@210, LeftShift up@310, Mouse3 up@410", rig.Describe());
                rig.Mapper.Stop(finalSync: false);
                // The README describes responsive ADS/hip fire. This is the same
                // DOOM-style one-trigger aiming/firing setup, using that mode.
                rig = Apply("ZL_MODE = MAY_SKIP_R\nZL = RMOUSE\nZLF = LMOUSE", click).Rig;
                FastPull(rig, click);
                Assert.AreEqual("Mouse3 down@10, Mouse1 down@30, Mouse3 up@30, Mouse1 up@100", rig.Describe());
                TestContext.WriteLine("Responsive ADS/hip fire click=" + click + ": " + rig.Describe());
                rig.Mapper.Stop(finalSync: false);
            }
        }

        [TestMethod]
        public void Readme_HairTriggerAttack_MeleeAndGrenade()
        {
            string script = JsmCorpus.Get("readme-snippets/20_s2.2.txt").Text;
            foreach (bool click in new[] { false, true })
            foreach (bool hold in new[] { false, true })
            {
                JsmRig rig = Apply(script, click).Rig;
                int release = hold ? 300 : 60;
                for (int t = 0; t <= 400; t++)
                {
                    short raw = (short)(t < 10 || t >= release ? 0 : t < 20 ? 180 : 255);
                    Position(rig, UniversalInputId.RightTrigger, raw, click, raw == 255);
                    rig.Tick();
                }
                string expected = hold ? "G down@170, G up@300" : "V down@60, V up@100";
                Assert.AreEqual(expected, rig.Describe(), "README attack hold=" + hold + " click=" + click);
                TestContext.WriteLine("README attack hold=" + hold + " click=" + click + ": " + rig.Describe());
                rig.Mapper.Stop(finalSync: false);
            }
        }

        [TestMethod]
        public void RestingPad_ThresholdZeroHasInfo_AndDoesNotLatch()
        {
            const string script = "TRIGGER_THRESHOLD = 0\nZL = Q";
            var applied = Apply(script, false);
            var interpreted = JsmInterpreterTestKit.Run(applied.Session.AppliedText);
            JsmDiagnostic info = interpreted.Diagnostics.Single(d => d.Code == "JSM0404");
            // The line is wherever the layout filed it (under "# Global"), not line 1.
            Assert.AreEqual(applied.Session.AppliedText.Split("\r\n").ToList().FindIndex(l => l.StartsWith("TRIGGER_THRESHOLD", StringComparison.Ordinal)) + 1, info.Line);
            Assert.AreEqual(JsmSeverity.Info, info.Severity);
            Assert.AreEqual(0.02, (double)JsmTriggerProjectionTests.Settings(applied.Rig.Model)["DeadZone"]);
            applied.Rig.SetTrigger(Axis, 0.01).Tick(300);
            Assert.AreEqual(string.Empty, applied.Rig.Describe());
            applied.Rig.Mapper.Stop(finalSync: false);
        }

        [TestMethod]
        public void SecondApply_ReleasesOldBindings_AndRunsTheNewMode()
        {
            foreach (bool click in new[] { false, true })
            {
                var applied = Apply(Script("NO_SKIP"), click);
                JsmRig rig = applied.Rig;
                Position(rig, Axis, 255, click, true);
                rig.Tick(30);
                Assert.IsTrue(rig.IsDown("Q") && rig.IsDown("F"));
                applied.Session.SetDraft("ZL_MODE = NO_FULL\nZL = E");
                Assert.AreEqual(JsmApplyStatus.Applied, applied.Session.Apply(confirmResets: true).Status);
                Assert.IsFalse(rig.IsDown("Q") || rig.IsDown("F"), "Apply releases both old keys immediately");
                rig.Tick(2);
                Assert.IsTrue(rig.IsDown("E"));
                Position(rig, Axis, 0, click, false);
                rig.Tick(3);
                Assert.AreEqual("Q down@0, F down@1, F up@29, Q up@29, E down@30, E up@32", rig.Describe());
                rig.Mapper.Stop(finalSync: false);
            }
        }

        [TestMethod]
        public void MutationControls_RejectBrokenModeDelayHairAndFullPull()
        {
            const string wanted = "Q down@60, F down@210, F up@310, Q up@410";
            foreach (string mutation in new[] { "mode", "delay", "click" })
            {
                UniversalProfile model = JsmMergeTestKit.Merge(JsmBaseline.CreateNewTextProfile("mutation"), Script("MAY_SKIP", delay: 50)).Model;
                JObject settings = JsmTriggerProjectionTests.Settings(model);
                if (mutation == "mode") settings["DualStageMode"] = "MustSkip";
                if (mutation == "delay") settings["HipFireDelay"] = 0;
                JsmRig rig = JsmRig.FromModel(model, JsmTriggerInputTests.Capabilities(mutation == "click"));
                SlowPull(rig, false);
                Assert.ThrowsExactly<AssertFailedException>(() => Assert.AreEqual(wanted, rig.Describe()), mutation + " must fail the timeline assertion");
                TestContext.WriteLine("Rejected " + mutation + " mutation: " + rig.Describe());
                rig.Mapper.Stop(finalSync: false);
            }
            foreach (string mutation in new[] { "hair", "minimum" })
            {
                UniversalProfile model = JsmMergeTestKit.Merge(JsmBaseline.CreateNewTextProfile("mutation"), Script("NO_FULL", mutation == "hair" ? "-1" : "0")).Model;
                JObject settings = JsmTriggerProjectionTests.Settings(model);
                if (mutation == "hair") settings["HairTrigger"] = false;
                else settings["DeadZone"] = 0;
                JsmRig rig = JsmRig.FromModel(model, JsmTriggerInputTests.Capabilities(false));
                JsmDualStageReference reference = new JsmDualStageReference { Mode = "NO_FULL", Threshold = mutation == "hair" ? -1 : 0.02f };
                int mismatches = 0;
                for (int t = 0; t <= 900; t++)
                {
                    short raw = JsmTriggerParityTests.Raw(mutation == "hair" ? 6 : 7, t);
                    Position(rig, Axis, raw, false, false);
                    rig.Tick();
                    reference.Tick(t, raw / 255f);
                    if (reference.Soft != rig.IsDown("Q")) mismatches++;
                }
                Assert.ThrowsExactly<AssertFailedException>(() => Assert.AreEqual(0, mismatches), mutation + " must fail parity");
                TestContext.WriteLine("Rejected " + mutation + " mutation: " + mismatches + " mismatched polls");
                rig.Mapper.Stop(finalSync: false);
            }
        }

        [TestMethod]
        public void ShippedConfigs_ReportEveryTriggerLine_AndValidate()
        {
            int configs = 0, lines = 0;
            foreach (JsmCorpusFile file in JsmCorpus.Configs)
            {
                JsmDocument document = JsmDocument.Parse(file.Text, JsmCommandTable.Default);
                var run = JsmInterpreter.Run(document, JsmInterpreterTestKit.CorpusResolver(), null);
                var merged = JsmMergeCompiler.Merge(JsmBaseline.CreateNewTextProfile(file.Name), run.State);
                Assert.IsTrue(merged.Succeeded, file.Name);
                Assert.IsTrue(UniversalProfileValidator.Validate(merged.Model).IsValid, file.Name);
                configs++;
                for (int index = 0; index < document.Lines.Count; index++)
                {
                    JsmLine line = document.Lines[index];
                    string name = line.Command?.Name;
                    if (line.Kind != JsmLineKind.Command || name == null ||
                        !(line.Command.Category == "Triggers" || new[] { "ZL", "ZR", "ZLF", "ZRF" }.Contains(name))) continue;
                    lines++;
                    string reason = line.Command.Support == JsmSupport.Preserved ? "not merged: " + line.StatusReason :
                        merged.Report.Entries.FirstOrDefault(entry => entry.Kind == JsmMergeEntryKind.NotMerged && entry.Line == index + 1 && entry.Subject == name)?.Detail;
                    if (reason == null && Enum.TryParse(name, out JsmButton button)) reason = JsmTriggerProjection.InertReason(run.State, button);
                    TestContext.WriteLine(file.Name + ":" + (index + 1) + " " + line.Raw.Trim() + " => " + (reason ?? "merged (or already at this value)"));
                }
            }
            Assert.AreEqual(13, configs);
            Assert.AreEqual(13, lines);
            TestContext.WriteLine(configs + " configs, " + lines + " trigger lines checked.");
        }

        [TestMethod]
        public void TemplateProfiles_WithTriggers_GenerateAndMergeIdentically()
        {
            int checkedProfiles = 0;
            foreach (var template in JsmMergeTestKit.Templates())
            {
                if (!template.Profile.ActionSets.SelectMany(set => set.Layers).SelectMany(layer => layer.Actions)
                    .Any(action => ((string)action["type"] ?? string.Empty).StartsWith("Trigger"))) continue;
                var roundTrip = JsmExportTestKit.Check(template.Profile);
                Assert.IsNull(roundTrip.Problem, template.Name + ": " + roundTrip.Problem);
                checkedProfiles++;
                TestContext.WriteLine("Identical: " + template.Name);
            }
            foreach (string skipped in JsmMergeTestKit.NotMigrated) TestContext.WriteLine("Existing migration rejection: " + skipped);
            Assert.AreEqual(8, JsmMergeTestKit.NotMigrated.Count);
            Assert.AreEqual(23, checkedProfiles, "all migrated templates containing trigger actions");
        }
    }
}
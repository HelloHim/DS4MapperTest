using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels.Jsm;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmTriggerProjectionTests
    {
        public TestContext TestContext { get; set; }
        internal static UniversalProfile With(string left = "NO_FULL", string right = "NO_FULL")
        {
            UniversalProfile model = JsmBaseline.CreateProfile("triggers");
            JsmTriggerProjection.SetAction(model, JsmTrigger.Left, JsmTriggerProjection.BaselinePayload(left));
            JsmTriggerProjection.SetAction(model, JsmTrigger.Right, JsmTriggerProjection.BaselinePayload(right));
            if (left.StartsWith("X_") || right.StartsWith("X_"))
                model.ProfileSettings["OutputGamepadSettings"] = new JObject { ["Enabled"] = true, ["OutputGamepad"] = "Xbox360" };
            return model;
        }
        internal static JObject Payload(UniversalProfile model, JsmTrigger side = JsmTrigger.Left) => (JObject)JsmTriggerProjection.Action(model, side)["payload"];
        internal static JObject Settings(UniversalProfile model, JsmTrigger side = JsmTrigger.Left) => (JObject)Payload(model, side)["Settings"];
        internal static JsmProjectionRead Entry(UniversalProfile model, string name) => JsmProjectionRegistry.Default.Entries.Single(entry => entry.Name == name).Read(model, null);
        private static void Equal(UniversalProfile expected, UniversalProfile actual) => Assert.IsNull(JsmModelEquivalence.FirstDifference(JsmMergeTestKit.Json(expected), JsmMergeTestKit.Json(actual)));

        [TestMethod]
        public void SharedAction_IsIsolatedOnlyWhenOneTriggerChanges()
        {
            UniversalProfile model = With("MAY_SKIP", "MAY_SKIP");
            var left = model.Bindings.Single(binding => binding.Input == UniversalInputId.LeftTrigger);
            var right = model.Bindings.Single(binding => binding.Input == UniversalInputId.RightTrigger);
            right.Action = left.Action;
            JObject original = (JObject)JsmTriggerProjection.Action(model, JsmTrigger.Right).DeepClone();
            string text = "ZL_MODE = MUST_SKIP\nZR_MODE = MAY_SKIP\nTRIGGER_THRESHOLD = 0.02\nTRIGGER_SKIP_DELAY = 150";
            UniversalProfile changed = JsmMergeTestKit.Merge(model, text).Model;
            Assert.IsTrue(JToken.DeepEquals(original, JsmTriggerProjection.Action(changed, JsmTrigger.Right)));
            Assert.AreEqual("MustSkip", (string)Settings(changed)["DualStageMode"]);
            Assert.AreNotEqual(changed.Bindings.Single(binding => binding.Input == UniversalInputId.LeftTrigger).Action,
                changed.Bindings.Single(binding => binding.Input == UniversalInputId.RightTrigger).Action);
            Equal(changed, JsmMergeTestKit.Merge(changed, text).Model);
            Equal(model, JsmMergeTestKit.Merge(model, JsmExporter.Generate(model).Text).Model);
        }

        [TestMethod]
        public void UnknownActionDetails_StayUiOnly_AndReplacementReportsTheirLoss()
        {
            UniversalProfile model = With();
            Payload(model)["FutureSetting"] = new JObject { ["value"] = 42 };
            Assert.AreEqual(JsmReadKind.UiOnly, Entry(model, "ZL_MODE").Kind);
            Equal(model, JsmMergeTestKit.Merge(model, JsmExporter.Generate(model).Text).Model);
            Equal(model, JsmMergeTestKit.Merge(model, string.Empty).Model);
            var changed = JsmMergeTestKit.Merge(model, "ZL_MODE = MAY_SKIP");
            Assert.IsTrue(changed.Report.Entries.Any(entry => entry.Kind == JsmMergeEntryKind.ReplacedUiOnly && entry.Detail.Contains("additional saved action details")));
        }

        [TestMethod]
        public void EveryMode_ReadsAndGenerates_AndMergesBackExactly()
        {
            foreach (string mode in JsmTriggerProjection.Modes)
            {
                UniversalProfile model = With(mode, mode);
                Assert.AreEqual(mode, Entry(model, "ZL_MODE").Lines.Single().Value);
                var generated = JsmExporter.Generate(model);
                Assert.IsTrue(generated.Report.Succeeded, mode + " " + generated.Report.Render());
                StringAssert.Contains(generated.Text, "ZL_MODE = " + mode);
                Equal(model, JsmMergeTestKit.Merge(model, generated.Text).Model);
                JsmInterpretResult run = JsmInterpreter.Run(JsmDocument.Parse(generated.Text, JsmCommandTable.Default), null, null);
                Assert.AreEqual(0, run.Diagnostics.Count, mode + " " + string.Join("; ", run.Diagnostics.Select(d => d.Message)));
            }
        }

        [TestMethod]
        public void ApplyThreshold_UsesSafeMinimum_PreservesText_AndReportsInfo()
        {
            foreach (string value in new[] { "0", "0.01", "0.019999", "DEFAULT" })
            {
                string text = "TRIGGER_THRESHOLD = " + value + " # leave my value\r\n";
                JsmDocument document = JsmDocument.Parse(text, JsmCommandTable.Default);
                JsmInterpretResult run = JsmInterpreter.Run(document, null, null);
                JsmDiagnostic note = run.Diagnostics.Single(d => d.Code == "JSM0404");
                Assert.AreEqual(JsmSeverity.Info, note.Severity);
                Assert.AreEqual(1, note.Line);
                Assert.AreEqual("Applied as 0.02: a threshold below this can make a controller that rests slightly pulled press constantly.", note.Message);
                Assert.AreEqual(text, document.Text);
                UniversalProfile changed = JsmMergeCompiler.Merge(With(), run.State).Model;
                Assert.AreEqual(0.02, (double)Settings(changed)["DeadZone"]);
                Assert.AreEqual(0.02, (double)Settings(changed, JsmTrigger.Right)["DeadZone"]);
            }
            Assert.IsFalse(JsmInterpreter.Run(JsmDocument.Parse("TRIGGER_THRESHOLD = 0.02", JsmCommandTable.Default), null, null)
                .Diagnostics.Any(d => d.Code == "JSM0404"));
        }

        [TestMethod]
        public void NegativeThreshold_IsHairTrigger_AndWritesMinusOne_KeepingDormantThreshold()
        {
            UniversalProfile model = With("MAY_SKIP");
            Settings(model)["DeadZone"] = 0.25;
            foreach (string number in new[] { "-1", "-0.001", "-1000" })
            {
                UniversalProfile changed = JsmMergeTestKit.Merge(model, "ZL_MODE = MAY_SKIP\nTRIGGER_THRESHOLD = " + number).Model;
                Assert.IsTrue((bool)Settings(changed)["HairTrigger"]);
                Assert.AreEqual(0.25, (double)Settings(changed)["DeadZone"]);
                Assert.AreEqual("-1", Entry(changed, "TRIGGER_THRESHOLD").Lines.Single().Value);
                var generated = JsmExporter.Generate(changed);
                Assert.IsTrue(generated.Report.Succeeded, generated.Report.Render());
                Equal(changed, JsmMergeTestKit.Merge(changed, generated.Text).Model);
            }
        }

        [TestMethod]
        public void FullPullInNoFull_AndBothBindingsInTranslate_AreInertAndLeaveResidue()
        {
            foreach (string prefix in new[] { "", "VIRTUAL_CONTROLLER = XBOX\nZL_MODE = X_LT\nZR_MODE = X_RT\n" })
            {
                string text = prefix + "ZL = A\nZLF = B\nZR = C\nZRF = D";
                JsmInterpretResult run = JsmInterpreter.Run(JsmDocument.Parse(text, JsmCommandTable.Default), null, null);
                Assert.AreEqual(prefix.Length == 0 ? 2 : 4, run.Diagnostics.Count(d => d.Code == "JSM0402"));
                JsmMergeResult result = JsmMergeCompiler.Merge(With(), run.State);
                Assert.IsTrue(result.Succeeded);
                Assert.AreEqual(prefix.Length == 0 ? 2 : 4, result.Report.Of(JsmMergeEntryKind.NotMerged).Count());
                Assert.IsFalse(result.Model.Bindings.Any(binding => binding.Input == UniversalInputId.LeftTriggerFullPull || binding.Input == UniversalInputId.RightTriggerFullPull));
            }
        }

        [TestMethod]
        public void OneApply_ChangesModesAndPlacesAllFourBindingsInTheirNewSlots()
        {
            UniversalProfile model = JsmMergeTestKit.Merge(With(), "ZL = A\nZR = B").Model;
            var changed = JsmMergeTestKit.Merge(model, "ZL_MODE = MAY_SKIP\nZR_MODE = MUST_SKIP_R\nZL = C\nZLF = D\nZR = E\nZRF = F");
            Assert.AreEqual("MaySkip", (string)Settings(changed.Model)["DualStageMode"]);
            Assert.AreEqual("MustSkipR", (string)Settings(changed.Model, JsmTrigger.Right)["DualStageMode"]);
            foreach (var (button, expected) in new[] { (JsmButton.ZL, "C"), (JsmButton.ZLF, "D"), (JsmButton.ZR, "E"), (JsmButton.ZRF, "F") })
                Assert.AreEqual(expected, JsmMergeCompiler.Read(changed.Model, button).BaseText);
            Equal(changed.Model, JsmMergeTestKit.Merge(changed.Model, "ZL_MODE = MAY_SKIP\nZR_MODE = MUST_SKIP_R\nZL = C\nZLF = D\nZR = E\nZRF = F").Model);
        }

        [TestMethod]
        public void UnequalGlobals_UseLeftConsensus_ButGenerationKeepsBothValues_ExplicitApplyWritesBoth()
        {
            UniversalProfile model = With("MAY_SKIP", "MUST_SKIP");
            Settings(model)["DeadZone"] = 0.1;
            Settings(model, JsmTrigger.Right)["DeadZone"] = 0.2;
            Settings(model)["HipFireDelay"] = 100;
            Settings(model, JsmTrigger.Right)["HipFireDelay"] = 200;
            Assert.AreEqual("0.1", JsmTriggerProjection.Consensus(JsmTriggerProjection.Read(model), "TRIGGER_THRESHOLD"));
            Assert.AreEqual("100", JsmTriggerProjection.Consensus(JsmTriggerProjection.Read(model), "TRIGGER_SKIP_DELAY"));
            var generated = JsmExporter.Generate(model);
            Assert.IsTrue(generated.Report.Succeeded, generated.Report.Render());
            Assert.IsFalse(generated.Text.Contains("TRIGGER_THRESHOLD ="));
            Assert.IsFalse(generated.Text.Contains("TRIGGER_SKIP_DELAY ="));
            Equal(model, JsmMergeTestKit.Merge(model, generated.Text).Model);
            var changed = JsmMergeTestKit.Merge(model, "ZL_MODE = MAY_SKIP\nZR_MODE = MUST_SKIP\nTRIGGER_THRESHOLD = 0.3\nTRIGGER_SKIP_DELAY = 250").Model;
            foreach (JsmTrigger side in JsmTriggerProjection.Triggers)
            {
                Assert.AreEqual(0.3, (double)Settings(changed, side)["DeadZone"]);
                Assert.AreEqual(250, (double)Settings(changed, side)["HipFireDelay"]);
            }
        }

        [TestMethod]
        public void EmptyText_LeavesAppOnlyActionsAndThresholdsAlone()
        {
            UniversalProfile model = With("MAY_SKIP", "NO_SKIP");
            Settings(model)["ForceHipFireDelay"] = true;
            Settings(model, JsmTrigger.Right)["DeadZone"] = 0.01;
            Assert.AreEqual(JsmReadKind.UiOnly, Entry(model, "ZL_MODE").Kind);
            StringAssert.Contains(Entry(model, "ZR_MODE").Reason, "below the safe minimum");
            Equal(model, JsmMergeTestKit.Merge(model, "").Model);
        }

        [TestMethod]
        public void ReplacingAppOnlySettings_AsksBeforeChangingAnything_AndUndoRestoresEverything()
        {
            UniversalProfile model = With("X_LT");
            Settings(model)["AntiDeadZone"] = 0.3;
            Payload(model)["Name"] = "kept name";
            JsmSessionTestKit.FakeRuntime runtime = new JsmSessionTestKit.FakeRuntime(model);
            JsmProfileSession session = JsmSessionTestKit.Session(model, runtime);
            session.SetDraft(session.DraftText + "ZL_MODE = MAY_SKIP\r\n");
            JsmApplyOutcome asked = session.Apply();
            Assert.AreEqual(JsmApplyStatus.NeedsConfirmation, asked.Status, asked.Message);
            StringAssert.Contains(asked.Message, "Changing it to MAY_SKIP replaces them. Continue?");
            Assert.IsFalse(JsmEditorText.HasBannedTerm(asked.Message));
            Assert.AreEqual(0, runtime.Switches.Count);
            Equal(model, runtime.Running);
            JsmApplyOutcome applied = session.Apply(confirmResets: true);
            Assert.AreEqual(JsmApplyStatus.Applied, applied.Status, applied.Message);
            StringAssert.Contains(applied.Summary.Render(), "Left trigger changed from X_LT to MAY_SKIP");
            Assert.AreEqual("kept name", (string)Payload(runtime.Running)["Name"]);
            Assert.AreEqual(JsmApplyStatus.Undone, session.UndoApply().Status);
            Equal(model, runtime.Running);

            UniversalProfile plain = With("X_LT");
            JsmSessionTestKit.FakeRuntime plainRuntime = new JsmSessionTestKit.FakeRuntime(plain);
            JsmProfileSession plainSession = JsmSessionTestKit.Session(plain, plainRuntime);
            plainSession.SetDraft(plainSession.DraftText.Replace("ZL_MODE = X_LT", "ZL_MODE = MAY_SKIP"));
            Assert.AreEqual(JsmApplyStatus.Applied, plainSession.Apply().Status);
        }

        [TestMethod]
        public void RemovingAMode_ResetsOnlyAnExactTrigger_AndKeepsTheOtherTrigger()
        {
            UniversalProfile model = With("MAY_SKIP", "MUST_SKIP");
            Settings(model, JsmTrigger.Right)["ForceHipFireDelay"] = true;
            UniversalProfile after = JsmMergeTestKit.Merge(model, "TRIGGER_THRESHOLD = 0.1").Model;
            Assert.AreEqual("TriggerButtonAction", (string)Payload(after)["ActionMode"]);
            Assert.AreEqual(Payload(model, JsmTrigger.Right).ToString(), Payload(after, JsmTrigger.Right).ToString());
        }

        [TestMethod]
        public void TriggerModeShifts_AreModeShifts_AndTheTriggersAreLeftAlone()
        {
            const string text = "L,ZL_MODE = MAY_SKIP\nL,ZR_MODE = MUST_SKIP\nL,TRIGGER_THRESHOLD = -1\nL,TRIGGER_SKIP_DELAY = 50";
            UniversalProfile before = With();
            JsmMergeResult merged = JsmMergeTestKit.Merge(before, text);
            Assert.AreEqual(0, merged.Report.Of(JsmMergeEntryKind.NotMerged).Count());
            JArray shifts = (JArray)merged.Model.ProfileSettings["ModeShifts"];
            Assert.AreEqual(1, shifts.Count);
            CollectionAssert.AreEqual(new[] { "ZL_MODE", "ZR_MODE", "TRIGGER_THRESHOLD", "TRIGGER_SKIP_DELAY" },
                ((JArray)shifts[0]["Lines"]).Select(line => (string)line["Command"]).ToArray());
            merged.Model.ProfileSettings.Remove("ModeShifts");
            Equal(before, merged.Model);
        }

        [TestMethod]
        public void AppOnlyExtras_BlockModeAndSettingsLines_ButAnExplicitModeCarriesBindingResidue()
        {
            foreach (var (mode, key, value) in new (string, string, JToken)[]
            {
                ("MAY_SKIP", "AntiDeadZone", 0.1), ("MAY_SKIP", "MaxZone", 0.8), ("MAY_SKIP", "ForceHipFireDelay", true),
                ("MAY_SKIP", "SoftPullHapticsIntensity", "Light"), ("MAY_SKIP", "FullPullHapticsIntensity", "Heavy"),
                ("X_LT", "DeadZone", 0.1), ("X_RT", "AntiDeadZone", 0.1), ("X_RT", "MaxZone", 0.8),
                ("NO_FULL", "DeadZone", 0.01), ("NO_FULL", "DeadZone", 0.123456789),
                ("MUST_SKIP", "HipFireDelay", 0.123456789), ("NO_FULL", "ExtraSetting", 17),
            })
            {
                UniversalProfile model = With(mode);
                Settings(model)[key] = value.DeepClone();
                Assert.AreEqual(JsmReadKind.UiOnly, Entry(model, "ZL_MODE").Kind, mode + " " + key);
                var generated = JsmExporter.Generate(model);
                Assert.IsTrue(generated.Report.Succeeded, mode + " " + key + " " + generated.Report.Render());
                Assert.IsFalse(generated.Text.Contains("ZL_MODE ="), mode + " " + key);
                Equal(model, JsmMergeTestKit.Merge(model, generated.Text).Model);
            }
            UniversalProfile withBinding = JsmMergeTestKit.Merge(With(), "ZL = A").Model;
            JObject func = (JObject)Payload(withBinding)["Functions"][0];
            func["Settings"] = new JObject { ["FireDelayMs"] = 73, ["Interruptable"] = false };
            JsmMergeResult changed = JsmMergeTestKit.Merge(withBinding, "ZL_MODE = MAY_SKIP\nZL = B");
            StringAssert.Contains(Payload(changed.Model)["SoftPull"].ToString(), "73");
        }

        [TestMethod]
        public void VirtualModes_RequireAVirtualController_AndAcceptOfficialAliases()
        {
            foreach (string mode in new[] { "X_LT", "X_RT", "PS_L2", "PS_R2" })
            {
                var rejected = JsmInterpreter.Run(JsmDocument.Parse("ZL_MODE = " + mode, JsmCommandTable.Default), null, null);
                Assert.IsTrue(rejected.Diagnostics.Any(d => d.Code == "JSM0408"), mode);
                var accepted = JsmInterpreter.Run(JsmDocument.Parse("VIRTUAL_CONTROLLER = XBOX\nZL_MODE = " + mode, JsmCommandTable.Default), null, null);
                Assert.IsFalse(accepted.HasErrors, mode);
                UniversalProfile changed = JsmMergeCompiler.Merge(With(), accepted.State).Model;
                Assert.AreEqual(mode == "X_LT" || mode == "PS_L2" ? "X360_LT" : "X360_RT", (string)Settings(changed)["OutputTrigger"]);
            }
        }

        [TestMethod]
        public void Patcher_ChangesOnlyValues_InsertsInTriggerGroup_AndKeepsUiOnlyLines()
        {
            const string text = "ZL_MODE   = NO_SKIP # keep mode comment\r\nTRIGGER_THRESHOLD = 0.1 # keep threshold comment\r\nE = A\r\n";
            UniversalProfile before = JsmMergeTestKit.Merge(With(), text).Model;
            UniversalProfile after = before.Clone();
            Settings(after)["DualStageMode"] = "MaySkip";
            Settings(after)["HipFireDelay"] = 225;
            foreach (JsmTrigger side in JsmTriggerProjection.Triggers) Settings(after, side)["DeadZone"] = 0.2;
            JsmPatchSet patch = JsmLinePatcher.Patch(JsmDocument.Parse(text, JsmCommandTable.Default), before, after);
            Assert.AreEqual(0, patch.Diagnostics.Count, string.Join("; ", patch.Diagnostics.Select(d => d.Message)));
            Assert.AreEqual("ZL_MODE   = MAY_SKIP # keep mode comment\r\nTRIGGER_THRESHOLD = 0.2 # keep threshold comment\r\nTRIGGER_SKIP_DELAY = 225\r\nE = A\r\n", patch.Document.Text);
            Equal(after, JsmMergeTestKit.Merge(after, patch.Document.Text).Model);
            UniversalProfile appOnly = after.Clone();
            Settings(appOnly)["ForceHipFireDelay"] = true;
            Assert.AreEqual(patch.Document.Text, JsmLinePatcher.Patch(patch.Document, after, appOnly).Document.Text);
        }

        [TestMethod]
        public void NewTextProfiles_HaveSafeNoFullTriggers_AndSkipModesStartAt150()
        {
            UniversalProfile model = JsmBaseline.CreateNewTextProfile("new");
            foreach (JsmTrigger side in JsmTriggerProjection.Triggers)
            {
                Assert.AreEqual("TriggerButtonAction", (string)Payload(model, side)["ActionMode"]);
                Assert.AreEqual(0.02, (double)Settings(model, side)["DeadZone"]);
            }
            model = JsmMergeTestKit.Merge(model, "ZL_MODE = MAY_SKIP").Model;
            Assert.AreEqual(150, (double)Settings(model)["HipFireDelay"]);
        }
    }
}
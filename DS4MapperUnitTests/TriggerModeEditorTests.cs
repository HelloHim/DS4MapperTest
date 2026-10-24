using DS4MapperTest;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.TriggerActions;
using DS4MapperTest.ViewModels;
using DS4MapperUnitTests.Jsm;

namespace DS4MapperUnitTests
{
    [TestClass]
    public class TriggerModeEditorTests
    {
        [TestMethod]
        public void FlatList_ContainsAllModesWithDescriptions_AndOnlySkipModesShowDelay()
        {
            using Fixture fixture = new Fixture();
            CollectionAssert.AreEqual(new[] { "NO_FULL", "NO_SKIP", "NO_SKIP_EXCLUSIVE", "MAY_SKIP", "MUST_SKIP",
                "MAY_SKIP_R", "MUST_SKIP_R", "X_LT", "X_RT", "Mouse", "No Action" },
                fixture.Item.ModeItems.Select(item => item.DisplayName).ToArray());
            fixture.Item.ConfirmModeChange = message => true;
            foreach (TriggerModeChoice mode in fixture.Item.ModeItems)
            {
                fixture.Item.CurrentMode = mode.ChoiceValue;
                Assert.AreEqual(mode.ChoiceValue, fixture.Item.CurrentMode);
                Assert.AreEqual(mode.Description, fixture.Item.ModeDescription);
                Assert.IsTrue(mode.Description.Length > 20);
                Assert.IsFalse(mode.Description.Contains("JoyShockMapper"));
                bool skip = new[] { "MAY_SKIP", "MUST_SKIP", "MAY_SKIP_R", "MUST_SKIP_R" }.Contains(mode.DisplayName);
                Assert.AreEqual(skip, fixture.Item.ShowSkipDelay, mode.DisplayName);
                Assert.AreEqual((int)mode.ChoiceValue <= 6, fixture.Item.ShowThreshold, mode.DisplayName);
                TriggerActionSelectViewModel older = new TriggerActionSelectViewModel(fixture.Rig.Mapper, fixture.Item.MappedAction);
                older.PrepareView();
                Assert.AreEqual((int)mode.ChoiceValue, older.SelectedIndex);
                Assert.AreEqual(mode.Description, older.ModeDescription);
            }
        }

        [TestMethod]
        public void HairTrigger_DisablesThreshold_ForButtonAndDualStage_WithoutChangingItsValue()
        {
            using Fixture fixture = new Fixture();
            foreach (TriggerBindingMode mode in new[] { TriggerBindingMode.NoFull, TriggerBindingMode.NoSkip })
            {
                fixture.Item.CurrentMode = mode;
                fixture.Item.TriggerThreshold = 0.13;
                Assert.IsTrue(fixture.Item.ThresholdEnabled);
                fixture.Item.HairTrigger = true;
                Assert.IsFalse(fixture.Item.ThresholdEnabled);
                Assert.AreEqual(0.13, fixture.Item.TriggerThreshold);
                Assert.IsTrue(fixture.Item.MappedAction.ChangedProperties.Contains("HairTrigger"));
                fixture.Item.HairTrigger = false;
                Assert.IsTrue(fixture.Item.ThresholdEnabled);
            }
        }

        [TestMethod]
        public void SwitchingAllDualModes_KeepsBothBindingsAndSharedSettings_WithIndependentCopies()
        {
            using Fixture fixture = new Fixture();
            var originalSoft = fixture.Item.ButtonAction.EventButton;
            fixture.Item.HairTrigger = true;
            fixture.Item.TriggerThreshold = 0.25;
            fixture.Item.CurrentMode = TriggerBindingMode.NoSkip;
            Assert.AreNotSame(originalSoft, fixture.Item.DualStageAction.SoftPullActButton);
            Assert.AreEqual(originalSoft.ActionFuncs[0].OutputActions[0].OutputCode,
                fixture.Item.DualStageAction.SoftPullActButton.ActionFuncs[0].OutputActions[0].OutputCode);
            fixture.Item.DualStageAction.FullPullActButton.ActionFuncs.Add(new NormalPressFunc(new OutputActionData(OutputActionData.ActionType.Keyboard, 66)));
            fixture.Item.TriggerSkipDelay = 225;
            fixture.Item.DualAntiDeadZone = 0.2;
            fixture.Item.DualMaxZone = 0.8;
            fixture.Item.ForceHipFireDelay = true;
            fixture.Item.SoftPullHapticsChoice = MapAction.HapticsIntensity.Light;
            fixture.Item.HapticsChoice = MapAction.HapticsIntensity.Heavy;
            foreach (TriggerBindingMode mode in Enum.GetValues<TriggerBindingMode>().Where(TriggerModeOptions.HasFullStage))
            {
                var old = fixture.Item.DualStageAction;
                fixture.Item.CurrentMode = mode;
                var current = fixture.Item.DualStageAction;
                Assert.AreEqual(originalSoft.ActionFuncs[0].OutputActions[0].OutputCode, current.SoftPullActButton.ActionFuncs[0].OutputActions[0].OutputCode);
                Assert.AreEqual(66, current.FullPullActButton.ActionFuncs[0].OutputActions[0].OutputCode);
                if (current != old)
                {
                    Assert.AreNotSame(old.FullPullActButton.ActionFuncs[0], current.FullPullActButton.ActionFuncs[0]);
                    Assert.AreNotSame(old.SoftPullActButton.ActionFuncs[0], current.SoftPullActButton.ActionFuncs[0]);
                }
                Assert.AreEqual(0.25, current.DeadMod.DeadZone);
                Assert.IsTrue(current.HairTrigger);
                Assert.AreEqual(225, current.TriggerSkipDelay);
                Assert.AreEqual(0.2, current.DeadMod.AntiDeadZone);
                Assert.AreEqual(0.8, current.DeadMod.MaxZone);
                Assert.IsTrue(current.ForceHipTime);
                Assert.AreEqual(MapAction.HapticsIntensity.Light, current.SoftPullActionHapticsIntensity);
                Assert.AreEqual(MapAction.HapticsIntensity.Heavy, current.FullPullActionHapticsIntensity);
            }
        }

        [TestMethod]
        public void NoFull_PromptsBeforeRemovingFullBinding_CancelKeepsEverything_ConfirmKeepsSoft()
        {
            using Fixture fixture = new Fixture();
            fixture.Item.CurrentMode = TriggerBindingMode.MaySkip;
            fixture.Item.DualStageAction.FullPullActButton.ActionFuncs.Add(new NormalPressFunc(new OutputActionData(OutputActionData.ActionType.Keyboard, 66)));
            var original = fixture.Item.MappedAction;
            string warning = null;
            fixture.Item.ConfirmModeChange = message => { warning = message; return false; };
            fixture.Item.CurrentMode = TriggerBindingMode.NoFull;
            Assert.AreSame(original, fixture.Item.MappedAction);
            Assert.AreEqual("Changing to NO_FULL removes the full pull bindings. Continue?", warning);
            fixture.Item.ConfirmModeChange = message => true;
            fixture.Item.CurrentMode = TriggerBindingMode.NoFull;
            Assert.IsTrue(fixture.Item.IsButtonMode);
            Assert.AreEqual(1, fixture.Item.ButtonAction.EventButton.ActionFuncs.Count);
            Assert.AreEqual(65, fixture.Item.ButtonAction.EventButton.ActionFuncs[0].OutputActions[0].OutputCode);
        }

        [TestMethod]
        public void TranslateChoices_SetTheOutputSide_AndKeepTheTranslateZones()
        {
            using Fixture fixture = new Fixture();
            fixture.Item.ConfirmModeChange = message => true;
            fixture.Item.CurrentMode = TriggerBindingMode.XLeft;
            Assert.AreEqual(JoypadActionCodes.X360_LT, fixture.Item.OutputTrigger);
            fixture.Item.TranslateDeadZone = 0.15;
            fixture.Item.TranslateAntiDeadZone = 0.2;
            fixture.Item.TranslateMaxZone = 0.9;
            fixture.Item.CurrentMode = TriggerBindingMode.XRight;
            Assert.AreEqual(JoypadActionCodes.X360_RT, fixture.Item.OutputTrigger);
            Assert.AreEqual("Virtual right trigger", fixture.Item.OutputTriggerCaption);
            Assert.AreEqual(0.15, fixture.Item.TranslateDeadZone);
            Assert.AreEqual(0.2, fixture.Item.TranslateAntiDeadZone);
            Assert.AreEqual(0.9, fixture.Item.TranslateMaxZone);
        }

        private sealed class Fixture : IDisposable
        {
            public JsmRig Rig { get; } = JsmRig.FromText("ZL = A\nZR = B");
            public TriggerKeybindItem Item { get; }
            public Fixture()
            {
                ProfileEditorTestViewModel editor = new ProfileEditorTestViewModel(Rig.Mapper,
                    new ProfileEntity(string.Empty, "trigger test", InputDeviceType.None), Rig.Mapper.ActionProfile);
                editor.Test();
                Item = editor.TriggerKeybinds.Single(item => item.MappedAction.TriggerDef.trigCode == TriggerActionCodes.LeftTrigger);
            }
            public void Dispose() => Rig.Mapper.Stop(finalSync: false);
        }
    }
}
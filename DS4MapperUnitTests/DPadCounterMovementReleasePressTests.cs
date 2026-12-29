using System.Reflection;
using DS4MapperTest;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.DPadActions;
using DS4MapperTest.MapperUtil;
using Newtonsoft.Json;

namespace DS4MapperUnitTests
{
    [TestClass]
    public class DPadCounterMovementReleasePressTests
    {
        private const uint VK_A = 0x41;
        private const uint VK_D = 0x44;
        private const uint VK_LEFT = 0x25;
        private const uint VK_RIGHT = 0x27;

        private sealed class NoOpVirtualKBM : VirtualKBMBase
        {
            public override bool Connect() => true;
            public override bool Disconnect() => true;
            public override void MoveRelativeMouse(int x, int y) { }
            public override void MoveAbsoluteMouse(double x, double y) { }
            public override void PerformMouseWheelEvent(int vertical, int horizontal) { }
            public override void PerformMouseButtonEvent(uint mouseButton) { }
            public override void PerformMouseButtonPress(uint mouseButton) { }
            public override void PerformMouseButtonRelease(uint mouseButton) { }
            public override void PerformKeyPress(uint key) { }
            public override void PerformKeyPressAlt(uint key) { }
            public override void PerformKeyRelease(uint key) { }
            public override void PerformKeyReleaseAlt(uint key) { }
            public override string GetDisplayName() => "NoOp";
            public override string GetIdentifier() => "noop";
            public override string GetFullDisplayName() => "NoOp";
        }

        private TestMapper mapper;

        [TestInitialize]
        public void TestInitialize()
        {
            TestMapper.KeyReferenceCountDict.Clear();
            ProfileSerializer.EventInputMapper = new SendInputMapping();
            mapper = new TestMapper(new Profile());
            typeof(Mapper).GetField("eventInputHandler", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(mapper, new NoOpVirtualKBM());
        }

        private static ButtonAction Key(VirtualKeys key)
        {
            ButtonAction button = new ButtonAction();
            button.ActionFuncs.Add(new NormalPressFunc(new OutputActionData(
                OutputActionData.ActionType.Keyboard, (int)key,
                (int)ProfileSerializer.EventInputMapper.GetRealEventKey((uint)key))));
            return button;
        }

        private static DPadAction CreateAction(bool arrows = false)
        {
            DPadAction action = new DPadAction();
            action.EventCodes4[(int)DpadDirections.Left] = Key(VirtualKeys.A);
            action.EventCodes4[(int)DpadDirections.Right] = Key(VirtualKeys.D);
            action.CounterMovementReleasePress.Enabled = true;
            action.UseArrowKeysForCounterMovementPresses = arrows;
            return action;
        }

        private void Report(DPadAction action, DpadDirections direction)
        {
            action.Prepare(mapper, direction);
            if (action.active) action.Event(mapper);
            mapper.SyncKeyboard();
        }

        private static bool KeyDown(uint vk) => TestMapper.KeyReferenceCountDict.ContainsKey(vk);

        [TestMethod]
        public void Release_PressesOppositeDirectionThenLetsGo()
        {
            DPadAction action = CreateAction();
            Report(action, DpadDirections.Left);
            Assert.IsTrue(KeyDown(VK_A));

            Report(action, DpadDirections.Centered);
            Assert.IsFalse(KeyDown(VK_A));
            Assert.IsTrue(KeyDown(VK_D));
            Assert.IsTrue(action.CounterPressActive);

            // TestMapper reports one second per report, so the press window has passed.
            Report(action, DpadDirections.Centered);
            Assert.IsFalse(KeyDown(VK_D));
            Assert.IsFalse(action.active);
        }

        [TestMethod]
        public void Disabled_DoesNotPressOpposite()
        {
            DPadAction action = CreateAction();
            action.CounterMovementReleasePress.Enabled = false;

            Report(action, DpadDirections.Left);
            Report(action, DpadDirections.Centered);

            Assert.IsFalse(KeyDown(VK_D));
        }

        [TestMethod]
        public void ArrowKeys_ReplaceTheNormalBindAndReleaseWhenRealInputTakesOver()
        {
            DPadAction action = CreateAction(arrows: true);
            Report(action, DpadDirections.Left);
            Report(action, DpadDirections.Centered);
            Assert.IsTrue(KeyDown(VK_RIGHT));
            Assert.IsFalse(KeyDown(VK_D));

            Report(action, DpadDirections.Right);
            Report(action, DpadDirections.Right);
            Assert.IsFalse(KeyDown(VK_RIGHT));
            Assert.IsTrue(KeyDown(VK_D));
            Assert.IsFalse(KeyDown(VK_LEFT));
        }

        [TestMethod]
        public void ChildLayerCopy_KeepsSettings()
        {
            DPadAction parent = CreateAction(arrows: true);
            DPadAction child = (DPadAction)parent.DuplicateAction();

            Assert.IsTrue(child.CounterMovementReleasePress.Enabled);
            Assert.IsTrue(child.UseArrowKeysForCounterMovementPresses);
        }

        [TestMethod]
        public void Settings_SurviveSaveAndLoad()
        {
            DPadAction action = CreateAction(arrows: true);
            action.ChangedProperties.Add(DPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_ENABLED);
            action.ChangedProperties.Add(DPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_USE_ARROW_KEYS);

            string json = JsonConvert.SerializeObject(
                new DpadActionSerializer.DpadPadActionSettings(action));
            DPadAction loaded = new DPadAction();
            JsonConvert.PopulateObject(json, new DpadActionSerializer.DpadPadActionSettings(loaded));

            Assert.IsTrue(loaded.CounterMovementReleasePress.Enabled);
            Assert.IsTrue(loaded.UseArrowKeysForCounterMovementPresses);
        }
    }
}

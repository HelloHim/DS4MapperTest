using System.Collections.Generic;
using System.Threading;
using Newtonsoft.Json;
using DS4MapperTest;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.MapperUtil;

namespace DS4MapperUnitTests
{
    [TestClass]
    public class InterruptablePressTests
    {
        [TestMethod]
        public void ShortPress_FiresRegularTapAfterDoubleWindow()
        {
            OutputActionData output = new OutputActionData(OutputActionData.ActionType.Keyboard, 0x5A);
            ButtonAction action = new ButtonAction(new NormalPressFunc(output));
            action.ActionFuncs.Add(new DoublePressFunc { DurationMs = 25 });
            TestMapper mapper = new TestMapper();

            action.Prepare(mapper, true);
            action.Event(mapper);
            action.Prepare(mapper, false);
            action.Event(mapper);
            Assert.IsTrue(action.active, "The button must remain active while its regular tap is deferred.");
            Thread.Sleep(35);
            action.Event(mapper);

            Assert.IsTrue(output.activatedEvent, "The delayed regular press should be down after the double window.");
        }

        private static (ButtonAction action, OutputActionData output) CreateRegularWithOthers(
            bool interruptable, int holdMs, int doubleMs)
        {
            OutputActionData output = new OutputActionData(OutputActionData.ActionType.Keyboard, 0x5A);
            NormalPressFunc regular = new NormalPressFunc(output) { Interruptable = interruptable };
            ButtonAction action = new ButtonAction(regular);
            if (holdMs > 0) action.ActionFuncs.Add(new HoldPressFunc { DurationMs = holdMs });
            if (doubleMs > 0) action.ActionFuncs.Add(new DoublePressFunc { DurationMs = doubleMs });
            return (action, output);
        }

        private static void Press(ButtonAction action, TestMapper mapper)
        {
            action.Prepare(mapper, true);
            action.Event(mapper);
        }

        [TestMethod]
        public void InterruptableDefaultsToOnForTheRegularPress()
        {
            Assert.IsTrue(new NormalPressFunc().Interruptable);
        }

        [TestMethod]
        public void InterruptableOn_RegularPressWaitsWhenHoldIsBound()
        {
            var (action, output) = CreateRegularWithOthers(true, holdMs: 150, doubleMs: 0);

            Press(action, new TestMapper());

            Assert.IsFalse(output.activatedEvent, "The regular press must wait for the hold window.");
        }

        [TestMethod]
        public void InterruptableOff_RegularPressFiresImmediatelyEvenWithHoldAndDoublePressBound()
        {
            var (action, output) = CreateRegularWithOthers(false, holdMs: 150, doubleMs: 150);

            Press(action, new TestMapper());

            Assert.IsTrue(output.activatedEvent, "With Interruptable off the regular press never waits.");
        }

        [TestMethod]
        public void InterruptableOn_RegularPressFiresImmediatelyWhenNothingElseIsBound()
        {
            var (action, output) = CreateRegularWithOthers(true, holdMs: 0, doubleMs: 0);

            Press(action, new TestMapper());

            Assert.IsTrue(output.activatedEvent);
        }

        [TestMethod]
        public void InterruptableOn_WaitCoversTheLongestOfHoldAndDoublePressTimes()
        {
            var (action, output) = CreateRegularWithOthers(true, holdMs: 400, doubleMs: 60);
            TestMapper mapper = new();

            Press(action, mapper);
            Thread.Sleep(150);
            action.Event(mapper);
            Assert.IsFalse(output.activatedEvent,
                "The 60 ms double press window has passed, but the 400 ms hold window has not.");

            // Released before the hold fires: the regular tap goes out once the longest window ends.
            action.Prepare(mapper, false);
            action.Event(mapper);
            Thread.Sleep(300);
            action.Event(mapper);
            Assert.IsTrue(output.activatedEvent, "Both windows have passed, so the regular press fires.");
        }

        [TestMethod]
        public void InterruptableOn_HeldPastHoldTimeCancelsTheRegularPress()
        {
            OutputActionData regularOutput = new OutputActionData(OutputActionData.ActionType.Keyboard, 0x5A);
            OutputActionData holdOutput = new OutputActionData(OutputActionData.ActionType.Keyboard, 0x58);
            HoldPressFunc hold = new HoldPressFunc { DurationMs = 60 };
            hold.OutputActions.Add(holdOutput);
            ButtonAction action = new ButtonAction(new NormalPressFunc(regularOutput));
            action.ActionFuncs.Add(hold);
            TestMapper mapper = new();

            Press(action, mapper);
            Thread.Sleep(120);
            action.Event(mapper);
            action.Event(mapper);

            Assert.IsTrue(holdOutput.activatedEvent, "The hold press should have won.");
            Assert.IsFalse(regularOutput.activatedEvent, "The regular press must not fire when the hold wins.");
        }

        [TestMethod]
        public void RegularPressInterruptableOnlyWritesToTheProfileWhenOff()
        {
            NormalPressFuncSerializer on = new(new NormalPressFunc(
                new OutputActionData(OutputActionData.ActionType.Keyboard, 0x5A)));
            Assert.IsFalse(JsonConvert.SerializeObject(on).Contains("Interruptable"));

            NormalPressFuncSerializer off = new(new NormalPressFunc(
                new OutputActionData(OutputActionData.ActionType.Keyboard, 0x5A)) { Interruptable = false });
            StringAssert.Contains(JsonConvert.SerializeObject(off), "\"Interruptable\":false");
        }

        [TestMethod]
        public void RegularPressInterruptableLoadsFromJson()
        {
            ActionFunc loaded = LoadFunc("NormalPress", "{\"Interruptable\":false}");

            Assert.IsFalse(((NormalPressFunc)loaded).Interruptable);
        }

        [TestMethod]
        public void HoldAndDoublePressNoLongerWriteInterruptable()
        {
            HoldPressFuncSerializer hold = new(new HoldPressFunc { DurationMs = 200 });
            DoublePressFuncSerializer doublePress = new(new DoublePressFunc { DurationMs = 200 });

            Assert.IsFalse(JsonConvert.SerializeObject(hold).Contains("Interruptable"));
            Assert.IsFalse(JsonConvert.SerializeObject(doublePress).Contains("Interruptable"));
        }

        private static ActionFunc LoadFunc(string type, string settings)
        {
            string json = "{\"Type\":\"" + type + "\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"A\"}]," +
                "\"Settings\":" + settings + "}";
            ActionFuncSerializer loaded = JsonConvert.DeserializeObject<ActionFuncSerializer>(json);
            loaded.PopulateFunc();
            return loaded.ActionFunc;
        }

        [TestMethod]
        public void LegacyProfile_AllActivatorsNonInterruptable_TurnsOffTheRegularPress()
        {
            NormalPressFunc regular = new();
            List<ActionFunc> funcs = new()
            {
                regular,
                LoadFunc("HoldPress", "{\"Interruptable\":false}"),
                LoadFunc("DoublePress", "{\"Interruptable\":false}"),
            };

            ButtonAction.MigrateLegacyInterruptable(funcs);

            Assert.IsFalse(regular.Interruptable);
        }

        [TestMethod]
        public void LegacyProfile_MixedActivators_KeepTheRegularPressWaiting()
        {
            NormalPressFunc regular = new();
            List<ActionFunc> funcs = new()
            {
                regular,
                LoadFunc("HoldPress", "{\"Interruptable\":false}"),
                LoadFunc("DoublePress", "{}"),
            };

            ButtonAction.MigrateLegacyInterruptable(funcs);

            Assert.IsTrue(regular.Interruptable);
        }

        [TestMethod]
        public void LegacyProfile_InterruptableTrueChangesNothing()
        {
            NormalPressFunc regular = new();
            List<ActionFunc> funcs = new()
            {
                regular,
                LoadFunc("HoldPress", "{\"Interruptable\":true}"),
            };

            ButtonAction.MigrateLegacyInterruptable(funcs);

            Assert.IsTrue(regular.Interruptable);
        }
    }
}

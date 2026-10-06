using DS4MapperTest.ActionUtil;
using DS4MapperTest.MapperUtil;

namespace DS4MapperUnitTests
{
    // Layers and the editor copy funcs with ActionFuncCopyFactory (a layer's
    // button that is not overridden runs copies of the parent's funcs). A copy
    // must carry every setting of the func and of its outputs.
    [TestClass]
    public class ActionFuncCopyTests
    {
        private static string CopyDifference(ActionFuncSettingsCases.Case testCase)
        {
            ActionFunc original = ActionFuncSettingsCases.LoadFunc(testCase.Payload);
            ActionFunc copy = ActionFuncCopyFactory.CopyFunc(original);
            if (copy == null) return "no copy (" + original.GetType().Name + " is not handled by ActionFuncCopyFactory)";
            if (copy.GetType() != original.GetType()) return "copied as " + copy.GetType().Name;
            if (copy.OutputActions.Any(output => original.OutputActions.Contains(output))) return "the copy shares output objects with the original";
            return ActionFuncSettingsCases.Differences(ActionFuncSettingsCases.Describe(original), ActionFuncSettingsCases.Describe(copy));
        }

        [TestMethod]
        public void EverySettingsKeyOfEveryFunc_SurvivesACopy()
        {
            List<string> failures = new List<string>();
            foreach (ActionFuncSettingsCases.Case testCase in ActionFuncSettingsCases.FuncCases())
            {
                string difference = CopyDifference(testCase);
                if (difference != null) failures.Add(testCase + ": " + difference);
            }

            Assert.AreEqual(0, failures.Count, failures.Count + " lost: " + string.Join(" || ", failures));
        }

        [TestMethod]
        public void EverySettingOfEveryOutput_SurvivesACopy()
        {
            List<string> failures = new List<string>();
            foreach (ActionFuncSettingsCases.Case testCase in ActionFuncSettingsCases.OutputCases())
            {
                string difference = CopyDifference(testCase);
                if (difference != null) failures.Add(testCase + ": " + difference);
            }

            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures));
        }

        // The settings reported missing from copies, by name, built in code
        // rather than loaded, so the copy constructors are tested directly too.
        [TestMethod]
        public void ToggleAndTurbo_SurviveTheCopyConstructors()
        {
            NormalPressFunc press = new NormalPressFunc { TurboEnabled = true, TurboDurationMs = 70, FireDelayMs = 12, Interruptable = false, toggleEnabled = true };
            NormalPressFunc pressCopy = new NormalPressFunc(press);
            Assert.IsTrue(pressCopy.toggleEnabled);
            Assert.IsTrue(pressCopy.TurboEnabled);
            Assert.AreEqual(70, pressCopy.TurboDurationMs);
            Assert.AreEqual(12, pressCopy.FireDelayMs);
            Assert.IsFalse(pressCopy.Interruptable);

            HoldPressFunc hold = new HoldPressFunc { DurationMs = 200, TurboEnabled = true, TurboDurationMs = 60, toggleEnabled = true, LegacyNonInterruptable = true };
            HoldPressFunc holdCopy = new HoldPressFunc(hold);
            Assert.IsTrue(holdCopy.toggleEnabled);
            Assert.IsTrue(holdCopy.TurboEnabled);
            Assert.AreEqual(60, holdCopy.TurboDurationMs);
            Assert.AreEqual(200, holdCopy.DurationMs);
            Assert.IsTrue(holdCopy.LegacyNonInterruptable);

            StartPressFunc start = new StartPressFunc { DurationMs = 40, toggleEnabled = true };
            StartPressFunc startCopy = new StartPressFunc(start);
            Assert.IsTrue(startCopy.toggleEnabled);
            Assert.AreEqual(40, startCopy.DurationMs);

            AnalogFunc analog = new AnalogFunc { MinOutput = 0.1, MaxOutput = 0.6, OutputAxis = JoypadActionCodes.Axis2 };
            AnalogFunc analogCopy = (AnalogFunc)ActionFuncCopyFactory.CopyFunc(analog);
            Assert.AreEqual(0.1, analogCopy.MinOutput);
            Assert.AreEqual(0.6, analogCopy.MaxOutput);
            Assert.AreEqual(JoypadActionCodes.Axis2, analogCopy.OutputAxis);
        }
    }
}

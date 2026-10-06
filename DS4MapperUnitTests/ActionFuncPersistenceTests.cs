using DS4MapperTest.ActionUtil;
using DS4MapperTest.MapperUtil;
using DS4MapperUnitTests.Jsm;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests
{
    // A func or output loaded from a profile, saved and loaded again, must
    // have exactly the settings it had after the first load.
    [TestClass]
    public class ActionFuncPersistenceTests
    {
        private static string SaveLoadDifference(JObject payload)
        {
            SortedDictionary<string, string> loaded = ActionFuncSettingsCases.Describe(ActionFuncSettingsCases.LoadFunc(payload));
            SortedDictionary<string, string> reloaded = ActionFuncSettingsCases.Describe(ActionFuncSettingsCases.SaveAndReloadFunc(payload));
            return ActionFuncSettingsCases.Differences(loaded, reloaded);
        }

        [TestMethod]
        public void EverySettingsKeyOfEveryFunc_SurvivesSaveAndLoad()
        {
            List<string> failures = new List<string>();
            int count = 0;
            foreach (ActionFuncSettingsCases.Case testCase in ActionFuncSettingsCases.FuncCases())
            {
                count++;
                string difference = SaveLoadDifference(testCase.Payload);
                if (difference != null) failures.Add(testCase + ": " + difference);
            }

            Assert.IsTrue(count >= 140, "cases: " + count);
            Assert.AreEqual(0, failures.Count, failures.Count + " lost: " + string.Join(" || ", failures));
        }

        // Losses found while fixing the reported ones and left for a separate
        // fix: the writer never writes a SwitchActionLayer's ChangeCondition. When
        // that is fixed this list fails and the case moves to the test above.
        private static readonly string[] KnownLosses =
        {
            "{\"Type\":\"SwitchActionLayer\",\"Layer\":3,\"Settings\":{\"ChangeCondition\":\"Released\"}}",
        };

        [TestMethod]
        public void EverySettingOfEveryOutput_SurvivesSaveAndLoad()
        {
            List<string> failures = new List<string>();
            foreach (ActionFuncSettingsCases.Case testCase in ActionFuncSettingsCases.OutputCases().Where(c => !KnownLosses.Contains(c.Label)))
            {
                string difference = SaveLoadDifference(testCase.Payload);
                if (difference != null) failures.Add(testCase + ": " + difference);
            }

            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures));
        }

        [TestMethod]
        public void KnownLosses_AreStillLost()
        {
            foreach (ActionFuncSettingsCases.Case testCase in ActionFuncSettingsCases.OutputCases().Where(c => KnownLosses.Contains(c.Label)))
            {
                Assert.IsNotNull(SaveLoadDifference(testCase.Payload), testCase + " is no longer lost: move it out of KnownLosses");
            }

            Assert.AreEqual(KnownLosses.Length, ActionFuncSettingsCases.OutputCases().Count(c => KnownLosses.Contains(c.Label)));
        }

        // The cases reported by the Step 5a spikes, by name.
        [TestMethod]
        [DataRow("{\"Type\":\"HoldPress\",\"OutputActions\":[],\"Settings\":{\"HoldTime\":30}}")]
        [DataRow("{\"Type\":\"DoublePress\",\"OutputActions\":[],\"Settings\":{\"DurationMs\":0}}")]
        [DataRow("{\"Type\":\"StartPress\",\"OutputActions\":[],\"Settings\":{\"DurationMs\":0}}")]
        [DataRow("{\"Type\":\"Analog\",\"OutputActions\":[],\"Settings\":{\"MinOutput\":0.1,\"MaxOutput\":0.6,\"OutputAxis\":\"Axis2\"}}")]
        [DataRow("{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"CameraTurn\",\"Angle\":90,\"Duration\":50,\"Counts360\":1000}]}")]
        public void ReportedLosses_AreFixed(string func)
        {
            JObject payload = new JObject { ["Id"] = 0, ["ActionMode"] = "ButtonAction", ["Functions"] = new JArray { JObject.Parse(func) } };
            Assert.IsNull(SaveLoadDifference(payload));
        }

        [TestMethod]
        public void TheValues_ComeBackAsWritten()
        {
            Assert.AreEqual(30, ((HoldPressFunc)Reload("{\"Type\":\"HoldPress\",\"OutputActions\":[],\"Settings\":{\"HoldTime\":30}}")).DurationMs);
            Assert.AreEqual(0, ((DoublePressFunc)Reload("{\"Type\":\"DoublePress\",\"OutputActions\":[],\"Settings\":{\"DurationMs\":0}}")).DurationMs);
            Assert.AreEqual(0, ((StartPressFunc)Reload("{\"Type\":\"StartPress\",\"OutputActions\":[],\"Settings\":{\"DurationMs\":0}}")).DurationMs);
            AnalogFunc analog = (AnalogFunc)Reload("{\"Type\":\"Analog\",\"OutputActions\":[],\"Settings\":{\"MinOutput\":0.1,\"MaxOutput\":0.6,\"OutputAxis\":\"Axis2\"}}");
            Assert.AreEqual(0.1, analog.MinOutput);
            Assert.AreEqual(0.6, analog.MaxOutput);
            Assert.AreEqual(JoypadActionCodes.Axis2, analog.OutputAxis);
            Assert.AreEqual(1000.0, Reload("{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"CameraTurn\",\"Angle\":90,\"Duration\":50,\"Counts360\":1000}]}")
                .OutputActions.Single().cameraTurnCounts360);
        }

        private static ActionFunc Reload(string func)
        {
            JObject payload = new JObject { ["Id"] = 0, ["ActionMode"] = "ButtonAction", ["Functions"] = new JArray { JObject.Parse(func) } };
            return ActionFuncSettingsCases.SaveAndReloadFunc(payload);
        }
    }
}

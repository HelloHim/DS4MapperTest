using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Projection;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmTimingConsensusTests
    {
        private static JObject Hold(int ms) => P(F("HoldPress", K("E"), "{\"HoldTime\":" + ms + "}"));
        private static JObject Tap(int ms) => P(F("Release", K("R"), "{\"MaxHoldTimeEnabled\":true,\"MaxHoldTimeMs\":" + ms + ",\"DelayDuration\":40}"));
        private static JObject Double(int ms) => P(F("DoublePress", K("X"), "{\"DurationMs\":" + ms + "}"));

        [TestMethod]
        public void TheDefaults_LiveInOnePlace_AndMatchTheCommandTable()
        {
            JsmTimingSettings defaults = JsmTimingSettings.JsmDefaults;
            Assert.AreEqual(new JsmTimingSettings(150, 80, 50, 150), defaults);
            Assert.AreEqual(defaults.HoldPressTimeMs.ToString(), Default("HOLD_PRESS_TIME"));
            Assert.AreEqual(defaults.TurboPeriodMs.ToString(), Default("TURBO_PERIOD"));
            Assert.AreEqual(defaults.SimPressWindowMs.ToString(), Default("SIM_PRESS_WINDOW"));
            Assert.AreEqual(defaults.DblPressWindowMs.ToString(), Default("DBL_PRESS_WINDOW"));
        }

        private static string Default(string name)
        {
            Assert.IsTrue(JsmCommandTable.Default.TryGet(name, out JsmCommand command), name);
            return command.Info.DefaultText;
        }

        [TestMethod]
        public void NoFuncs_GivesJsmDefaults()
        {
            JsmTimingConsensus consensus = JsmTimingConsensus.Compute(new[] { P(F("NormalPress", K("A"))) });
            Assert.AreEqual(JsmTimingSettings.JsmDefaults, consensus.Settings);
        }

        // JoyShockMapper rejects HOLD_PRESS_TIME at or below SIM_PRESS_WINDOW (filterHoldPressDelay), so
        // such a time never wins, and the funcs that use it read UiOnly.
        [TestMethod]
        public void AHoldTimeJsmRejects_NeverWins()
        {
            JsmTimingConsensus consensus = JsmTimingConsensus.Compute(new[] { Hold(25), Hold(25), Hold(50), Hold(200) });
            Assert.AreEqual(200, consensus.Settings.HoldPressTimeMs);
            Assert.AreEqual(2, consensus.HoldPressTimeVotes[25], "the votes are still counted");
            Assert.AreEqual(150, JsmTimingConsensus.Compute(new[] { Hold(25) }).Settings.HoldPressTimeMs);
            Assert.AreEqual(JsmReadKind.UiOnly, JsmButtonSlot.Split(Hold(25), consensus.Settings).Read.Kind);
        }

        [TestMethod]
        public void Majority_Wins_AndTapsVoteForHoldPressTime()
        {
            JsmTimingConsensus consensus = JsmTimingConsensus.Compute(new[] { Hold(200), Tap(200), Hold(150), Double(120), Double(120), Double(300) });
            Assert.AreEqual(200, consensus.Settings.HoldPressTimeMs);
            Assert.AreEqual(120, consensus.Settings.DblPressWindowMs);
            Assert.AreEqual(2, consensus.HoldPressTimeVotes[200]);
        }

        [TestMethod]
        public void Tie_TakesTheSmallest()
        {
            Assert.AreEqual(150, JsmTimingConsensus.Compute(new[] { Hold(200), Hold(150) }).Settings.HoldPressTimeMs);
        }

        [TestMethod]
        public void OnlyFuncsExactApartFromTheTime_Vote()
        {
            // A hold with turbo has no JSM form now (K+ is the regular press with turbo): it does not vote.
            // Regular presses with turbo vote for TURBO_PERIOD.
            JObject toggledTurbo = P(F("HoldPress", K("E"), "{\"HoldTime\":400,\"Toggle\":true,\"TurboEnabled\":true,\"TurboDurationMs\":90}"));
            JObject toggled = P(F("HoldPress", K("E"), "{\"HoldTime\":300,\"Toggle\":true}"));
            JObject turbo = P(F("HoldPress", K("E"), "{\"HoldTime\":300,\"TurboEnabled\":true,\"TurboDurationMs\":60}"));
            JObject pressTurbo = P(F("NormalPress", K("E"), "{\"TurboEnabled\":true,\"TurboDurationMs\":60}"));
            JsmTimingConsensus consensus = JsmTimingConsensus.Compute(new[] { toggledTurbo, toggledTurbo, toggledTurbo, toggledTurbo, toggled, toggled, turbo, turbo, pressTurbo, pressTurbo, Hold(200) });
            Assert.AreEqual(300, consensus.Settings.HoldPressTimeMs);
            Assert.AreEqual(60, consensus.Settings.TurboPeriodMs);

            JObject sim = P(F("SimultaneousPress", K("Q"), "{\"Trigger\":\"BtnEast\",\"SimultaneousPressTimeMs\":70}"));
            Assert.AreEqual(70, JsmTimingConsensus.Compute(new[] { sim }).Settings.SimPressWindowMs);

            // A double press votes for both its times: its window and its First Press Limit.
            JObject dbl = P(F("DoublePress", K("X"), "{\"DurationMs\":300,\"FirstPressLimitMs\":200}"));
            JsmTimingSettings both = JsmTimingConsensus.Compute(new[] { dbl }).Settings;
            Assert.AreEqual(300, both.DblPressWindowMs);
            Assert.AreEqual(200, both.HoldPressTimeMs);
        }

        [TestMethod]
        public void ADeviatingFunc_MakesOnlyItsBindingUiOnly_AndKeepsItsTime()
        {
            JObject odd = P(F("NormalPress", K("A"), "{\"Interruptable\":false}"), F("HoldPress", K("E"), "{\"HoldTime\":300}"));
            JObject[] layer = { Hold(200), Hold(200), odd };
            JsmTimingSettings consensus = JsmTimingConsensus.Compute(layer).Settings;
            Assert.AreEqual(200, consensus.HoldPressTimeMs);

            Assert.AreEqual(JsmReadKind.Exact, JsmButtonSlot.Split(layer[0], consensus).Read.Kind);
            JsmButtonSplit split = JsmButtonSlot.Split(odd, consensus);
            Assert.AreEqual(JsmReadKind.UiOnly, split.Read.Kind);
            JsmFuncRead press = split.Funcs.Single(func => func.Role?.Kind == JsmFuncKind.Press);
            JsmFuncRead hold = split.Funcs.Single(func => func.Role?.Kind == JsmFuncKind.Hold);
            Assert.AreEqual(JsmReadKind.Exact, press.Kind, "the binding's other funcs are fine");
            Assert.AreEqual(JsmReadKind.UiOnly, hold.Kind);
            StringAssert.Contains(hold.Reasons.Single().Reason, "hold time 300 ms differs from HOLD_PRESS_TIME 200");
            Assert.IsTrue(JToken.DeepEquals(odd, JsmButtonSlot.Join(split.Value, split.Residue, consensus)), "its own time is kept");
        }
    }
}

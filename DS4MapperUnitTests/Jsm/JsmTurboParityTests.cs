using DS4MapperTest.Universal;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;

namespace DS4MapperUnitTests.Jsm
{
    // Turbo (K+, !K+, ^K+) is an INTENDED DIFFERENCE from JoyShockMapper (docs: jsm-compatibility). JSM waits
    // HOLD_PRESS_TIME, then lifts the key for 40 ms every TURBO_PERIOD. The app starts at the press: the key
    // is down for TURBO_PERIOD ms, up for TURBO_PERIOD ms, and so on, and goes up the moment the button is
    // released. !K+ taps for 40 ms at the start of each period. The Hold Press func keeps JSM's own turbo
    // (UiHoldTurbo_RepeatTimeIsThePeriod), but it no longer has a JSM text form.
    [TestClass]
    public class JsmTurboParityTests
    {
        private const UniversalInputId S = UniversalInputId.FaceButtonSouth;

        private static string App(string text, int endMs, int dtMs, params (string, int, int)[] presses)
        {
            return JsmRig.FromText(text).Run(endMs, dtMs, presses.Select(press => (S, press.Item2, press.Item3)).ToArray()).Describe();
        }

        // The events of a timeline as (down time, up time) pairs of one key, for phase checks.
        private static List<(int Down, int Up)> Pulses(string timeline, string key)
        {
            List<(int, int)> result = new List<(int, int)>();
            int down = -1;
            foreach (string part in timeline.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] pieces = part.Split(' ');
                if (pieces[0] != key) continue;
                string[] at = pieces[1].Split('@');
                int time = int.Parse(at[1]);
                if (at[0] == "down") down = time;
                else result.Add((down, time));
            }

            return result;
        }

        [TestMethod]
        public void Turbo_StartsAtThePress_AndEveryPhaseIsTheTurboTime()
        {
            // JSM would send nothing before 201 ms (the hold time) and lift for only 40 ms of each 80.
            List<(int Down, int Up)> pulses = Pulses(App("S = SPACE+", 700, 1, ("S", 10, 610)), "Space");
            Assert.IsTrue(pulses.Count >= 4, "pulses: " + pulses.Count);
            Assert.IsTrue(pulses[0].Down <= 12, "starts at the press, not after the hold time: " + pulses[0].Down);
            foreach ((int down, int up) in pulses.Take(pulses.Count - 1))
            {
                Assert.IsTrue(Math.Abs((up - down) - 80) <= 2, "down phase " + (up - down));
            }

            for (int i = 1; i < pulses.Count; i++)
            {
                Assert.IsTrue(Math.Abs((pulses[i].Down - pulses[i - 1].Up) - 80) <= 2, "up phase " + (pulses[i].Down - pulses[i - 1].Up));
            }
        }

        [TestMethod]
        public void Turbo_FollowsTurboPeriod_AsThePhaseLength()
        {
            foreach (int period in new[] { 50, 120, 200 })
            {
                List<(int Down, int Up)> pulses = Pulses(App("TURBO_PERIOD = " + period + "\nS = SPACE+", 1500, 1, ("S", 10, 1210)), "Space");
                Assert.IsTrue(pulses.Count >= 3, "TURBO_PERIOD " + period);
                Assert.IsTrue(Math.Abs((pulses[0].Up - pulses[0].Down) - period) <= 2, "TURBO_PERIOD " + period + ": down " + (pulses[0].Up - pulses[0].Down));
                Assert.IsTrue(Math.Abs((pulses[1].Down - pulses[0].Up) - period) <= 2, "TURBO_PERIOD " + period + ": up " + (pulses[1].Down - pulses[0].Up));
            }
        }

        // A release in the down phase lets go at the release; a release in the up phase has nothing left to release.
        [TestMethod]
        public void Turbo_LetsGoTheMomentTheButtonIsReleased()
        {
            List<(int Down, int Up)> inDown = Pulses(App("S = SPACE+", 500, 1, ("S", 10, 50)), "Space");
            Assert.AreEqual(1, inDown.Count);
            Assert.IsTrue(Math.Abs(inDown[0].Up - 50) <= 2, "up at " + inDown[0].Up);

            string inUp = App("S = SPACE+", 500, 1, ("S", 10, 120));
            Assert.IsFalse(inUp.Contains("down@170"), "no press after the release: " + inUp);
            Assert.IsTrue(inUp.EndsWith("up@90"), inUp);
        }

        [TestMethod]
        public void ToggleTurbo_DoesNotLatch_AndLetsGoOnRelease()
        {
            string timeline = App("S = ^SPACE+", 700, 1, ("S", 10, 230), ("S", 400, 420));
            List<(int Down, int Up)> pulses = Pulses(timeline, "Space");
            Assert.IsTrue(pulses.Count >= 2, timeline);
            Assert.IsTrue(pulses.All(pulse => pulse.Up > pulse.Down), "every down has an up: " + timeline);
            Assert.IsTrue(pulses.Last().Up <= 425, "nothing is left held after the release: " + timeline);
            Assert.IsFalse(pulses.Any(pulse => pulse.Down > 230 && pulse.Down < 400), "no turbo between the presses: " + timeline);
        }

        [TestMethod]
        public void InstantTurbo_TapsFor40MsAtTheStartOfEveryPeriod()
        {
            List<(int Down, int Up)> pulses = Pulses(App("S = !SPACE+", 600, 1, ("S", 10, 450)), "Space");
            Assert.IsTrue(pulses.Count >= 4, "pulses: " + pulses.Count);
            Assert.IsTrue(pulses[0].Down <= 12, "starts at the press");
            foreach ((int down, int up) in pulses.Take(pulses.Count - 1))
            {
                Assert.IsTrue(Math.Abs((up - down) - 40) <= 2, "tap " + (up - down));
            }

            for (int i = 1; i < pulses.Count; i++)
            {
                Assert.IsTrue(Math.Abs((pulses[i].Down - pulses[i - 1].Down) - 80) <= 2, "period " + (pulses[i].Down - pulses[i - 1].Down));
            }
        }

        [TestMethod]
        public void InstantTapOnHold_OneShortTapAfterTheHoldTime()
        {
            // "S = !SPACE_": nothing at the press; at HOLD_PRESS_TIME one 40 ms tap, even if the button stays down.
            List<(int Down, int Up)> pulses = Pulses(App("S = !SPACE_", 800, 1, ("S", 10, 700)), "Space");
            Assert.AreEqual(1, pulses.Count);
            Assert.IsTrue(pulses[0].Down >= 155 && pulses[0].Down <= 165, "down " + pulses[0].Down);
            Assert.IsTrue(Math.Abs((pulses[0].Up - pulses[0].Down) - 40) <= 2, "tap " + (pulses[0].Up - pulses[0].Down));

            Assert.AreEqual("", App("S = !SPACE_", 800, 1, ("S", 10, 100)), "released before the hold time");
        }

        [TestMethod]
        public void ChordTurbo_RunsWhileTheChordIsHeld()
        {
            JsmRig rig = JsmRig.FromText("-,S = SPACE+");
            string timeline = rig.Run(700, (UniversalInputId.View, 10, 600), (UniversalInputId.FaceButtonSouth, 50, 500)).Describe();
            Assert.IsFalse(rig.Merge.Report.Render().Contains("NotMerged -,S"), rig.Merge.Report.Render());
            List<(int Down, int Up)> pulses = Pulses(timeline, "Space");
            Assert.IsTrue(pulses.Count >= 3, timeline);
            Assert.IsTrue(Math.Abs((pulses[0].Up - pulses[0].Down) - 80) <= 3, timeline);
        }

        // The UI's Hold Press turbo keeps JSM's own timing (it no longer has a text form).
        [TestMethod]
        public void UiHoldTurbo_RepeatTimeIsThePeriod()
        {
            JObject hold = P(F("HoldPress", K("K"), "{\"HoldTime\":150,\"TurboEnabled\":true,\"TurboDurationMs\":100}"));
            Assert.AreEqual("K down@201, K up@260, K down@301, K up@360, K down@401, K up@460",
                JsmSpikeRig.Load(("A", hold)).Run(600, ("A", 10, 500)).Describe());
            Assert.AreEqual(new JsmDigitalButtonReference { TurboPeriod = 100 }.Bind("A", "K+").Run(600, ("A", 10, 500)).Describe(),
                JsmSpikeRig.Load(("A", hold)).Run(600, ("A", 10, 500)).Describe());
        }
    }
}

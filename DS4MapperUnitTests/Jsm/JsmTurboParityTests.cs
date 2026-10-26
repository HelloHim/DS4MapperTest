using DS4MapperTest.Universal;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;

namespace DS4MapperUnitTests.Jsm
{
    // Turbo (K+) against JoyShockMapper at bb69784 (JsmDigitalButtonReference). From the hold,
    // each TURBO_PERIOD starts by letting the key go and presses it again once more than 40 ms
    // of the period have passed. The app's HoldPress turbo follows the same arithmetic on the
    // press time, so the timelines are equal: the app's hold fires one poll before JSM's
    // (deviation D5), but that poll only lifts a key that is not down yet.
    [TestClass]
    public class JsmTurboParityTests
    {
        private const UniversalInputId S = UniversalInputId.FaceButtonSouth;

        private static string Reference(string value, int periodMs, int endMs, int dtMs, params (string, int, int)[] presses)
        {
            return new JsmDigitalButtonReference { TurboPeriod = periodMs }.Bind("S", value).Run(endMs, dtMs, presses).Describe();
        }

        private static string App(string text, int endMs, int dtMs, params (string, int, int)[] presses)
        {
            return JsmRig.FromText(text).Run(endMs, dtMs, presses.Select(press => (S, press.Item2, press.Item3)).ToArray()).Describe();
        }

        [TestMethod]
        public void Turbo_DefaultPeriod_LiftsTheKey40MsEveryPeriod()
        {
            string jsm = Reference("SPACE+", 80, 600, 1, ("S", 10, 510));
            Assert.AreEqual("Space down@201, Space up@240, Space down@281, Space up@320, Space down@361, Space up@400, Space down@441, Space up@480", jsm);
            Assert.AreEqual(jsm, App("S = SPACE+", 600, 1, ("S", 10, 510)));

            // Negative control: the old app turbo, down at the hold and flipping every period.
            Assert.AreNotEqual("Space down@160, Space up@240, Space down@320, Space up@400, Space down@480, Space up@510",
                App("S = SPACE+", 600, 1, ("S", 10, 510)));
        }

        // TURBO_PERIOD from the text, including periods shorter than the 40 ms lift and 0.
        [TestMethod]
        public void Turbo_FollowsTurboPeriod()
        {
            foreach (int period in new[] { 50, 120, 41, 40, 30, 1, 0 })
            {
                string jsm = Reference("SPACE+", period, 700, 1, ("S", 10, 610));
                Assert.AreEqual(jsm, App("TURBO_PERIOD = " + period + "\nS = SPACE+", 700, 1, ("S", 10, 610)), "TURBO_PERIOD " + period);
            }
        }

        // A release in the down phase lets go at the release; a release in the lift never
        // presses again (the queued press is dropped).
        [TestMethod]
        public void Turbo_ReleaseInEitherPhase()
        {
            foreach (int release in new[] { 161, 200, 201, 230, 239, 240, 241, 260, 280, 281 })
            {
                string jsm = Reference("SPACE+", 80, 500, 1, ("S", 10, release));
                Assert.AreEqual(jsm, App("S = SPACE+", 500, 1, ("S", 10, release)), "released at " + release);
            }

            Assert.AreEqual("Space down@201, Space up@230", App("S = SPACE+", 500, 1, ("S", 10, 230)));
            Assert.AreEqual("Space down@201, Space up@240", App("S = SPACE+", 500, 1, ("S", 10, 260)));
            Assert.AreEqual("", App("S = SPACE+", 500, 1, ("S", 10, 160)), "released before the hold");
        }

        // Mouse buttons and several keys follow the same waveform.
        [TestMethod]
        public void Turbo_MouseAndSeveralOutputs()
        {
            Assert.AreEqual(Reference("LMOUSE+", 80, 600, 1, ("S", 10, 510)), App("S = LMOUSE+", 600, 1, ("S", 10, 510)));
            Assert.AreEqual(Reference("A+ B+", 80, 600, 1, ("S", 10, 510)), App("S = A+ B+", 600, 1, ("S", 10, 510)));
            StringAssert.StartsWith(App("S = A+ B+", 600, 1, ("S", 10, 510)), "A down@201, B down@201, A up@240, B up@240");
        }

        // A virtual pad button: the pad state follows the same phases.
        [TestMethod]
        public void Turbo_VirtualPadButton()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nS = X_A+");
            bool At(int t)
            {
                rig.Run(t, (S, 10, 510));
                return rig.PadState.BtnSouth;
            }

            Assert.IsFalse(At(199));
            Assert.IsFalse(At(200));
            Assert.IsTrue(At(201));
            Assert.IsTrue(At(239));
            Assert.IsFalse(At(240));
            Assert.IsFalse(At(280));
            Assert.IsTrue(At(281));
            Assert.IsFalse(At(520), "released with the button");
        }

        // Tap and turbo on one button (W = R E+): a short press taps R, a long one turbos E.
        [TestMethod]
        public void TapAndTurbo()
        {
            string jsmTap = new JsmDigitalButtonReference().Bind("S", "R E+").Run(400, ("S", 10, 100)).Describe();
            Assert.AreEqual("R down@100, R up@141", jsmTap);
            Assert.AreEqual("R down@100, R up@140", App("S = R E+", 400, 1, ("S", 10, 100)), "D6: the tap pulse is one poll shorter");

            Assert.AreEqual(new JsmDigitalButtonReference().Bind("S", "R E+").Run(600, ("S", 10, 400)).Describe(),
                App("S = R E+", 600, 1, ("S", 10, 400)));
        }

        // At 125 Hz (8 ms reports) every lift and press lands on the same report as in JSM.
        [TestMethod]
        public void Turbo_At125Hz()
        {
            foreach (int period in new[] { 80, 50, 30 })
            {
                string jsm = Reference("SPACE+", period, 800, 8, ("S", 8, 600));
                Assert.AreEqual(jsm, App("TURBO_PERIOD = " + period + "\nS = SPACE+", 800, 8, ("S", 8, 600)), "TURBO_PERIOD " + period);
            }
        }

        // The UI's Hold Press turbo is the same func: Repeat Time is the period.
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

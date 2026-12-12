using DS4MapperTest.Universal;

namespace DS4MapperUnitTests.Jsm
{
    // Simultaneous presses (A+B) against JoyShockMapper at bb69784 (JsmDigitalButtonReference).
    // JSM pairs two buttons only while both are still in WaitSim: the second press must come
    // within SIM_PRESS_WINDOW of the first. JSM polls L before R (main.cpp), so when R is the
    // second press it pairs on the next poll (and still accepts a gap of exactly the window);
    // the app decides in the report of the second press itself, with the same boundary. Every
    // app timeline below is therefore JSM's or one poll earlier (deviation D5); the asserts say which.
    // The regular binding of a button with a simultaneous press waits for the window, as in
    // JSM, whatever Interruptable says; text writes Interruptable off.
    [TestClass]
    public class JsmSimultaneousParityTests
    {
        private const UniversalInputId L = UniversalInputId.LeftShoulder;
        private const UniversalInputId R = UniversalInputId.RightShoulder;
        private const string Text = "L = A\nR = B\nL+R = Q";

        private static string Reference(int endMs, params (string, int, int)[] presses)
        {
            return new JsmDigitalButtonReference().Declare("L", "R").Bind("L", "A").Bind("R", "B")
                .BindSimultaneous("L", "R", "Q").Run(endMs, presses).Describe();
        }

        private static string App(int endMs, params (string, int, int)[] presses)
        {
            return JsmRig.FromText(Text).Run(endMs, presses.Select(press => (press.Item1 == "L" ? L : R, press.Item2, press.Item3)).ToArray()).Describe();
        }

        [TestMethod]
        public void SecondPressInsideTheWindow_EitherOrder()
        {
            Assert.AreEqual("Q down@31, Q up@200", Reference(500, ("L", 10, 300), ("R", 30, 200)));
            Assert.AreEqual("Q down@30, Q up@200", App(500, ("L", 10, 300), ("R", 30, 200)), "D5");

            // L is polled before R: when L is the second press, JSM pairs in that same poll.
            Assert.AreEqual("Q down@30, Q up@200", Reference(500, ("R", 10, 300), ("L", 30, 200)));
            Assert.AreEqual(Reference(500, ("R", 10, 300), ("L", 30, 200)), App(500, ("R", 10, 300), ("L", 30, 200)));
        }

        [TestMethod]
        public void BothInTheSameReport()
        {
            Assert.AreEqual("Q down@11, Q up@100", Reference(300, ("L", 10, 100), ("R", 10, 100)));
            Assert.AreEqual("Q down@10, Q up@100", App(300, ("L", 10, 100), ("R", 10, 100)), "D5");
        }

        // The boundary: 50 ms apart pairs, 51 ms apart does not; each button then sends its own
        // binding after its own window.
        [TestMethod]
        public void TheWindowBoundary()
        {
            Assert.AreEqual("Q down@61, Q up@200", Reference(500, ("L", 10, 300), ("R", 60, 200)));
            Assert.AreEqual("Q down@60, Q up@200", App(500, ("L", 10, 300), ("R", 60, 200)), "D5");

            Assert.AreEqual("A down@61, B down@112, B up@200, A up@300", Reference(500, ("L", 10, 300), ("R", 61, 200)));
            Assert.AreEqual("A down@60, B down@111, B up@200, A up@300", App(500, ("L", 10, 300), ("R", 61, 200)), "D5");
        }

        // The rule the app used to have: a partner held at any time during the window paired,
        // so a partner pressed long before (or 80 ms before) still sent Q.
        [TestMethod]
        public void PartnerHeldLongBefore_DoesNotPair()
        {
            Assert.AreEqual("B down@61, A down@551, A up@700, B up@800", Reference(1000, ("R", 10, 800), ("L", 500, 700)));
            Assert.AreEqual("B down@60, A down@550, A up@700, B up@800", App(1000, ("R", 10, 800), ("L", 500, 700)), "D5");
            Assert.IsFalse(App(500, ("L", 10, 300), ("R", 90, 200)).Contains("Q"), "the old rule fired Q here");
        }

        // A press released inside its window: the regular binding is pressed in the report of
        // the release and let go in the next one, as JSM (WaitSim::Released).
        [TestMethod]
        public void ReleasedInsideTheWindow()
        {
            Assert.AreEqual("A down@30, A up@31", Reference(300, ("L", 10, 30)));
            Assert.AreEqual(Reference(300, ("L", 10, 30)), App(300, ("L", 10, 30)));

            // Paired before the release: the pair ends at the first release.
            Assert.AreEqual("Q down@21, Q up@30", Reference(300, ("L", 10, 30), ("R", 20, 200)));
            Assert.AreEqual("Q down@20, Q up@30", App(300, ("L", 10, 30), ("R", 20, 200)), "D5");
        }

        // Once paired, neither button sends its own binding for that press, whichever lets go
        // first; Q goes up at the first release.
        [TestMethod]
        public void AfterThePair_NoOwnBinding()
        {
            Assert.AreEqual("Q down@31, Q up@100", Reference(600, ("L", 10, 100), ("R", 30, 400)));
            Assert.AreEqual("Q down@30, Q up@100", App(600, ("L", 10, 100), ("R", 30, 400)), "D5");
        }

        [TestMethod]
        public void RepeatedPairs()
        {
            (string, int, int)[] presses = { ("L", 10, 100), ("R", 20, 100), ("L", 300, 400), ("R", 310, 380) };
            Assert.AreEqual("Q down@21, Q up@100, Q down@311, Q up@380", Reference(600, presses));
            Assert.AreEqual("Q down@20, Q up@100, Q down@310, Q up@380", App(600, presses), "D5");
        }

        // A hold on one of the buttons still works alone; a pair claims it.
        [TestMethod]
        public void HoldNextToASimultaneousPress()
        {
            string text = "L = A B\nL+R = Q";
            string Ref(params (string, int, int)[] presses) => new JsmDigitalButtonReference().Declare("L", "R").Bind("L", "A B")
                .BindSimultaneous("L", "R", "Q").Run(600, presses).Describe();
            string AppRun(params (UniversalInputId, int, int)[] presses) => JsmRig.FromText(text).Run(600, presses).Describe();

            Assert.AreEqual("B down@161, B up@300", Ref(("L", 10, 300)));
            Assert.AreEqual("B down@160, B up@300", AppRun((L, 10, 300)), "D5");
            Assert.AreEqual("Q down@31, Q up@300", Ref(("L", 10, 300), ("R", 30, 400)));
            Assert.AreEqual("Q down@30, Q up@300", AppRun((L, 10, 300), (R, 30, 400)), "D5: and no hold");
        }

        // Releasing the actions (profile switch, disconnect) lets go of Q.
        [TestMethod]
        public void PairedOutput_IsLetGoByTheRelease()
        {
            JsmRig rig = JsmRig.FromText(Text).Run(100, (L, 10, 300), (R, 30, 300));
            Assert.IsTrue(rig.IsDown("Q"));
            rig.Mapper.ActionProfile.CurrentActionSet.ReleaseActions(rig.Mapper);
            rig.Run(110, (L, 10, 300), (R, 30, 300));
            Assert.IsFalse(rig.IsDown("Q"));
        }
    }
}

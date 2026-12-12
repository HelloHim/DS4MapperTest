using DS4MapperTest.ButtonActions;
using DS4MapperTest.Universal;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;

namespace DS4MapperUnitTests.Jsm
{
    // Toggles against JoyShockMapper at bb69784 (JsmDigitalButtonReference, a port of
    // DigitalButton.cpp and Mapping.cpp): the app's funcs, run in the real mapper, give the
    // reference's timeline. Where a hold threshold is involved the app fires one poll earlier
    // (deviation D5: the app tests elapsed >= T, JSM elapsed > T); that poll is asserted, not
    // hidden. Presses start at t = 10, one report per millisecond.
    [TestClass]
    public class JsmToggleParityTests
    {
        private const UniversalInputId W = UniversalInputId.FaceButtonWest;
        private static readonly (string, int, int)[] ThreeTaps = { ("W", 10, 60), ("W", 200, 260), ("W", 400, 450) };

        private static (UniversalInputId, int, int)[] OnW(params (string, int, int)[] presses)
        {
            return presses.Select(press => (W, press.Item2, press.Item3)).ToArray();
        }

        private static string Reference(string value, int endMs, params (string, int, int)[] presses)
        {
            return new JsmDigitalButtonReference().Bind("W", value).Run(endMs, presses).Describe();
        }

        private static string App(string text, int endMs, params (string, int, int)[] presses)
        {
            return JsmRig.FromText(text).Run(endMs, OnW(presses)).Describe();
        }

        // ^K\ toggles on at a press and off at the next PRESS. The app used to let go at the
        // second release (K 10-260).
        [TestMethod]
        public void TogglePress_TurnsOffAtTheNextPress()
        {
            string jsm = Reference(@"^R\", 600, ThreeTaps);
            Assert.AreEqual("R down@10, R up@200, R down@400", jsm);
            Assert.AreEqual(jsm, App(@"W = ^R\", 600, ThreeTaps));
            Assert.AreNotEqual("R down@10, R up@260, R down@400", App(@"W = ^R\", 600, ThreeTaps), "the old release-time toggle");

            // Holding the press that turns it off keeps it off: no re-latch while held or at its release.
            Assert.AreEqual("R down@10, R up@200", App(@"W = ^R\", 900, ("W", 10, 60), ("W", 200, 700)));
            Assert.AreEqual(Reference(@"^R\", 900, ("W", 10, 60), ("W", 200, 700)), App(@"W = ^R\", 900, ("W", 10, 60), ("W", 200, 700)));
        }

        // ^K_ toggles when the hold fires: on at the first hold, off at the next hold. A short
        // press in between changes nothing. The app used to switch at the press and re-latch on
        // the second press (K up@400, K down@401).
        [TestMethod]
        public void ToggleHold_SwitchesWhenTheHoldFires()
        {
            (string, int, int)[] twoHolds = { ("W", 10, 210), ("W", 400, 600) };
            Assert.AreEqual("R down@161, R up@551", Reference("^R_", 900, twoHolds));
            Assert.AreEqual("R down@160, R up@550", App("W = ^R_", 900, twoHolds), "D5: one poll before JSM");

            (string, int, int)[] holdThenTap = { ("W", 10, 210), ("W", 400, 450) };
            Assert.AreEqual("R down@161", Reference("^R_", 900, holdThenTap));
            Assert.AreEqual("R down@160", App("W = ^R_", 900, holdThenTap), "a short press does not untoggle");

            Assert.AreEqual("", App("W = ^R_", 900, ("W", 10, 100)), "never at the press");
            Assert.IsFalse(App("W = ^R_", 900, twoHolds).Contains("down@401"), "the old re-latch");

            // A third hold turns it on again, at its own hold time.
            Assert.AreEqual("R down@160, R up@550, R down@850",
                App("W = ^R_", 1200, ("W", 10, 210), ("W", 400, 600), ("W", 700, 900)));
            Assert.AreEqual("R down@161, R up@551, R down@851",
                Reference("^R_", 1200, ("W", 10, 210), ("W", 400, 600), ("W", 700, 900)));
        }

        // ZL = ^RMOUSE\ RMOUSE_ (README: tap to toggle aim, hold to aim while held). The hold's
        // release also ends the toggle (ApplyBtnRelease clears every toggle of the key).
        [TestMethod]
        public void ToggleAndHold_TheHoldReleaseEndsTheToggle()
        {
            JsmDigitalButtonReference Zl() => new JsmDigitalButtonReference();
            (string, int, int)[] held = { ("ZL", 10, 300) };
            (string, int, int)[] taps = { ("ZL", 10, 60), ("ZL", 200, 250) };
            string jsmHeld = Zl().Bind("ZL", @"^RMOUSE\ RMOUSE_").Run(500, held).Describe();
            string jsmTaps = Zl().Bind("ZL", @"^RMOUSE\ RMOUSE_").Run(500, taps).Describe();
            Assert.AreEqual("Mouse3 down@10, Mouse3 up@300", jsmHeld);
            Assert.AreEqual("Mouse3 down@10, Mouse3 up@200", jsmTaps);

            UniversalInputId zl = UniversalInputId.LeftTrigger;
            Assert.AreEqual(jsmHeld, JsmRig.FromText(@"ZL = ^RMOUSE\ RMOUSE_").Run(500, (zl, 10, 300)).Describe());
            Assert.AreEqual(jsmTaps, JsmRig.FromText(@"ZL = ^RMOUSE\ RMOUSE_").Run(500, (zl, 10, 60), (zl, 200, 250)).Describe());

            // After the hold ended it, the next tap toggles on again.
            Assert.AreEqual("Mouse3 down@10, Mouse3 up@300, Mouse3 down@400",
                JsmRig.FromText(@"ZL = ^RMOUSE\ RMOUSE_").Run(600, (zl, 10, 300), (zl, 400, 450)).Describe());
            Assert.AreEqual("Mouse3 down@10, Mouse3 up@300, Mouse3 down@400",
                Zl().Bind("ZL", @"^RMOUSE\ RMOUSE_").Run(600, ("ZL", 10, 300), ("ZL", 400, 450)).Describe());
        }

        // Two funcs of one button pressing the same output at different times and letting go in
        // the same report: the mapper used to count the two releases as one (per report sets),
        // which left the key or mouse button down for good.
        [TestMethod]
        public void SameOutputFromTwoFuncs_IsLetGoAtTheRelease()
        {
            Assert.AreEqual(Reference(@"R\ R_", 500, ("W", 10, 300)), App(@"W = R\ R_", 500, ("W", 10, 300)));
            Assert.AreEqual("R down@10, R up@300", App(@"W = R\ R_", 500, ("W", 10, 300)));
            Assert.AreEqual("Mouse1 down@10, Mouse1 up@300", App(@"W = LMOUSE\ LMOUSE_", 500, ("W", 10, 300)));
        }

        // ^K/ and ^K' already matched (spike 9) and still do.
        [TestMethod]
        public void ToggleReleaseAndTap_StillMatch()
        {
            Assert.AreEqual(Reference("^R/", 900, ThreeTaps), App("W = ^R/", 900, ThreeTaps));
            Assert.AreEqual("R down@60, R up@260, R down@450", App("W = ^R/", 900, ThreeTaps));

            (string, int, int)[] tapsAndHold = { ("W", 10, 60), ("W", 200, 260), ("W", 400, 700), ("W", 800, 850) };
            Assert.AreEqual(Reference("^R'", 1200, tapsAndHold), App("W = ^R'", 1200, tapsAndHold));
            Assert.AreEqual("R down@60, R up@260, R down@850", App("W = ^R'", 1200, tapsAndHold));
        }

        // N,N = ^X\: each double press flips the toggle; single presses in between change nothing.
        // The app used to turn it off at the first press of the next pair.
        [TestMethod]
        public void ToggledDoublePress_FlipsOnEachDoublePress()
        {
            (string, int, int)[] presses = { ("A", 10, 30), ("A", 60, 100), ("A", 300, 320), ("A", 600, 620), ("A", 650, 700) };
            string jsm = new JsmDigitalButtonReference().BindDouble("A", @"^X\").Run(1000, presses).Describe();
            Assert.AreEqual("X down@60, X up@650", jsm);
            JObject dbl = P(F("DoublePress", K("X"), "{\"DurationMs\":150,\"Toggle\":true}"));
            Assert.AreEqual(jsm, JsmSpikeRig.Load(("A", dbl)).Run(1000, presses).Describe());
        }

        // A toggled Start Press (UI only, no JSM form) used to toggle once and then never fire
        // again. It now works like a toggled regular press: on at a press, off at the next.
        [TestMethod]
        public void ToggledStartPress_TogglesEveryPress()
        {
            JObject start = P(F("StartPress", K("K"), "{\"DurationMs\":40,\"Toggle\":true}"));
            Assert.AreEqual("K down@10, K up@200, K down@400, K up@600",
                JsmSpikeRig.Load(("A", start)).Run(900, ("A", 10, 60), ("A", 200, 260), ("A", 400, 450), ("A", 600, 650)).Describe());
        }

        // A toggle that is on lets go when its button action is released (profile switch, layer
        // change, disconnect): nothing is left down.
        [TestMethod]
        public void ToggledOn_IsLetGoByTheButtonRelease()
        {
            foreach (JObject payload in new[]
            {
                P(F("NormalPress", K("K"), "{\"Toggle\":true}")),
                P(F("StartPress", K("K"), "{\"DurationMs\":40,\"Toggle\":true}")),
                P(F("HoldPress", K("K"), "{\"HoldTime\":150,\"Toggle\":true}")),
                P(F("Release", K("K"), "{\"DelayDuration\":40,\"Toggle\":true}")),
            })
            {
                JsmSpikeRig rig = JsmSpikeRig.Load(("A", payload)).Run(400, ("A", 10, 200));
                Assert.IsTrue(rig.IsDown("K"), payload.ToString());
                ButtonMapAction action = rig.Mapper.ActionProfile.CurrentActionSet.CurrentActionLayer.buttonActionDict["A"];
                action.Release(rig.Mapper);
                rig.Run(410);
                Assert.IsFalse(rig.IsDown("K"), "stuck after release: " + payload);
            }
        }
    }
}

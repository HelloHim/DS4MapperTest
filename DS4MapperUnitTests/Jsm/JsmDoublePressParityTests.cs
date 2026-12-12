using DS4MapperTest.Universal;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;

namespace DS4MapperUnitTests.Jsm
{
    // Double presses (N,N) next to the button's own binding, against JoyShockMapper at bb69784
    // (JsmDigitalButtonReference). JSM runs the base binding's start press at once on the first
    // press, gives the whole second press to the double press when it comes within
    // DBL_PRESS_WINDOW of the first release (of the first press, when that press was held past
    // HOLD_PRESS_TIME), and holds a tap back until the window has passed. Text writes the
    // regular press with Interruptable off and the double press's First Press Limit as
    // HOLD_PRESS_TIME; the UI default, Interruptable on, keeps its own behaviour (last tests).
    [TestClass]
    public class JsmDoublePressParityTests
    {
        private const UniversalInputId N = UniversalInputId.FaceButtonNorth;

        private static string Reference(string value, int endMs, params (int, int)[] presses)
        {
            JsmDigitalButtonReference reference = new JsmDigitalButtonReference().Declare("N");
            if (value != null) reference.Bind("N", value);
            return reference.BindDouble("N", "X").Run(endMs, presses.Select(press => ("N", press.Item1, press.Item2)).ToArray()).Describe();
        }

        private static string App(string value, int endMs, params (int, int)[] presses)
        {
            string text = (value != null ? "N = " + value + "\n" : string.Empty) + "N,N = X";
            return JsmRig.FromText(text).Run(endMs, presses.Select(press => (N, press.Item1, press.Item2)).ToArray()).Describe();
        }

        private static void Same(string value, int endMs, params (int, int)[] presses)
        {
            Assert.AreEqual(Reference(value, endMs, presses), App(value, endMs, presses),
                (value ?? "(double only)") + " " + string.Join(" ", presses));
        }

        // N = R, N,N = X: a lone press is R at once; a double press is R then X, never R on the
        // second press (the app used to send R again with Interruptable off).
        [TestMethod]
        public void RegularAndDouble()
        {
            Assert.AreEqual("R down@10, R up@60", Reference("R", 500, (10, 60)));
            Same("R", 500, (10, 60));

            Assert.AreEqual("R down@10, R up@60, X down@110, X up@260", Reference("R", 500, (10, 60), (110, 260)));
            Same("R", 500, (10, 60), (110, 260));
            Assert.IsFalse(App("R", 500, (10, 60), (110, 260)).Contains("R down@110"), "the old second regular press");
        }

        // The window: 150 ms after the release is still a double press; 151 is not. Past the
        // window the press is a plain press (JSM's tap state), one poll earlier in the app (D5).
        [TestMethod]
        public void WindowBoundary()
        {
            Same("R", 600, (10, 60), (210, 300));
            Assert.AreEqual("R down@10, R up@60, X down@210, X up@300", App("R", 600, (10, 60), (210, 300)));

            Assert.AreEqual("R down@10, R up@60, R down@212, R up@300", Reference("R", 600, (10, 60), (211, 300)));
            Assert.AreEqual("R down@10, R up@60, R down@211, R up@300", App("R", 600, (10, 60), (211, 300)), "D5");
            Same("R", 600, (10, 60), (212, 300));
            Same("R", 600, (10, 60), (260, 300));
        }

        // A first press held past HOLD_PRESS_TIME counts the window from its start: a quick
        // second press is not a double press.
        [TestMethod]
        public void LongFirstPress()
        {
            Assert.AreEqual("R down@10, R up@300, R down@330, R up@400", Reference("R", 600, (10, 300), (330, 400)));
            Same("R", 600, (10, 300), (330, 400));
            Same(null, 600, (10, 300), (330, 400));

            // HOLD_PRESS_TIME above DBL_PRESS_WINDOW: a first press of 200 ms still allows a
            // double press 50 ms later (both inside 300 ms of its start).
            string text = "HOLD_PRESS_TIME = 250\nDBL_PRESS_WINDOW = 300\nN = R\nN,N = X";
            string jsm = new JsmDigitalButtonReference { HoldPressTime = 250, DblPressWindow = 300 }.Bind("N", "R").BindDouble("N", "X")
                .Run(700, ("N", 10, 210), ("N", 260, 400)).Describe();
            Assert.AreEqual("R down@10, R up@210, X down@260, X up@400", jsm);
            Assert.AreEqual(jsm, JsmRig.FromText(text).Run(700, (N, 10, 210), (N, 260, 400)).Describe());
        }

        // A long second press stays the double press's: no hold of the base binding.
        [TestMethod]
        public void LongSecondPress()
        {
            Same("R", 700, (10, 60), (110, 500));
            Same("R E", 700, (10, 60), (110, 500));
            Assert.AreEqual("X down@110, X up@500", App("R E", 700, (10, 60), (110, 500)));
        }

        // A third press: inside the 40 ms tap state after the double press it is a plain press,
        // later it starts a new pair.
        [TestMethod]
        public void ThirdPress()
        {
            Same("R", 800, (10, 60), (110, 160), (300, 350));
            Same("R", 800, (10, 60), (110, 160), (180, 200));
            Same("R", 800, (10, 60), (110, 160), (180, 200), (250, 300));
            Same("R", 800, (10, 60), (110, 160), (180, 200), (210, 260));
        }

        [TestMethod]
        public void RepeatedDoubles()
        {
            Same("R", 900, (10, 30), (60, 100), (300, 320), (350, 400));
            Same(null, 900, (10, 30), (60, 100), (300, 320), (350, 400));
        }

        // Tap and hold next to a double press (N = R E): a tap waits for the window and is
        // dropped by a double press; a hold works on the first press.
        [TestMethod]
        public void TapHoldAndDouble()
        {
            Assert.AreEqual("R down@211, R up@252", Reference("R E", 600, (10, 60)));
            Assert.AreEqual("R down@211, R up@251", App("R E", 600, (10, 60)), "D6: the tap pulse is one poll shorter");

            Same("R E", 600, (10, 60), (110, 160));
            Assert.AreEqual("X down@110, X up@160", App("R E", 600, (10, 60), (110, 160)));

            Assert.AreEqual("E down@161, E up@300", Reference("R E", 600, (10, 300)));
            Assert.AreEqual("E down@160, E up@300", App("R E", 600, (10, 300)), "D5");

            // A second press after the window starts a new pair: the first tap went out at the
            // end of its window, the second waits for its own.
            Assert.AreEqual("R down@211, R up@252, R down@451, R up@492", Reference("R E", 600, (10, 60), (260, 300)));
            Assert.AreEqual("R down@211, R up@251, R down@451, R up@491", App("R E", 600, (10, 60), (260, 300)), "D6");
        }

        // Double press with a toggled regular press (N = ^R\): the second press of a double
        // press does not toggle.
        [TestMethod]
        public void ToggleAndDouble()
        {
            Same(@"^R\", 800, (10, 60), (110, 160));
            Same(@"^R\", 800, (10, 60), (110, 160), (400, 450));
            Same(@"^R/", 800, (10, 60), (110, 160));
        }

        // Releasing the action while the second press holds X, or while a tap waits for the
        // window, leaves nothing down and sends nothing later.
        [TestMethod]
        public void Cancellation()
        {
            JsmRig rig = JsmRig.FromText("N = R E\nN,N = X").Run(150, (N, 10, 60), (N, 110, 400));
            Assert.IsTrue(rig.IsDown("X"));
            rig.Mapper.ActionProfile.CurrentActionSet.ReleaseActions(rig.Mapper);
            rig.Run(160, (N, 10, 60), (N, 110, 400));
            Assert.IsFalse(rig.IsDown("X"));

            JsmRig waiting = JsmRig.FromText("N = R E\nN,N = X").Run(100, (N, 10, 60));
            waiting.Mapper.ActionProfile.CurrentActionSet.ReleaseActions(waiting.Mapper);
            waiting.Run(500, (N, 10, 60));
            Assert.AreEqual("", waiting.Describe(), "the deferred tap is dropped with the action");
        }

        // Interruptable on (the UI default) keeps its behaviour next to a double press: the
        // regular press waits for the window and a lone press becomes a 30 ms tap at its end.
        [TestMethod]
        public void InterruptableOn_KeepsItsWait()
        {
            JObject waiting = P(F("NormalPress", K("R")), F("DoublePress", K("X"), "{\"DurationMs\":150}"));
            Assert.AreEqual("X down@110, X up@260", JsmSpikeRig.Load(("A", waiting)).Run(500, ("A", 10, 60), ("A", 110, 260)).Describe());
            Assert.AreEqual("R down@160, R up@190", JsmSpikeRig.Load(("A", waiting)).Run(500, ("A", 10, 60)).Describe());
        }

        // First Press Limit is saved when set and left out at 0; a profile from before it
        // existed loads as 0. Text writes it as HOLD_PRESS_TIME next to Interruptable off.
        [TestMethod]
        public void FirstPressLimit_Persistence()
        {
            JObject set = JsmSerializerRoundTrip.RoundTrip(P(F("DoublePress", K("X"), "{\"DurationMs\":150,\"FirstPressLimitMs\":200}")));
            Assert.AreEqual(200, (int)set["Functions"][0]["Settings"]["FirstPressLimitMs"]);

            JObject old = JsmSerializerRoundTrip.RoundTrip(P(F("DoublePress", K("X"), "{\"DurationMs\":150}")));
            Assert.IsNull(old["Functions"][0]["Settings"]["FirstPressLimitMs"], "0 is not written");
            DS4MapperTest.ButtonActions.ButtonAction loaded = (DS4MapperTest.ButtonActions.ButtonAction)JsmSerializerRoundTrip.LoadAction(
                P(F("DoublePress", K("X"), "{\"DurationMs\":150}")));
            Assert.AreEqual(0, loaded.ActionFuncs.OfType<DS4MapperTest.ActionUtil.DoublePressFunc>().Single().FirstPressLimitMs);

            JsmRig rig = JsmRig.FromText("HOLD_PRESS_TIME = 180\nN = R\nN,N = X");
            JObject slot = (JObject)rig.Model.ActionSets[0].Layers[0].Actions
                .Single(action => action["payload"]?["Functions"]?.Any(func => (string)func["Type"] == "DoublePress") == true)["payload"];
            Assert.AreEqual(180, (int)slot["Functions"].Single(func => (string)func["Type"] == "DoublePress")["Settings"]["FirstPressLimitMs"]);
            Assert.IsFalse((bool)slot["Functions"].Single(func => (string)func["Type"] == "NormalPress")["Settings"]["Interruptable"]);
        }

        // A UI double press keeps First Press Limit 0: the window starts at the release however
        // long the first press was, as before.
        [TestMethod]
        public void NoFirstPressLimit_KeepsTheOldWindow()
        {
            JObject dbl = P(F("DoublePress", K("X"), "{\"DurationMs\":150}"));
            Assert.AreEqual("X down@330, X up@400", JsmSpikeRig.Load(("A", dbl)).Run(600, ("A", 10, 300), ("A", 330, 400)).Describe());
        }
    }
}

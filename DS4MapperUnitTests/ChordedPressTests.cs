using DS4MapperTest;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Profiles;
using DS4MapperUnitTests.Jsm;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;

namespace DS4MapperUnitTests
{
    // The Chorded Press behaves like a JoyShockMapper chord (JSM_PLAN.md, Step 11, rules
    // a, b, c and f of spike A): a chorded press whose trigger is held when its input is
    // pressed (the same report counts) claims that press, so the input's other functions
    // do not fire for it, and its outputs last until the input is released. An input
    // pressed before the trigger keeps its other functions. The trigger button's own
    // binding is untouched. Known difference from JSM: several chorded presses claiming
    // one press all fire (JSM uses only the latest pressed trigger). A chorded press left
    // Unbound keeps firing on every press, as before.
    //
    // Profiles run in the real UniversalMapper through JsmRig: one report per virtual
    // millisecond, "K down@60" meaning the key went down in the report at t = 60.
    [TestClass]
    public class ChordedPressTests
    {
        private const UniversalInputId L = UniversalInputId.LeftShoulder;
        private const UniversalInputId R = UniversalInputId.RightShoulder;
        private const UniversalInputId E = UniversalInputId.FaceButtonEast;
        private const UniversalInputId N = UniversalInputId.FaceButtonNorth;
        private const UniversalInputId W = UniversalInputId.FaceButtonWest;

        private static string Chorded(string trigger, string key) => F("ChordedPress", K(key), "{\"Trigger\":\"" + trigger + "\"}");

        private static UniversalProfile Model(string text, params (UniversalInputId Input, string Func)[] funcs)
        {
            UniversalProfile model = JsmLayerKit.Base(text);
            foreach ((UniversalInputId input, string func) in funcs)
            {
                JsmLayerKit.AddFunc(model, 0, input, func);
            }

            return model;
        }

        // E = Y with a Chorded press of E on L sending X.
        private static UniversalProfile ChordOnL(string text = "E = Y") => Model(text, (E, Chorded("BtnLShoulder", "X")));

        private static string Run(UniversalProfile model, int endMs, params (UniversalInputId, int, int)[] presses)
        {
            return JsmRig.FromModel(model).Run(endMs, presses).Describe();
        }

        // (a) L held, then E pressed: only X; E's own Y does not fire for that press. A later
        // press of E without L gives Y again.
        [TestMethod]
        public void ChordHeld_ReplacesTheTargetAction()
        {
            Assert.AreEqual("X down@50, X up@60, Y down@250, Y up@260", Run(ChordOnL(), 300, (L, 10, 200), (E, 50, 60), (E, 250, 260)));
            Assert.AreEqual("Y down@50, Y up@60", Run(ChordOnL(), 300, (E, 50, 60)), "no chord held");
        }

        // (b) E pressed 1, 2, 5, 10 and 20 ms before L keeps its own binding for the whole
        // press; (a) the same report and 1 ms after are chorded.
        [TestMethod]
        public void TargetBeforeTheTrigger_KeepsItsBinding_SameReportIsChorded()
        {
            UniversalProfile model = ChordOnL();
            foreach (int before in new[] { 1, 2, 5, 10, 20 })
            {
                Assert.AreEqual("Y down@" + (50 - before) + ", Y up@100", Run(model, 300, (L, 50, 200), (E, 50 - before, 100)), before + " ms before");
            }

            Assert.AreEqual("X down@50, X up@100", Run(model, 300, (L, 50, 200), (E, 50, 100)), "same report");
            Assert.AreEqual("X down@51, X up@100", Run(model, 300, (L, 50, 200), (E, 51, 100)), "1 ms after");
            Assert.AreEqual("Y down@10, Y up@300", Run(model, 400, (E, 10, 300), (L, 50, 100), (L, 150, 200)), "E held across L");
        }

        // (c) The trigger released while E is held: X stays down until E's release.
        [TestMethod]
        public void TriggerReleasedFirst_TheChordLastsUntilTheTargetIsReleased()
        {
            UniversalProfile model = ChordOnL();
            Assert.AreEqual("X down@50, X up@200", Run(model, 300, (L, 10, 100), (E, 50, 200)));
            Assert.AreEqual("X down@50, X up@300", Run(model, 400, (L, 10, 100), (L, 150, 200), (E, 50, 300)));
            Assert.AreEqual("X down@50, X up@100", Run(model, 300, (L, 10, 200), (E, 50, 100)), "E released first");
            Assert.AreEqual("X down@50, X up@200, Y down@250, Y up@260", Run(model, 300, (L, 10, 100), (E, 50, 200), (E, 250, 260)));
        }

        // (f) The trigger button keeps its own binding: L = Q holds Q, L = Q NONE taps Q on a
        // short press.
        [TestMethod]
        public void TheTriggerButtonKeepsItsOwnBinding()
        {
            Assert.AreEqual("Q down@10, X down@50, X up@60, Q up@200", Run(ChordOnL("E = Y\nL = Q"), 300, (L, 10, 200), (E, 50, 60)));
            Assert.AreEqual("X down@50, X up@60, Q down@320, Q up@360", Run(ChordOnL("E = Y\nL = Q NONE"), 400, (L, 10, 200), (E, 50, 60), (L, 300, 320)));
        }

        // E with only the chorded press (no regular press): X under L, nothing without it.
        [TestMethod]
        public void TargetWithOnlyTheChordedPress()
        {
            UniversalProfile only = Model("E = NONE", (E, Chorded("BtnLShoulder", "X")));
            Assert.AreEqual("X down@50, X up@60", Run(only, 300, (L, 10, 200), (E, 50, 60), (E, 250, 260)));
            Assert.AreEqual("X down@50, X up@200", Run(only, 300, (L, 10, 100), (E, 50, 200)));
        }

        // (a) Every other function of the target is held back for a claimed press: hold, start
        // press, release, double press and simultaneous press. Each mutation control shows the
        // function fires when no chord is held.
        [TestMethod]
        public void ClaimedPress_HoldsBackEveryOtherFunction()
        {
            Assert.AreEqual("X down@50, X up@400", Run(ChordOnL("E = Y D"), 600, (L, 10, 500), (E, 50, 400)), "hold");
            Assert.AreEqual("X down@50, X up@60", Run(ChordOnL("E = Y D"), 600, (L, 10, 500), (E, 50, 60)), "tap of a tap and hold");
            StringAssert.Contains(Run(ChordOnL("E = Y D"), 600, (E, 50, 400)), "D down@");

            foreach ((string name, string func, string key) in new[]
            {
                ("start press", F("StartPress", K("T")), "T"),
                ("release", F("Release", K("V")), "V"),
                ("double press", F("DoublePress", K("D")), "D"),
            })
            {
                UniversalProfile model = Model("E = Y", (E, Chorded("BtnLShoulder", "X")), (E, func));
                Assert.AreEqual("X down@50, X up@60, X down@80, X up@90", Run(model, 600, (L, 10, 500), (E, 50, 60), (E, 80, 90)), name);
                StringAssert.Contains(Run(model, 600, (E, 50, 60), (E, 80, 90)), key + " down@", name + ", mutation control");
            }

            UniversalProfile simultaneous = Model("E = Y", (E, Chorded("BtnLShoulder", "X")), (E, F("SimultaneousPress", K("S"), "{\"Trigger\":\"BtnNorth\"}")));
            Assert.AreEqual("X down@50, X up@100", Run(simultaneous, 300, (L, 10, 200), (N, 50, 100), (E, 50, 100)), "simultaneous press");
            StringAssert.Contains(Run(simultaneous, 300, (N, 50, 100), (E, 50, 100)), "S down@", "simultaneous press, mutation control");
        }

        // Two chorded presses on E with different triggers (only from hand written JSON: the
        // editor allows one per binding). One trigger held: only its chord. Both held: both
        // fire, in either order (a known difference from JSM, which uses the latest pressed).
        // E's own Y is held back either way.
        [TestMethod]
        public void TwoChordedPresses_EachClaims_BothFireWhenBothAreHeld()
        {
            UniversalProfile model = Model("E = Y", (E, Chorded("BtnLShoulder", "X")), (E, Chorded("BtnRShoulder", "Z")));
            Assert.AreEqual("X down@50, X up@60", Run(model, 300, (L, 10, 200), (E, 50, 60)));
            Assert.AreEqual("Z down@50, Z up@60", Run(model, 300, (R, 10, 200), (E, 50, 60)));
            Assert.AreEqual("X down@50, Z down@50, X up@60, Z up@60", Run(model, 300, (L, 10, 200), (R, 20, 200), (E, 50, 60)));
            Assert.AreEqual("X down@50, Z down@50, X up@60, Z up@60", Run(model, 300, (R, 10, 200), (L, 20, 200), (E, 50, 60)));
            Assert.AreEqual("Y down@50, Y up@60", Run(model, 300, (E, 50, 60)));
        }

        // A chorded press left Unbound (Empty, which is Always On) behaves as before: it fires on
        // every press next to the target's own binding, and it never claims a press. Next to a
        // real chord it fires as well.
        [TestMethod]
        public void UnboundTrigger_BehavesAsBefore()
        {
            UniversalProfile unbound = Model("E = Y", (E, F("ChordedPress", K("X"))));
            Assert.AreEqual("X down@50, Y down@50, X up@60, Y up@60", Run(unbound, 300, (E, 50, 60)));
            Assert.AreEqual("X down@50, Y down@50, X up@60, Y up@60", Run(unbound, 300, (L, 10, 200), (E, 50, 60)));

            UniversalProfile both = Model("E = Y", (E, F("ChordedPress", K("Z"))), (E, Chorded("BtnLShoulder", "X")));
            Assert.AreEqual("Y down@50, Z down@50, Y up@60, Z up@60", Run(both, 300, (E, 50, 60)));
            Assert.AreEqual("X down@50, Z down@50, X up@60, Z up@60", Run(both, 300, (L, 10, 200), (E, 50, 60)));
        }

        // Hosts other than a plain button: a D-pad direction, a trigger in button mode and a stick
        // direction behave the same way.
        [TestMethod]
        public void DPadTriggerAndStickHosts_AreClaimedToo()
        {
            UniversalProfile dpad = JsmLayerKit.Base("UP = Y");
            ((JArray)JsmLayerKit.PayloadIn(dpad, 0, UniversalInputId.DPadUp)["Bindings"]["Up"]["Functions"]).Add(JObject.Parse(Chorded("BtnLShoulder", "X")));
            Assert.AreEqual("X down@50, X up@60", Run(dpad, 300, (L, 10, 200), (UniversalInputId.DPadUp, 50, 60)));
            Assert.AreEqual("Y down@50, Y up@60", Run(dpad, 300, (UniversalInputId.DPadUp, 50, 60)));

            UniversalProfile zl = JsmLayerKit.Base("ZL = Y");
            ((JArray)JsmLayerKit.PayloadIn(zl, 0, UniversalInputId.LeftTrigger)["Functions"]).Add(JObject.Parse(Chorded("BtnLShoulder", "X")));
            Assert.AreEqual("X down@50, X up@60", Run(zl, 300, (L, 10, 200), (UniversalInputId.LeftTrigger, 50, 60)));
            Assert.AreEqual("Y down@50, Y up@60", Run(zl, 300, (UniversalInputId.LeftTrigger, 50, 60)));

            UniversalProfile stick = JsmLayerKit.Base("LUP = Y");
            ((JArray)JsmLayerKit.PayloadIn(stick, 0, UniversalInputId.LeftStick)["Bindings"]["Up"]["Functions"]).Add(JObject.Parse(Chorded("BtnLShoulder", "X")));
            JsmRig stickRig = JsmRig.FromModel(stick);
            stickRig.Press(L).Tick(10).SetStick(UniversalInputId.LeftStick, 0, 1).Tick(10).SetStick(UniversalInputId.LeftStick, 0, 0).Tick(10);
            Assert.AreEqual("X down@10, X up@20", stickRig.Describe());
        }

        // Every order of two chord buttons and two targets (E = C, W = Q; E chorded on L = X and
        // on R = Y; W chorded on L = Z), one event every 3 reports: after every report the keys
        // down are EXACTLY what the rules give (each held target's binding resolved at its press:
        // the chords held then, or its own binding), and nothing is down at the end.
        [TestMethod]
        public void EveryOrderOfTwoChordsAndTwoTargets_MatchesTheRulesExactly()
        {
            UniversalProfile model = Model("E = C\nW = Q", (E, Chorded("BtnLShoulder", "X")), (E, Chorded("BtnRShoulder", "Y")), (W, Chorded("BtnLShoulder", "Z")));
            int orders = 0;
            foreach (List<(UniversalInputId Button, bool Down)> order in JsmLayerKit.Orders(new[] { L, R, E, W }))
            {
                orders++;
                string failure = ExactCheck(model, order, 3);
                Assert.IsNull(failure, failure);
            }

            Assert.AreEqual(2520, orders);
        }

        // Null when every report of the order passes, otherwise what went wrong. The profile
        // must hold the bindings above (also used by JsmLightweightChordSpikeTests).
        internal static string ExactCheck(UniversalProfile model, List<(UniversalInputId Button, bool Down)> events, int spacing)
        {
            Dictionary<UniversalInputId, (int Down, int Up)> windows = new[] { L, R, E, W }.ToDictionary(button => button,
                button => (10 + spacing * events.IndexOf((button, true)), 10 + spacing * events.IndexOf((button, false))));
            bool HeldAt(UniversalInputId button, int t) => windows[button].Down <= t && t < windows[button].Up;
            Dictionary<UniversalInputId, (string Own, (UniversalInputId Chord, string Key)[] Chords)> targets = new Dictionary<UniversalInputId, (string, (UniversalInputId, string)[])>
            {
                [E] = ("C", new[] { (L, "X"), (R, "Y") }),
                [W] = ("Q", new[] { (L, "Z") }),
            };

            int end = 10 + spacing * events.Count + 10;
            JsmRig rig = JsmRig.FromModel(model);
            (UniversalInputId, int, int)[] presses = windows.Select(pair => (pair.Key, pair.Value.Down, pair.Value.Up)).ToArray();
            HashSet<string> held = new HashSet<string>(StringComparer.Ordinal);
            int edge = 0;
            for (int t = 0; t <= end; t++)
            {
                rig.Run(t, presses);
                for (; edge < rig.Timeline.Count; edge++)
                {
                    if (rig.Timeline[edge].Down) held.Add(rig.Timeline[edge].Output);
                    else held.Remove(rig.Timeline[edge].Output);
                }

                HashSet<string> expected = new HashSet<string>(StringComparer.Ordinal);
                foreach (KeyValuePair<UniversalInputId, (string Own, (UniversalInputId Chord, string Key)[] Chords)> target in targets)
                {
                    if (!HeldAt(target.Key, t)) continue;
                    int pressedAt = windows[target.Key].Down;
                    List<string> chorded = target.Value.Chords.Where(chord => HeldAt(chord.Chord, pressedAt)).Select(chord => chord.Key).ToList();
                    if (chorded.Count > 0) expected.UnionWith(chorded);
                    else expected.Add(target.Value.Own);
                }

                if (!held.SetEquals(expected))
                {
                    return string.Join(" ", events.Select(item => item.Button + (item.Down ? "+" : "-"))) + ": at " + t + " held {" +
                        string.Join(",", held.OrderBy(s => s)) + "}, expected {" + string.Join(",", expected.OrderBy(s => s)) + "} (" + rig.Describe() + ")";
                }
            }

            return held.Count == 0 ? null : "still held at the end: " + string.Join(",", held);
        }

        // Nothing new is saved: the JSON of a chorded press, its serializer round trip and its
        // copy are what they were (one setting, Trigger, written by enum name).
        [TestMethod]
        public void SerializerAndCopy_AreUnchanged()
        {
            ChordedPressFunc func = new ChordedPressFunc { TriggerButton = JoypadActionCodes.BtnLShoulder };
            func.OutputActions.Add(new OutputActionData(OutputActionData.ActionType.Keyboard, 0x58));
            string json = JsonConvert.SerializeObject(new ChordedPressFuncSerializer(func));
            Assert.AreEqual("{\"Type\":\"ChordedPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":88}],\"Settings\":{\"Trigger\":\"X360_LB\"}}", json);

            ChordedPressFunc copy = (ChordedPressFunc)ActionFuncCopyFactory.CopyFunc(func);
            Assert.AreEqual(json, JsonConvert.SerializeObject(new ChordedPressFuncSerializer(copy)));

            UniversalProfile model = ChordOnL();
            JsmRig rig = JsmRig.FromModel(model);
            UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(rig.Mapper, rig.Mapper.ActionProfile, model);
            Assert.AreEqual("X down@50, X up@60", Run(saved, 300, (L, 10, 200), (E, 50, 60)), "the classic save runs the same");
        }

        // No shipped template holds a chorded press, so the change of behaviour does not reach
        // any of them (they still load and save the same: TemplateProfileRoundTripTests).
        [TestMethod]
        public void NoTemplateHoldsAChordedPress()
        {
            List<string> files = TemplateProfileRoundTripTests.TemplateFiles().ToList();
            Assert.IsTrue(files.Count >= 30, "templates: " + files.Count);
            foreach (string file in files)
            {
                Assert.IsFalse(File.ReadAllText(file).Contains("ChordedPress", StringComparison.Ordinal), file);
            }
        }
    }
}

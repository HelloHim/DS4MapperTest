using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;

namespace DS4MapperUnitTests.Jsm
{
    // Chords merged from text, run in the real UniversalMapper (JsmRig, one report per virtual
    // millisecond; JSM_PLAN.md 12.6, Step 11a). Every scenario states when each key goes down AND
    // up, and the chord scenarios have a mutation control: the same assertion run against a
    // deliberately broken profile must fail, so a test cannot pass on silence. The deviations from
    // JoyShockMapper (D1 one report late, D2 a held button switches binding) are pinned exactly.
    [TestClass]
    public class JsmRuntimeChordTests
    {
        private const UniversalInputId L = UniversalInputId.LeftShoulder;
        private const UniversalInputId R = UniversalInputId.RightShoulder;
        private const UniversalInputId E = UniversalInputId.FaceButtonEast;
        private const UniversalInputId W = UniversalInputId.FaceButtonWest;
        private const UniversalInputId S = UniversalInputId.FaceButtonSouth;
        private const UniversalInputId N = UniversalInputId.FaceButtonNorth;

        private const string L4D2 = "W = R E # Reload / Use\nS = SPACE # Jump\nE = CONTROL # Crouch\nN = T # Voice Chat\n\n" +
            "L = Q NONE # Other weapon, hold to select with face button.\nL,W = 3 # Explosives\nL,S = 4 # Pills\nL,E = 5 # Medpack\nL,N = F # Flashlight\n";

        private static UniversalProfile Model(string text) => JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;

        private static string Run(UniversalProfile model, int endMs, params (UniversalInputId, int, int)[] presses)
        {
            return JsmRig.FromModel(model).Run(endMs, presses).Describe();
        }

        // The model with every compiler hold func taken off the chord button's base slot.
        private static UniversalProfile WithoutHoldFunc(UniversalProfile model, UniversalInputId input)
        {
            UniversalProfile broken = model.Clone();
            JObject payload = JsmLayerKit.PayloadIn(broken, 0, input);
            payload["Functions"] = JsmChordHolds.Strip(payload, new[] { 1, 2, 3 })["Functions"];
            return broken;
        }

        // README 1.5, Left 4 Dead 2: hold L and press a face button for an item; L alone taps Q.
        [TestMethod]
        public void L4D2_FromTheReadme()
        {
            UniversalProfile model = Model(L4D2);
            (UniversalInputId, int, int)[] presses =
            {
                (L, 10, 300), (W, 50, 60), (S, 80, 90), (E, 110, 120), (N, 140, 150),
                (W, 400, 410), (L, 500, 550),
            };
            Assert.AreEqual("N3 down@50, N3 up@60, N4 down@80, N4 up@90, N5 down@110, N5 up@120, F down@140, F up@150, " +
                "R down@410, R up@450, Q down@550, Q up@590", Run(model, 700, presses));

            // Mutation control: without the hold func L holds no layer, and W is "R E" again.
            Assert.AreNotEqual("N3 down@50, N3 up@60", Run(WithoutHoldFunc(model, L), 70, (L, 10, 300), (W, 50, 60)));
        }

        [TestMethod]
        public void AChord_WhileItsButtonIsHeld()
        {
            UniversalProfile model = Model("E = C\nL,E = X");
            Assert.AreEqual("X down@50, X up@60, C down@250, C up@260", Run(model, 300, (L, 10, 200), (E, 50, 60), (E, 250, 260)));
            Assert.AreEqual("C down@50, C up@60", Run(WithoutHoldFunc(model, L), 300, (L, 10, 200), (E, 50, 60)), "mutation control");

            UniversalProfile noLayerBinding = model.Clone();
            noLayerBinding.Bindings.RemoveAll(binding => binding.ActionLayer == 1);
            Assert.AreEqual("C down@50, C up@60", Run(noLayerBinding, 300, (L, 10, 200), (E, 50, 60)), "mutation control: an empty layer changes nothing");
        }

        [TestMethod]
        public void ATriggerChord_ZL()
        {
            UniversalProfile model = Model("ZL = RMOUSE\nE = C\nZL,E = X");
            Assert.AreEqual("Mouse3 down@0, X down@10, X up@20, Mouse3 up@30, C down@40, C up@50", Trigger(model));
            Assert.AreEqual("Mouse3 down@0, C down@10, C up@20, Mouse3 up@30, C down@40, C up@50", Trigger(WithoutTriggerHold(model)), "mutation control");
        }

        private static string Trigger(UniversalProfile model)
        {
            JsmRig rig = JsmRig.FromModel(model);
            rig.SetTrigger(UniversalInputId.LeftTrigger, 0.5).Tick(10);
            rig.Press(E).Tick(10).Release(E).Tick(10);
            rig.SetTrigger(UniversalInputId.LeftTrigger, 0.0).Tick(10);
            rig.Press(E).Tick(10).Release(E).Tick(10);
            return rig.Describe();
        }

        private static UniversalProfile WithoutTriggerHold(UniversalProfile model)
        {
            UniversalProfile broken = model.Clone();
            JObject payload = JsmLayerKit.PayloadIn(broken, 0, UniversalInputId.LeftTrigger);
            payload["Functions"] = JsmChordHolds.Strip(payload, new[] { 1 })["Functions"];
            return broken;
        }

        [TestMethod]
        public void AChordButton_ThatIsAlsoBound()
        {
            UniversalProfile model = Model("E = C\nL = Y\nL,E = X");
            Assert.AreEqual("Y down@10, X down@50, X up@60, Y up@200, C down@250, C up@260", Run(model, 300, (L, 10, 200), (E, 50, 60), (E, 250, 260)));
        }

        // Latest pressed chord wins; a button the latest chord does not bind falls back to the
        // earlier chord, then to the base (JSM's chord stack).
        [TestMethod]
        public void TwoStackedChords_LatestWins_AndFallsBack()
        {
            UniversalProfile model = Model("E = C\nW = Q\nL,E = X\nL,W = Z\nR,E = Y");
            (UniversalInputId, int, int)[] presses = { (L, 10, 300), (R, 20, 200), (E, 50, 60), (W, 70, 80), (E, 250, 260), (W, 270, 280), (E, 350, 360) };
            const string Expected = "Y down@50, Y up@60, Z down@70, Z up@80, X down@250, X up@260, Z down@270, Z up@280, C down@350, C up@360";
            Assert.AreEqual(Expected, Run(model, 400, presses));

            // R first, then L: L is the latest.
            Assert.AreEqual("X down@50, X up@60", Run(model, 100, (R, 10, 100), (L, 20, 100), (E, 50, 60)));

            // Mutation control: R holding L's layer instead of its own.
            UniversalProfile broken = model.Clone();
            JsmLayerKit.PayloadIn(broken, 0, R)["Functions"] = JArray.Parse("[" + JsmLayerKit.HoldLayer(1) + "]");
            Assert.AreNotEqual(Expected, Run(broken, 400, presses));
        }

        // A chord button that is a target of another chord keeps its chord inside that chord's layer.
        [TestMethod]
        public void AChordButton_InsideAnotherChord()
        {
            UniversalProfile model = Model("E = C\nL,E = X\nR,L = K\nR,E = Y");
            Assert.AreEqual("K down@20, X down@50, X up@60, K up@100", Run(model, 150, (R, 10, 150), (L, 20, 100), (E, 50, 60)));

            UniversalProfile broken = model.Clone();
            JObject inR = JsmLayerKit.PayloadIn(broken, 2, L);
            inR["Functions"] = JsmChordHolds.Strip(inR, new[] { 1 })["Functions"];
            Assert.AreEqual("K down@20, Y down@50, Y up@60, K up@100", Run(broken, 150, (R, 10, 150), (L, 20, 100), (E, 50, 60)), "mutation control");
        }

        // Deviation D2 (Step 11a spike 4): a held button switches binding when the chord changes.
        // JSM keeps the binding it was pressed with: C 10-300 for the first, X 50-200 for the second.
        [TestMethod]
        public void D2_AHeldTarget_SwitchesBindingWhenTheChordChanges()
        {
            UniversalProfile model = Model("E = C\nL,E = X");
            Assert.AreEqual("C down@10, C up@50, X down@51, X up@100, C down@101, C up@300", Run(model, 400, (E, 10, 300), (L, 50, 100)), "target pressed before the chord");
            Assert.AreEqual("X down@50, X up@100, C down@101, C up@200", Run(model, 400, (L, 10, 100), (E, 50, 200)), "chord released before the target");
            Assert.IsTrue(JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "E = C\nL,E = X").Diagnostics
                .Any(d => d.Code == DS4MapperTest.Jsm.Document.JsmDiagnosticCodes.HeldButtonRebinds && d.Line == 2), "the line says so");
        }

        // Deviation D1 (Step 11a spike 1): the chord applies one report after its press and stops one
        // report after its release, for a button pressed in the same report. Pinned so it cannot grow.
        [TestMethod]
        public void D1_TheChordAppliesOneReportLate()
        {
            UniversalProfile model = Model("E = C\nL,E = X");
            Assert.AreEqual("X down@11, X up@300", Run(model, 400, (L, 10, 400), (E, 10, 300)), "same report as the chord: no C is sent, X one report later");
            Assert.AreEqual("X down@11, X up@300", Run(model, 400, (L, 10, 400), (E, 11, 300)), "one report later: X at once");
            Assert.AreEqual("C down@101, C up@300", Run(model, 400, (L, 10, 100), (E, 100, 300)), "same report as the release");
            Assert.AreEqual("C down@101, C up@300", Run(model, 400, (L, 10, 100), (E, 101, 300)));
        }

        // Every order of the presses and releases of two chords and two targets (2,520): after every
        // report each key that is down belongs to a binding of a held button, and nothing is left
        // down at the end. The mutation control (a chord whose layer is never removed) fails.
        [TestMethod]
        public void EveryOrderOfTwoChordsAndTwoTargets_LeavesNothingStuck()
        {
            UniversalProfile model = Model("E = C\nW = Q\nL,E = X\nL,W = Z\nR,E = Y");
            JsmLayerKit.ChordScenario scenario = JsmLayerKit.ChordScenario.TwoChordsTwoTargets();
            int orders = 0;
            foreach (List<(UniversalInputId Button, bool Down)> order in JsmLayerKit.Orders(scenario.Buttons))
            {
                orders++;
                string failure = scenario.Check(model, order, 3);
                Assert.IsNull(failure, failure);
            }

            Assert.AreEqual(2520, orders);

            UniversalProfile broken = model.Clone();
            JsmLayerKit.PayloadIn(broken, 0, L)["Functions"] = JArray.Parse("[" + F("NormalPress", "{\"Type\":\"ApplyActionLayer\",\"Layer\":1,\"Settings\":{\"ChangeCondition\":\"Pressed\"}}") + "]");
            Assert.IsTrue(JsmLayerKit.Orders(scenario.Buttons).Take(200).Any(order => scenario.Check(broken, order, 3) != null), "mutation control");
        }

        // A UI layer next to chord layers keeps working, held by its own UI hold func.
        [TestMethod]
        public void AUiLayer_NextToChordLayers_KeepsWorking()
        {
            UniversalProfile model = Model("E = C\nW = Q");
            JsmLayerKit.AddLayer(model, 1, "My layer");
            JsmLayerKit.Bind(model, 1, W, P(F("NormalPress", K("U"))));
            JsmLayerKit.AddFunc(model, 0, R, JsmLayerKit.HoldLayer(1));
            UniversalProfile merged = JsmMergeTestKit.Merge(model, "E = C\nW = Q\nL,E = X").Model;
            Assert.AreEqual("X down@50, X up@60, U down@150, U up@160, Q down@250, Q up@260",
                Run(merged, 300, (L, 10, 100), (E, 50, 60), (R, 110, 200), (W, 150, 160), (W, 250, 260)));
        }
    }
}

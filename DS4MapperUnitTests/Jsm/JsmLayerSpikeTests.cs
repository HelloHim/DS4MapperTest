using DS4MapperTest;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.GyroActions;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;

namespace DS4MapperUnitTests.Jsm
{
    // The Step 11a spikes (JSM_PLAN.md 13, Step 11): how the app's action layers and
    // HoldActionLayer outputs behave when they carry JSM chords, compared with
    // JoyShockMapper at commit bb69784 (src/DigitalButton.cpp: a button's binding is fixed
    // when it is pressed, _nameToRelease; chords are looked up latest pressed first).
    // Profiles are UniversalProfiles built by hand (JsmLayerKit) and run in the real
    // UniversalMapper through JsmRig: one report per virtual millisecond, "K down@60"
    // meaning the key went down in the report at t = 60. The app applies queued layer
    // changes at the end of a mapping pass (UniversalMapper.ProcessSnapshot calls
    // ProcessActionSetLayerChecks after every input and before the keyboard sync), so a
    // change made by the report at t is seen by the inputs of the report at t + 1.
    [TestClass]
    public class JsmLayerSpikeTests
    {
        private const UniversalInputId L = UniversalInputId.LeftShoulder;
        private const UniversalInputId R = UniversalInputId.RightShoulder;
        private const UniversalInputId E = UniversalInputId.FaceButtonEast;
        private const UniversalInputId W = UniversalInputId.FaceButtonWest;

        private static string Press(string key) => F("NormalPress", K(key));

        // E = C, layer 1 "JSM chord L" with E = X, and L holding layer 1.
        private static UniversalProfile OneChord(string baseText = "E = C")
        {
            UniversalProfile model = JsmLayerKit.Base(baseText);
            JsmLayerKit.AddLayer(model, 1, "JSM chord L");
            JsmLayerKit.Bind(model, 1, E, P(Press("X")));
            JsmLayerKit.AddFunc(model, 0, L, JsmLayerKit.HoldLayer(1));
            return model;
        }

        // E = C, W = Q; layer 1 (chord L): E = X, W = Z; layer 2 (chord R): E = Y.
        private static UniversalProfile TwoChords()
        {
            UniversalProfile model = JsmLayerKit.Base("E = C\nW = Q");
            JsmLayerKit.AddLayer(model, 1, "JSM chord L");
            JsmLayerKit.AddLayer(model, 2, "JSM chord R");
            JsmLayerKit.Bind(model, 1, E, P(Press("X")));
            JsmLayerKit.Bind(model, 1, W, P(Press("Z")));
            JsmLayerKit.Bind(model, 2, E, P(Press("Y")));
            JsmLayerKit.Bind(model, 0, L, P(JsmLayerKit.HoldLayer(1)));
            JsmLayerKit.Bind(model, 0, R, P(JsmLayerKit.HoldLayer(2)));
            return model;
        }

        private static string Run(UniversalProfile model, int endMs, params (UniversalInputId, int, int)[] presses)
        {
            return JsmRig.FromModel(model).Run(endMs, presses).Describe();
        }

        // SPIKE 1. A ButtonAction whose NormalPress has one HoldActionLayer output.
        //
        // JSON (as stored and as the classic save writes it):
        //   {"Type":"NormalPress","OutputActions":[{"Type":"HoldActionLayer","Layer":1}]}
        // "Layer" is the layer's POSITION in the set's layer list (ActionSet.AddActionLayer
        // indexes actionLayers[i]); the universal model keeps positions equal to indexes as
        // long as the indexes have no gap (spike 8). There is no set field: a hold layer
        // always acts on the current set.
        //
        // Replacement: a layer's ButtonAction REPLACES the whole base action of that button
        // (the legacy loader does not soft-copy button actions, Mapper.cs). With E = C D_ in
        // the base and E = X in the layer, holding E for 290 ms under L gives only X: the
        // base hold D never fires.
        //
        // Delay (deviation D1): the layer is applied at the end of the pass that saw the
        // chord press, so a target pressed one report later uses the layer. At 1 ms reports:
        // L at 10 and E at 11 gives X at 11, one report (1 ms) after the chord. E pressed in
        // the SAME report as L is first pressed through the base binding and is switched in
        // the same pass, before the keyboard sync, so the base key is never sent and the
        // layer binding goes down one report later (X at 11). A chord release at t removes
        // the layer at the end of the pass at t, symmetrically: a target pressed at t (the
        // first report without L) is pressed through the layer and switched in the same pass,
        // so its base binding goes down at t + 1; a target pressed from t + 1 gets the base
        // binding at once, and a target held from before switches back (spike 4). In JSM the
        // chord is looked up when the target is pressed, so the delay there is zero.
        [TestMethod]
        public void Spike1_HoldActionLayer_ReplacesTheButtonOnePassAfterThePress()
        {
            UniversalProfile model = OneChord("E = C D_");
            Assert.AreEqual("{\"Id\":1,\"ActionMode\":\"ButtonAction\",\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"HoldActionLayer\",\"Layer\":1}]}]}",
                JsmLayerKit.PayloadIn(model, 0, L).ToString(Formatting.None));

            // The whole base action is replaced: no C, no D.
            Assert.AreEqual("X down@11, X up@300", Run(model, 400, (L, 10, 400), (E, 11, 300)));
            Assert.AreEqual("X down@12, X up@300", Run(model, 400, (L, 10, 400), (E, 12, 300)));

            UniversalProfile plain = OneChord();
            Assert.AreEqual("X down@11, X up@300", Run(plain, 400, (L, 10, 400), (E, 10, 300)), "same report: C is never sent");

            // Chord released at 100 (last held at 99).
            Assert.AreEqual("X down@99, X up@100", Run(plain, 400, (L, 10, 100), (E, 99, 100)));
            Assert.AreEqual("C down@101, C up@300", Run(plain, 400, (L, 10, 100), (E, 100, 300)), "same report as the release");
            Assert.AreEqual("C down@200, C up@300", Run(plain, 400, (L, 10, 100), (E, 200, 300)));
        }

        // SPIKE 2. A chord button with no binding of its own: a ButtonAction holding only the
        // hold-layer func works (spike 1's L). A chord button that is also bound (L = Y) keeps
        // its own func next to the hold-layer func, two NormalPress funcs, and both work:
        // Y is held for as long as L and X comes from E under the chord.
        [TestMethod]
        public void Spike2_ChordButton_WithAndWithoutItsOwnBinding()
        {
            Assert.AreEqual("X down@50, X up@100", Run(OneChord(), 400, (L, 10, 300), (E, 50, 100)));

            UniversalProfile bound = OneChord("E = C\nL = Y");
            Assert.AreEqual("{\"Id\":1,\"ActionMode\":\"ButtonAction\",\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"Y\"}],\"Settings\":{\"Interruptable\":false}},{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"HoldActionLayer\",\"Layer\":1}]}]}",
                JsmLayerKit.PayloadIn(bound, 0, L).ToString(Formatting.None));
            Assert.AreEqual("Y down@10, X down@50, X up@100, Y up@300", Run(bound, 400, (L, 10, 300), (E, 50, 100)));

            // Found while merging the README's "L = Q NONE": next to a hold, double or simultaneous
            // press on the same button the hold-layer func must not be interruptable. A regular press
            // with Interruptable on (the default) waits for that func's decision window and is
            // cancelled when it claims the press (ButtonAction.ConfigureRegularPressInterruptDelay),
            // so the layer never applies: E gives C at 50 and at 200. With
            // "Settings":{"Interruptable":false} the layer applies at the press, as in JSM, and the
            // tap of L still works (Q at the release of a short press).
            UniversalProfile tapHold = JsmLayerKit.Base("E = C\nL = Q NONE");
            JsmLayerKit.AddLayer(tapHold, 1, "JSM chord L");
            JsmLayerKit.Bind(tapHold, 1, E, P(Press("X")));
            JsmLayerKit.AddFunc(tapHold, 0, L, JsmLayerKit.HoldLayer(1));
            Assert.AreEqual("C down@50, C up@60, C down@200, C up@210", Run(tapHold, 400, (L, 10, 300), (E, 50, 60), (E, 200, 210)));

            JArray funcs = (JArray)JsmLayerKit.PayloadIn(tapHold, 0, L)["Functions"];
            funcs[funcs.Count - 1] = JObject.Parse(JsmLayerKit.CompilerHold(1));
            Assert.AreEqual("X down@50, X up@60, X down@200, X up@210", Run(tapHold, 400, (L, 10, 300), (E, 50, 60), (E, 200, 210)));
            Assert.AreEqual("X down@30, X up@40, Q down@60, Q up@100", Run(tapHold, 400, (L, 10, 60), (E, 30, 40)));
        }

        // SPIKE 3. Two chords stacked. ActionSet.AddActionLayer copies the new layer's actions
        // over the composite, so the latest pressed chord wins; a button the latest layer does
        // not bind keeps the earlier layer's binding (W under L then R is Z), and releasing a
        // chord rebuilds the composite from the remaining layers latest first
        // (RemovePartialActionLayer). This is JSM's rule (walk the held chords latest first and
        // use the first with a binding). No difference found for presses in different reports.
        //
        // A chord button that is a target in another chord's layer (R,L = K) must carry the
        // hold-layer func in that layer too: without it, L pressed while R is held gives K but
        // not the L layer (E stays C).
        [TestMethod]
        public void Spike3_StackedChords_LatestWinsAndFallsBack()
        {
            UniversalProfile model = TwoChords();
            Assert.AreEqual("Y down@50, Y up@60, Z down@70, Z up@80", Run(model, 400, (L, 10, 300), (R, 20, 300), (E, 50, 60), (W, 70, 80)));
            Assert.AreEqual("X down@50, X up@60, Z down@70, Z up@80", Run(model, 400, (R, 10, 300), (L, 20, 300), (E, 50, 60), (W, 70, 80)));
            Assert.AreEqual("X down@150, X up@160, Z down@170, Z up@180", Run(model, 400, (L, 10, 300), (R, 20, 100), (E, 150, 160), (W, 170, 180)));
            Assert.AreEqual("Y down@150, Y up@160, Q down@170, Q up@180", Run(model, 400, (L, 10, 100), (R, 20, 300), (E, 150, 160), (W, 170, 180)));

            UniversalProfile target = JsmLayerKit.Base("E = C");
            JsmLayerKit.AddLayer(target, 1, "JSM chord L");
            JsmLayerKit.AddLayer(target, 2, "JSM chord R");
            JsmLayerKit.Bind(target, 1, E, P(Press("X")));
            JsmLayerKit.Bind(target, 2, L, P(Press("K")));
            JsmLayerKit.Bind(target, 0, L, P(JsmLayerKit.HoldLayer(1)));
            JsmLayerKit.Bind(target, 0, R, P(JsmLayerKit.HoldLayer(2)));
            Assert.AreEqual("K down@20, C down@50, C up@60, K up@300", Run(target, 400, (R, 10, 300), (L, 20, 300), (E, 50, 60)), "without the func in R's layer");

            JsmLayerKit.AddFunc(target, 2, L, JsmLayerKit.HoldLayer(1));
            Assert.AreEqual("K down@20, X down@50, X up@60, K up@300", Run(target, 400, (R, 10, 300), (L, 20, 300), (E, 50, 60)));
            Assert.AreEqual("K down@20, K up@100, C down@150, C up@160", Run(target, 400, (R, 10, 300), (L, 20, 100), (E, 150, 160)));

            // R released first: L's action in R's layer (K and the hold func) is released and L
            // falls back to its base action, which applies layer 1 again; L's layer is kept.
            Assert.AreEqual("K down@20, K up@100, X down@150, X up@160", Run(target, 400, (R, 10, 100), (L, 20, 300), (E, 150, 160)));
        }

        // SPIKE 3, the app bug. Mapper keeps ONE queued layer change (queuedActionLayer and
        // applyQueuedActionLayer), overwritten by every HoldActionLayer press or release in the
        // pass. Two chord changes in the same report keep only the last one:
        //  - L and R pressed in the same report: only R's layer is applied; W gives Q, not Z,
        //    until L is released and pressed again;
        //  - L released and R pressed in the same report: L's layer is never removed. After R
        //    is released E gives X and W gives Z with nothing held (a stuck modeshift), until
        //    L is pressed and released again;
        //  - a dual stage trigger with a hold-layer func on both pulls, released from a full
        //    pull to zero in one report: the soft pull's layer stays applied.
        // JSM has no such limit. No key is left down in any of these; the wrong layer is.
        // Recorded as deviation D7 (JSM_PLAN.md "Step 11a results").
        [TestMethod]
        public void Spike3_TwoChordChangesInOneReport_KeepOnlyTheLast()
        {
            UniversalProfile model = TwoChords();
            Assert.AreEqual("Y down@50, Y up@60, Q down@70, Q up@80", Run(model, 400, (L, 10, 300), (R, 10, 300), (E, 50, 60), (W, 70, 80)));
            Assert.AreEqual("Y down@150, Y up@160, Z down@170, Z up@180, X down@250, X up@260, Z down@270, Z up@280",
                Run(model, 400, (L, 10, 100), (R, 100, 200), (E, 150, 160), (W, 170, 180), (E, 250, 260), (W, 270, 280)));

            // Pressing and releasing L again clears the stuck layer.
            Assert.AreEqual("Y down@150, Y up@160, Z down@170, Z up@180, C down@350, C up@360",
                Run(model, 400, (L, 10, 100), (R, 100, 200), (E, 150, 160), (W, 170, 180), (L, 300, 310), (E, 350, 360)));

            UniversalProfile dual = JsmLayerKit.Base("E = C");
            JsmLayerKit.AddLayer(dual, 1, "JSM chord ZL");
            JsmLayerKit.AddLayer(dual, 2, "JSM chord ZLF");
            JsmLayerKit.Bind(dual, 1, E, P(Press("X")));
            JsmLayerKit.Bind(dual, 2, E, P(Press("Y")));
            JsmLayerKit.Bind(dual, 0, UniversalInputId.LeftTrigger, JObject.Parse("{\"ActionMode\":\"TriggerDualStageAction\",\"SoftPull\":{\"Functions\":[" + JsmLayerKit.HoldLayer(1) +
                "]},\"FullPull\":{\"Functions\":[" + JsmLayerKit.HoldLayer(2) + "]},\"Settings\":{\"DualStageMode\":\"Threshold\"}}"));
            JsmRig rig = JsmRig.FromModel(dual);
            rig.SetTrigger(UniversalInputId.LeftTrigger, 0.5).Tick(10);
            rig.SetTrigger(UniversalInputId.LeftTrigger, 1.0).Press(UniversalInputId.LeftTriggerFullPull).Tick(10);
            rig.Press(E).Tick(10).Release(E).Tick(10);
            rig.SetTrigger(UniversalInputId.LeftTrigger, 0.0).Release(UniversalInputId.LeftTriggerFullPull).Tick(10);
            rig.Press(E).Tick(10).Release(E).Tick(10);
            Assert.AreEqual("Y down@20, Y up@30, X down@50, X up@60", rig.Describe(), "the soft pull's layer is stuck");
        }

        // SPIKE 4. Release behaviour (deviation D2). JSM fixes a button's binding at its own
        // press: a target pressed before the chord keeps its base binding until it is released,
        // and a target pressed under the chord keeps the chord binding after the chord is
        // released. The app switches a held target at every layer change: the old outputs go
        // up in the pass that changes the layer and the new binding starts one report later as
        // a fresh press (its hold and tap timers start again). No key is stuck and nothing is
        // released twice.
        //   E held 10-300, L held 50-100: C 10-50, X 51-100, C 101-300 (JSM: C 10-300).
        //   L held 10-100, E held 50-200: X 50-100, C 101-200 (JSM: X 50-200).
        //   With E = C D_: E held 10-300 and L 50-100 gives D at 251 = 101 + 150 (JSM: D at 161).
        //
        // OutputActionData.skipRelease does not change this: it is set by the mapper when a
        // HoldActionLayer output is pressed and cleared on its release, but no code reads it
        // (no Release path checks it), and the profile serializer ignores a "skipRelease" key
        // (it loads as false and is not written back). It cannot be configured.
        [TestMethod]
        public void Spike4_HeldTarget_SwitchesBindingAtEveryLayerChange()
        {
            UniversalProfile model = OneChord();
            Assert.AreEqual("C down@10, C up@50, X down@51, X up@100, C down@101, C up@300", Run(model, 400, (E, 10, 300), (L, 50, 100)));
            Assert.AreEqual("X down@50, X up@100, C down@101, C up@200", Run(model, 400, (L, 10, 100), (E, 50, 200)));
            StringAssert.EndsWith(Run(OneChord("E = C D_"), 400, (E, 10, 300), (L, 50, 100)), "D down@251, D up@300");

            UniversalProfile skip = JsmLayerKit.Base("E = C");
            JsmLayerKit.AddLayer(skip, 1, "JSM chord L");
            JsmLayerKit.Bind(skip, 1, E, P(Press("X")));
            JsmLayerKit.Bind(skip, 0, L, P(F("NormalPress", "{\"Type\":\"HoldActionLayer\",\"Layer\":1,\"skipRelease\":true}")));
            JsmRig rig = JsmRig.FromModel(skip);
            ButtonAction loaded = (ButtonAction)rig.Mapper.ActionProfile.ActionSets[0].ActionLayers[0].buttonActionDict["LeftShoulder"];
            Assert.IsFalse(loaded.ActionFuncs[0].OutputActions[0].skipRelease, "the key is not read");
            Assert.AreEqual("C down@10, C up@50, X down@51, X up@100, C down@101, C up@300", rig.Run(400, (E, 10, 300), (L, 50, 100)).Describe());
            string saved = string.Concat(UniversalClassicProfileProjector.BuildUpdatedProfile(rig.Mapper, rig.Mapper.ActionProfile, skip)
                .ActionSets[0].Layers[0].Actions.Select(action => action.ToString(Formatting.None)));
            Assert.IsFalse(saved.Contains("skipRelease"), saved);
        }

        // SPIKE 5. Chord buttons that are not plain buttons. The hold-layer func works in:
        //  - the Functions of a TriggerButtonAction (ZL soft pull, next to ZL = RMOUSE or alone);
        //  - the SoftPull and FullPull of a TriggerDualStageAction (ZL and ZLF);
        //  - the ButtonAction of LeftTriggerFullPull (ZLF without a dual stage);
        //  - a StickPadAction direction (LUP, the Bindings.Up Functions);
        //  - a DPadAction direction (UP).
        // Shapes: the func is appended to the Functions list of the slot, exactly as on a
        // button. A layered E = X then applies while the trigger, stick direction or D-pad
        // direction is held. (Dual stage with both pulls as chords and a release from full to
        // zero in one report: spike 3, the app bug.)
        [TestMethod]
        public void Spike5_TriggerStickAndDPadSlots_HostTheHoldLayerFunc()
        {
            UniversalProfile zl = JsmLayerKit.Base("E = C\nZL = RMOUSE");
            JsmLayerKit.AddLayer(zl, 1, "JSM chord ZL");
            JsmLayerKit.Bind(zl, 1, E, P(Press("X")));
            ((JArray)JsmLayerKit.PayloadIn(zl, 0, UniversalInputId.LeftTrigger)["Functions"]).Add(JObject.Parse(JsmLayerKit.HoldLayer(1)));
            Assert.AreEqual("{\"Id\":1,\"ActionMode\":\"TriggerButtonAction\",\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"MouseButton\",\"Code\":\"RightButton\"}],\"Settings\":{\"Interruptable\":false}},{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"HoldActionLayer\",\"Layer\":1}]}]}",
                JsmLayerKit.PayloadIn(zl, 0, UniversalInputId.LeftTrigger).ToString(Formatting.None));
            Assert.AreEqual("Mouse3 down@0, X down@10, X up@20, Mouse3 up@30, C down@40, C up@50", Analog(zl, UniversalInputId.LeftTrigger, 0.5, null));

            UniversalProfile alone = JsmLayerKit.Base("E = C");
            JsmLayerKit.AddLayer(alone, 1, "JSM chord ZL");
            JsmLayerKit.Bind(alone, 1, E, P(Press("X")));
            JsmLayerKit.Bind(alone, 0, UniversalInputId.LeftTrigger, JObject.Parse("{\"ActionMode\":\"TriggerButtonAction\",\"Functions\":[" + JsmLayerKit.HoldLayer(1) + "]}"));
            Assert.AreEqual("X down@10, X up@20, C down@40, C up@50", Analog(alone, UniversalInputId.LeftTrigger, 0.5, null));

            UniversalProfile dual = JsmLayerKit.Base("E = C");
            JsmLayerKit.AddLayer(dual, 1, "JSM chord ZL");
            JsmLayerKit.AddLayer(dual, 2, "JSM chord ZLF");
            JsmLayerKit.Bind(dual, 1, E, P(Press("X")));
            JsmLayerKit.Bind(dual, 2, E, P(Press("Y")));
            JsmLayerKit.Bind(dual, 0, UniversalInputId.LeftTrigger, JObject.Parse("{\"ActionMode\":\"TriggerDualStageAction\",\"SoftPull\":{\"Functions\":[" + JsmLayerKit.HoldLayer(1) +
                "]},\"FullPull\":{\"Functions\":[" + JsmLayerKit.HoldLayer(2) + "]},\"Settings\":{\"DualStageMode\":\"Threshold\"}}"));
            JsmRig dualRig = JsmRig.FromModel(dual);
            dualRig.SetTrigger(UniversalInputId.LeftTrigger, 0.5).Tick(10);
            dualRig.Press(E).Tick(10).Release(E).Tick(10);
            dualRig.SetTrigger(UniversalInputId.LeftTrigger, 1.0).Press(UniversalInputId.LeftTriggerFullPull).Tick(10);
            dualRig.Press(E).Tick(10).Release(E).Tick(10);
            dualRig.SetTrigger(UniversalInputId.LeftTrigger, 0.5).Release(UniversalInputId.LeftTriggerFullPull).Tick(10);
            dualRig.Press(E).Tick(10).Release(E).Tick(10);
            dualRig.SetTrigger(UniversalInputId.LeftTrigger, 0.0).Tick(10);
            dualRig.Press(E).Tick(10).Release(E).Tick(10);
            Assert.AreEqual("X down@10, X up@20, Y down@40, Y up@50, X down@70, X up@80, C down@100, C up@110", dualRig.Describe(), "released through the soft pull");

            UniversalProfile full = JsmLayerKit.Base("E = C");
            JsmLayerKit.AddLayer(full, 1, "JSM chord ZLF");
            JsmLayerKit.Bind(full, 1, E, P(Press("Y")));
            JsmLayerKit.Bind(full, 0, UniversalInputId.LeftTriggerFullPull, P(JsmLayerKit.HoldLayer(1)));
            Assert.AreEqual("Y down@10, Y up@20, C down@40, C up@50", Analog(full, UniversalInputId.LeftTrigger, 1.0, UniversalInputId.LeftTriggerFullPull));

            UniversalProfile stick = JsmLayerKit.Base("E = C\nLUP = 1");
            JsmLayerKit.AddLayer(stick, 1, "JSM chord LUP");
            JsmLayerKit.Bind(stick, 1, E, P(Press("X")));
            JObject stickPayload = JsmLayerKit.PayloadIn(stick, 0, UniversalInputId.LeftStick);
            ((JArray)stickPayload["Bindings"]["Up"]["Functions"]).Add(JObject.Parse(JsmLayerKit.HoldLayer(1)));
            JsmRig stickRig = JsmRig.FromModel(stick);
            stickRig.SetStick(UniversalInputId.LeftStick, 0, 1).Tick(10);
            stickRig.Press(E).Tick(10).Release(E).Tick(10);
            stickRig.SetStick(UniversalInputId.LeftStick, 0, 0).Tick(10);
            stickRig.Press(E).Tick(10).Release(E).Tick(10);
            Assert.AreEqual("N1 down@0, X down@10, X up@20, N1 up@30, C down@40, C up@50", stickRig.Describe());

            UniversalProfile dpad = JsmLayerKit.Base("E = C\nUP = 1");
            JsmLayerKit.AddLayer(dpad, 1, "JSM chord UP");
            JsmLayerKit.Bind(dpad, 1, E, P(Press("X")));
            JObject dpadPayload = JsmLayerKit.PayloadIn(dpad, 0, UniversalInputId.DPadUp);
            ((JArray)dpadPayload["Bindings"]["Up"]["Functions"]).Add(JObject.Parse(JsmLayerKit.HoldLayer(1)));
            Assert.AreEqual("N1 down@10, X down@50, X up@60, N1 up@100, C down@150, C up@160", Run(dpad, 200, (UniversalInputId.DPadUp, 10, 100), (E, 50, 60), (E, 150, 160)));
        }

        // Presses an analog trigger (and its full pull input) for 30 reports with E tapped in
        // the middle, then lets go and taps E again.
        private static string Analog(UniversalProfile model, UniversalInputId trigger, double value, UniversalInputId? fullPull)
        {
            JsmRig rig = JsmRig.FromModel(model);
            rig.SetTrigger(trigger, value);
            if (fullPull.HasValue) rig.Press(fullPull.Value);
            rig.Tick(10);
            rig.Press(E).Tick(10).Release(E).Tick(10);
            rig.SetTrigger(trigger, 0.0);
            if (fullPull.HasValue) rig.Release(fullPull.Value);
            rig.Tick(10);
            rig.Press(E).Tick(10).Release(E).Tick(10);
            return rig.Describe();
        }

        // SPIKE 6 (for Step 11b). A GyroMouseAction in a layer whose payload has only
        // {"ActionMode":"GyroMouseAction","Settings":{"Sensitivity":2}} inherits everything
        // else from the base layer's GyroMouseAction (the loader calls SoftCopyFromParent for
        // a gyro action of the same type; GyroMouse copies every property whose key is not in
        // the layer's JSON): the trigger (AlwaysOn), dead zone, smoothing, vertical
        // sensitivity and the calibration. At 90 deg/s of yaw with GYRO_SENS = 1 and the JSM
        // calibration the base moves 359 counts per 100 ms and the layer 719 (twice; integer
        // remainders), and the base value comes back when the chord is released.
        // So Step 11b can emit partial gyro payloads holding only the changed keys.
        [TestMethod]
        public void Spike6_LayeredGyroMouse_WithOnlySensitivity_InheritsTheRest()
        {
            UniversalProfile model = JsmLayerKit.Base("GYRO_SENS = 1");
            JObject settings = (JObject)JsmLayerKit.PayloadIn(model, 0, UniversalInputId.Gyroscope)["Settings"];
            settings["DeadZone"] = 0.05;
            settings["SmoothingEnabled"] = true;
            JsmLayerKit.AddLayer(model, 1, "JSM chord L");
            JsmLayerKit.Bind(model, 1, UniversalInputId.Gyroscope, JObject.Parse("{\"ActionMode\":\"GyroMouseAction\",\"Settings\":{\"Sensitivity\":2}}"));
            JsmLayerKit.Bind(model, 0, L, P(JsmLayerKit.HoldLayer(1)));

            JsmRig rig = JsmRig.FromModel(model).SetGyro(Math.PI / 2, 0, 0);
            rig.Tick(100);
            int before = rig.MouseX;
            rig.Tick(100);
            int baseCounts = rig.MouseX - before;
            rig.Press(L).Tick(2);
            before = rig.MouseX;
            rig.Tick(100);
            int layerCounts = rig.MouseX - before;
            rig.Release(L).Tick(2);
            before = rig.MouseX;
            rig.Tick(100);
            Assert.AreEqual("359 / 719 / 359", baseCounts + " / " + layerCounts + " / " + (rig.MouseX - before));

            ActionSet set = rig.Mapper.ActionProfile.ActionSets[0];
            GyroMouse baseGyro = (GyroMouse)set.ActionLayers[0].gyroActionDict["Gyroscope"];
            GyroMouse layerGyro = (GyroMouse)set.ActionLayers[1].gyroActionDict["Gyroscope"];
            Assert.AreSame(baseGyro, layerGyro.ParentAction);
            Assert.AreEqual(2.0, layerGyro.mouseParams.sensitivity);
            Assert.AreEqual(baseGyro.mouseParams.verticalSensitivity, layerGyro.mouseParams.verticalSensitivity);
            Assert.AreEqual(0.05, layerGyro.mouseParams.deadzone);
            Assert.IsTrue(layerGyro.mouseParams.smoothing);
            Assert.AreEqual(baseGyro.mouseParams.realWorldCalibration, layerGyro.mouseParams.realWorldCalibration);
            CollectionAssert.AreEqual(baseGyro.mouseParams.gyroTriggerButtons, layerGyro.mouseParams.gyroTriggerButtons);
            Assert.AreEqual(baseGyro.mouseParams.triggerActivates, layerGyro.mouseParams.triggerActivates);
        }

        // SPIKE 7. Layer switches release keys. Two chords (L, R) and two targets (E, W) of
        // TwoChords(), every order of their eight presses and releases (2,520 orders, one
        // event every 3 reports). After every report each key that is down must belong to a
        // binding of a target held now or in the previous report, in the base or in the layer
        // of a chord held now or in the previous report; at the end every key and mouse button
        // is up. Observed: no failure in any order (the app's composite rebuild releases the
        // old binding of every switched target, spike 4). A broken variant whose chord never
        // removes its layer (ApplyActionLayer in place of HoldActionLayer) fails the same check
        // (mutation control).
        [TestMethod]
        public void Spike7_EveryOrderOfTwoChordsAndTwoTargets_LeavesNothingStuck()
        {
            JsmLayerKit.ChordScenario scenario = JsmLayerKit.ChordScenario.TwoChordsTwoTargets();
            UniversalProfile model = TwoChords();
            int orders = 0;
            foreach (List<(UniversalInputId Button, bool Down)> order in JsmLayerKit.Orders(scenario.Buttons))
            {
                orders++;
                string failure = scenario.Check(model, order, 3);
                Assert.IsNull(failure, failure);
            }

            Assert.AreEqual(2520, orders);

            UniversalProfile broken = TwoChords();
            JsmLayerKit.PayloadIn(broken, 0, L)["Functions"] = JArray.Parse("[" + F("NormalPress", "{\"Type\":\"ApplyActionLayer\",\"Layer\":1,\"Settings\":{\"ChangeCondition\":\"Pressed\"}}") + "]");
            int failures = JsmLayerKit.Orders(scenario.Buttons).Take(200).Count(order => scenario.Check(broken, order, 3) != null);
            Assert.IsTrue(failures > 0, "the check must fail when a chord's layer is never removed");
        }

        // SPIKE 8. The classic save. A profile with layers 0 (Default), 1 ("JSM chord L") and 2
        // ("My layer", a UI layer held by R) keeps its layer indexes, names, bindings and the
        // hold-layer funcs through UniversalClassicProfileProjector.BuildUpdatedProfile and a
        // UniversalProfileStore save and load, and still runs. The layer name round trips.
        // The registry can rely on (set, index, name).
        //
        // Layer indexes must stay without gaps. The runtime and the legacy loader address a
        // layer by its position in the set's list (Mapper binds mapping.ActionLayer as a list
        // index; HoldActionLayer's "Layer" is a list index), while the model and the save keep
        // the stored index. With layer 1 deleted from the model and layer 2 kept, the profile
        // validates but at runtime the UI layer sits at position 1: R's HoldActionLayer 2 does
        // nothing, the layer's bindings are dropped by the loader, and the classic save writes
        // the layer with no bindings (lost). So a chord layer below another layer is never
        // deleted (it would renumber or orphan the layers above it).
        // (The classic editor's own "remove layer" leaves the same gap; app issue, not changed.)
        [TestMethod]
        public void Spike8_ClassicSave_KeepsLayerIndexesNamesAndHoldFuncs()
        {
            UniversalProfile model = JsmLayerKit.Base("E = C\nW = Q");
            JsmLayerKit.AddLayer(model, 1, "JSM chord L");
            JsmLayerKit.AddLayer(model, 2, "My layer");
            JsmLayerKit.Bind(model, 1, E, P(Press("X")));
            JsmLayerKit.Bind(model, 2, W, P(Press("Z")));
            JsmLayerKit.Bind(model, 0, L, P(JsmLayerKit.HoldLayer(1)));
            JsmLayerKit.Bind(model, 0, R, P(JsmLayerKit.HoldLayer(2)));

            JsmRig rig = JsmRig.FromModel(model);
            UniversalProfile projected = UniversalClassicProfileProjector.BuildUpdatedProfile(rig.Mapper, rig.Mapper.ActionProfile, model);
            Assert.AreEqual("0:Default; 1:JSM chord L; 2:My layer", Layers(projected));
            Assert.AreEqual("1:FaceButtonEast; 2:FaceButtonWest", string.Join("; ", projected.Bindings.Where(b => b.ActionLayer > 0).Select(b => b.ActionLayer + ":" + b.Input)));
            Assert.AreEqual("[" + JsmLayerKit.HoldLayer(1) + "]", JsmLayerKit.PayloadIn(projected, 0, L)["Functions"].ToString(Formatting.None));
            Assert.AreEqual("[" + JsmLayerKit.HoldLayer(2) + "]", JsmLayerKit.PayloadIn(projected, 0, R)["Functions"].ToString(Formatting.None));

            string directory = Path.Combine(Path.GetTempPath(), "jsm-layer-spike-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                UniversalProfileStore store = new UniversalProfileStore(directory);
                store.Save(projected);
                UniversalProfile loaded = store.LoadFromPath(store.GetProfilePath(projected.ProfileId));
                Assert.AreEqual("0:Default; 1:JSM chord L; 2:My layer", Layers(loaded));
                Assert.AreEqual("X down@50, X up@60, Z down@150, Z up@160", Run(loaded, 200, (L, 10, 100), (E, 50, 60), (R, 110, 200), (W, 150, 160)));
            }
            finally
            {
                Directory.Delete(directory, true);
            }

            UniversalProfile gap = model.Clone();
            gap.ActionSets[0].Layers.RemoveAll(layer => layer.Index == 1);
            gap.Bindings.RemoveAll(binding => binding.ActionLayer == 1);
            JsmLayerKit.Bind(gap, 0, L, P(Press("K")));
            Assert.IsTrue(UniversalProfileValidator.Validate(gap).IsValid);
            JsmRig gapRig = JsmRig.FromModel(gap);
            Assert.AreEqual("Q down@150, Q up@160", gapRig.Run(200, (R, 110, 200), (W, 150, 160)).Describe(), "the UI layer no longer works");
            UniversalProfile gapSaved = UniversalClassicProfileProjector.BuildUpdatedProfile(gapRig.Mapper, gapRig.Mapper.ActionProfile, gap);
            Assert.AreEqual("0:Default; 2:My layer", Layers(gapSaved));
            Assert.IsFalse(gapSaved.Bindings.Any(binding => binding.ActionLayer == 2), "the classic save loses the UI layer's bindings");
        }

        private static string Layers(UniversalProfile model)
        {
            return string.Join("; ", model.ActionSets.Single(set => set.Index == 0).Layers.OrderBy(layer => layer.Index).Select(layer => layer.Index + ":" + layer.Name));
        }
    }

    // Builds multi layer UniversalProfiles by hand, for the layer spikes and the chord tests.
    internal static class JsmLayerKit
    {
        public static UniversalProfile Base(string text) => JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;

        public static UniversalProfileActionLayer AddLayer(UniversalProfile model, int index, string name)
        {
            UniversalProfileActionLayer layer = new UniversalProfileActionLayer { Index = index, Name = name };
            model.ActionSets.Single(set => set.Index == 0).Layers.Add(layer);
            return layer;
        }

        public static UniversalProfileActionLayer Layer(UniversalProfile model, int index)
        {
            return model.ActionSets.Single(set => set.Index == 0).Layers.Single(layer => layer.Index == index);
        }

        // A plain hold-layer func, as the classic editor makes it (Interruptable left at its default).
        public static string HoldLayer(int layer)
        {
            return F("NormalPress", "{\"Type\":\"HoldActionLayer\",\"Layer\":" + layer + "}");
        }

        // The JSM compiler's hold func (JsmChordHolds.Func): Interruptable off.
        public static string CompilerHold(int layer)
        {
            return F("NormalPress", "{\"Type\":\"HoldActionLayer\",\"Layer\":" + layer + "}", "{\"Interruptable\":false}");
        }

        // Adds an action holding the payload to the layer and binds the input to it.
        public static JObject Bind(UniversalProfile model, int layerIndex, UniversalInputId input, JObject payload)
        {
            UniversalProfileActionLayer layer = Layer(model, layerIndex);
            int id = layer.Actions.Count == 0 ? 0 : layer.Actions.Max(action => (int)action["id"]) + 1;
            payload = (JObject)payload.DeepClone();
            payload["Id"] = id;
            layer.Actions.Add(new JObject { ["id"] = id, ["type"] = (string)payload["ActionMode"], ["payload"] = payload });
            UniversalProfileBinding binding = model.Bindings.FirstOrDefault(item => item.ActionSet == 0 && item.ActionLayer == layerIndex && item.Input == input);
            if (binding != null)
            {
                binding.Action = id;
            }
            else
            {
                model.Bindings.Add(new UniversalProfileBinding
                {
                    ActionSet = 0,
                    ActionLayer = layerIndex,
                    Input = input,
                    ValueKind = UniversalInputCatalog.GetMetadata(input).ValueKind,
                    Action = id,
                    LegacyInput = DS4MapperTest.Universal.Mapping.UniversalLegacyBindingMap.TryGetBinding(input, out var runtime) ? runtime.LegacyBindingId : string.Empty,
                });
            }

            return payload;
        }

        public static JObject PayloadIn(UniversalProfile model, int layerIndex, UniversalInputId input)
        {
            UniversalProfileBinding binding = model.Bindings.SingleOrDefault(item => item.ActionSet == 0 && item.ActionLayer == layerIndex && item.Input == input);
            if (binding == null) return null;
            return (JObject)Layer(model, layerIndex).Actions.Single(action => (int)action["id"] == binding.Action)["payload"];
        }

        // Appends a func to the ButtonAction the input is bound to in the layer (one is created
        // when the input has none or a ButtonNoAction).
        public static void AddFunc(UniversalProfile model, int layerIndex, UniversalInputId input, string func)
        {
            JObject payload = PayloadIn(model, layerIndex, input);
            if (payload == null || (string)payload["ActionMode"] == "ButtonNoAction")
            {
                Bind(model, layerIndex, input, P(func));
                return;
            }

            ((JArray)payload["Functions"]).Add(JObject.Parse(func));
        }

        // Every order of one press and one release per button, each press before its release.
        public static IEnumerable<List<(UniversalInputId Button, bool Down)>> Orders(IReadOnlyList<UniversalInputId> buttons)
        {
            return Walk(buttons, buttons.ToDictionary(button => button, button => 0), new List<(UniversalInputId, bool)>());
        }

        private static IEnumerable<List<(UniversalInputId Button, bool Down)>> Walk(IReadOnlyList<UniversalInputId> buttons,
            Dictionary<UniversalInputId, int> state, List<(UniversalInputId Button, bool Down)> current)
        {
            if (current.Count == buttons.Count * 2)
            {
                yield return new List<(UniversalInputId, bool)>(current);
                yield break;
            }

            foreach (UniversalInputId button in buttons)
            {
                if (state[button] == 2) continue;
                state[button]++;
                current.Add((button, state[button] == 1));
                foreach (List<(UniversalInputId Button, bool Down)> order in Walk(buttons, state, current))
                {
                    yield return order;
                }

                current.RemoveAt(current.Count - 1);
                state[button]--;
            }
        }

        // Chord buttons, targets and the key each target sends in the base and under each
        // chord, with the "every key that is down has a binding" check of spike 7.
        internal sealed class ChordScenario
        {
            public IReadOnlyList<UniversalInputId> Buttons { get; }
            private readonly Dictionary<(UniversalInputId Target, UniversalInputId? Chord), string> outputs;

            public ChordScenario(IReadOnlyList<UniversalInputId> chords, Dictionary<(UniversalInputId, UniversalInputId?), string> outputs)
            {
                this.outputs = outputs;
                Buttons = chords.Concat(outputs.Keys.Select(key => key.Item1).Distinct()).ToList();
            }

            public static ChordScenario TwoChordsTwoTargets()
            {
                return new ChordScenario(new[] { UniversalInputId.LeftShoulder, UniversalInputId.RightShoulder },
                    new Dictionary<(UniversalInputId, UniversalInputId?), string>
                    {
                        [(UniversalInputId.FaceButtonEast, null)] = "C",
                        [(UniversalInputId.FaceButtonEast, UniversalInputId.LeftShoulder)] = "X",
                        [(UniversalInputId.FaceButtonEast, UniversalInputId.RightShoulder)] = "Y",
                        [(UniversalInputId.FaceButtonWest, null)] = "Q",
                        [(UniversalInputId.FaceButtonWest, UniversalInputId.LeftShoulder)] = "Z",
                    });
            }

            // Runs the order with 'spacing' reports between events. Null when every report
            // passes, otherwise what went wrong.
            public string Check(UniversalProfile model, IReadOnlyList<(UniversalInputId Button, bool Down)> order, int spacing)
            {
                List<(UniversalInputId Button, bool Down)> events = order.ToList();
                Dictionary<UniversalInputId, (int Down, int Up)> windows = Buttons.ToDictionary(button => button,
                    button => (10 + spacing * events.IndexOf((button, true)), 10 + spacing * events.IndexOf((button, false))));
                (UniversalInputId, int, int)[] presses = windows.Select(pair => (pair.Key, pair.Value.Down, pair.Value.Up)).ToArray();
                int end = 10 + spacing * events.Count + 10;
                JsmRig rig = JsmRig.FromModel(model);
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

                    HashSet<string> allowed = Allowed(windows, t);
                    string extra = held.FirstOrDefault(output => !allowed.Contains(output));
                    if (extra != null)
                    {
                        return Describe(events) + ": " + extra + " held at " + t + " with no binding for it (" + rig.Describe() + ")";
                    }
                }

                return held.Count == 0 ? null : Describe(events) + ": still held at the end: " + string.Join(",", held) + " (" + rig.Describe() + ")";
            }

            // The keys a binding explains at t: of each target held at t or t - 1, in the base or
            // under a chord held at t or t - 1.
            private HashSet<string> Allowed(Dictionary<UniversalInputId, (int Down, int Up)> windows, int t)
            {
                bool Held(UniversalInputId button) => windows[button].Down <= t && t - 1 < windows[button].Up;
                HashSet<string> allowed = new HashSet<string>(StringComparer.Ordinal);
                foreach (KeyValuePair<(UniversalInputId Target, UniversalInputId? Chord), string> pair in outputs)
                {
                    if (Held(pair.Key.Target) && (pair.Key.Chord == null || Held(pair.Key.Chord.Value)))
                    {
                        allowed.Add(pair.Value);
                    }
                }

                return allowed;
            }

            private static string Describe(IReadOnlyList<(UniversalInputId Button, bool Down)> order)
            {
                return string.Join(" ", order.Select(item => item.Button + (item.Down ? "+" : "-")));
            }
        }
    }
}

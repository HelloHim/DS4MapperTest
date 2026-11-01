using DS4MapperTest;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.GyroActions;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;

namespace DS4MapperUnitTests.Jsm
{
    // The Step 11 lightweight chord spikes (JSM_PLAN.md, "Step 11 spike results (lightweight
    // chords)"): how the app's ChordedPressFunc and the gyro's Button Sensitivity Override behave
    // when they carry JSM chords and modeshifts, compared with JoyShockMapper at bb69784 and with
    // the layer version (commits 5cb8952 to 39358b2). Profiles are UniversalProfiles run in the real
    // UniversalMapper through JsmRig: one report per virtual millisecond, "K down@60" meaning the key
    // went down in the report at t = 60.
    //
    // SPIKE A. JSM's rules, from the source at bb69784 (DigitalButton.cpp, JoyShock.cpp, main.cpp,
    // JSMAssignment.hpp, JSMVariable.hpp) and README sections 1.5 and 7:
    //  (a) The chord stack (DigitalButton::Context::chordStack) holds every pressed button, latest
    //      first, with NONE always last. A button is pushed by the base react(Pressed) of every
    //      state, so on the poll of its own press. When B's press resolves its mapping
    //      (GetPressMapping, on entry to ActiveStartPress) the stack is walked from the front and
    //      the first chord with a binding for B wins (skipping B itself); NONE gives B's base
    //      binding. So A held, then B pressed: B uses A,B.
    //  (b) The result is stored in _keyToRelease (and _nameToRelease) and kept until B's release
    //      (ClearKey). B pressed before A keeps its base binding for the whole press; pressing A
    //      while B is held changes nothing for B.
    //  (c) A released while B is held: B keeps the chord binding and its keys until B is released
    //      (taps, holds and turbo of that binding included). The chord only matters at B's press.
    //  (d) Chords have no time window. Only the stack at the moment B's press resolves matters,
    //      and that is the poll of B's press, unless B waits first: a button with SIM mappings waits
    //      in WaitSim up to SIM_PRESS_WINDOW (50 ms), a button with a double press waits in
    //      DblPressStart, and the chord is looked up when the wait ends. Within one poll the buttons
    //      are processed in a fixed order (main.cpp: sticks, D-pad, L, ZL, MINUS, L3, CAPTURE, side
    //      buttons, E, S, N, W, R, ZR, PLUS, HOME, R3), so A and B pressed in the same poll chord only
    //      when A comes first in that order (L,E yes; R,E no). AMBIGUOUS in practice: it depends on
    //      the order, not on the user. A simultaneous press A+B is different: both within
    //      SIM_PRESS_WINDOW (50 ms, not modeshiftable) in either order.
    //  (e) Two chords held: the latest pressed that has a binding for B wins, else the earlier one,
    //      else the base. The stack is a stack of layers; releasing the latest falls back.
    //  (f) The chord button's own binding is untouched: A resolves its own press like any button
    //      (GetPressMapping skips A's own id), so A = Q fires Q on A's press and A = Q NONE taps Q
    //      on a short release, whether or not A was used as a chord. A's press comes first (it is
    //      pressed first), then B's chord binding.
    //  (g) A setting modeshift A,SETTING = v is a ChordedVariable value at A. Every read
    //      (JoyShock::getSetting) walks the chord stack the same way: the latest pressed button
    //      with a value wins, else the base. It is active exactly while A is pressed, whether or
    //      not A has a binding (README 7). The gyro block of the poll reads MIN/MAX_GYRO_SENS and
    //      the thresholds BEFORE the buttons of that poll are processed, so a gyro modeshift takes
    //      effect from the poll after A's press (and ends the poll after A's release).
    //      GYRO_SENS = x y sets both MIN_GYRO_SENS and MAX_GYRO_SENS at that chord (GyroSensAssignment
    //      on both variables); MIN_GYRO_SENS, MAX_GYRO_SENS, MIN_GYRO_THRESHOLD and
    //      MAX_GYRO_THRESHOLD are each a separate modeshift, so A,MIN_GYRO_SENS leaves MAX and the
    //      thresholds to the base (or an earlier chord). Chordable: every JSMSetting with a
    //      JSMAssignment command, which is every setting except the JSMVariable ones in main.cpp
    //      (SIM_PRESS_WINDOW, AUTOLOAD, AUTOCONNECT, GRID_SIZE, HIDE_MINIMIZED, VIRTUAL_CONTROLLER,
    //      RUMBLE, LEFT/RIGHT_TRIGGER_OFFSET, LEFT/RIGHT_TRIGGER_RANGE, AUTO_CALIBRATE_GYRO,
    //      JSM_DIRECTORY). AMBIGUOUS: TICK_TIME and DBL_PRESS_WINDOW are JSMSettings (so the parser
    //      accepts a modeshift) but the README lists TICK_TIME as an exception and the
    //      DBL_PRESS_WINDOW help says "does not support modeshift"; the command table follows the
    //      README for TICK_TIME and the source for DBL_PRESS_WINDOW (JsmCommandTableTests).
    //      GYRO_ON and GYRO_OFF are chordable (README: R,GYRO_ON = NONE\ turns the gyro off while R
    //      is held).
    //
    // UPDATED after the spikes: the Chorded press now behaves like a JSM chord (ButtonAction
    // .ClaimChordedPress, ChordedPressFunc). A chorded press whose trigger is held at the target's
    // press claims it (the target's other functions do not fire) and lasts until the target's
    // release. The assertions that pinned the old behaviour (the target's binding firing too, the
    // chord cut at the trigger's release) now pin the new one; JSM_PLAN.md lists each old and new
    // value. The comments of spike B below describe the behaviour the spikes measured.
    [TestClass]
    public class JsmLightweightChordSpikeTests
    {
        private const UniversalInputId L = UniversalInputId.LeftShoulder;
        private const UniversalInputId R = UniversalInputId.RightShoulder;
        private const UniversalInputId E = UniversalInputId.FaceButtonEast;

        private static string Chorded(string trigger, string key) => F("ChordedPress", K(key), "{\"Trigger\":\"" + trigger + "\"}");

        // The JSM text merged into the baseline, then the given funcs appended to slots of the base layer.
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

        // The layer version: what the Step 11a compiler (reverted, kept on archive/jsm-chord-layers)
        // made of "E = Y\nL,E = X", built by hand: layer 1 "JSM chord L" with E = X, and L holding
        // layer 1 with its non interruptable hold func.
        private static UniversalProfile LayerChord()
        {
            UniversalProfile model = JsmLayerKit.Base("E = Y");
            JsmLayerKit.AddLayer(model, 1, "JSM chord L");
            JsmLayerKit.Bind(model, 1, E, P(F("NormalPress", K("X"))));
            JsmLayerKit.AddFunc(model, 0, L, F("NormalPress", "{\"Type\":\"HoldActionLayer\",\"Layer\":1}", "{\"Interruptable\":false}"));
            return model;
        }

        private static string Run(UniversalProfile model, int endMs, params (UniversalInputId, int, int)[] presses)
        {
            return JsmRig.FromModel(model).Run(endMs, presses).Describe();
        }

        // SPIKE A (pinned side). The command table's chordability of the commands this step needs.
        [TestMethod]
        public void SpikeA_TheGyroModeshiftsAreChordableInJsm()
        {
            foreach (string name in new[] { "GYRO_SENS", "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD",
                "GYRO_SPACE", "GYRO_AXIS_X", "GYRO_AXIS_Y", "MOUSE_X_FROM_GYRO_AXIS", "MOUSE_Y_FROM_GYRO_AXIS", "GYRO_ON", "GYRO_OFF", "E" })
            {
                Assert.IsTrue(JsmCommandTable.Default.TryGet(name, out JsmCommand command), name);
                Assert.IsTrue(command.Info.Chordable, name);
            }

            Assert.IsTrue(JsmCommandTable.Default.TryGet("SIM_PRESS_WINDOW", out JsmCommand sim));
            Assert.IsFalse(sim.Info.Chordable);
        }

        // SPIKE B1. ChordedPressFunc (ActionUtil/ChordedPressFunc.cs).
        // Settings: ONE, "Trigger" (a JoypadActionCodes, StringEnumConverter), written only when it is
        // not Empty. No timing window, no compensation, no Interruptable, no Toggle and no Name in the
        // JSON (the copy factory keeps Name and Toggle, the serializer drops them). The JSON:
        //   {"Type":"ChordedPress","OutputActions":[...],"Settings":{"Trigger":"BtnLShoulder"}}
        // The serializer writes the trigger by enum NAME, and several codes share a value, so a saved
        // profile says "X360_LB" for BtnLShoulder (and "X360_RB", "Axis5" and so on): same value,
        // different text. Anything that compares saved JSON must compare the parsed code.
        // Runtime: Prepare reads mapper.IsButtonActive(Trigger) once, when the host button goes
        // down; UniversalMapper.IsButtonActive reads the CURRENT report (no pass delay) and only knows
        // the ActivationCandidates. The trigger picker (ChordedPressFuncUi.BuildTriggerItems) offers
        // "Unbound" plus mapper.ActionTriggerItems without AlwaysOn: the candidates the controller has.
        // NOT possible as a trigger: D-pad directions, stick directions, mute, quick access and
        // anything else outside the candidates; a D-pad code is accepted by the JSON but never active.
        [TestMethod]
        public void SpikeB1_OneTriggerSetting_TheCandidatesOnly()
        {
            ChordedPressFunc func = new ChordedPressFunc { TriggerButton = JoypadActionCodes.BtnLShoulder, Name = "n", toggleEnabled = true };
            func.OutputActions.Add(new OutputActionData(OutputActionData.ActionType.Keyboard, 0x58));
            Assert.AreEqual("{\"Type\":\"ChordedPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":88}],\"Settings\":{\"Trigger\":\"X360_LB\"}}",
                JsonConvert.SerializeObject(new ChordedPressFuncSerializer(func)));
            Assert.AreEqual("{\"Type\":\"ChordedPress\",\"OutputActions\":[]}", JsonConvert.SerializeObject(new ChordedPressFuncSerializer(new ChordedPressFunc())));
            Assert.AreEqual(JoypadActionCodes.BtnLShoulder, Enum.Parse<JoypadActionCodes>("X360_LB"), "an alias of the same value");

            JsmRig rig = JsmRig.FromModel(ChordOnL());
            JoypadActionCodes[] candidates =
            {
                JoypadActionCodes.BtnSouth, JoypadActionCodes.BtnEast, JoypadActionCodes.BtnWest, JoypadActionCodes.BtnNorth,
                JoypadActionCodes.BtnLShoulder, JoypadActionCodes.BtnRShoulder, JoypadActionCodes.AxisLTrigger, JoypadActionCodes.AxisRTrigger,
                JoypadActionCodes.LTFullPull, JoypadActionCodes.RTFullPull, JoypadActionCodes.BtnLGrip, JoypadActionCodes.BtnRGrip,
                JoypadActionCodes.BtnLGrip2, JoypadActionCodes.BtnRGrip2, JoypadActionCodes.BtnThumbL, JoypadActionCodes.BtnThumbR,
                JoypadActionCodes.LSTouch, JoypadActionCodes.RSTouch, JoypadActionCodes.BtnLSideL, JoypadActionCodes.BtnLSideR,
                JoypadActionCodes.BtnRSideL, JoypadActionCodes.BtnRSideR, JoypadActionCodes.LPadTouch, JoypadActionCodes.RPadTouch,
                JoypadActionCodes.LPadClick, JoypadActionCodes.RPadClick, JoypadActionCodes.CenterPadTouch, JoypadActionCodes.CenterPadClick,
                JoypadActionCodes.BtnSelect, JoypadActionCodes.BtnStart, JoypadActionCodes.BtnMode, JoypadActionCodes.BtnCapture,
                JoypadActionCodes.MiscButton1, JoypadActionCodes.MiscButton2, JoypadActionCodes.MiscButton3, JoypadActionCodes.MiscButton4,
                JoypadActionCodes.MiscButton5, JoypadActionCodes.MiscButton6, JoypadActionCodes.MiscButton7, JoypadActionCodes.MiscButton8,
                JoypadActionCodes.MiscButton9, JoypadActionCodes.MiscButton10, JoypadActionCodes.MiscButton11, JoypadActionCodes.MiscButton12,
                JoypadActionCodes.MiscButton13, JoypadActionCodes.MiscButton14, JoypadActionCodes.MiscButton15, JoypadActionCodes.MiscButton16,
            };
            CollectionAssert.AreEquivalent(new[] { JoypadActionCodes.Empty }.Concat(candidates).ToList(),
                ChordedPressFuncUi.BuildTriggerItems(rig.Mapper).Select(item => item.Code).ToList());

            // Every kind of candidate works as a trigger, the trigger pulls included (AxisLTrigger is
            // any pull above 0, LTFullPull the full pull input).
            foreach ((string code, Action<JsmRig> hold) in new (string, Action<JsmRig>)[]
            {
                ("AxisLTrigger", r => r.SetTrigger(UniversalInputId.LeftTrigger, 0.5)),
                ("LTFullPull", r => r.SetTrigger(UniversalInputId.LeftTrigger, 1.0).Press(UniversalInputId.LeftTriggerFullPull)),
                ("BtnThumbL", r => r.Press(UniversalInputId.LeftStickClick)),
                ("BtnSelect", r => r.Press(UniversalInputId.View)),
                ("BtnLGrip", r => r.Press(UniversalInputId.LeftRearPrimary)),
                ("BtnLSideL", r => r.Press(UniversalInputId.LeftSidePrimary)),
                ("CenterPadClick", r => r.Press(UniversalInputId.PrimaryTouchSurfaceClick)),
                ("LSTouch", r => r.Press(UniversalInputId.LeftStickTouch)),
            })
            {
                JsmRig triggerRig = JsmRig.FromModel(Model("E = Y", (E, Chorded(code, "X"))));
                hold(triggerRig);
                triggerRig.Tick(10).Press(E).Tick(10).Release(E).Tick(10);
                Assert.AreEqual("X down@10, X up@20", triggerRig.Describe(), code);
            }

            Assert.AreEqual("Y down@50, Y up@60", Run(Model("E = Y", (E, Chorded("BtnDPadUp", "X"))), 300, (UniversalInputId.DPadUp, 10, 200), (E, 50, 60)),
                "a D-pad direction is never an active trigger");

            // APP QUIRK: JoypadActionCodes.Empty and AlwaysOn are the same value (JoypadActionCodes.cs:
            // "Empty, AlwaysOn = Empty"), and IsButtonActive(AlwaysOn) is true. A Chorded press left
            // "Unbound" (the editor's default for a new one; no Trigger key in the JSON) fires on every
            // press of its button, like a second regular press.
            Assert.AreEqual(JoypadActionCodes.AlwaysOn, Enum.Parse<JoypadActionCodes>("Empty"));
            Assert.AreEqual("X down@50, Y down@50, X up@60, Y up@60", Run(Model("E = Y", (E, F("ChordedPress", K("X")))), 300, (E, 50, 60)));
        }

        // SPIKE B2 (i), (vi). L held, then E pressed: the Chorded press fires X, and E's regular press
        // fires Y TOO, in the same report (nothing suppresses it: ChordedPressFunc has no
        // canPressInterrupt and ConfigureRegularPressInterruptDelay does not count it). JSM: only X.
        // With no regular press on E (vi) the result is exactly JSM's.
        [TestMethod]
        public void SpikeB2_ChordHeld_TheRegularPressFiresToo()
        {
            UniversalProfile model = ChordOnL();
            Assert.AreEqual("{\"Id\":0,\"ActionMode\":\"ButtonAction\",\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"Y\"}],\"Settings\":{\"Interruptable\":false}}," +
                "{\"Type\":\"ChordedPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"X\"}],\"Settings\":{\"Trigger\":\"BtnLShoulder\"}}]}",
                JsmLayerKit.PayloadIn(model, 0, E).ToString(Formatting.None));
            Assert.AreEqual("X down@50, X up@60, Y down@250, Y up@260", Run(model, 300, (L, 10, 200), (E, 50, 60), (E, 250, 260)));
            Assert.AreEqual("Y down@50, Y up@60", Run(JsmLayerKit.Base("E = Y"), 300, (L, 10, 200), (E, 50, 60)), "mutation control: no chorded func");

            UniversalProfile only = Model("E = NONE", (E, Chorded("BtnLShoulder", "X")));
            Assert.AreEqual("{\"Id\":0,\"ActionMode\":\"ButtonAction\",\"Functions\":[{\"Type\":\"ChordedPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"X\"}],\"Settings\":{\"Trigger\":\"BtnLShoulder\"}}]}",
                JsmLayerKit.PayloadIn(only, 0, E).ToString(Formatting.None));
            Assert.AreEqual("X down@50, X up@60", Run(only, 300, (L, 10, 200), (E, 50, 60), (E, 250, 260)), "only a chorded func: exact");

            // A hold on the target also fires under the chord: E = Y D gives X and D (JSM: X only).
            Assert.AreEqual("X down@50, X up@400", Run(ChordOnL("E = Y D"), 600, (L, 10, 500), (E, 50, 400)));
            Assert.AreEqual("X down@50, X up@60", Run(ChordOnL("E = Y D"), 600, (L, 10, 500), (E, 50, 60)));
        }

        // SPIKE B2 (ii), (d). E pressed 1, 2, 5, 10 or 20 ms BEFORE L: the chord is never seen for
        // that press (the func checks the trigger once, at E's press, and is not re-armed while E is
        // held): only Y, exactly JSM's rule (b). E pressed in the SAME report as L: chorded at once
        // (the trigger is read from the current report), X and Y together; JSM chords L,E in the
        // same poll too (L is processed before E) but not R,E. One report after L: chorded.
        [TestMethod]
        public void SpikeB2_NearSimultaneous_TheBindingIsFixedAtTheTargetsPress()
        {
            UniversalProfile model = ChordOnL();
            foreach (int before in new[] { 1, 2, 5, 10, 20 })
            {
                Assert.AreEqual("Y down@" + (50 - before) + ", Y up@100", Run(model, 300, (L, 50, 200), (E, 50 - before, 100)), before + " ms before");
            }

            Assert.AreEqual("X down@50, X up@100", Run(model, 300, (L, 50, 200), (E, 50, 100)), "same report");
            Assert.AreEqual("X down@51, X up@100", Run(model, 300, (L, 50, 200), (E, 51, 100)), "1 ms after");

            // E held across a full press and release of L: nothing changes for E (JSM: same).
            Assert.AreEqual("Y down@10, Y up@300", Run(model, 400, (E, 10, 300), (L, 50, 100), (L, 150, 200)));
        }

        // SPIKE B2 (iii), (iv). L released while E (and X) is held: X goes up in the report of L's
        // release, E's Y stays down until E's release (ChordedPressFunc.Event re-reads the trigger
        // every report and finishes). JSM keeps X until E's release. Pressing L again while E is
        // still held does not bring X back. E released first: both up together.
        [TestMethod]
        public void SpikeB2_ChordReleasedFirst_CutsTheChordBindingShort()
        {
            UniversalProfile model = ChordOnL();
            Assert.AreEqual("X down@50, X up@200", Run(model, 300, (L, 10, 100), (E, 50, 200)));
            Assert.AreEqual("X down@50, X up@300", Run(model, 400, (L, 10, 100), (L, 150, 200), (E, 50, 300)));
            Assert.AreEqual("X down@50, X up@100", Run(model, 300, (L, 10, 200), (E, 50, 100)));
        }

        // SPIKE B2 (v). Two Chorded presses on E, on L (X) and on R (Z), both chords held: BOTH fire,
        // with Y, in whatever order L and R were pressed. No priority, no fallback (JSM: the latest
        // chord only). The editor allows one Chorded press per binding (CanAddChordedPress is
        // !HasChordedPress), so a second one exists only in a profile written by hand or by code.
        [TestMethod]
        public void SpikeB2_TwoChordedFuncs_AllFire()
        {
            UniversalProfile model = Model("E = Y", (E, Chorded("BtnLShoulder", "X")), (E, Chorded("BtnRShoulder", "Z")));
            Assert.AreEqual("X down@50, Z down@50, X up@60, Z up@60", Run(model, 300, (L, 10, 200), (R, 20, 200), (E, 50, 60)));
            Assert.AreEqual("X down@50, Z down@50, X up@60, Z up@60", Run(model, 300, (R, 10, 200), (L, 20, 200), (E, 50, 60)));
            Assert.AreEqual("X down@50, X up@60", Run(model, 300, (L, 10, 200), (E, 50, 60)));
        }

        // SPIKE B2 (vii), (f). The trigger button's own binding is its own action and fires as usual:
        // L = Q holds Q for the whole press; L = Q NONE taps Q only on a short press. Exactly JSM.
        [TestMethod]
        public void SpikeB2_TheTriggerButtonKeepsItsOwnBinding()
        {
            Assert.AreEqual("Q down@10, X down@50, X up@60, Q up@200", Run(ChordOnL("E = Y\nL = Q"), 300, (L, 10, 200), (E, 50, 60)));
            Assert.AreEqual("X down@50, X up@60, Q down@320, Q up@360", Run(ChordOnL("E = Y\nL = Q NONE"), 400, (L, 10, 200), (E, 50, 60), (L, 300, 320)));
        }

        // SPIKE B2. Hosts: a Chorded press works in a D-pad direction, a trigger in button mode and a
        // stick direction exactly as on a button (the regular press there fires too).
        [TestMethod]
        public void SpikeB2_DPadTriggerAndStickSlotsHostTheFunc()
        {
            UniversalProfile dpad = JsmLayerKit.Base("UP = Y");
            ((JArray)JsmLayerKit.PayloadIn(dpad, 0, UniversalInputId.DPadUp)["Bindings"]["Up"]["Functions"]).Add(JObject.Parse(Chorded("BtnLShoulder", "X")));
            Assert.AreEqual("X down@50, X up@60", Run(dpad, 300, (L, 10, 200), (UniversalInputId.DPadUp, 50, 60)));

            UniversalProfile zl = JsmLayerKit.Base("ZL = Y");
            ((JArray)JsmLayerKit.PayloadIn(zl, 0, UniversalInputId.LeftTrigger)["Functions"]).Add(JObject.Parse(Chorded("BtnLShoulder", "X")));
            Assert.AreEqual("X down@50, X up@60", Run(zl, 300, (L, 10, 200), (UniversalInputId.LeftTrigger, 50, 60)));

            UniversalProfile stick = JsmLayerKit.Base("LUP = Y");
            ((JArray)JsmLayerKit.PayloadIn(stick, 0, UniversalInputId.LeftStick)["Bindings"]["Up"]["Functions"]).Add(JObject.Parse(Chorded("BtnLShoulder", "X")));
            JsmRig stickRig = JsmRig.FromModel(stick);
            stickRig.Press(L).Tick(10).SetStick(UniversalInputId.LeftStick, 0, 1).Tick(10).SetStick(UniversalInputId.LeftStick, 0, 0).Tick(10);
            Assert.AreEqual("X down@10, X up@20", stickRig.Describe());
        }

        // SPIKE B2. No stuck keys: the two chords and two targets of the layer spike 7 (E = C, W = Q,
        // E chorded on L = X and on R = Y, W chorded on L = Z), every one of the 2,520 orders, one
        // event every 3 reports: after every report each key that is down belongs to a binding of a
        // held button, and nothing is down at the end.
        // UPDATED when the Chorded press became a JSM chord (it now outlives its trigger, rule c):
        // the check is ChordedPressTests.ExactCheck, which asks for exactly the keys the rules give
        // after every report, in place of the layer spike's "held chord or held target" check.
        [TestMethod]
        public void SpikeB2_EveryOrderOfTwoChordsAndTwoTargets_LeavesNothingStuck()
        {
            JsmLayerKit.ChordScenario scenario = JsmLayerKit.ChordScenario.TwoChordsTwoTargets();
            UniversalProfile model = Model("E = C\nW = Q", (E, Chorded("BtnLShoulder", "X")), (E, Chorded("BtnRShoulder", "Y")),
                (UniversalInputId.FaceButtonWest, Chorded("BtnLShoulder", "Z")));
            int orders = 0;
            foreach (List<(UniversalInputId Button, bool Down)> order in JsmLayerKit.Orders(scenario.Buttons))
            {
                orders++;
                string failure = ChordedPressTests.ExactCheck(model, order, 3);
                Assert.IsNull(failure, failure);
            }

            Assert.AreEqual(2520, orders);
        }

        // SPIKE B4. Round trips: the copy factory keeps the trigger, outputs, Name and Toggle; the
        // classic save (UniversalClassicProfileProjector.BuildUpdatedProfile) keeps the func with its
        // trigger, written under the alias name, and the saved profile still runs the same.
        [TestMethod]
        public void SpikeB4_CopyAndClassicSave_KeepTheFunc()
        {
            ChordedPressFunc func = new ChordedPressFunc { TriggerButton = JoypadActionCodes.BtnLShoulder, Name = "n", toggleEnabled = true };
            func.OutputActions.Add(new OutputActionData(OutputActionData.ActionType.Keyboard, 0x58));
            ChordedPressFunc copy = (ChordedPressFunc)ActionFuncCopyFactory.CopyFunc(func);
            Assert.AreNotSame(func, copy);
            Assert.AreEqual(JoypadActionCodes.BtnLShoulder, copy.TriggerButton);
            Assert.AreEqual("n", copy.Name);
            Assert.IsTrue(copy.toggleEnabled);
            Assert.AreEqual(1, copy.OutputActions.Count);
            Assert.AreNotSame(func.OutputActions[0], copy.OutputActions[0]);
            Assert.IsTrue(copy.onChorded);

            UniversalProfile model = ChordOnL();
            JsmRig rig = JsmRig.FromModel(model);
            UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(rig.Mapper, rig.Mapper.ActionProfile, model);
            Assert.AreEqual("{\"Id\":0,\"ActionMode\":\"ButtonAction\",\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"Y\"}],\"Settings\":{\"Interruptable\":false,\"FireDelayMs\":0,\"ShouldSerializeFireDelayMs\":false}}," +
                "{\"Type\":\"ChordedPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"X\"}],\"Settings\":{\"Trigger\":\"X360_LB\"}}]}",
                JsmLayerKit.PayloadIn(saved, 0, E).ToString(Formatting.None));
            Assert.AreEqual("X down@50, X up@60", Run(saved, 300, (L, 10, 200), (E, 50, 60)));
        }

        // SPIKE C. Where the editor offers "Chorded Press" (code reading; the trigger list is pinned in
        // SpikeB1). Every "Add extra binding" menu lists Hold, Double, Chorded and Simultaneous Press,
        // each enabled by its CanAdd... flag, which is "not already present" (one of each per binding):
        //  - face buttons, shoulders, centre buttons (View, Menu, System, Capture), stick clicks, stick
        //    touch, rear paddles and side buttons, extra misc buttons, touchpad touch and click:
        //    FaceButtonBindingItem (SharedButtonKeybindsControl), CanAddChordedPress = IsAvailable && !Has;
        //  - triggers: the soft pull only while the trigger is a TriggerButtonAction (TriggerKeybindItem,
        //    IsButtonMode); each pull of a dual stage trigger (TriggerDualStageBindItem); not in the
        //    analog trigger modes;
        //  - D-pad directions (DPadDirectionBindingItem) and stick direction slots (StickExtraBindingItem,
        //    StickSideBindingsControl and StickSideModeSettingsControl): !HasChordedPress.
        // So Chorded press is an extra binding on every slot kind, like Hold and Double press. Missing:
        // a second chord on the same binding, and D-pad, stick direction or microphone triggers.
        [TestMethod]
        public void SpikeC_TheTriggerPickerIsTheActivationList()
        {
            JsmRig rig = JsmRig.FromModel(ChordOnL());
            List<ActionTriggerItem> items = ChordedPressFuncUi.BuildTriggerItems(rig.Mapper);
            Assert.AreEqual(JoypadActionCodes.Empty, items[0].Code);
            Assert.AreEqual("Unbound", items[0].DisplayName);
            Assert.AreEqual(1, items.Count(item => item.Code == JoypadActionCodes.AlwaysOn), "Unbound is the Always On value");
            Assert.AreEqual(rig.Mapper.ActionTriggerItems.Count, items.Count, "Unbound, then the activation list without Always On");
        }

        // A GyroMouseAction of GYRO_SENS = 1 (JSM calibration, no dead zone) whose override is held
        // by the given buttons with the given values (each key prefixed by ButtonSensitivityOverride).
        private static UniversalProfile Override(string text, JToken buttons, params (string Key, JToken Value)[] values)
        {
            UniversalProfile model = JsmLayerKit.Base(text);
            JObject settings = (JObject)JsmLayerKit.PayloadIn(model, 0, UniversalInputId.Gyroscope)["Settings"];
            settings["ButtonSensitivityOverrideEnabled"] = true;
            settings["ButtonSensitivityOverrideButtons"] = buttons;
            settings["ButtonSensitivityOverrideCustomised"] = true;
            foreach ((string key, JToken value) in values)
            {
                settings["ButtonSensitivityOverride" + key] = value;
            }

            return model;
        }

        private static readonly (string, JToken)[] StaticTwo = { ("AccelCurve", "None"), ("Sensitivity", 2.0), ("VerticalSensitivity", 2.0) };

        // Mouse counts over 100 reports at a constant angular velocity (rad/s), after 'hold' and two
        // settling reports.
        private static int Counts(UniversalProfile model, double yaw, double pitch, bool vertical, Action<JsmRig> hold)
        {
            JsmRig rig = JsmRig.FromModel(model).SetGyro(yaw, pitch, 0);
            rig.Tick(100);
            hold?.Invoke(rig);
            rig.Tick(2);
            int before = vertical ? rig.MouseY : rig.MouseX;
            rig.Tick(100);
            return (vertical ? rig.MouseY : rig.MouseX) - before;
        }

        // SPIKE D1-D3. The Button Sensitivity Override (GyroMouse.Prepare). ONE override per gyro
        // action, with a LIST of buttons (Or by default, And optional) from the activation list
        // (GyroButtonSensitivityOverrideViewModel lists mapper.ActionTriggerItems without Always On).
        // While the buttons are held it replaces the whole GyroSensitivityValues: AccelCurve,
        // Sensitivity, VerticalSensitivity, Min/MaxAccelX/YSens, Min/MaxGyroThreshold, PowerVRef,
        // PowerExponent, NaturalVHalf. Everything else (dead zones, smoothing, calibration, in-game
        // sensitivity, orientation, gyro space, invert, the trigger sensitivity modifier, the gyro
        // buttons) stays the base's. Once customised the values are a snapshot: they no longer follow
        // the base, and a value the JSON leaves out loads as 0, not as the base value (so a partial
        // override stops the gyro). It is read from the CURRENT report (IsButtonsActiveDraft):
        // switched instantly, in the report of the press and of the release, no ramp. JSM applies a
        // gyro modeshift from the poll after the press (rule g), one report later; the layer version
        // also one report later.
        // Counts at 90 deg/s: 360 per 100 ms at GYRO_SENS = 1, 720 with the override at 2.
        [TestMethod]
        public void SpikeD_TheOverrideSwitchesInTheReportOfThePress()
        {
            UniversalProfile model = Override("GYRO_SENS = 1", "BtnLShoulder", StaticTwo);
            JsmRig rig = JsmRig.FromModel(model).SetGyro(Math.PI / 2, 0, 0);
            rig.Tick(200);
            List<int> perReport = new List<int>();
            for (int i = 0; i < 12; i++)
            {
                if (i == 4) rig.Press(L);
                if (i == 8) rig.Release(L);
                int before = rig.MouseX;
                rig.Tick(1);
                perReport.Add(rig.MouseX - before);
            }

            Assert.AreEqual("4,4,3,4,7,7,7,8,3,4,3,4", string.Join(",", perReport), "L down in the 5th report, up in the 9th");
            Assert.AreEqual("360/720", Counts(model, Math.PI / 2, 0, false, null) + "/" + Counts(model, Math.PI / 2, 0, false, r => r.Press(L)));

            UniversalProfile off = model.Clone();
            JsmLayerKit.PayloadIn(off, 0, UniversalInputId.Gyroscope)["Settings"]["ButtonSensitivityOverrideEnabled"] = false;
            Assert.AreEqual(360, Counts(off, Math.PI / 2, 0, false, r => r.Press(L)), "mutation control: disabled");
        }

        // SPIKE D4-D5. Static, acceleration and vertical sensitivity.
        //  - Base MIN_GYRO_SENS 1, MAX_GYRO_SENS 3, thresholds 0 and 180 (a Linear curve): 719 counts at
        //    90 deg/s (sensitivity 2). An override with the same curve and 2 and 6 (JSM: L,MIN_GYRO_SENS
        //    = 2 plus L,MAX_GYRO_SENS = 6): 1439 (sensitivity 4). An override at None and 2 (JSM:
        //    L,GYRO_SENS = 2): 719, static whatever the base curve, as in JSM.
        //  - An override holding only AccelCurve Linear and MinAccelXSens 2: every other value is 0,
        //    the gyro stops (0 counts). A merge must write every value.
        //  - Vertical: base GYRO_SENS = 1 0.5 gives 180 counts of pitch; the override 2 1 gives 359.
        [TestMethod]
        public void SpikeD_StaticAccelerationAndVertical()
        {
            double q = Math.PI / 2;
            const string Accel = "MIN_GYRO_SENS = 1\nMAX_GYRO_SENS = 3\nMIN_GYRO_THRESHOLD = 0\nMAX_GYRO_THRESHOLD = 180";
            UniversalProfile accel = Override(Accel, "BtnLShoulder", ("AccelCurve", "Linear"), ("Sensitivity", 3.0), ("VerticalSensitivity", 3.0),
                ("MinAccelXSens", 2.0), ("MinAccelYSens", 2.0), ("MaxAccelXSens", 6.0), ("MaxAccelYSens", 6.0), ("MinGyroThreshold", 0.0), ("MaxGyroThreshold", 180.0));
            Assert.AreEqual("719/1439", Counts(accel, q, 0, false, null) + "/" + Counts(accel, q, 0, false, r => r.Press(L)));
            Assert.AreEqual(719, Counts(Override(Accel, "BtnLShoulder", StaticTwo), q, 0, false, r => r.Press(L)));

            UniversalProfile partial = Override(Accel, "BtnLShoulder", ("AccelCurve", "Linear"), ("MinAccelXSens", 2.0));
            Assert.AreEqual(0, Counts(partial, q, 0, false, r => r.Press(L)));
            GyroMouse loaded = (GyroMouse)JsmRig.FromModel(partial).Mapper.ActionProfile.ActionSets[0].ActionLayers[0].gyroActionDict["Gyroscope"];
            GyroSensitivityValues values = loaded.mouseParams.buttonSensitivityOverride.values;
            Assert.AreEqual("0 0 0", values.maxAccelXSens + " " + values.minAccelYSens + " " + values.maxGyroThreshold);

            UniversalProfile vertical = Override("GYRO_SENS = 1 0.5", "BtnLShoulder", ("AccelCurve", "None"), ("Sensitivity", 2.0), ("VerticalSensitivity", 1.0));
            Assert.AreEqual("180/359/720", Counts(vertical, 0, q, true, null) + "/" + Counts(vertical, 0, q, true, r => r.Press(L)) + "/" + Counts(vertical, q, 0, false, r => r.Press(L)));
        }

        // SPIKE D6, E. Several buttons and the trigger sensitivity modifier.
        //  - One override, two buttons (Or): both apply the SAME values (720 with L, 720 with R). Two
        //    modeshifts with different values on different buttons need two overrides: impossible.
        //  - ZLF works as the override button (LTFullPull): soft pull 360, full pull 179 at 0.5.
        //  - The trigger sensitivity modifier (Left, DecreaseWithPull, AbsoluteSensitivity 0.5,
        //    Instant curve, vertical too) is ZL,GYRO_SENS = 0.5 for any pull above 0: 179 at a 0.3 and
        //    at a 0.01 pull, 179 vertical (it scales the vertical by the same ratio). Next to an
        //    override on L at 3 (1079 alone): ZL and L held gives 179 whichever was pressed last, since
        //    the modifier only ever lowers (DecreaseWithPull takes the minimum). JSM: the latest wins,
        //    so ZL then L gives 3.
        [TestMethod]
        public void SpikeD_SeveralButtons_AndTheTriggerSensitivityModifier()
        {
            double q = Math.PI / 2;
            UniversalProfile both = Override("GYRO_SENS = 1", new JArray("BtnLShoulder", "BtnRShoulder"), StaticTwo);
            Assert.AreEqual("720/720", Counts(both, q, 0, false, r => r.Press(L)) + "/" + Counts(both, q, 0, false, r => r.Press(R)));

            UniversalProfile zlf = Override("GYRO_SENS = 1", "LTFullPull", ("AccelCurve", "None"), ("Sensitivity", 0.5), ("VerticalSensitivity", 0.5));
            Assert.AreEqual("360/179", Counts(zlf, q, 0, false, r => r.SetTrigger(UniversalInputId.LeftTrigger, 0.5)) + "/" +
                Counts(zlf, q, 0, false, r => r.SetTrigger(UniversalInputId.LeftTrigger, 1.0).Press(UniversalInputId.LeftTriggerFullPull)));

            UniversalProfile tsm = Override("GYRO_SENS = 1", "BtnLShoulder", ("AccelCurve", "None"), ("Sensitivity", 3.0), ("VerticalSensitivity", 3.0));
            JObject settings = (JObject)JsmLayerKit.PayloadIn(tsm, 0, UniversalInputId.Gyroscope)["Settings"];
            settings["TriggerSensitivityModifierEnabled"] = true;
            settings["TriggerSensitivityModifierTrigger"] = "Left";
            settings["TriggerSensitivityModifierBehaviour"] = "DecreaseWithPull";
            settings["TriggerSensitivityModifierConfigureUsing"] = "AbsoluteSensitivity";
            settings["TriggerSensitivityModifierResponseCurve"] = "Instant";
            settings["TriggerSensitivityModifierTargetSensitivity"] = 0.5;
            settings["TriggerSensitivityModifierModifyVerticalSensitivity"] = true;
            string observed = string.Join(" ",
                Counts(tsm, q, 0, false, r => r.SetTrigger(UniversalInputId.LeftTrigger, 0.3)),
                Counts(tsm, q, 0, false, r => r.SetTrigger(UniversalInputId.LeftTrigger, 0.01)),
                Counts(tsm, q, 0, false, r => r.Press(L)),
                Counts(tsm, q, 0, false, r => { r.SetTrigger(UniversalInputId.LeftTrigger, 0.3).Tick(5); r.Press(L); }),
                Counts(tsm, q, 0, false, r => { r.Press(L).Tick(5); r.SetTrigger(UniversalInputId.LeftTrigger, 0.3); }),
                Counts(tsm, 0, q, true, r => r.SetTrigger(UniversalInputId.LeftTrigger, 0.3)),
                Counts(tsm, 0, q, true, null));
            Assert.AreEqual("179 179 1079 179 179 179 360", observed, "ZL, ZL 0.01, L, ZL then L, L then ZL, ZL vertical, base vertical");
        }

        // SPIKE D7. Round trips. The classic save writes every override key (the unset values as 0)
        // with the buttons under their alias names, and the saved profile behaves the same. A layered
        // GyroMouseAction that does not set the override inherits it (SoftCopyFromParent; its
        // unit tests are in ButtonSensitivityOverrideTests).
        [TestMethod]
        public void SpikeD7_ClassicSaveAndLayers_KeepTheOverride()
        {
            UniversalProfile model = Override("GYRO_SENS = 1", new JArray("BtnLShoulder", "BtnRShoulder"), StaticTwo);
            JsmRig rig = JsmRig.FromModel(model);
            UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(rig.Mapper, rig.Mapper.ActionProfile, model);
            string json = JsmLayerKit.PayloadIn(saved, 0, UniversalInputId.Gyroscope)["Settings"].ToString(Formatting.None);
            StringAssert.EndsWith(json, "\"ButtonSensitivityOverrideEnabled\":true,\"ButtonSensitivityOverrideButtons\":[\"X360_LB\",\"X360_RB\"],\"ButtonSensitivityOverrideEvalCond\":\"Or\"," +
                "\"ButtonSensitivityOverrideCustomised\":true,\"ButtonSensitivityOverrideAccelCurve\":\"None\",\"ButtonSensitivityOverrideSensitivity\":2.0,\"ButtonSensitivityOverrideVerticalSensitivity\":2.0," +
                "\"ButtonSensitivityOverrideMinAccelXSens\":0.0,\"ButtonSensitivityOverrideMaxAccelXSens\":0.0,\"ButtonSensitivityOverrideMinAccelYSens\":0.0,\"ButtonSensitivityOverrideMaxAccelYSens\":0.0," +
                "\"ButtonSensitivityOverrideMinGyroThreshold\":0.0,\"ButtonSensitivityOverrideMaxGyroThreshold\":0.0,\"ButtonSensitivityOverridePowerVRef\":0.0,\"ButtonSensitivityOverridePowerExponent\":0.0,\"ButtonSensitivityOverrideNaturalVHalf\":0.0}");
            Assert.AreEqual(720, Counts(saved, Math.PI / 2, 0, false, r => r.Press(R)));

            JsmLayerKit.AddLayer(model, 1, "My layer");
            JsmLayerKit.Bind(model, 1, UniversalInputId.Gyroscope, JObject.Parse("{\"ActionMode\":\"GyroMouseAction\",\"Settings\":{\"DeadZone\":0.0}}"));
            ActionSet set = JsmRig.FromModel(model).Mapper.ActionProfile.ActionSets[0];
            GyroMouse layered = (GyroMouse)set.ActionLayers[1].gyroActionDict["Gyroscope"];
            Assert.IsTrue(layered.mouseParams.buttonSensitivityOverride.enabled);
            Assert.AreEqual(2.0, layered.mouseParams.buttonSensitivityOverride.values.sensitivity);
        }

        // SPIKE F. The lightweight Chorded press against the layer version (Step 11a) on the same
        // timelines. E = Y; chord L,E = X. L held 50-200, E pressed before, with or after L, up at 100.
        //  - E 1 to 20 ms before L: Chorded press Y only (JSM's rule b exactly); the layer version
        //    switches E from Y to X one report after L (D2).
        //  - Same report: Chorded press X and Y at once; the layer version X one report later, Y never
        //    (D1).
        //  - L released before E: Chorded press cuts X at L's release (Y stays held throughout);
        //    the layer version switches E from X back to Y one report after L's release (D2).
        [TestMethod]
        public void SpikeF_ChordedPressAgainstTheLayerVersion()
        {
            UniversalProfile chorded = ChordOnL();
            UniversalProfile layer = LayerChord();
            foreach (int before in new[] { 1, 2, 5, 10, 20 })
            {
                Assert.AreEqual("Y down@" + (50 - before) + ", Y up@100", Run(chorded, 300, (L, 50, 200), (E, 50 - before, 100)), before + " ms before, chorded");
                Assert.AreEqual("Y down@" + (50 - before) + ", Y up@50, X down@51, X up@100", Run(layer, 300, (L, 50, 200), (E, 50 - before, 100)), before + " ms before, layer");
            }

            Assert.AreEqual("X down@51, X up@100", Run(layer, 300, (L, 50, 200), (E, 50, 100)), "same report, layer");
            Assert.AreEqual("X down@51, X up@100", Run(layer, 300, (L, 50, 200), (E, 51, 100)), "1 ms after, layer");
            Assert.AreEqual("X down@50, X up@200", Run(chorded, 300, (L, 10, 100), (E, 50, 200)), "L released first, chorded");
            Assert.AreEqual("X down@50, X up@100, Y down@101, Y up@200", Run(layer, 300, (L, 10, 100), (E, 50, 200)), "L released first, layer");
        }
    }
}

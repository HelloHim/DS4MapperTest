using DS4MapperTest;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal.Mapping;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Reflection;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;

namespace DS4MapperUnitTests.Jsm
{
    // The spikes: how the app's real button
    // funcs behave, compared with JoyShockMapper at commit bb69784
    // (src/DigitalButton.cpp, src/Mapping.cpp, include/JoyShockMapper.h).
    // Each test records the observed timeline and asserts it, so a change in
    // the app shows up here. Timelines come from JsmSpikeRig: one report per
    // virtual millisecond (unless a test says otherwise), a press reported
    // from t = 10, "K down@160" meaning the key went down in the report at
    // t = 160.
    //
    // JSM facts used throughout (DigitalButton.cpp):
    //  - every threshold is "elapsed > T" on integer milliseconds, tested on
    //    each poll while pressed; the app tests "elapsed >= T" (HoldPressFunc,
    //    the Interruptable window) and "elapsed > T" (StartPressFunc), and
    //    ReleaseFunc tests the hold time once, at the release;
    //  - MAGIC_TAP_DURATION and MAGIC_INSTANT_DURATION are 40 ms: a tap or an
    //    instant key goes up on the first poll after more than 40 ms.
    [TestClass]
    public class JsmSpikeTests
    {
        private static string Run(JObject payload, int endMs, params (string, int, int)[] presses)
        {
            return JsmSpikeRig.Load(("A", payload)).Run(endMs, presses).Describe();
        }

        private static string Run(JObject payload, int endMs, int dtMs, params (string, int, int)[] presses)
        {
            return JsmSpikeRig.Load(("A", payload)).Run(endMs, dtMs, presses).Describe();
        }

        private const string Tap150 = "{\"DelayDuration\":40,\"MaxHoldTimeEnabled\":true,\"MaxHoldTimeMs\":150}";

        [TestMethod]
        public void TheRig_ControlsTheFuncTimers()
        {
            JsmSpikeRig rig = JsmSpikeRig.Load(("A", P(F("HoldPress", K("K"), "{\"HoldTime\":150}"))));
            Assert.AreEqual("K down@160, K up@310", rig.Run(400, ("A", 10, 310)).Describe());
        }

        // SPIKE 1. Tap: Release with MaxHoldTimeEnabled, MaxHoldTimeMs 150,
        // DelayDuration 40, against JSM "K'".
        //
        // Observed (1 ms polls): held 149 ms: down@159 up@199. Held 150 ms:
        // down@160 up@200. Held 151 ms: nothing.
        // JSM: a tap is a release before any pressed poll saw more than
        // HOLD_PRESS_TIME. With 1 ms polls the last pressed poll of a 151 ms
        // press saw 150, so JSM taps at 149, 150 AND 151 ms; from 152 ms it
        // holds. The tap key stays down until a poll sees more than 40 ms:
        // 41 ms (one poll longer than the app's 40).
        // With a hold func in the binding ("R E"): at 1 ms polls a 151 ms press
        // gives the app's hold (its HoldPress fires at elapsed >= 150, one poll
        // before JSM's > 150) where JSM taps. At 8 ms polls (125 Hz) a press
        // released at 152 ms gives NOTHING in the app: no pressed poll reached
        // 150 (the last saw 144) and the release saw more than 150. JSM taps.
        // Finding: equal to JSM except within one input poll of
        // HOLD_PRESS_TIME and of the 40 ms pulse end. Table 2.12 keeps K' and
        // K_ exact under a stated tolerance (deviations D5 and D6 in the plan).
        [TestMethod]
        public void Spike1_Tap()
        {
            JObject tap = P(F("Release", K("K"), Tap150));
            Assert.AreEqual("K down@159, K up@199", Run(tap, 260, ("A", 10, 159)));
            Assert.AreEqual("K down@160, K up@200", Run(tap, 260, ("A", 10, 160)));
            Assert.AreEqual("", Run(tap, 260, ("A", 10, 161)));

            JObject tapHold = P(F("Release", K("R"), Tap150), F("HoldPress", K("E"), "{\"HoldTime\":150}"));
            Assert.AreEqual("R down@160, R up@200", Run(tapHold, 300, ("A", 10, 160)));
            Assert.AreEqual("E down@160, E up@161", Run(tapHold, 300, ("A", 10, 161)), "JSM: tap R");
            Assert.AreEqual("E down@160, E up@162", Run(tapHold, 300, ("A", 10, 162)), "JSM: E down@161");

            Assert.AreEqual("R down@152, R up@192", Run(tapHold, 300, 8, ("A", 8, 152)));
            Assert.AreEqual("", Run(tapHold, 300, 8, ("A", 8, 160)), "the dead zone: JSM taps R");
            Assert.AreEqual("E down@160, E up@168", Run(tapHold, 300, 8, ("A", 8, 168)));

            Assert.AreEqual(JsmReadKind.Exact, JsmButtonSlot.Split(tap).Read.Kind);
        }

        // SPIKE 2. Where each slot lives and what a func list looks like, as
        // the real serializer writes it back after loading (exact JSON below).
        //  - ButtonAction: the payload itself; "Functions" is the func list.
        //  - DPadAction and StickPadAction: "Bindings" keyed Up, Down, Left,
        //    Right (DpadDirections names), each { "Name"?, "Functions" }. The
        //    save writes every direction of the mode, empty ones as
        //    { "Functions": [] }.
        //  - TriggerButtonAction: the payload's own "Functions" (soft pull) next
        //    to "Settings": { "DeadZone" }. It has no full pull.
        //  - TriggerDualStageAction: "SoftPull" and "FullPull", each
        //    { "Name"?, "Functions" }; the save adds every Settings default.
        //  - ButtonNoAction: { "Id", "Name"?, "ActionMode": "ButtonNoAction" }.
        // A func is { "Type", "OutputActions": [...], "Settings"? }; Settings is
        // left out when every value is at the serializer's default.
        [TestMethod]
        public void Spike2_JsonShapes()
        {
            Assert.AreEqual(
                "{\"Id\":0,\"ActionMode\":\"ButtonAction\",\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"Space\"}]}]}",
                Saved("{\"Id\":0,\"ActionMode\":\"ButtonAction\",\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"Space\"}]}]}"));
            Assert.AreEqual(
                "{\"Id\":0,\"ActionMode\":\"DPadAction\",\"Bindings\":{\"Up\":{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"Up\"}]}]},\"Down\":{\"Functions\":[]},\"Left\":{\"Name\":\"l\",\"Functions\":[]},\"Right\":{\"Functions\":[]}},\"Settings\":{\"PadMode\":\"Standard\"}}",
                Saved("{\"Id\":0,\"ActionMode\":\"DPadAction\",\"Bindings\":{\"Up\":{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"Up\"}]}]},\"Left\":{\"Name\":\"l\",\"Functions\":[]}},\"Settings\":{\"PadMode\":\"Standard\"}}"));
            Assert.AreEqual(
                "{\"Id\":0,\"ActionMode\":\"TriggerButtonAction\",\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"MouseButton\",\"Code\":\"RightButton\"}]}],\"Settings\":{\"DeadZone\":0.1}}",
                Saved("{\"Id\":0,\"ActionMode\":\"TriggerButtonAction\",\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"MouseButton\",\"Code\":\"RightButton\"}]}],\"Settings\":{\"DeadZone\":0.1}}"));
            Assert.AreEqual(
                "{\"Id\":0,\"ActionMode\":\"TriggerDualStageAction\",\"SoftPull\":{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"MouseButton\",\"Code\":\"RightButton\"}]}]},\"FullPull\":{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"MouseButton\",\"Code\":\"LeftButton\"}]}]},\"Settings\":{\"DeadZone\":0.0,\"MaxZone\":1.0,\"AntiDeadZone\":0.0,\"DualStageMode\":\"NoSkip\",\"HipFireDelay\":150,\"ForceHipFireDelay\":false}}",
                Saved("{\"Id\":0,\"ActionMode\":\"TriggerDualStageAction\",\"SoftPull\":{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"MouseButton\",\"Code\":\"RightButton\"}]}]},\"FullPull\":{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"MouseButton\",\"Code\":\"LeftButton\"}]}]},\"Settings\":{\"DualStageMode\":\"Threshold\"}}"));
            Assert.AreEqual(
                "{\"Id\":0,\"ActionMode\":\"StickPadAction\",\"Bindings\":{\"Up\":{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"W\"}]}]},\"Down\":{\"Functions\":[]},\"Left\":{\"Functions\":[]},\"Right\":{\"Functions\":[]}},\"Settings\":{\"DeadZone\":0.1}}",
                Saved("{\"Id\":0,\"ActionMode\":\"StickPadAction\",\"Bindings\":{\"Up\":{\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"W\"}]}]}},\"Settings\":{\"DeadZone\":0.1}}"));
            Assert.AreEqual("{\"Id\":0,\"Name\":\"x\",\"ActionMode\":\"ButtonNoAction\"}", Saved("{\"Id\":0,\"ActionMode\":\"ButtonNoAction\",\"Name\":\"x\"}"));

            // Every one of these slots is something Split accepts.
            foreach (string slot in new[] { "{\"Functions\":[]}", "{\"Id\":0,\"ActionMode\":\"TriggerButtonAction\",\"Functions\":[]}" })
            {
                Assert.AreEqual(JsmReadKind.Default, JsmButtonSlot.Split(JObject.Parse(slot)).Read.Kind);
            }
        }

        private static string Saved(string payload)
        {
            return JsmSerializerRoundTrip.RoundTrip(JObject.Parse(payload)).ToString(Formatting.None);
        }

        // SPIKE 2 (continued). What the real serializers change or lose. These
        // are app behaviours, recorded and not fixed here (a later step changes no
        // app code); Join never produces the lossy forms, and the laws compare
        // with JsmModelEquivalence, which documents what it ignores.
        //  - NormalPress settings gain "FireDelayMs": 0 and the junk
        //    "ShouldSerializeFireDelayMs": false (a property named like a
        //    ShouldSerialize method).
        //  - The legacy "Interruptable": false on a HoldPress moves to the
        //    NormalPress on load (ButtonAction.MigrateLegacyInterruptable).
        //  - Fixed after a later step (ActionFuncPersistenceTests): HoldTime 30 and a
        //    DoublePress or StartPress DurationMs of 0 are written, and Analog
        //    "MinOutput", "MaxOutput" and "OutputAxis" are written when they
        //    are not the defaults.
        //  - CameraTurn "Counts360" is not written on the output, by design: it
        //    is the profile wide calibration (CalibCounts at the profile root),
        //    pushed into every CameraTurn on load. It is read from an output
        //    only to migrate an old profile with no root calibration. A whole
        //    profile save and load keeps it (ActionFuncPersistenceTests); a lone
        //    payload, as here, does not carry it.
        //  - SimultaneousPress "Trigger" is written by the enum's first name
        //    ("BtnEast" is saved as "X360_B": the same value).
        //  - Keyboard codes are kept as written and loaded through
        //    ParseKeyboardCodeString's list. Fixed after a later step: the names the
        //    UI writes ("Semicolon", "Equal", "PrintScreen", "Numpad1") now
        //    load as the keys it writes them for (KeyboardCodeNameTests); a
        //    name outside the list, such as "OEM1", still loads as no key.
        [TestMethod]
        public void Spike2_SerializerLosses()
        {
            Assert.AreEqual(
                "{\"Id\":0,\"Name\":\"n\",\"ActionMode\":\"ButtonAction\",\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"R\"}],\"Settings\":{\"Interruptable\":false,\"FireDelayMs\":0,\"ShouldSerializeFireDelayMs\":false}},{\"Type\":\"HoldPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"E\"}],\"Settings\":{\"HoldTime\":150}}]}",
                Saved("{\"Id\":0,\"ActionMode\":\"ButtonAction\",\"Name\":\"n\",\"Functions\":[{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"R\"}]},{\"Type\":\"HoldPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"E\"}],\"Settings\":{\"HoldTime\":150,\"Interruptable\":false}}]}"));
            Assert.AreEqual(
                "{\"Id\":0,\"ActionMode\":\"ButtonAction\",\"Functions\":[{\"Type\":\"HoldPress\",\"OutputActions\":[],\"Settings\":{\"HoldTime\":30}},{\"Type\":\"DoublePress\",\"OutputActions\":[],\"Settings\":{\"DurationMs\":0}},{\"Type\":\"StartPress\",\"OutputActions\":[],\"Settings\":{\"DurationMs\":0}}]}",
                Saved("{\"Id\":0,\"ActionMode\":\"ButtonAction\",\"Functions\":[{\"Type\":\"HoldPress\",\"OutputActions\":[],\"Settings\":{\"HoldTime\":30}},{\"Type\":\"DoublePress\",\"OutputActions\":[],\"Settings\":{\"DurationMs\":0}},{\"Type\":\"StartPress\",\"OutputActions\":[],\"Settings\":{\"DurationMs\":0}}]}"));
            Assert.AreEqual(
                "{\"Id\":0,\"ActionMode\":\"ButtonAction\",\"Functions\":[{\"Type\":\"Analog\",\"OutputActions\":[],\"Settings\":{\"MaxOutput\":0.8}},{\"Type\":\"SimultaneousPress\",\"OutputActions\":[],\"Settings\":{\"Trigger\":\"X360_B\"}},{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"CameraTurn\",\"Angle\":90.0,\"Duration\":50.0}]}]}",
                Saved("{\"Id\":0,\"ActionMode\":\"ButtonAction\",\"Functions\":[{\"Type\":\"Analog\",\"OutputActions\":[],\"Settings\":{\"MinOutput\":0.2,\"MaxOutput\":0.8}},{\"Type\":\"SimultaneousPress\",\"OutputActions\":[],\"Settings\":{\"Trigger\":\"BtnEast\"}},{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"CameraTurn\",\"Angle\":90,\"Duration\":50,\"Counts360\":1000}]}]}"));

            Assert.AreEqual((int)VirtualKeys.OEM1, LoadedKey("Semicolon"));
            Assert.AreEqual((int)VirtualKeys.OEMPlus, LoadedKey("Equal"));
            Assert.AreEqual((int)VirtualKeys.Snapshot, LoadedKey("PrintScreen"));
            Assert.AreEqual((int)VirtualKeys.Numpad1, LoadedKey("Numpad1"));
            Assert.AreEqual(0, LoadedKey("OEM1"));
            Assert.AreEqual((int)VirtualKeys.OEM1, LoadedKey("186"));
            Assert.AreEqual("Semicolon", DS4MapperTest.OutputDataAliasUtil.KeyboardStringAliasDict[VirtualKeys.OEM1], "what the UI writes for ';'");
        }

        private static int LoadedKey(string code)
        {
            ButtonAction action = (ButtonAction)JsmSerializerRoundTrip.LoadAction(P(F("NormalPress", K(code))));
            return action.ActionFuncs.Single().OutputActions.Single().OutputCode;
        }

        // SPIKE 3. StartPress DurationMs 40 against JSM "!K\".
        // Observed: held 100 ms: down@10 up@51. Released after 20 ms: down@10
        // up@30. At 8 ms polls: down@8 up@56.
        // JSM: the key goes down on the press and up on the first pressed poll
        // that saw more than 40 ms (51, and 56 at 8 ms polls): equal. A release
        // before 40 ms: the app lets go at the release. In JSM's source the
        // OnPress instant is only released by a pressed poll after 40 ms, and
        // TapPress clears the queue without releasing it, so a release before
        // 40 ms appears to leave the key down there; not run against real JSM,
        // so recorded as an open point, not as a difference.
        // Finding: exact (table 2.12 unchanged).
        [TestMethod]
        public void Spike3_InstantStartPress()
        {
            JObject start = P(F("StartPress", K("K"), "{\"DurationMs\":40}"));
            Assert.AreEqual("K down@10, K up@51", Run(start, 200, ("A", 10, 110)));
            Assert.AreEqual("K down@10, K up@30", Run(start, 200, ("A", 10, 30)));
            Assert.AreEqual("K down@8, K up@56", Run(start, 200, 8, ("A", 8, 112)));
            Assert.AreEqual(JsmReadKind.Exact, JsmButtonSlot.Split(start).Read.Kind);
        }

        // SPIKE 4. HoldPress HoldTime 150 against JSM "K_", alone and next to a
        // regular press ("R\ E_") and a tap ("R E").
        // Observed: "K_" alone: down@160 (elapsed 150; JSM 161, as spike 1),
        // up at the release. "R\ E_" with the regular press's Interruptable off:
        // R down@10, E down@160, both up at the release: JSM's timeline. With
        // Interruptable on (the app default): a long press never sends R, and
        // a 50 ms tap sends R from 160 to 190 (a deferred 30 ms tap); JSM sends
        // R at once. "R E": tap at 100 ms gives R 110 to 150, a 300 ms hold
        // gives E 160 to 310.
        // Interruptable is no longer a HoldPress setting: the HoldPress
        // "Interruptable": false of old profiles is read only, and when every
        // hold, double and simultaneous func of a binding has it,
        // ButtonAction.MigrateLegacyInterruptable sets it on the NormalPress.
        // Finding: K_ exact (tolerance D5). The condition moves from the
        // HoldPress row to the NormalPress row: a NormalPress with Interruptable
        // on is UiOnly when the binding has a Hold, Double or Simultaneous func.
        [TestMethod]
        public void Spike4_HoldPress()
        {
            Assert.AreEqual("K down@160, K up@310", Run(P(F("HoldPress", K("K"), "{\"HoldTime\":150}")), 400, ("A", 10, 310)));

            JObject off = P(F("NormalPress", K("R"), "{\"Interruptable\":false}"), F("HoldPress", K("E"), "{\"HoldTime\":150}"));
            Assert.AreEqual("R down@10, E down@160, E up@310, R up@310", Run(off, 400, ("A", 10, 310)));
            Assert.AreEqual("R down@10, R up@60", Run(off, 400, ("A", 10, 60)));

            JObject on = P(F("NormalPress", K("R")), F("HoldPress", K("E"), "{\"HoldTime\":150}"));
            Assert.AreEqual("E down@160, E up@310", Run(on, 400, ("A", 10, 310)));
            Assert.AreEqual("R down@160, R up@190", Run(on, 400, ("A", 10, 60)));

            JObject legacy = P(F("NormalPress", K("R")), F("HoldPress", K("E"), "{\"HoldTime\":150,\"Interruptable\":false}"));
            Assert.AreEqual("R down@10, R up@60", Run(legacy, 400, ("A", 10, 60)));

            JObject tapHold = P(F("Release", K("R"), Tap150), F("HoldPress", K("E"), "{\"HoldTime\":150}"));
            Assert.AreEqual("R down@110, R up@150", Run(tapHold, 400, ("A", 10, 110)));
            Assert.AreEqual("E down@160, E up@310", Run(tapHold, 400, ("A", 10, 310)));

            Assert.AreEqual(JsmReadKind.Exact, JsmButtonSlot.Split(off).Read.Kind);
            Assert.AreEqual(JsmReadKind.Exact, JsmButtonSlot.Split(legacy).Read.Kind);
            Assert.AreEqual(JsmReadKind.UiOnly, JsmButtonSlot.Split(on).Read.Kind);
        }

        // SPIKE 5. Output order inside one func.
        // ButtonAction.Event sends a func's outputs in list order on the press
        // and releases them in reverse order (OutputActionDataEnumerator
        // MovePrevious); within one report all keys reach the keyboard
        // together (Mapper.SyncKeyboard), so order inside a report is not
        // observable. A Wait stops the sequence until its period has passed.
        // Observed: [A, Wait 100, B]: A down@10, B down@110. [Wait 50, A]: A
        // down@60. [A, CameraTurn, B] and [A, B, Wait]: A and B down@10. A press
        // released before the Wait ends never sends B.
        // Finding: the list order matters exactly when a residue output that
        // can delay (a Wait) comes before an expressible one. Rule 8.6(b)2
        // holds as written: residue before or between keys makes the slot
        // UiOnly; residue after the keys is kept and the line stays exact.
        [TestMethod]
        public void Spike5_OutputOrder()
        {
            string wait100 = "{\"Type\":\"Wait\",\"Period\":100}";
            Assert.AreEqual("A down@10, B down@110, A up@310, B up@310", Run(P(F("NormalPress", K("A") + "," + wait100 + "," + K("B"))), 400, ("A", 10, 310)));
            Assert.AreEqual("A down@60, A up@310", Run(P(F("NormalPress", "{\"Type\":\"Wait\",\"Period\":50}," + K("A"))), 400, ("A", 10, 310)));
            Assert.AreEqual("A down@10, B down@10, A up@310, B up@310",
                Run(P(F("NormalPress", K("A") + ",{\"Type\":\"CameraTurn\",\"Angle\":90,\"Duration\":50}," + K("B"))), 400, ("A", 10, 310)));
            Assert.AreEqual("A down@10, B down@10, A up@310, B up@310", Run(P(F("NormalPress", K("A") + "," + K("B") + "," + wait100)), 400, ("A", 10, 310)));
            Assert.AreEqual("A down@10, A up@60", Run(P(F("NormalPress", K("A") + "," + wait100 + "," + K("B"))), 400, ("A", 10, 60)));

            Assert.AreEqual(JsmReadKind.UiOnly, JsmButtonSlot.Split(P(F("NormalPress", K("A") + "," + wait100 + "," + K("B")))).Read.Kind);
            Assert.AreEqual(JsmReadKind.Exact, JsmButtonSlot.Split(P(F("NormalPress", K("A") + "," + K("B") + "," + wait100))).Read.Kind);
        }

        // SPIKE 6. Double press against JSM "N,N = X".
        // Observed, DoublePress DurationMs 150 alone: a second press 100 ms
        // after the first release gives X for the second press; at exactly 150
        // ms too; at 151 ms nothing. JSM (DblPressNoPressTap): the same, "more
        // than DBL_PRESS_WINDOW since the release" starts over.
        // Next to a regular press N: with Interruptable off the second press
        // sends N and X (JSM: X only); with it on the first press of a single
        // tap is held back to 160 (JSM: N at once, the base mapping's start
        // press is not delayed by a double press binding).
        // The DoublePress func has one output list that acts like a start
        // press, so the double press binding can only be "X" or "X1\ X2\"; the
        // tap and hold forms of JSM ("N,N = K1 K2") would need more than one
        // func that waits for a double press and have no app equivalent.
        // Finding: table 2.12 changes. DoublePress is exact only when it is the
        // only expressible func of its button, with start press items only.
        // The double press was then changed to JSM's rules (digital inputs, "align
        // double press while preserving interruptable"): its second press is its
        // own, so with Interruptable off N no longer goes down again at 110.
        // Interruptable on (withNWaiting) keeps its wait.
        [TestMethod]
        public void Spike6_DoublePress()
        {
            JObject dbl = P(F("DoublePress", K("K"), "{\"DurationMs\":150}"));
            Assert.AreEqual("K down@160, K up@260", Run(dbl, 500, ("A", 10, 60), ("A", 160, 260)));
            Assert.AreEqual("K down@210, K up@260", Run(dbl, 500, ("A", 10, 60), ("A", 210, 260)));
            Assert.AreEqual("", Run(dbl, 500, ("A", 10, 60), ("A", 211, 260)));

            JObject withN = P(F("NormalPress", K("N"), "{\"Interruptable\":false}"), F("DoublePress", K("K"), "{\"DurationMs\":150}"));
            Assert.AreEqual("N down@10, N up@60, K down@110, K up@260", Run(withN, 500, ("A", 10, 60), ("A", 110, 260)));
            JObject withNWaiting = P(F("NormalPress", K("N")), F("DoublePress", K("K"), "{\"DurationMs\":150}"));
            Assert.AreEqual("K down@110, K up@260", Run(withNWaiting, 500, ("A", 10, 60), ("A", 110, 260)));
            Assert.AreEqual("N down@160, N up@190", Run(withNWaiting, 500, ("A", 10, 60)));

            // Exactness after the double press was aligned: the funcs here have no First Press
            // Limit, so they stay UI only; with JSM's limit (what text writes) both are exact.
            Assert.AreEqual(JsmReadKind.UiOnly, JsmButtonSlot.Split(dbl).Read.Kind);
            Assert.AreEqual(JsmReadKind.UiOnly, JsmButtonSlot.Split(withN).Read.Kind);
            Assert.AreEqual(JsmReadKind.Exact, JsmButtonSlot.Split(P(F("DoublePress", K("K"), "{\"DurationMs\":150,\"FirstPressLimitMs\":150}"))).Read.Kind);
            Assert.AreEqual(JsmReadKind.Exact, JsmButtonSlot.Split(P(F("NormalPress", K("N"), "{\"Interruptable\":false}"),
                F("DoublePress", K("K"), "{\"DurationMs\":150,\"FirstPressLimitMs\":150}"))).Read.Kind);
            Assert.AreEqual(JsmReadKind.UiOnly, JsmButtonSlot.Split(withNWaiting).Read.Kind);
        }

        // SPIKE 7. Simultaneous press against JSM "A+B = Q" with
        // SIM_PRESS_WINDOW 50. Button A: NormalPress LSHIFT plus
        // SimultaneousPress(Trigger BtnEast, 50 ms, Q); button B: NormalPress E
        // plus SimultaneousPress(Trigger BtnSouth, 50 ms, Q), the mirrored pair.
        // Observed: B 20 ms after A: Q from B's press to the first release, no
        // LSHIFT, no E (JSM: the same). B 50 ms after A: Q (JSM: Q). B 51 ms
        // after A: LSHIFT at 60, then Q at 61 (JSM: LSHIFT at 61, no Q, E after
        // B's own window). B 80 ms after A: LSHIFT at 60 and Q at 90 (JSM: no
        // Q). A alone: LSHIFT held back to 60 (JSM 61). A tapped for 20 ms:
        // LSHIFT 60 to 90 (JSM: down at the release, up a poll later).
        // The app's SimultaneousPress fires whenever its trigger button is
        // held during its own window; JSM needs both presses inside
        // SIM_PRESS_WINDOW of each other (WaitSim). A press of B long after A
        // therefore fires Q in the app only.
        // The trigger must be in UniversalMapper.ActivationCandidates (that is
        // what IsButtonActive can poll). For "SL + SR = GYRO_OFF GYRO_INVERT"
        // the pairs are LSL with LSR and RSL with RSR (JsmSideButtons): the
        // inputs LeftSidePrimary, LeftSideSecondary, RightSidePrimary,
        // RightSideSecondary, all four candidates (BtnLSideL, BtnLSideR,
        // BtnRSideL, BtnRSideR). Its outputs GYRO_OFF and GYRO_INVERT have no
        // app output yet (gap G3/G4), so that line is not expressible anyway.
        // Finding: table 2.12 changes. SimultaneousPress is never exact; Split
        // still recognises it and flags NeedsMirrorCheck for a later step.
        // The pairing rule was then changed to JSM's (digital inputs, "align
        // simultaneous press detection with jsm"): B 51 or 80 ms after A no
        // longer pairs, and B sends its own E after its own window. Both regular
        // presses here keep the UI default, Interruptable on.
        [TestMethod]
        public void Spike7_SimultaneousPress()
        {
            JObject simA = P(F("NormalPress", K("LeftShift")), F("SimultaneousPress", K("Q"), "{\"Trigger\":\"BtnEast\",\"SimultaneousPressTimeMs\":50}"));
            JObject simB = P(F("NormalPress", K("E")), F("SimultaneousPress", K("Q"), "{\"Trigger\":\"BtnSouth\",\"SimultaneousPressTimeMs\":50}"));
            string Sim(params (string, int, int)[] presses) => JsmSpikeRig.Load(("A", simA), ("B", simB)).Run(500, presses).Describe();

            Assert.AreEqual("Q down@30, Q up@200", Sim(("A", 10, 300), ("B", 30, 200)));
            Assert.AreEqual("Q down@60, Q up@200", Sim(("A", 10, 300), ("B", 60, 200)));
            Assert.AreEqual("LeftShift down@60, E down@111, E up@200, LeftShift up@300", Sim(("A", 10, 300), ("B", 61, 200)));
            Assert.AreEqual("LeftShift down@60, E down@140, E up@200, LeftShift up@300", Sim(("A", 10, 300), ("B", 90, 200)));
            Assert.AreEqual("LeftShift down@60, LeftShift up@300", Sim(("A", 10, 300)));
            Assert.AreEqual("LeftShift down@60, LeftShift up@90", Sim(("A", 10, 30)));

            HashSet<JoypadActionCodes> candidates = ActivationCandidates();
            foreach (JsmButton side in new[] { JsmButton.LSL, JsmButton.LSR, JsmButton.RSL, JsmButton.RSR })
            {
                Assert.IsNotNull(JsmSideButtons.InputOf(side), side.ToString());
            }

            CollectionAssert.IsSubsetOf(new[] { JoypadActionCodes.BtnLSideL, JoypadActionCodes.BtnLSideR, JoypadActionCodes.BtnRSideL, JoypadActionCodes.BtnRSideR },
                candidates.ToArray());
            Assert.IsTrue(JsmSideButtons.SameSide(JsmButton.LSL, JsmButton.LSR) && JsmSideButtons.SameSide(JsmButton.RSL, JsmButton.RSR));
            Assert.IsFalse(JsmOutputNameMap.TryCreateFragment("SMALL_RUMBLE", out _) || JsmOutputNameMap.TryCreateFragment("CALIBRATE", out _));

            JsmButtonSplit split = JsmButtonSlot.Split(simA);
            Assert.AreEqual(JsmReadKind.UiOnly, split.Read.Kind);
            Assert.IsTrue(split.NeedsMirrorCheck);
        }

        private static HashSet<JoypadActionCodes> ActivationCandidates()
        {
            FieldInfo field = typeof(UniversalMapper).GetField("ActivationCandidates", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(field, "UniversalMapper.ActivationCandidates moved");
            return new HashSet<JoypadActionCodes>(((Array)field.GetValue(null)).Cast<object>()
                .Select(pair => (JoypadActionCodes)pair.GetType().GetField("Item1").GetValue(pair)));
        }

        // SPIKE 8. Turbo: HoldPress with TurboEnabled, TurboDurationMs 80,
        // against JSM "K+" (TURBO_PERIOD 80).
        // Observed: down@160, up@240, down@320, up@400, down@480, up at the
        // release (510): key down first, flipping every TurboDurationMs, so the
        // period is twice TurboDurationMs.
        // JSM (ActiveHoldPress, Mapping::AddMapping turbo case): at the hold
        // (161) the turbo event releases the key and re-presses it 40 ms later:
        // down@201, up@240, down@281, up@320, ... - up for 40 ms of every
        // TURBO_PERIOD, starting with a key up. No TurboDurationMs reproduces
        // that phase and duty cycle.
        // NormalPress turbo: down@10 (at the press), up@90, down@170, ...: it
        // starts at the press, never after HOLD_PRESS_TIME (as table 2.12 said).
        // Finding: table 2.12 changes. HoldPress turbo is never exact (UiOnly);
        // "K+" written from text is Partial; TurboDurationMs is UI only.
        // HoldPress turbo was then changed to JSM's arithmetic (digital inputs, "align
        // turbo timing with jsm"): the assertion below is that timeline, equal
        // to JSM's; JsmTurboParityTests compares it with the JSM reference port.
        [TestMethod]
        public void Spike8_Turbo()
        {
            JObject holdTurbo = P(F("HoldPress", K("K"), "{\"HoldTime\":150,\"TurboEnabled\":true,\"TurboDurationMs\":80}"));
            Assert.AreEqual("K down@201, K up@240, K down@281, K up@320, K down@361, K up@400, K down@441, K up@480", Run(holdTurbo, 600, ("A", 10, 510)));
            JObject pressTurbo = P(F("NormalPress", K("K"), "{\"TurboEnabled\":true,\"TurboDurationMs\":80}"));
            Assert.AreEqual("K down@10, K up@90, K down@170, K up@250, K down@330, K up@410, K down@490, K up@510", Run(pressTurbo, 600, ("A", 10, 510)));

            Assert.AreEqual(JsmReadKind.UiOnly, JsmButtonSlot.Split(holdTurbo).Read.Kind, "a hold with turbo has no JSM form now");
            Assert.AreEqual(JsmReadKind.Exact, JsmButtonSlot.Split(pressTurbo).Read.Kind, "K+ is the regular press with turbo (starts at the press)");
        }

        // SPIKE 9. Toggle on each func against JSM "^K\", "^K_", "^K/" (and "^K'").
        // The findings below are the observations. The toggles of the
        // regular, hold, start and double press were then fixed to follow JSM
        // (digital inputs, "align toggle events with jsm"); the assertions below
        // are the fixed timelines and JsmToggleParityTests compares them with
        // the JSM reference port.
        // Presses: 10-60, 200-260, 400-450 unless stated.
        //  - NormalPress Toggle: down@10, up@260 (at the second RELEASE),
        //    down@400. JSM ^K\ toggles on each press: up@200. Not exact.
        //  - HoldPress Toggle (held 10-210, then 400-600 or 400-450): down@10 (at
        //    the press, not after the hold), up@400 and down again@401 on the
        //    second press, up at its release. JSM ^K_: down@161, up when the
        //    second press is held past 150 ms. Not exact; the re-press at 401
        //    looks like an app bug in HoldPressFunc toggling (reported, not
        //    fixed: a later step changes no app code).
        //  - Release Toggle: down@60, up@260, down@450: on each release. JSM ^K/:
        //    the same. Exact, whatever DelayDuration says.
        //  - Release Toggle with max hold (^K'): taps toggle (down@60, up@260),
        //    a long press (400-700) changes nothing, the next tap toggles
        //    (down@850). JSM ^K': the same. Exact.
        //  - StartPress Toggle: down@10, up@260, then never again. Not exact
        //    (and apparently broken; reported).
        //  - DoublePress Toggle: on at the first double press (60), off at the
        //    FIRST press of the next pair (500), on again at its second (550).
        //    JSM: off at the next double press. Not exact.
        //  - "!K/" (Release, DelayDuration 40, no toggle): down@300 up@340 after
        //    a 290 ms press (JSM up@341); pressed again inside the 40 ms (320)
        //    the app keeps the key down until 440, JSM releases it at the new
        //    press (InstRelease). Within tolerance D6 (a pulse cut short).
        // Finding: table 2.12 changes for ^K\ (UiOnly), ^K_ (UiOnly) and the
        // toggled double press (UiOnly); ^K/ and ^K' are exact.
        [TestMethod]
        public void Spike9_Toggle()
        {
            (string, int, int)[] three = { ("A", 10, 60), ("A", 200, 260), ("A", 400, 450) };
            Assert.AreEqual("K down@10, K up@200, K down@400", Run(P(F("NormalPress", K("K"), "{\"Toggle\":true}")), 600, three));

            JObject holdToggle = P(F("HoldPress", K("K"), "{\"HoldTime\":150,\"Toggle\":true}"));
            Assert.AreEqual("K down@160, K up@550", Run(holdToggle, 900, ("A", 10, 210), ("A", 400, 600)));
            Assert.AreEqual("K down@160", Run(holdToggle, 900, ("A", 10, 210), ("A", 400, 450)));

            Assert.AreEqual("K down@60, K up@260, K down@450", Run(P(F("Release", K("K"), "{\"DelayDuration\":40,\"Toggle\":true}")), 900, three));
            Assert.AreEqual("K down@60, K up@260, K down@850", Run(P(F("Release", K("K"), "{\"DelayDuration\":40,\"Toggle\":true,\"MaxHoldTimeEnabled\":true,\"MaxHoldTimeMs\":150}")),
                1200, ("A", 10, 60), ("A", 200, 260), ("A", 400, 700), ("A", 800, 850)));
            Assert.AreEqual("K down@10, K up@200, K down@400", Run(P(F("StartPress", K("K"), "{\"DurationMs\":40,\"Toggle\":true}")), 900, three));
            Assert.AreEqual("K down@60, K up@550", Run(P(F("DoublePress", K("K"), "{\"DurationMs\":150,\"Toggle\":true}")),
                1500, ("A", 10, 30), ("A", 60, 100), ("A", 500, 520), ("A", 550, 600)));

            JObject instantRelease = P(F("Release", K("K"), "{\"DelayDuration\":40}"));
            Assert.AreEqual("K down@300, K up@340", Run(instantRelease, 900, ("A", 10, 300)));
            Assert.AreEqual("K down@300, K up@440", Run(instantRelease, 900, ("A", 10, 300), ("A", 320, 400)));

            Assert.AreEqual(JsmReadKind.Exact, JsmButtonSlot.Split(P(F("NormalPress", K("K"), "{\"Toggle\":true}"))).Read.Kind, @"JSM ^K\ after the toggle alignment");
            Assert.AreEqual(JsmReadKind.Exact, JsmButtonSlot.Split(holdToggle).Read.Kind, "JSM ^K_ after the toggle alignment");
            Assert.AreEqual(JsmReadKind.Exact, JsmButtonSlot.Split(P(F("Release", K("K"), "{\"DelayDuration\":40,\"Toggle\":true}"))).Read.Kind);
            Assert.AreEqual(JsmReadKind.Exact, JsmButtonSlot.Split(instantRelease).Read.Kind);
        }
    }
}

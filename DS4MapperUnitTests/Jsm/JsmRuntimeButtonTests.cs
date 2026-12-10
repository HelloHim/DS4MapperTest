using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;

namespace DS4MapperUnitTests.Jsm
{
    // The JSM README button examples, written from text, merged into the JSM baseline and run
    // in the real mapper (JsmRig). Every timeline asserts when each key goes down AND up. "JSM"
    // in a comment is JoyShockMapper's timeline for the same input (DigitalButton.cpp at
    // bb69784, as worked out in JsmSpikeTests); where the two differ the difference is asserted,
    // not hidden. Presses start at t = 10, one report per millisecond.
    [TestClass]
    public class JsmRuntimeButtonTests
    {
        private const UniversalInputId W = UniversalInputId.FaceButtonWest;

        // W = R E: R on a tap, E once held for HOLD_PRESS_TIME (150).
        // JSM: held 149 or 150 ms: R from the release for 41 ms; held 151 ms: still a tap (the
        // last pressed poll saw 150), E from 161 when held longer. The app: the same at 149 and
        // 150 with a 40 ms pulse; at 151 ms the hold fires one poll early (deviation D5).
        [TestMethod]
        public void TapAndHold_W_R_E()
        {
            Assert.AreEqual("R down@159, R up@199", JsmRig.FromText("W = R E").Run(300, (W, 10, 159)).Describe());
            Assert.AreEqual("R down@160, R up@200", JsmRig.FromText("W = R E").Run(300, (W, 10, 160)).Describe());
            Assert.AreEqual("E down@160, E up@161", JsmRig.FromText("W = R E").Run(300, (W, 10, 161)).Describe(), "D5: JSM taps R here");
            Assert.AreEqual("E down@160, E up@310", JsmRig.FromText("W = R E").Run(400, (W, 10, 310)).Describe(), "JSM: E down@161");
        }

        // E = !C\ !C/: C pressed briefly on the press and again on the release.
        // JSM: C down@10 up@51, down@110 up@151 (D6: the release pulse is one poll longer).
        [TestMethod]
        public void InstantOnPressAndRelease()
        {
            Assert.AreEqual("C down@10, C up@51, C down@110, C up@150",
                JsmRig.FromText(@"E = !C\ !C/").Run(300, (UniversalInputId.FaceButtonEast, 10, 110)).Describe());
        }

        // -,S = SPACE+ is a chord with turbo: the Chorded press runs it now (turbo phases from the press).
        // The same turbo without the chord starts at the press too (an intended difference from JSM, which
        // waits for the hold time and then lifts SPACE for 40 ms every TURBO_PERIOD: JsmTurboParityTests).
        [TestMethod]
        public void Turbo_FromText()
        {
            JsmRig chord = JsmRig.FromText("-,S = SPACE+");
            StringAssert.StartsWith(chord.Run(600, (UniversalInputId.View, 10, 500), (UniversalInputId.FaceButtonSouth, 50, 450)).Describe(), "Space down@");
            Assert.IsFalse(chord.Merge.Report.Render().Contains("NotMerged -,S"), chord.Merge.Report.Render());

            JsmRig turbo = JsmRig.FromText("S = SPACE+");
            StringAssert.StartsWith(turbo.Run(600, (UniversalInputId.FaceButtonSouth, 10, 510)).Describe(), "Space down");
            Assert.IsFalse(turbo.Merge.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.MergedWithDifference), "no difference note");
        }

        // N,N = X: X for the second press of a double press. JSM: the same.
        [TestMethod]
        public void DoublePress()
        {
            Assert.AreEqual("X down@160, X up@260",
                JsmRig.FromText("N,N = X").Run(400, (UniversalInputId.FaceButtonNorth, 10, 60), (UniversalInputId.FaceButtonNorth, 160, 260)).Describe());
        }

        // L+R = Q: Q while both are held, up at the first release. JSM: the same, one poll later
        // when R is the second press (JsmSimultaneousParityTests).
        [TestMethod]
        public void SimultaneousPress()
        {
            JsmRig rig = JsmRig.FromText("L+R = Q");
            Assert.AreEqual("Q down@30, Q up@200",
                rig.Run(400, (UniversalInputId.LeftShoulder, 10, 300), (UniversalInputId.RightShoulder, 30, 200)).Describe());
            Assert.IsFalse(rig.Merge.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.MergedWithDifference), "the pairing now matches: no difference note");
        }

        // ZL = ^RMOUSE\ RMOUSE_ (README: aim toggled by a tap, held by a hold).
        // JSM: a held press ends with RMOUSE up at the release (the hold's release also clears the
        // toggle); a second tap untoggles at its press (200). The app: the same.
        [TestMethod]
        public void ToggleAndHold_ZL()
        {
            Assert.AreEqual("Mouse3 down@10, Mouse3 up@300",
                JsmRig.FromText(@"ZL = ^RMOUSE\ RMOUSE_").Run(500, (UniversalInputId.LeftTrigger, 10, 300)).Describe());
            Assert.AreEqual("Mouse3 down@10, Mouse3 up@200",
                JsmRig.FromText(@"ZL = ^RMOUSE\ RMOUSE_").Run(500, (UniversalInputId.LeftTrigger, 10, 60), (UniversalInputId.LeftTrigger, 200, 250)).Describe());
        }

        // UP = !1\ 1: 1 briefly on the press, and held after HOLD_PRESS_TIME.
        // JSM: 1 down@10 up@51; held: again from 161 to the release.
        [TestMethod]
        public void InstantAndHold_UP()
        {
            Assert.AreEqual("N1 down@10, N1 up@51", JsmRig.FromText(@"UP = !1\ 1").Run(400, (UniversalInputId.DPadUp, 10, 60)).Describe());
            Assert.AreEqual("N1 down@10, N1 up@51, N1 down@160, N1 up@300", JsmRig.FromText(@"UP = !1\ 1").Run(400, (UniversalInputId.DPadUp, 10, 300)).Describe());
        }

        // R3 = !1\ LMOUSE+ !Q/: 1 on the press, LMOUSE turbo when held, Q on the release.
        // JSM: 1 down@10 up@51; LMOUSE lifted 40 ms per TURBO_PERIOD from 161; Q down@500 up@541.
        // The app: the LMOUSE turbo starts at the press and runs 80 ms down, 80 ms up (an intended difference).
        [TestMethod]
        public void InstantTurboAndRelease_R3()
        {
            string timeline = JsmRig.FromText(@"R3 = !1\ LMOUSE+ !Q/").Run(600, (UniversalInputId.RightStickClick, 10, 500)).Describe();
            StringAssert.Contains(timeline, "N1 down@10, N1 up@51");
            StringAssert.Contains(timeline, "Mouse1 down@10");
            StringAssert.Contains(timeline, "Mouse1 up@90");
            StringAssert.Contains(timeline, "Mouse1 down@170");
            StringAssert.Contains(timeline, "Mouse1 up@500");
            StringAssert.Contains(timeline, "Q down@500");
            StringAssert.EndsWith(timeline, "Q up@540");
        }

        // SL + SR = CALIBRATE SMALL_RUMBLE: those outputs have no app output (the GYRO_* ones have since got one). The line
        // is not silently dropped: each side pair is reported and carries a JSM0502 diagnostic.
        [TestMethod]
        public void SideButtonsWithGyroOutputs_AreReportedNotMerged()
        {
            JsmMergeResult merge = JsmRig.FromText("SL + SR = CALIBRATE SMALL_RUMBLE").Merge;
            string report = merge.Report.Render();
            StringAssert.Contains(report, "NotMerged LSL+LSR: 'CALIBRATE'");
            StringAssert.Contains(report, "NotMerged RSL+RSR: 'SMALL_RUMBLE'");
            Assert.IsTrue(merge.Diagnostics.Where(d => d.Code == JsmDiagnosticCodes.Preserved).All(d => d.Line == 1));
            Assert.AreEqual(4, merge.Diagnostics.Count(d => d.Code == JsmDiagnosticCodes.Preserved));
            Assert.IsTrue(merge.Report.NoChanges);
        }

        // X_* and PS_* outputs: the X360 codes are pad neutral; the DualShock 4 output is built
        // from the same intermediate state (Mapper.PopulateDualShock4: BtnSouth -> Cross,
        // CenterPadClick -> Touchpad), so PS_CROSS and PS_PAD_CLICK reach a DS4 pad.
        [TestMethod]
        public void PadOutputs_ReachTheVirtualPadState()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = DS4\nS = PS_CROSS\nE = PS_PAD_CLICK")
                .Run(15, (UniversalInputId.FaceButtonSouth, 10, 20), (UniversalInputId.FaceButtonEast, 10, 20));
            Assert.IsTrue(rig.PadState.BtnSouth);
            Assert.IsTrue(rig.PadState.BtnTouchClick);
            rig.Run(25, (UniversalInputId.FaceButtonSouth, 10, 20));
            Assert.IsFalse(rig.PadState.BtnSouth, "released with the button");
        }
    }
}

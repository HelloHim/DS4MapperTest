using DS4MapperTest;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // JoyShockMapper's virtual controller output (VIRTUAL_CONTROLLER, the LEFT_STICK and RIGHT_STICK stick modes,
    // GYRO_OUTPUT, TOUCHPAD_MODE = PS_TOUCHPAD, the virtual stick settings), against JoyShockMapper at bb69784:
    // JoyShock.cpp processGyroStick (lines 1512 to 1599) and processStick (1172 to 1178), main.cpp 1097 to 1114
    // (gyro output) and 215 to 222 (touchpad). The expected numbers are worked out by hand from that code.
    // These are parser, merge and mapper tests (the virtual pad state the report is built from); nothing here
    // drives a real virtual device.
    [TestClass]
    public class JsmVirtualControllerTests
    {
        private const double Tolerance = 1e-9;

        // ---- helpers -------------------------------------------------------------------------------------

        private static JObject Output(UniversalProfile model) => model.ProfileSettings?["OutputGamepadSettings"] as JObject;

        private static UniversalProfile WithOutput(UniversalProfile model, bool enabled, string type)
        {
            UniversalProfile copy = model.Clone();
            if (copy.ProfileSettings == null) copy.ProfileSettings = new JObject();
            copy.ProfileSettings["OutputGamepadSettings"] = new JObject { ["Enabled"] = enabled, ["OutputGamepad"] = type };
            return copy;
        }

        private static JsmMergeResult Merge(UniversalProfile model, string text, JsmMergeOptions options)
        {
            return JsmMergeCompiler.Merge(model, JsmMergeTestKit.State(text), options);
        }

        private static string Text(UniversalProfile model) => JsmExporter.Generate(model).Text;

        private static double ToRadians(double degrees) => degrees * Math.PI / 180.0;

        // ---- VIRTUAL_CONTROLLER: selection and the UI override --------------------------------------------------

        [TestMethod]
        public void VirtualController_TextEnablesTheOutputWhenItWasOff()
        {
            UniversalProfile off = WithOutput(JsmMergeTestKit.Baseline(), false, "Xbox360");
            foreach ((string name, string type) in new[] { ("XBOX", "Xbox360"), ("DS4", "DualShock4") })
            {
                JsmMergeResult merged = Merge(off, "VIRTUAL_CONTROLLER = " + name, JsmMergeOptions.Apply);
                Assert.AreEqual(true, (bool)Output(merged.Model)["Enabled"], name);
                Assert.AreEqual(type, (string)Output(merged.Model)["OutputGamepad"], name);
                StringAssert.Contains(Text(merged.Model), "VIRTUAL_CONTROLLER = " + name);
            }
        }

        [TestMethod]
        public void VirtualController_UiOverride_KeepsTheAppTypeAndWarnsOnTheEffectiveLine()
        {
            UniversalProfile dualSense = WithOutput(JsmMergeTestKit.Baseline(), true, "DualSenseEdge");
            JsmMergeResult kept = Merge(dualSense, "VIRTUAL_CONTROLLER = DS4\nVIRTUAL_CONTROLLER = XBOX\nE = X_B", JsmMergeOptions.KeepUiController);
            Assert.AreEqual("DualSenseEdge", (string)Output(kept.Model)["OutputGamepad"]);
            Assert.AreEqual(true, (bool)Output(kept.Model)["Enabled"]);

            JsmDiagnostic warning = kept.Diagnostics.Single(diagnostic => diagnostic.Code == JsmDiagnosticCodes.VirtualControllerOverridden);
            Assert.AreEqual(2, warning.Line, "the later line is the effective one");
            Assert.AreEqual(JsmSeverity.Warning, warning.Severity);
            Assert.AreEqual("Virtual-controller selection is overridden by the UI. The profile currently outputs as DualSense Edge; this line requests XBOX.",
                warning.Message);

            // The bindings still work: X_B is the east button, which the DualSense Edge has.
            Assert.IsTrue(JsmMergeTestKit.FuncsOf(kept.Model, UniversalInputId.FaceButtonEast).ToString().Contains("X360_B"));

            // NONE is overridden too: an automatic merge must not switch the UI's output off.
            JsmMergeResult none = Merge(dualSense, "VIRTUAL_CONTROLLER = NONE", JsmMergeOptions.KeepUiController);
            Assert.AreEqual(true, (bool)Output(none.Model)["Enabled"]);
            StringAssert.Contains(none.Diagnostics.Single(d => d.Code == JsmDiagnosticCodes.VirtualControllerOverridden).Message, "requests NONE");
        }

        [TestMethod]
        public void VirtualController_ExplicitApplyReclaims_AndNoLineAsksForNothing()
        {
            UniversalProfile dualSense = WithOutput(JsmMergeTestKit.Baseline(), true, "SwitchPro2");
            JsmMergeResult reclaimed = Merge(dualSense, "VIRTUAL_CONTROLLER = XBOX", JsmMergeOptions.Apply);
            Assert.AreEqual("Xbox360", (string)Output(reclaimed.Model)["OutputGamepad"]);
            Assert.IsFalse(reclaimed.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.VirtualControllerOverridden));
            Assert.IsTrue(reclaimed.Report.Entries.Any(entry => entry.Subject == "VIRTUAL_CONTROLLER" && entry.Detail.Contains("Switch Pro Controller 2")),
                string.Join("\n", reclaimed.Report.Entries));

            foreach (JsmMergeOptions options in new[] { JsmMergeOptions.Apply, JsmMergeOptions.KeepUiController })
            {
                JsmMergeResult noLine = Merge(dualSense, "GYRO_SENS = 2", options);
                Assert.AreEqual("SwitchPro2", (string)Output(noLine.Model)["OutputGamepad"], "no VIRTUAL_CONTROLLER line asks for nothing");
                Assert.IsFalse(noLine.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.VirtualControllerOverridden));
            }
        }

        [TestMethod]
        public void VirtualController_GenerationNeverNamesAnAppOnlyType()
        {
            foreach (string type in new[] { "DualSenseEdge", "DualSense", "SwitchPro2" })
            {
                UniversalProfile model = WithOutput(JsmMergeTestKit.Baseline(), true, type);
                (string text, JsmGenerationReport report) = JsmExporter.Generate(model);
                Assert.IsFalse(text.Contains("VIRTUAL_CONTROLLER"), type + ":\n" + text);
                StringAssert.Contains(report.Render(), JsmProfileSettingsProjection.OutputTypeTitle(type));
            }
        }

        // The automatic apply claims the selection only when its VIRTUAL_CONTROLLER line changed; the explicit
        // Apply always does, also of an unchanged text.
        [TestMethod]
        public void VirtualController_AutomaticApplyKeepsTheUiChoice_ExplicitApplyTakesItBack()
        {
            UniversalProfile start = JsmMergeTestKit.Baseline();
            JsmSessionTestKit.FakeRuntime runtime = new JsmSessionTestKit.FakeRuntime(start);
            JsmProfileSession session = JsmSessionTestKit.Session(start, runtime);
            session.SetDraft("VIRTUAL_CONTROLLER = XBOX\nS = X_A\n");
            Assert.AreEqual(JsmApplyStatus.Applied, session.Apply().Status);
            Assert.AreEqual("Xbox360", (string)Output(runtime.Running)["OutputGamepad"]);

            // The UI chooses the DualSense Edge.
            runtime.Edit(model => Output(model)["OutputGamepad"] = "DualSenseEdge");

            // An unrelated edit, applied automatically: the UI's choice stays, the text keeps its line.
            session.SetDraft("VIRTUAL_CONTROLLER = XBOX\nS = X_A\nE = X_B\n");
            JsmApplyOutcome automatic = session.ApplyAutomatically();
            Assert.AreEqual(JsmApplyStatus.Applied, automatic.Status, automatic.Message);
            Assert.AreEqual("DualSenseEdge", (string)Output(runtime.Running)["OutputGamepad"]);
            StringAssert.Contains(session.DraftText, "VIRTUAL_CONTROLLER = XBOX");
            Assert.IsTrue(JsmMergeTestKit.FuncsOf(runtime.Running, UniversalInputId.FaceButtonEast).ToString().Contains("X360_B"), "the edit was applied");

            // An automatic apply that changes the line itself is a request.
            session.SetDraft("VIRTUAL_CONTROLLER = DS4\nS = X_A\nE = X_B\n");
            Assert.AreEqual(JsmApplyStatus.Applied, session.ApplyAutomatically().Status);
            Assert.AreEqual("DualShock4", (string)Output(runtime.Running)["OutputGamepad"]);

            // The UI again, then an explicit Apply of the unchanged text takes it back.
            runtime.Edit(model => Output(model)["OutputGamepad"] = "SwitchPro2");
            JsmApplyOutcome sync = session.ApplyAutomatically();
            Assert.AreEqual("SwitchPro2", (string)Output(runtime.Running)["OutputGamepad"], sync.Message);
            JsmApplyOutcome explicitApply = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, explicitApply.Status, explicitApply.Message);
            Assert.AreEqual("DualShock4", (string)Output(runtime.Running)["OutputGamepad"]);
        }

        // Save and reopen: the profile keeps the UI's choice, the stored text keeps its line, and opening the
        // editor changes neither (no switch); the warning is back from the model and the text.
        [TestMethod]
        public void VirtualController_OverrideSurvivesSaveAndReopen()
        {
            UniversalProfile start = JsmMergeTestKit.Baseline();
            JsmSessionTestKit.FakeRuntime runtime = new JsmSessionTestKit.FakeRuntime(start);
            JsmProfileSession session = JsmSessionTestKit.Session(start, runtime);
            session.SetDraft("VIRTUAL_CONTROLLER = XBOX\n");
            session.Apply();
            runtime.Edit(model => Output(model)["OutputGamepad"] = "DualSenseEdge");
            session.SyncWithApp();
            StringAssert.Contains(session.DraftText, "VIRTUAL_CONTROLLER = XBOX", "the sync keeps the line");

            UniversalProfile saved = runtime.Running.Clone();
            session.StampInto(saved);
            UniversalProfile reloaded = UniversalProfileSerializer.Deserialize(UniversalProfileSerializer.Serialize(saved));
            JsmSessionTestKit.FakeRuntime reopenedRuntime = new JsmSessionTestKit.FakeRuntime(reloaded);
            JsmProfileSession reopened = JsmProfileSession.Open(reloaded, reopenedRuntime, reopenedRuntime);
            reopened.SyncWithApp();

            Assert.AreEqual("DualSenseEdge", (string)Output(reopenedRuntime.Running)["OutputGamepad"]);
            Assert.AreEqual(0, reopenedRuntime.Switches.Count, "opening the editor switches nothing");
            StringAssert.Contains(reopened.DraftText, "VIRTUAL_CONTROLLER = XBOX");
            DS4MapperTest.ViewModels.Jsm.JsmEditorAnalysis analysis =
                DS4MapperTest.ViewModels.Jsm.JsmEditorAnalysis.Analyze(reopened.DraftText, reopened.Baseline, reopened.Conflicts);
            Assert.IsTrue(analysis.HasVirtualControllerOverride);
        }

        // ---- logical outputs across controller types ----------------------------------------------------------

        [TestMethod]
        public void LogicalButtons_ReachTheSameControlOnEveryControllerType()
        {
            IntermediateState east = new IntermediateState { BtnEast = true };
            Assert.AreEqual(Xbox360Button.B, Mapper.Xbox360Buttons(east));
            Assert.AreEqual(DS4Button.Circle, Mapper.DualShock4Buttons(east, out _));
            Assert.AreEqual(DualSenseButton.Circle, Mapper.DualSenseButtons(east, true, out _));
            Assert.AreEqual(NS2ProButton.A, Mapper.SwitchPro2Buttons(east), "east on a Nintendo layout is A");

            IntermediateState south = new IntermediateState { BtnSouth = true };
            Assert.AreEqual(Xbox360Button.A, Mapper.Xbox360Buttons(south));
            Assert.AreEqual(DS4Button.Cross, Mapper.DualShock4Buttons(south, out _));
            Assert.AreEqual(NS2ProButton.B, Mapper.SwitchPro2Buttons(south));

            IntermediateState back = new IntermediateState { BtnSelect = true, BtnStart = true, BtnMode = true };
            Assert.AreEqual(Xbox360Button.Back | Xbox360Button.Start | Xbox360Button.Guide, Mapper.Xbox360Buttons(back));
            Assert.AreEqual(DS4Button.Share | DS4Button.Options | DS4Button.Ps, Mapper.DualShock4Buttons(back, out _));
            Assert.AreEqual(DualSenseButton.Create | DualSenseButton.Options | DualSenseButton.Ps, Mapper.DualSenseButtons(back, true, out _));
            Assert.AreEqual(NS2ProButton.Minus | NS2ProButton.Plus | NS2ProButton.Home, Mapper.SwitchPro2Buttons(back));

            IntermediateState shoulders = new IntermediateState { BtnLShoulder = true, BtnThumbR = true, DpadUp = true };
            Assert.AreEqual(Xbox360Button.LeftShoulder | Xbox360Button.RightThumb | Xbox360Button.Up, Mapper.Xbox360Buttons(shoulders));
            Assert.AreEqual(DS4Button.ShoulderLeft | DS4Button.ThumbRight, Mapper.DualShock4Buttons(shoulders, out byte dpad));
            Assert.AreEqual((byte)VIIPERDPadDir.PadUp, dpad);
            Assert.AreEqual(NS2ProButton.L | NS2ProButton.RightStick | NS2ProButton.Up, Mapper.SwitchPro2Buttons(shoulders));

            // A control a type does not have is dropped, never sent somewhere else.
            IntermediateState touchClick = new IntermediateState { BtnTouchClick = true };
            Assert.AreEqual((ushort)0, Mapper.Xbox360Buttons(touchClick));
            Assert.AreEqual(0u, Mapper.SwitchPro2Buttons(touchClick));
            Assert.AreEqual(DS4Button.Touchpad, Mapper.DualShock4Buttons(touchClick, out _));
        }

        [TestMethod]
        public void LogicalButtons_FollowTheUiController_NotTheTextLine()
        {
            UniversalProfile merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "VIRTUAL_CONTROLLER = XBOX\nE = X_B\nZR_MODE = X_RT").Model;
            JsmRig rig = JsmRig.FromModel(WithOutput(merged, true, "DualSenseEdge"));
            rig.Press(UniversalInputId.FaceButtonEast).SetTrigger(UniversalInputId.RightTrigger, 0.5).Tick(3);
            Assert.IsTrue(rig.PadState.BtnEast);
            Assert.AreEqual(0.5, rig.PadState.RTrigger, 0.01, "the analogue trigger reaches the DualSense Edge's R2");
            Assert.AreEqual(DualSenseButton.Circle | DualSenseButton.TriggerRight, Mapper.DualSenseButtons(rig.PadState, true, out _));
        }

        [TestMethod]
        public void Capabilities_TouchpadAndMotionOnControllersWithoutThem()
        {
            JsmMergeResult xbox = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "VIRTUAL_CONTROLLER = XBOX\nTOUCHPAD_MODE = PS_TOUCHPAD\nE = PS_PAD_CLICK");
            List<JsmDiagnostic> notes = xbox.Diagnostics.Where(d => d.Code == JsmDiagnosticCodes.OutputCapability).ToList();
            Assert.AreEqual(2, notes.Count, string.Join("\n", xbox.Diagnostics));
            StringAssert.Contains(notes[0].Message, "The virtual Xbox 360 has no touchpad");

            JsmMergeResult ds4 = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "VIRTUAL_CONTROLLER = DS4\nTOUCHPAD_MODE = PS_TOUCHPAD\nGYRO_OUTPUT = PS_MOTION");
            Assert.IsFalse(ds4.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.OutputCapability), string.Join("\n", ds4.Diagnostics));

            // The UI's Switch Pro Controller 2 over the text's DS4: motion yes, touchpad no.
            JsmMergeResult pro = Merge(WithOutput(JsmMergeTestKit.Baseline(), true, "SwitchPro2"),
                "VIRTUAL_CONTROLLER = DS4\nTOUCHPAD_MODE = PS_TOUCHPAD\nGYRO_OUTPUT = PS_MOTION", JsmMergeOptions.KeepUiController);
            Assert.AreEqual(1, pro.Diagnostics.Count(d => d.Code == JsmDiagnosticCodes.OutputCapability));
            StringAssert.Contains(pro.Diagnostics.Single(d => d.Code == JsmDiagnosticCodes.OutputCapability).Message, "Switch Pro Controller 2 has no touchpad");
        }

        // ---- the virtual stick output (processGyroStick), by hand ----------------------------------------------

        [TestMethod]
        public void VirtualStick_Compute_MatchesJoyShockMapperByHand()
        {
            JsmVirtualStickShaping plain = new JsmVirtualStickShaping();
            JsmVirtualStickShaping game = new JsmVirtualStickShaping { UndeadzoneInner = 0.2, Unpower = 2.0 };

            // The physical stick alone, no shaping: the processed stick as it is.
            JsmVirtualStickMixer.Compute(plain, 360, 0.3, 0.4, 0.5, 0, 0, out double x, out double y);
            Assert.AreEqual(0.3, x, Tolerance);
            Assert.AreEqual(0.4, y, Tolerance);

            // UNDEADZONE and UNPOWER undo each other on the stick: ((0.5 - 0.2) / 0.8)^2 * 360 = 50.625 deg/s, back
            // through sqrt(50.625 / 360) = 0.375 and 0.2 + 0.375 * 0.8 = 0.5.
            JsmVirtualStickMixer.Compute(game, 360, 0.5, 0, 0.5, 0, 0, out x, out y);
            Assert.AreEqual(0.5, x, Tolerance);
            Assert.AreEqual(0.0, y, Tolerance);

            // VIRTUAL_SCALE 2: 101.25 deg/s, sqrt(0.28125) = 0.5303301, 0.2 + 0.5303301 * 0.8 = 0.6242641.
            JsmVirtualStickShaping scaled = new JsmVirtualStickShaping { UndeadzoneInner = 0.2, Unpower = 2.0, VirtualScale = 2.0 };
            JsmVirtualStickMixer.Compute(scaled, 360, 0.5, 0, 0.5, 0, 0, out x, out _);
            Assert.AreEqual(0.2 + Math.Sqrt(0.28125) * 0.8, x, Tolerance);

            // The gyro alone: 90 deg/s of 360 = 0.25, past the game's dead zone of 0.2: 0.2 + 0.25 * 0.8 = 0.4.
            // Mouse space y down is stick y up negated.
            JsmVirtualStickShaping inner = new JsmVirtualStickShaping { UndeadzoneInner = 0.2 };
            JsmVirtualStickMixer.Compute(inner, 360, 0, 0, 0, 0, 90, out x, out y);
            Assert.AreEqual(0.0, x, Tolerance);
            Assert.AreEqual(-0.4, y, Tolerance);

            // Still: JoyShockMapper's hack sits on the dead zone edge, to the right.
            JsmVirtualStickMixer.Compute(inner, 360, 0, 0, 0, 0, 0, out x, out y);
            Assert.AreEqual(0.2, x, Tolerance);
            Assert.AreEqual(0.0, y, Tolerance);

            // Saturation: 720 deg/s is full stick, which is 1 - UNDEADZONE_OUTER.
            JsmVirtualStickMixer.Compute(new JsmVirtualStickShaping { UndeadzoneOuter = 0.05 }, 360, 0, 0, 0, 720, 0, out x, out _);
            Assert.AreEqual(0.95, x, Tolerance);

            // Below 1 % of full speed nothing is sent (3 deg/s of 360).
            JsmVirtualStickMixer.Compute(plain, 360, 0, 0, 0, 3, 0, out x, out y);
            Assert.AreEqual(0.0, x, Tolerance);

            // Stick and gyro add as speeds: 0.5 * 360 = 180 plus 90 is 270 of 360.
            JsmVirtualStickMixer.Compute(plain, 360, 0.5, 0, 0.5, 90, 0, out x, out _);
            Assert.AreEqual(0.75, x, Tolerance);

            // A setting with no live zone left: nothing is written, the stick keeps its last value as in JoyShockMapper.
            Assert.IsFalse(JsmVirtualStickMixer.Compute(new JsmVirtualStickShaping { UndeadzoneInner = 0.6, UndeadzoneOuter = 0.5 }, 360, 1, 0, 1, 0, 0, out x, out y));
        }

        // ---- physical stick to virtual stick, through the mapper -------------------------------------------------

        [TestMethod]
        public void StickModes_EveryRoute_ReachesItsVirtualStick()
        {
            foreach ((UniversalInputId physical, string modeCommand) in new[]
                { (UniversalInputId.LeftStick, "LEFT_STICK_MODE"), (UniversalInputId.RightStick, "RIGHT_STICK_MODE") })
            {
                foreach (string target in new[] { "LEFT_STICK", "RIGHT_STICK" })
                {
                    string text = "VIRTUAL_CONTROLLER = XBOX\n" + modeCommand + " = " + target + "\nSTICK_DEADZONE_INNER = 0\nSTICK_DEADZONE_OUTER = 0";
                    JsmRig rig = JsmRig.FromText(text);
                    rig.SetStick(physical, 0.6, 0.0).Tick(3);
                    double onTarget = target == "LEFT_STICK" ? rig.PadState.LX : rig.PadState.RX;
                    double other = target == "LEFT_STICK" ? rig.PadState.RX : rig.PadState.LX;
                    Assert.AreEqual(0.6, onTarget, 1e-3, physical + " -> " + target);
                    Assert.AreEqual(0.0, other, 1e-9, physical + " -> " + target + ": the other virtual stick stays centred");
                    rig.SetStick(physical, 0.0, 0.8).Tick(3);
                    Assert.AreEqual(0.8, target == "LEFT_STICK" ? rig.PadState.LY : rig.PadState.RY, 1e-3, "up is up");
                }
            }
        }

        // JoyShockMapper's dead zones on the physical stick, then the virtual stick output.
        [TestMethod]
        public void StickModes_UseTheStickDeadZonesAndTheVirtualStickSettings()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nRIGHT_STICK_MODE = RIGHT_STICK");
            rig.SetStick(UniversalInputId.RightStick, 0.5, 0.0).Tick(3);
            Assert.AreEqual((0.5 - 0.15) / (0.9 - 0.15), rig.PadState.RX, 1e-3, "JoyShockMapper's default zones 0.15 and 0.1");

            JsmRig shaped = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nRIGHT_STICK_MODE = RIGHT_STICK\nRIGHT_STICK_DEADZONE_INNER = 0\n" +
                "RIGHT_STICK_DEADZONE_OUTER = 0\nRIGHT_STICK_UNDEADZONE_INNER = 0.2\nRIGHT_STICK_UNPOWER = 2\nRIGHT_STICK_VIRTUAL_SCALE = 2");
            shaped.SetStick(UniversalInputId.RightStick, 0.5, 0.0).Tick(3);
            Assert.AreEqual(0.2 + Math.Sqrt(0.28125) * 0.8, shaped.PadState.RX, 1e-3);
            shaped.SetStick(UniversalInputId.RightStick, 0.0, 0.0).Tick(3);
            Assert.AreEqual(0.2, shaped.PadState.RX, 1e-9, "a still stick sits on the game's dead zone edge, as in JoyShockMapper");
        }

        [TestMethod]
        public void StickModes_ChangingTheDestinationCentresTheOldStick()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nLEFT_STICK_MODE = LEFT_STICK");
            rig.SetStick(UniversalInputId.LeftStick, 1.0, 0.0).Tick(3);
            Assert.AreEqual(1.0, rig.PadState.LX, 1e-3);

            UniversalProfile moved = JsmMergeTestKit.Merge(rig.Model, "VIRTUAL_CONTROLLER = XBOX\nLEFT_STICK_MODE = RIGHT_STICK").Model;
            rig.ActivateProfile(moved);
            rig.Tick(1);
            Assert.AreEqual(0.0, rig.PadState.LX, 1e-9, "the old virtual stick is centred");
            Assert.IsTrue(rig.PadReportSent, "and the centring is sent");
            Assert.AreEqual(1.0, rig.PadState.RX, 1e-3);

            UniversalProfile aim = JsmMergeTestKit.Merge(moved, "VIRTUAL_CONTROLLER = XBOX\nLEFT_STICK_MODE = AIM").Model;
            rig.ActivateProfile(aim);
            rig.Tick(1);
            Assert.AreEqual(0.0, rig.PadState.RX, 1e-9, "a mode with no virtual stick centres it");
            Assert.IsTrue(rig.PadReportSent);
        }

        // ---- gyro to virtual stick ----------------------------------------------------------------------------

        [TestMethod]
        public void GyroOutput_Stick_TurnsTheVirtualStickAtItsSensitivity()
        {
            // 45 deg/s at GYRO_SENS 2 is 90 deg/s of the game's 360: a quarter of the stick.
            JsmRig mouse = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2");
            mouse.SetGyro(ToRadians(45), 0, 0).Tick(20);
            Assert.AreNotEqual(0, mouse.MouseX);

            JsmRig stick = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2\nGYRO_OUTPUT = RIGHT_STICK");
            stick.SetGyro(ToRadians(45), 0, 0).Tick(20);
            Assert.AreEqual(0, stick.MouseX, "no mouse in stick output");
            Assert.AreEqual(0.25 * Math.Sign(mouse.MouseX), stick.PadState.RX, 1e-6, "the stick turns the way the mouse would");
            Assert.AreEqual(0.0, stick.PadState.LX, 1e-9);

            // Saturation and VIRTUAL_STICK_CALIBRATION: at 180 deg/s full stick is 90 * 2.
            JsmRig fast = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2\nGYRO_OUTPUT = LEFT_STICK\nVIRTUAL_STICK_CALIBRATION = 180");
            fast.SetGyro(ToRadians(180), 0, 0).Tick(20);
            Assert.AreEqual(1.0, Math.Abs(fast.PadState.LX), 1e-6);

            // Still: centred.
            stick.SetGyro(0, 0, 0).Tick(2);
            Assert.AreEqual(0.0, stick.PadState.RX, 1e-9);
        }

        [TestMethod]
        public void GyroOutput_Stick_AddsToAPhysicalStickOnTheSameVirtualStick()
        {
            JsmRig mouse = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2");
            mouse.SetGyro(ToRadians(45), 0, 0).Tick(20);
            int sign = Math.Sign(mouse.MouseX);

            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2\nGYRO_OUTPUT = RIGHT_STICK\nRIGHT_STICK_MODE = RIGHT_STICK\n" +
                "RIGHT_STICK_DEADZONE_INNER = 0\nRIGHT_STICK_DEADZONE_OUTER = 0");
            rig.SetStick(UniversalInputId.RightStick, 0.5 * sign, 0.0).SetGyro(ToRadians(45), 0, 0).Tick(20);
            Assert.AreEqual(0.75 * sign, rig.PadState.RX, 1e-3, "180 + 90 deg/s of 360, not the larger of the two");

            // Gyro off by its button: the stick alone.
            JsmRig gated = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2\nGYRO_ON = ZL\nGYRO_OUTPUT = RIGHT_STICK\nRIGHT_STICK_MODE = RIGHT_STICK\n" +
                "RIGHT_STICK_DEADZONE_INNER = 0\nRIGHT_STICK_DEADZONE_OUTER = 0");
            gated.SetStick(UniversalInputId.RightStick, 0.5 * sign, 0.0).SetGyro(ToRadians(45), 0, 0).Tick(20);
            Assert.AreEqual(0.5 * sign, gated.PadState.RX, 1e-3);
            gated.SetTrigger(UniversalInputId.LeftTrigger, 1.0).Tick(20);
            Assert.AreEqual(0.75 * sign, gated.PadState.RX, 1e-3, "gyro on with ZL");
        }

        // ---- gyro motion passthrough ----------------------------------------------------------------------------

        [TestMethod]
        public void GyroOutput_PsMotion_PassesMotionUngated_AndMovesNoMouse()
        {
            JsmRig passthru = JsmRig.FromText("VIRTUAL_CONTROLLER = DS4\nGYRO_SENS = 2\nGYRO_ON = ZL\nGYRO_OUTPUT = PS_MOTION");
            passthru.SetGyro(ToRadians(30), ToRadians(-20), ToRadians(10)).Tick(10);
            Assert.AreEqual(0, passthru.MouseX);
            Assert.AreNotEqual(0, passthru.PadState.GyroYaw, "ungated: ZL is not held");

            // The same conversion the app's own motion passthrough action uses.
            UniversalProfile reference = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "VIRTUAL_CONTROLLER = DS4").Model;
            UniversalProfileActionLayer layer = reference.ActionSets[0].Layers[0];
            int id = layer.Actions.Count == 0 ? 0 : layer.Actions.Max(action => (int)action["id"]) + 1;
            layer.Actions.Add(new JObject { ["id"] = id, ["type"] = "GyroPassthruAction", ["payload"] = new JObject { ["Id"] = id, ["ActionMode"] = "GyroPassthruAction" } });
            reference.Bindings.Add(new UniversalProfileBinding
            {
                ActionSet = 0, ActionLayer = 0, Input = UniversalInputId.Gyroscope, Action = id, LegacyInput = "Gyroscope",
                ValueKind = UniversalInputCatalog.GetMetadata(UniversalInputId.Gyroscope).ValueKind,
            });
            JsmRig app = JsmRig.FromModel(reference);
            app.SetGyro(ToRadians(30), ToRadians(-20), ToRadians(10)).Tick(10);
            Assert.AreEqual(app.PadState.GyroYaw, passthru.PadState.GyroYaw);
            Assert.AreEqual(app.PadState.GyroPitch, passthru.PadState.GyroPitch);
            Assert.AreEqual(app.PadState.GyroRoll, passthru.PadState.GyroRoll);

            // The text reads the app's always-on passthrough as PS_MOTION.
            StringAssert.Contains(Text(reference), "GYRO_OUTPUT = PS_MOTION");
        }

        [TestMethod]
        public void GyroOutput_LeavingPsMotion_SendsZeroMotionOnce()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = DS4\nGYRO_OUTPUT = PS_MOTION");
            rig.SetGyro(ToRadians(30), 0, 0).Tick(5);
            Assert.IsTrue(rig.PadState.GyroYaw != 0 || rig.PadState.GyroPitch != 0 || rig.PadState.GyroRoll != 0, "motion is passed through");

            rig.ActivateProfile(JsmMergeTestKit.Merge(rig.Model, "VIRTUAL_CONTROLLER = DS4\nGYRO_SENS = 1\nGYRO_ON = ZL").Model);
            rig.Tick(1);
            Assert.IsTrue(rig.PadState.GyroYaw == 0 && rig.PadState.GyroPitch == 0 && rig.PadState.GyroRoll == 0, "no motion");
            Assert.IsTrue(rig.PadReportSent, "the zero motion is sent");
        }

        // ---- touchpad passthrough -----------------------------------------------------------------------------

        [TestMethod]
        public void TouchpadPassthrough_ContactsKeepTheirSlotsAndLiftCleanly()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = DS4\nTOUCHPAD_MODE = PS_TOUCHPAD");
            rig.SetTouch(UniversalInputId.PrimaryTouchSurface, (7, 0.25, 0.75)).Tick(1);
            Assert.IsTrue(rig.PadState.Touch1Active);
            Assert.AreEqual(0.25, rig.PadState.Touch1XNorm, 1e-9);
            Assert.AreEqual(0.25, rig.PadState.Touch1YNorm, 1e-9, "y from the top on the virtual pad");
            Assert.IsFalse(rig.PadState.Touch2Active);

            rig.SetTouch(UniversalInputId.PrimaryTouchSurface, (7, 0.3, 0.75), (9, 0.8, 0.5)).Tick(1);
            Assert.IsTrue(rig.PadState.Touch1Active && rig.PadState.Touch2Active);
            Assert.AreEqual(0.8, rig.PadState.Touch2XNorm, 1e-9);

            // The first finger lifts: the second keeps its slot.
            rig.SetTouch(UniversalInputId.PrimaryTouchSurface, (9, 0.7, 0.5)).Tick(1);
            Assert.IsFalse(rig.PadState.Touch1Active);
            Assert.IsTrue(rig.PadState.Touch2Active);
            Assert.AreEqual(0.7, rig.PadState.Touch2XNorm, 1e-9);
            Assert.IsTrue(rig.PadReportSent);

            // A new finger takes the free slot.
            rig.SetTouch(UniversalInputId.PrimaryTouchSurface, (9, 0.7, 0.5), (11, 0.1, 0.1)).Tick(1);
            Assert.IsTrue(rig.PadState.Touch1Active);
            Assert.AreEqual(0.1, rig.PadState.Touch1XNorm, 1e-9);

            // Everything lifts: sent once as lifted, then nothing more to send.
            rig.SetTouch(UniversalInputId.PrimaryTouchSurface).Tick(1);
            Assert.IsFalse(rig.PadState.Touch1Active || rig.PadState.Touch2Active);
            Assert.IsTrue(rig.PadReportSent, "the lift is sent");
            rig.Tick(1);
            JsmRig control = JsmRig.FromText("VIRTUAL_CONTROLLER = DS4");
            control.Tick(rig.Now + 1);
            Assert.AreEqual(control.PadReportSent, rig.PadReportSent, "and then no more than a profile without the passthrough sends");
            Assert.IsFalse(rig.PadState.Touch1Active || rig.PadState.Touch2Active);
        }

        [TestMethod]
        public void TouchpadPassthrough_AProfileChangeWhileTouchingLiftsTheContacts()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = DS4\nTOUCHPAD_MODE = PS_TOUCHPAD");
            rig.SetTouch(UniversalInputId.PrimaryTouchSurface, (1, 0.5, 0.5)).Tick(2);
            Assert.IsTrue(rig.PadState.Touch1Active);

            rig.ActivateProfile(JsmMergeTestKit.Merge(rig.Model, "VIRTUAL_CONTROLLER = DS4").Model);
            rig.Tick(1);
            Assert.IsFalse(rig.PadState.Touch1Active);
            Assert.IsTrue(rig.PadReportSent, "no stuck contact: the lift is sent");
        }

        // ---- text: apply, generate, remove ------------------------------------------------------------------

        [TestMethod]
        public void Text_RoundTrips_ApplyGenerateApply()
        {
            string text = "VIRTUAL_CONTROLLER = DS4\nTOUCHPAD_MODE = PS_TOUCHPAD\nGYRO_SENS = 2\nGYRO_OUTPUT = LEFT_STICK\n" +
                "RIGHT_STICK_MODE = LEFT_STICK\nLEFT_STICK_MODE = RIGHT_STICK\nVIRTUAL_STICK_CALIBRATION = 270\n" +
                "LEFT_STICK_UNDEADZONE_INNER = 0.1\nLEFT_STICK_UNDEADZONE_OUTER = 0.05\nLEFT_STICK_UNPOWER = 1.5\nRIGHT_STICK_VIRTUAL_SCALE = 0.5";
            UniversalProfile merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;
            (string generated, JsmGenerationReport report) = JsmExporter.Generate(merged);
            Assert.IsTrue(report.Succeeded, report.Render());
            foreach (string line in text.Split('\n'))
            {
                StringAssert.Contains(generated, line, "generated:\n" + generated);
            }

            UniversalProfile again = JsmMergeTestKit.Merge(merged, generated).Model;
            Assert.IsTrue(JsmSessionTestKit.Equivalent(merged, again), "merging the generated text back changes nothing");

            UniversalProfile reloaded = UniversalProfileSerializer.Deserialize(UniversalProfileSerializer.Serialize(merged));
            Assert.AreEqual(generated, Text(reloaded), "save and reload keep every setting");
        }

        [TestMethod]
        public void Text_RemovedLinesGoBackToTheDefaults()
        {
            UniversalProfile merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "VIRTUAL_CONTROLLER = DS4\nTOUCHPAD_MODE = PS_TOUCHPAD\nGYRO_SENS = 2\nGYRO_OUTPUT = RIGHT_STICK\nRIGHT_STICK_MODE = RIGHT_STICK\n" +
                "VIRTUAL_STICK_CALIBRATION = 270\nRIGHT_STICK_UNDEADZONE_INNER = 0.1").Model;
            JsmMergeResult removed = JsmMergeTestKit.Merge(merged, "VIRTUAL_CONTROLLER = DS4\nGYRO_SENS = 2");
            string generated = Text(removed.Model);
            foreach (string gone in new[] { "TOUCHPAD_MODE", "GYRO_OUTPUT", "RIGHT_STICK_MODE", "VIRTUAL_STICK_CALIBRATION", "UNDEADZONE" })
            {
                Assert.IsFalse(generated.Contains(gone), gone + ":\n" + generated);
            }

            Assert.IsNull(Output(removed.Model)["VirtualSticks"], "the defaults are not stored");
            Assert.AreEqual(JsmTouchpadProjection.NoActionType, JsmTouchpadProjection.TypeOf(removed.Model));
            Assert.IsTrue(removed.Report.Entries.Count(entry => entry.Kind == JsmMergeEntryKind.Reset) >= 4, string.Join("\n", removed.Report.Entries));
        }

        [TestMethod]
        public void Text_GyroAndStickOutputs_AreNotWrittenWithoutAControllerTheTextCanName()
        {
            UniversalProfile merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2\nGYRO_OUTPUT = RIGHT_STICK\nLEFT_STICK_MODE = LEFT_STICK").Model;
            foreach (UniversalProfile model in new[] { WithOutput(merged, false, "Xbox360"), WithOutput(merged, true, "DualSenseEdge") })
            {
                (string text, JsmGenerationReport report) = JsmExporter.Generate(model);
                Assert.IsTrue(report.Succeeded, report.Render());
                Assert.IsFalse(text.Contains("GYRO_OUTPUT"), text);
                Assert.IsFalse(text.Contains("LEFT_STICK_MODE"), text);
                Assert.IsFalse(JsmDocument.Parse(text, JsmCommandTable.Default).Diagnostics.Any(d => d.Severity == JsmSeverity.Error));
            }
        }

        // The classic editor's save (the app's own serializers) keeps every new setting: the Joystick's
        // JoyShockMapper output, the gyro output mode, the virtual stick settings and the touchpad passthrough.
        [TestMethod]
        public void ClassicEditorSave_KeepsTheNewSettings()
        {
            UniversalProfile merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "VIRTUAL_CONTROLLER = DS4\nTOUCHPAD_MODE = PS_TOUCHPAD\nGYRO_SENS = 2\nGYRO_OUTPUT = LEFT_STICK\nRIGHT_STICK_MODE = RIGHT_STICK\n" +
                "VIRTUAL_STICK_CALIBRATION = 270\nRIGHT_STICK_UNDEADZONE_INNER = 0.1\nLEFT_STICK_UNPOWER = 1.5").Model;
            string before = Text(merged);
            JsmRig rig = JsmRig.FromModel(merged);
            UniversalProfile saved = DS4MapperTest.Universal.Editor.UniversalClassicProfileProjector.BuildUpdatedProfile(rig.Mapper, rig.Mapper.ActionProfile, merged);
            // (The save also writes the app's default light bar, which this bare test profile did not store.)
            string after = Text(saved);
            foreach (string line in before.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                StringAssert.Contains(after, line, "after the classic save:\n" + after);
            }

            Assert.AreEqual(270.0, (double)Output(saved)["VirtualSticks"]["Calibration"]);
        }

        // The app stores a Joystick's output stick as LS, X360_LS or Stick1: all are the virtual left stick.
        [TestMethod]
        public void StickModes_ReadEveryOutputStickSpelling()
        {
            UniversalProfile merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "VIRTUAL_CONTROLLER = XBOX\nLEFT_STICK_MODE = LEFT_STICK").Model;
            foreach (string spelling in new[] { "LS", "X360_LS", "Stick1" })
            {
                UniversalProfile copy = merged.Clone();
                ((JObject)JsmMergeTestKit.PayloadOf(copy, UniversalInputId.LeftStick)["Settings"])["OutputStick"] = spelling;
                StringAssert.Contains(Text(copy), "LEFT_STICK_MODE = LEFT_STICK", spelling);
                Assert.IsTrue(JsmMergeTestKit.Merge(copy, Text(copy)).Report.NoChanges, spelling + ": no rewrite of the stored spelling");
            }
        }

        [TestMethod]
        public void Rumble_IsImplemented()
        {
            // Relayed through the SDL backend since the second round (JsmVirtualControllerCompletionTests).
            JsmCommandTable.Default.TryGet("RUMBLE", out JsmCommand command);
            Assert.AreEqual(JsmSupport.Implemented, command.Info.Support);
        }
    }
}

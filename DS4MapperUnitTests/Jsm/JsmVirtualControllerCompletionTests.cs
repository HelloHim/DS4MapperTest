using DS4MapperTest;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // The second round of the virtual controller work, against JoyShockMapper bb69784: the stick's previous poll
    // (JoyShock.cpp 1056-1059, 1176; main.cpp 868-881), settings with no live range (1538-1543), FLICK_STICK_OUTPUT
    // (handleFlickStick 983-1029), motion only through a passthrough (main.cpp 1097-1124) and in VIIPER's units,
    // RUMBLE (sendRumble 94-101) relayed to the physical controller, X_ and PS_ bindings of an overridden
    // controller, misc activation buttons, and a virtual controller that did not start. Expected numbers are
    // worked out by hand from that code and from VIIPER's documented units. Mapper-state and report tests:
    // nothing here drives a real virtual device or a game.
    [TestClass]
    public class JsmVirtualControllerCompletionTests
    {
        private const double Tolerance = 1e-9;

        private static JObject Output(UniversalProfile model) => model.ProfileSettings?["OutputGamepadSettings"] as JObject;

        private static UniversalProfile WithOutput(UniversalProfile model, bool enabled, string type)
        {
            UniversalProfile copy = model.Clone();
            JObject output = Output(copy) ?? new JObject();
            output["Enabled"] = enabled;
            output["OutputGamepad"] = type;
            copy.ProfileSettings["OutputGamepadSettings"] = output;
            return copy;
        }

        private static string Text(UniversalProfile model) => JsmExporter.Generate(model).Text;

        private static double ToRadians(double degrees) => degrees * Math.PI / 180.0;

        private static JsmMergeResult KeepUi(UniversalProfile model, string text) =>
            JsmMergeCompiler.Merge(model, JsmMergeTestKit.State(text), JsmMergeOptions.KeepUiController);

        // ---- the stick's previous poll -------------------------------------------------------------------------

        // processGyroStick is handed the previous poll's processed stick and this poll's length: with no shaping
        // that is the previous vector times (velocity / length) = the previous vector. 0.6 then 0.3 gives 0.6.
        [TestMethod]
        public void VirtualStick_UsesThePreviousPollsDirectionAndThisPollsLength()
        {
            JsmVirtualStickShaping plain = new JsmVirtualStickShaping();
            Assert.IsTrue(JsmVirtualStickMixer.Compute(plain, 360, 0.6, 0.0, 0.3, 0, 0, out double x, out double y));
            Assert.AreEqual(0.6, x, Tolerance, "0.6 / 0.3 * (0.3 * 360) of 360");
            Assert.AreEqual(0.0, y, Tolerance);

            // Released this poll: the length is 0, so nothing from the stick at once.
            JsmVirtualStickMixer.Compute(plain, 360, 0.6, 0.0, 0.0, 0, 0, out x, out _);
            Assert.AreEqual(0.0, x, Tolerance);
        }

        [TestMethod]
        public void StickModes_FollowTheStickOnePollLate_AndReleaseAtOnce()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nRIGHT_STICK_MODE = RIGHT_STICK\nRIGHT_STICK_DEADZONE_INNER = 0\nRIGHT_STICK_DEADZONE_OUTER = 0");
            rig.Tick(2);
            rig.SetStick(UniversalInputId.RightStick, 0.6, 0.0).Tick(1);
            Assert.AreEqual(0.0, rig.PadState.RX, 1e-9, "the first poll of the push: the previous poll was centred");
            rig.Tick(1);
            Assert.AreEqual(0.6, rig.PadState.RX, 1e-3);

            // Turned 90 degrees in one poll: this poll still points the old way, at the new length.
            rig.SetStick(UniversalInputId.RightStick, 0.0, 0.6).Tick(1);
            Assert.AreEqual(0.6, rig.PadState.RX, 1e-3);
            Assert.AreEqual(0.0, rig.PadState.RY, 1e-3);
            rig.Tick(1);
            Assert.AreEqual(0.6, rig.PadState.RY, 1e-3);

            rig.SetStick(UniversalInputId.RightStick, 0.0, 0.0).Tick(1);
            Assert.AreEqual(0.0, rig.PadState.RY, 1e-9, "a release is at once (no length)");
        }

        // The previous poll belongs to the physical stick, not to the mode: after a mode change the first poll
        // already has it, as JoyShockMapper's Stick keeps lastX across mode changes.
        [TestMethod]
        public void StickModes_KeepThePreviousPollAcrossAModeChange()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nLEFT_STICK_MODE = AIM\nLEFT_STICK_DEADZONE_INNER = 0\nLEFT_STICK_DEADZONE_OUTER = 0");
            rig.SetStick(UniversalInputId.LeftStick, 0.5, 0.0).Tick(3);
            rig.ActivateProfile(JsmMergeTestKit.Merge(rig.Model,
                "VIRTUAL_CONTROLLER = XBOX\nLEFT_STICK_MODE = LEFT_STICK\nLEFT_STICK_DEADZONE_INNER = 0\nLEFT_STICK_DEADZONE_OUTER = 0").Model);
            rig.Tick(1);
            Assert.AreEqual(0.5, rig.PadState.LX, 1e-3);
        }

        // ---- settings with no live range ---------------------------------------------------------------------

        // JoyShockMapper returns before setStick, so the virtual stick keeps what it had; a source that stops still
        // centres it.
        [TestMethod]
        public void VirtualStick_NoLiveRange_KeepsTheLastOutput_AndAStoppedSourceCentres()
        {
            Assert.IsFalse(JsmVirtualStickMixer.Compute(new JsmVirtualStickShaping { UndeadzoneInner = 0.6, UndeadzoneOuter = 0.5 },
                360, 1, 0, 1, 0, 0, out _, out _));
            Assert.IsFalse(JsmVirtualStickMixer.Compute(new JsmVirtualStickShaping(), 0, 1, 0, 1, 0, 0, out _, out _));

            JsmVirtualStickMixer mixer = new JsmVirtualStickMixer();
            double written = double.NaN;
            void Write(StickActionCodes stick, double x, double y) => written = x;
            JsmVirtualStickSettings good = new JsmVirtualStickSettings();
            JsmVirtualStickSettings broken = new JsmVirtualStickSettings { Calibration = 0 };

            mixer.AddStick(StickActionCodes.RS, 0.5, 0, 0.5);
            mixer.Flush(good, Write);
            Assert.AreEqual(0.5, written, Tolerance);
            mixer.AddStick(StickActionCodes.RS, 0.9, 0, 0.9);
            mixer.Flush(broken, Write);
            Assert.AreEqual(0.5, written, Tolerance, "kept");
            mixer.Flush(broken, Write);
            Assert.AreEqual(0.0, written, Tolerance, "no source any more: centred");
        }

        // ---- FLICK_STICK_OUTPUT ----------------------------------------------------------------------------

        // A 90 degree flick at VIRTUAL_STICK_CALIBRATION 360 holds the stick at full speed for 0.25 s (the start
        // poll included), then nothing; the mouse does not move.
        [TestMethod]
        public void FlickStickOutput_AFlickHoldsTheStickAtFullSpeedForItsAngle()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nRIGHT_STICK_MODE = FLICK\nFLICK_STICK_OUTPUT = RIGHT_STICK");
            rig.Tick(5);
            rig.SetStick(UniversalInputId.RightStick, 1.0, 0.0).Tick(1);
            Assert.AreEqual(1.0, rig.PadState.RX, 1e-6, "the flick starts at full speed, to the right");
            rig.Tick(240);
            Assert.AreEqual(1.0, rig.PadState.RX, 1e-6);
            rig.Tick(20);
            Assert.AreEqual(0.0, rig.PadState.RX, 1e-6, "after 250 ms the flick is turned");
            Assert.AreEqual(0, rig.MouseX);

            // VIRTUAL_STICK_CALIBRATION 180 doubles the time.
            JsmRig slow = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nRIGHT_STICK_MODE = FLICK\nFLICK_STICK_OUTPUT = RIGHT_STICK\nVIRTUAL_STICK_CALIBRATION = 180");
            slow.Tick(5);
            slow.SetStick(UniversalInputId.RightStick, -1.0, 0.0).Tick(400);
            Assert.AreEqual(-1.0, slow.PadState.RX, 1e-6, "to the left, still turning at 400 ms of 500");
            slow.Tick(110);
            Assert.AreEqual(0.0, slow.PadState.RX, 1e-6);
        }

        // JoyShockMapper's own result: a flick straight ahead (angle 0) is held one poll to the left
        // (camSpeedX -= delta >= 0 ? speed : -speed, with its clock read before the flick starts).
        [TestMethod]
        public void FlickStickOutput_AForwardFlickIsOnePollToTheLeft_AsInJoyShockMapper()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nRIGHT_STICK_MODE = FLICK\nFLICK_STICK_OUTPUT = RIGHT_STICK");
            rig.Tick(5);
            rig.SetStick(UniversalInputId.RightStick, 0.0, 1.0).Tick(1);
            Assert.AreEqual(-1.0, rig.PadState.RX, 1e-6);
            rig.Tick(1);
            Assert.AreEqual(0.0, rig.PadState.RX, 1e-6);
        }

        [TestMethod]
        public void FlickStickOutput_AddsToTheGyroOnTheSameStick_AndRoundTrips()
        {
            JsmRig mouse = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2");
            mouse.SetGyro(ToRadians(45), 0, 0).Tick(20);
            int sign = Math.Sign(mouse.MouseX);

            // The gyro gives 90 deg/s of 360; a held stick past its flick (no rotation) adds nothing: 0.25.
            string text = "VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2\nGYRO_OUTPUT = RIGHT_STICK\nLEFT_STICK_MODE = FLICK\nFLICK_STICK_OUTPUT = RIGHT_STICK\nFLICK_SNAP_MODE = NONE";
            JsmRig rig = JsmRig.FromText(text);
            rig.SetGyro(ToRadians(45), 0, 0).Tick(20);
            Assert.AreEqual(0.25 * sign, rig.PadState.RX, 1e-6, "gyro alone (the flick stick is still)");

            UniversalProfile model = rig.Model;
            string generated = Text(model);
            StringAssert.Contains(generated, "FLICK_STICK_OUTPUT = RIGHT_STICK");
            Assert.IsTrue(JsmMergeTestKit.Merge(model, generated).Report.NoChanges);
            Assert.IsFalse(Text(JsmMergeTestKit.Merge(model, generated.Replace("FLICK_STICK_OUTPUT = RIGHT_STICK", "")).Model).Contains("FLICK_STICK_OUTPUT"),
                "a removed line goes back to MOUSE");

            // PS_MOTION is not a flick output: JoyShockMapper sends the flick to the right stick.
            UniversalProfile psMotion = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "VIRTUAL_CONTROLLER = XBOX\nRIGHT_STICK_MODE = FLICK\nFLICK_STICK_OUTPUT = PS_MOTION").Model;
            Assert.AreEqual("RightStick", (string)JsmMergeTestKit.PayloadOf(psMotion, UniversalInputId.RightStick)["Settings"]["OutputMode"]);
        }

        // ---- motion: only through a passthrough, in each virtual controller's units ---------------------------

        [TestMethod]
        public void Motion_TheGyroMouseSendsNoSensorData_UnlessAskedTo()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = DS4\nGYRO_SENS = 2");
            rig.SetGyro(ToRadians(60), ToRadians(20), 0).Tick(10);
            Assert.AreNotEqual(0, rig.MouseX, "the mouse moves");
            Assert.IsTrue(rig.PadState.GyroYaw == 0 && rig.PadState.GyroPitch == 0 && rig.PadState.GyroRoll == 0 && rig.PadState.AccelZ == 0,
                "no motion on the side (it was sent while the mouse moved, and dropped when it stopped)");

            UniversalProfile alsoMotion = rig.Model.Clone();
            ((JObject)JsmMergeTestKit.PayloadOf(alsoMotion, UniversalInputId.Gyroscope)["Settings"])["MotionPassthrough"] = true;
            JsmRig both = JsmRig.FromModel(alsoMotion);
            both.SetGyro(ToRadians(60), ToRadians(20), 0).Tick(10);
            Assert.AreNotEqual(0, both.MouseX);
            Assert.IsTrue(both.PadState.GyroYaw != 0 || both.PadState.GyroPitch != 0 || both.PadState.GyroRoll != 0, "Also Pass Motion");
            both.SetGyro(0, 0, 0).Tick(3);
            Assert.IsTrue(both.PadReportSent, "still sent while the controller is still (the accelerometer)");
            StringAssert.Contains(JsmExporter.Generate(alsoMotion).Report.Render(), "Also Pass Motion");
        }

        // VIIPER: DualShock 4 16 counts per deg/s and 512 per m/s2, DualSense 16.384 and 835.07 (docs/devices). The
        // app's counts are 16 per deg/s and 16384 per g.
        [TestMethod]
        public void Motion_IsConvertedToEachVirtualControllersUnits()
        {
            Assert.AreEqual((short)1600, Mapper.VirtualGyro(1600, Mapper.ViiperDs4GyroCountsPerDps), "100 deg/s");
            Assert.AreEqual((short)1638, Mapper.VirtualGyro(1600, Mapper.ViiperDualSenseGyroCountsPerDps), "100 deg/s * 16.384");
            Assert.AreEqual((short)Math.Round(9.80665 * 512), Mapper.VirtualAccel(16384, Mapper.ViiperDs4AccelCountsPerMs2), "1 g");
            Assert.AreEqual((short)Math.Round(9.80665 * 835.07), Mapper.VirtualAccel(16384, Mapper.ViiperDualSenseAccelCountsPerMs2), "1 g");
            Assert.AreEqual((short)Math.Round(-9.80665 * 512), Mapper.VirtualAccel(-16384, Mapper.ViiperDs4AccelCountsPerMs2));
            Assert.AreEqual(short.MaxValue, Mapper.VirtualGyro(short.MaxValue, Mapper.ViiperDualSenseGyroCountsPerDps), "clamped");
        }

        // ---- RUMBLE ------------------------------------------------------------------------------------------

        [TestMethod]
        public void Rumble_TextAndTheVibrationOption()
        {
            UniversalProfile xbox = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "VIRTUAL_CONTROLLER = XBOX").Model;
            Assert.AreEqual(true, (bool)Output(xbox)["ForceFeedbackEnabled"], "JoyShockMapper's default is ON, for an output the text turns on");
            Assert.IsFalse(Text(xbox).Contains("RUMBLE"));

            UniversalProfile off = JsmMergeTestKit.Merge(xbox, "VIRTUAL_CONTROLLER = XBOX\nRUMBLE = OFF").Model;
            Assert.AreEqual(false, (bool?)Output(off)["ForceFeedbackEnabled"] ?? false);
            StringAssert.Contains(Text(off), "RUMBLE = OFF");

            JsmMergeResult removed = JsmMergeTestKit.Merge(off, "VIRTUAL_CONTROLLER = XBOX");
            Assert.AreEqual(true, (bool)Output(removed.Model)["ForceFeedbackEnabled"], "the line is gone: back to ON");
            Assert.IsTrue(removed.Report.Entries.Any(entry => entry.Kind == JsmMergeEntryKind.Reset && entry.Subject == "RUMBLE"));

            UniversalProfile disabled = WithOutput(off, false, "Xbox360");
            Assert.IsFalse(Text(disabled).Contains("RUMBLE"), "with the output off there is nothing to relay");
        }

        // The game's rumble from each virtual controller type reaches the physical controller only while the
        // vibration option is on, and stops when the option goes off or the profile changes.
        [TestMethod]
        public void Rumble_IsRelayedToThePhysicalController_WhileTheOptionIsOn()
        {
            UniversalProfile model = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "VIRTUAL_CONTROLLER = XBOX").Model;
            JsmRig rig = JsmRig.FromModel(model);
            UniversalController controller = (UniversalController)rig.Mapper.Controller;
            controller.PublishRumbleSupport(true);

            rig.Mapper.SimulateGameRumble(Mapper.OutputContType.Xbox360, 255, 64);
            Assert.IsTrue(controller.TryTakeRumble(out double low, out double high));
            Assert.AreEqual(1.0, low, Tolerance, "the Xbox left (large) motor is the low frequency one");
            Assert.AreEqual(64 / 255.0, high, Tolerance);

            rig.Mapper.SimulateGameRumble(Mapper.OutputContType.DualShock4, 128, 0);
            controller.TryTakeRumble(out low, out high);
            Assert.AreEqual(128 / 255.0, low, Tolerance, "a DualShock 4's large motor");
            rig.Mapper.SimulateGameRumble(Mapper.OutputContType.DualSenseEdge, 0, 200);
            controller.TryTakeRumble(out low, out high);
            Assert.AreEqual(200 / 255.0, high, Tolerance, "a DualSense's small motor");

            rig.ActivateProfile(JsmMergeTestKit.Merge(model, "VIRTUAL_CONTROLLER = XBOX\nRUMBLE = OFF").Model);
            controller.TryTakeRumble(out low, out high);
            Assert.AreEqual((0.0, 0.0), (low, high), "the option off stops it");
            rig.Mapper.SimulateGameRumble(Mapper.OutputContType.Xbox360, 255, 255);
            Assert.IsFalse(controller.TryTakeRumble(out _, out _), "and nothing more is relayed");

            Assert.IsNotNull(JsmRig.FromModel(model).Mapper.RumbleLimitation, "a controller whose backend reported no rumble says why");
        }

        // ---- X_ and PS_ bindings while the UI overrides the controller ----------------------------------------

        // With its own (overridden) VIRTUAL_CONTROLLER line the text owns X_ bindings for a DualSense Edge too: the
        // patcher writes a UI edit of one, D-pad and trigger included; text with no controller line never takes or
        // resets them.
        [TestMethod]
        public void OverriddenController_BindingsStillSyncWithTheirLine()
        {
            string text = "VIRTUAL_CONTROLLER = XBOX\nS = X_A\nUP = X_UP\nZR_MODE = X_RT\n";
            UniversalProfile applied = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;
            UniversalProfile dualSense = WithOutput(applied, true, "DualSenseEdge");
            UniversalProfile edited = KeepUi(dualSense, "VIRTUAL_CONTROLLER = XBOX\nS = X_B\nUP = X_LEFT\nZR_MODE = X_RT\n").Model;
            Assert.AreEqual("DualSenseEdge", (string)Output(edited)["OutputGamepad"]);

            JsmPatchSet patch = JsmLinePatcher.Patch(JsmDocument.Parse(text, DS4MapperTest.Jsm.Commands.JsmCommandTable.Default), dualSense, edited);
            Assert.IsFalse(patch.Failed, string.Join("; ", patch.Diagnostics.Select(d => d.Message)));
            string after = patch.Document.Text;
            StringAssert.Contains(after, "VIRTUAL_CONTROLLER = XBOX", "the overridden line stays");
            StringAssert.Contains(after, "S = X_B");
            StringAssert.Contains(after, "UP = X_LEFT");
            StringAssert.Contains(after, "ZR_MODE = X_RT");

            // Removing the line in such a text resets it, as for Xbox.
            JsmMergeResult reset = KeepUi(edited, "VIRTUAL_CONTROLLER = XBOX\nUP = X_LEFT\nZR_MODE = X_RT\n");
            Assert.IsFalse((JsmMergeTestKit.FuncsOf(reset.Model, UniversalInputId.FaceButtonSouth)?.ToString() ?? string.Empty).Contains("X360_B"));

            // A text without a controller line: the DualSense Edge's X_ bindings stay the app's.
            JsmMergeResult noLine = KeepUi(edited, "GYRO_SENS = 1\n");
            StringAssert.Contains(JsmMergeTestKit.FuncsOf(noLine.Model, UniversalInputId.FaceButtonSouth)?.ToString() ?? string.Empty, "X360_B");
            Assert.IsFalse(Text(edited).Contains("S = X_B"), "generated text cannot say them without a controller line");
        }

        // ---- misc activation buttons (master 6bceeaf) and the outputs ------------------------------------------

        [TestMethod]
        public void MiscActivationButton_GatesGyroToStick_AndSurvivesTheClassicSave()
        {
            JsmRig mouse = JsmRig.FromText("VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2");
            mouse.SetGyro(ToRadians(45), 0, 0).Tick(20);
            int sign = Math.Sign(mouse.MouseX);

            UniversalProfile model = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "VIRTUAL_CONTROLLER = XBOX\nGYRO_SENS = 2\nGYRO_OUTPUT = RIGHT_STICK").Model;
            JObject settings = (JObject)JsmMergeTestKit.PayloadOf(model, UniversalInputId.Gyroscope)["Settings"];
            settings["TriggerButtons"] = "MiscButton1";
            settings["TriggerActivates"] = true;
            JsmRig rig = JsmRig.FromModel(model);
            rig.SetGyro(ToRadians(45), 0, 0).Tick(20);
            Assert.AreEqual(0.0, rig.PadState.RX, 1e-9, "off until Misc 1 is held");
            rig.Press(UniversalInputId.MiscButton1).Tick(20);
            Assert.AreEqual(0.25 * sign, rig.PadState.RX, 1e-6);
            rig.Release(UniversalInputId.MiscButton1).Tick(2);
            Assert.AreEqual(0.0, rig.PadState.RX, 1e-9);

            UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(rig.Mapper, rig.Mapper.ActionProfile, model);
            JObject savedSettings = (JObject)JsmMergeTestKit.PayloadOf(saved, UniversalInputId.Gyroscope)["Settings"];
            Assert.AreEqual("MiscButton1", savedSettings["TriggerButtons"].ToString());
            Assert.AreEqual("RightStick", (string)savedSettings["OutputMode"]);

            // JSM-CC names the misc buttons: the gyro button line is written with the output line.
            (string generated, JsmGenerationReport report) = JsmExporter.Generate(saved);
            Assert.IsTrue(report.Succeeded, report.ToString());
            StringAssert.Contains(generated, "GYRO_OUTPUT = RIGHT_STICK");
            StringAssert.Contains(generated, "GYRO_ON = MISC1");
        }

        // ---- DEFAULT and RESET_MAPPINGS ----------------------------------------------------------------------

        // DEFAULT is the command's default (NONE: output off, the type kept). RESET_MAPPINGS keeps
        // VIRTUAL_CONTROLLER and RUMBLE, as JoyShockMapper's does.
        [TestMethod]
        public void VirtualController_DefaultAndResetMappings()
        {
            UniversalProfile byDefault = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "VIRTUAL_CONTROLLER = XBOX\nVIRTUAL_CONTROLLER = DEFAULT").Model;
            Assert.AreEqual(false, (bool?)Output(byDefault)["Enabled"] ?? true);

            UniversalProfile reset = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "VIRTUAL_CONTROLLER = DS4\nRUMBLE = OFF\nRESET_MAPPINGS").Model;
            Assert.AreEqual(true, (bool)Output(reset)["Enabled"]);
            Assert.AreEqual("DualShock4", (string)Output(reset)["OutputGamepad"]);
            Assert.AreEqual(false, (bool?)Output(reset)["ForceFeedbackEnabled"] ?? false, "absent is off");
        }

        // ---- a virtual controller that did not start --------------------------------------------------------

        [TestMethod]
        public void Apply_SaysWhenTheVirtualControllerDidNotStart()
        {
            UniversalProfile start = JsmMergeTestKit.Baseline();
            JsmSessionTestKit.FakeRuntime runtime = new JsmSessionTestKit.FakeRuntime(start)
            {
                OutputProblem = "no VIIPER server is running in this session, so no virtual controller can be created",
            };
            JsmProfileSession session = JsmSessionTestKit.Session(start, runtime);
            session.SetDraft("VIRTUAL_CONTROLLER = XBOX\n");
            JsmApplyOutcome outcome = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, "the profile is applied");
            Assert.AreEqual(runtime.OutputProblem, outcome.OutputProblem);
            StringAssert.Contains(outcome.Message, "The virtual controller is not running");

            runtime.OutputProblem = null;
            session.SetDraft("VIRTUAL_CONTROLLER = DS4\n");
            Assert.IsNull(session.Apply().OutputProblem);
        }
    }
}

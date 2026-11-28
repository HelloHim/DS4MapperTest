using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmMergeTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // The gyro commands merged into a profile: GYRO_ON, GYRO_OFF, NO_GYRO_BUTTON,
    // GYRO_SPACE, GYRO_AXIS_X/Y and MOUSE_X/Y_FROM_GYRO_AXIS. Every merge is followed by a
    // read-then-write identity: merging the same text again onto the result changes nothing.
    // Lines that do not merge are always reported, and chorded lines never touch the base model.
    [TestClass]
    public class JsmGyroMergeTests
    {
        // ---- helpers ------------------------------------------------------------------------------

        private static string Text(UniversalProfile profile) => Json(profile).ToString(Formatting.None);

        private static JObject GyroSettings(UniversalProfile profile)
        {
            return (JObject)PayloadOf(profile, UniversalInputId.Gyroscope)?["Settings"];
        }

        // Merges, then merges the same text again: the second merge must be a no-op.
        private static JsmMergeResult MergeWithIdentity(UniversalProfile profile, string text)
        {
            JsmMergeResult result = Merge(profile, text);
            JsmMergeResult again = Merge(result.Model, text);
            Assert.AreEqual(Text(result.Model), Text(again.Model), "read-then-write identity: " + text);
            Assert.IsTrue(again.Report.NoChanges, again.Report.Render());
            return result;
        }

        // A profile whose gyro action was made in the UI: a dead zone and jitter compensation
        // the JSM text does not own.
        private static UniversalProfile WithUiGyroAction()
        {
            UniversalProfile profile = Baseline();
            JObject payload = JObject.Parse(@"{""Id"":7,""ActionMode"":""GyroMouseAction"",""Settings"":{""DeadZone"":0.2,""JitterCompensation"":true,""Sensitivity"":4.0,""VerticalSensitivity"":0.6}}");
            profile.ActionSets[0].Layers[0].Actions.Add(new JObject { ["id"] = 7, ["type"] = "GyroMouseAction", ["payload"] = payload });
            profile.Bindings.Add(new UniversalProfileBinding { ActionSet = 0, ActionLayer = 0, Input = UniversalInputId.Gyroscope, ValueKind = UniversalInputValueKind.Gyroscope, Action = 7, LegacyInput = "Gyroscope" });
            return profile;
        }

        // A profile whose gyro input holds another gyro action type.
        private static UniversalProfile WithGyroJoystickAction()
        {
            UniversalProfile profile = Baseline();
            JObject payload = JObject.Parse(@"{""Id"":7,""ActionMode"":""GyroMouseJoystickAction"",""Settings"":{}}");
            profile.ActionSets[0].Layers[0].Actions.Add(new JObject { ["id"] = 7, ["type"] = "GyroMouseJoystickAction", ["payload"] = payload });
            profile.Bindings.Add(new UniversalProfileBinding { ActionSet = 0, ActionLayer = 0, Input = UniversalInputId.Gyroscope, ValueKind = UniversalInputValueKind.Gyroscope, Action = 7, LegacyInput = "Gyroscope" });
            return profile;
        }

        private static string TriggerOf(string jsmButton)
        {
            Assert.IsTrue(JsmButtons.TryParse(jsmButton, out JsmButton button), jsmButton);
            Assert.IsTrue(JsmButtonMap.TryGet(button, out JsmButtonTarget target), jsmButton);
            Assert.IsNotNull(target.ActivationCode, jsmButton + " is an activation candidate");
            return OutputJoypadActionCodeHelper.Convert(target.ActivationCode.Value);
        }

        private static IEnumerable<JsmMergeEntry> NotMergedOnLine(JsmMergeResult result, int line)
        {
            return result.Report.Of(JsmMergeEntryKind.NotMerged).Where(entry => entry.Line == line);
        }

        // ---- GYRO_ON and GYRO_OFF -----------------------------------------------------------------

        [TestMethod]
        [DataRow("ZR")]
        [DataRow("R")]
        [DataRow("R3")]
        public void GyroOn_ActivationCandidate_CreatesTheActionWithThatTrigger(string button)
        {
            JsmMergeResult result = MergeWithIdentity(Baseline(), "GYRO_ON = " + button);
            JObject settings = GyroSettings(result.Model);

            Assert.IsNotNull(settings, "an activation candidate is a non-default gyro value");
            Assert.AreEqual(TriggerOf(button), (string)settings["TriggerButtons"]);
            Assert.AreEqual(true, (bool)settings["TriggerActivates"]);
            Assert.AreEqual("Or", (string)settings["EvalCond"]);
            Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.Changed).Any(entry => entry.Subject == "GYRO_ON" && entry.Line == 1),
                result.Report.Render());
        }

        [TestMethod]
        public void GyroOn_Button_ReplacesTheTriggerOfAnExistingActionAndKeepsItsUiSettings()
        {
            UniversalProfile first = Merge(WithUiGyroAction(), "GYRO_SENS = 1\nGYRO_ON = R").Model;

            JsmMergeResult result = MergeWithIdentity(first, "GYRO_SENS = 1\nGYRO_ON = ZR");
            JObject settings = GyroSettings(result.Model);

            Assert.AreEqual(TriggerOf("ZR"), (string)settings["TriggerButtons"]);
            Assert.AreEqual(true, (bool)settings["TriggerActivates"]);
            Assert.AreEqual(0.2, (double)settings["DeadZone"], 1e-9);
            Assert.AreEqual(true, (bool)settings["JitterCompensation"]);
        }

        [TestMethod]
        public void GyroOn_NonCandidate_IsRejectedWithoutAnyModelChange()
        {
            UniversalProfile before = Merge(WithUiGyroAction(), "GYRO_SENS = 1\nGYRO_ON = ZR").Model;

            JsmMergeResult result = MergeWithIdentity(before, "GYRO_SENS = 1\nGYRO_ON = MIC");

            Assert.AreEqual(Text(before), Text(result.Model));
            Assert.IsTrue(result.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.NotAGyroTrigger && d.Line == 2));
            Assert.IsTrue(NotMergedOnLine(result, 2).Any(), result.Report.Render());
        }

        [TestMethod]
        [DataRow("GYRO_ON = LEFT_STICK")]
        [DataRow("GYRO_ON = RIGHT_STICK")]
        [DataRow("GYRO_OFF = LEFT_STICK")]
        [DataRow("GYRO_OFF = RIGHT_STICK")]
        public void GyroOnOff_StickGates_AreNotMergedAndReported(string line)
        {
            Assert.AreEqual(JsmLineStatus.Ok, JsmDocument.Parse(line, JsmCommandTable.Default).Lines[0].Status);

            // Onto an existing action: the trigger it had is kept.
            UniversalProfile before = Merge(WithUiGyroAction(), "GYRO_SENS = 1\nGYRO_ON = ZR").Model;
            JsmMergeResult onAction = MergeWithIdentity(before, "GYRO_SENS = 1\n" + line);
            Assert.AreEqual((string)GyroSettings(before)["TriggerButtons"], (string)GyroSettings(onAction.Model)["TriggerButtons"]);
            Assert.AreEqual((bool)GyroSettings(before)["TriggerActivates"], (bool)GyroSettings(onAction.Model)["TriggerActivates"]);
            StringAssert.Contains(string.Join("\n", NotMergedOnLine(onAction, 2)), "LEFT_STICK and RIGHT_STICK");

            // Alone: no action is created for it, and it is still reported.
            UniversalProfile baseline = Baseline();
            JsmMergeResult alone = MergeWithIdentity(baseline, line);
            Assert.IsNull(PayloadOf(alone.Model, UniversalInputId.Gyroscope));
            Assert.AreEqual(Text(baseline), Text(alone.Model));
            StringAssert.Contains(string.Join("\n", NotMergedOnLine(alone, 1)), "LEFT_STICK and RIGHT_STICK");
        }

        [TestMethod]
        public void GyroOff_SetsATriggerThatTurnsTheGyroOff()
        {
            JsmMergeResult result = MergeWithIdentity(WithUiGyroAction(), "GYRO_SENS = 1\nGYRO_OFF = ZL");
            JObject settings = GyroSettings(result.Model);

            Assert.AreEqual(TriggerOf("ZL"), (string)settings["TriggerButtons"]);
            Assert.AreEqual(false, (bool)settings["TriggerActivates"]);
            Assert.AreEqual("Or", (string)settings["EvalCond"]);
            Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.Changed).Any(entry => entry.Subject == "GYRO_OFF" && entry.Line == 2),
                result.Report.Render());
        }

        [TestMethod]
        public void GyroOnAndGyroOff_TheLaterLineWins()
        {
            JObject onWins = GyroSettings(MergeWithIdentity(Baseline(), "GYRO_OFF = ZL\nGYRO_ON = ZR").Model);
            Assert.AreEqual(TriggerOf("ZR"), (string)onWins["TriggerButtons"]);
            Assert.AreEqual(true, (bool)onWins["TriggerActivates"]);

            JObject offWins = GyroSettings(MergeWithIdentity(Baseline(), "GYRO_ON = ZR\nGYRO_OFF = ZL").Model);
            Assert.AreEqual(TriggerOf("ZL"), (string)offWins["TriggerButtons"]);
            Assert.AreEqual(false, (bool)offWins["TriggerActivates"]);
        }

        // ---- NO_GYRO_BUTTON -----------------------------------------------------------------------

        [TestMethod]
        public void NoGyroButton_WithAnAction_RemovesItsTriggerAndReportsTheLine()
        {
            UniversalProfile before = Merge(WithUiGyroAction(), "GYRO_SENS = 1\nGYRO_ON = ZR").Model;

            JsmMergeResult result = MergeWithIdentity(before, "GYRO_SENS = 1\nGYRO_ON = ZR\nNO_GYRO_BUTTON");
            JObject settings = GyroSettings(result.Model);

            // No gyro button is the app's "always on" (an empty list would never be active).
            Assert.AreEqual("AlwaysOn", (string)settings["TriggerButtons"]);
            Assert.AreEqual(true, (bool)settings["TriggerActivates"]);
            Assert.AreEqual(0.2, (double)settings["DeadZone"], 1e-9);
            Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.Changed).Any(entry => entry.Subject == "NO_GYRO_BUTTON" && entry.Line == 3),
                result.Report.Render());
        }

        // JSM keeps the gyro on whenever no gyro button is set. Through the real mapper the
        // merged action has to move the pointer for each way of saying "no gyro button".
        [TestMethod]
        [DataRow("GYRO_SENS = 1")]
        [DataRow("GYRO_SENS = 1\nGYRO_ON = ZR\nNO_GYRO_BUTTON")]
        [DataRow("GYRO_SENS = 1\nGYRO_OFF = NONE\\")]
        public void NoGyroButton_TheGyroIsAlwaysOnAtRuntime(string text)
        {
            UniversalProfile model = Merge(Baseline(), text).Model;
            Assert.AreEqual("AlwaysOn", (string)GyroSettings(model)["TriggerButtons"], text);

            SendInputMapping mapping = new SendInputMapping();
            ProfileSerializer.EventInputMapper = mapping;
            using UniversalController controller = new(
                new UniversalControllerIdentity(Guid.NewGuid(),
                    UniversalControllerBackendIds.Sdl3, "gyro-on",
                    new UniversalDeviceIdentity(
                        UniversalControllerBackendIds.Sdl3, "gyro-on"), DateTimeOffset.UnixEpoch),
                JsmRig.Capabilities(), UniversalControllerStateSnapshot.Disconnected());
            UniversalMapper mapper = new(controller, model.Clone());
            CountingOutput output = new CountingOutput();
            mapper.Start(output, mapping);
            EndStartupGyroCalibration(mapper);
            try
            {
                for (int report = 1; report <= 4; report++)
                {
                    Dictionary<UniversalInputId, UniversalInputValue> values = new()
                    {
                        [UniversalInputId.Gyroscope] = UniversalInputValue.Gyroscope(0.0, Math.PI / 2, 0.0),
                    };
                    mapper.ProcessSnapshot(new UniversalControllerStateSnapshot(
                        DateTimeOffset.UnixEpoch.AddMilliseconds(8 * report), report, true, values));
                }

                // 90 deg/s for 8 ms at GYRO_SENS 1 and the JSM calibration (40, 1): 28.8 counts a report.
                Assert.IsTrue(output.X > 0, "90 deg/s of yaw must move the pointer: " + text);
            }
            finally
            {
                mapper.Stop(finalSync: false);
            }
        }

        [TestMethod]
        [DataRow("NO_GYRO_BUTTON")]
        [DataRow("GYRO_OFF = ZL\nNO_GYRO_BUTTON")]
        public void NoGyroButton_WithoutAnAction_NeverCreatesOneButIsNoted(string text)
        {
            UniversalProfile baseline = Baseline();
            JsmMergeResult result = MergeWithIdentity(baseline, text);

            Assert.IsNull(PayloadOf(result.Model, UniversalInputId.Gyroscope));
            Assert.AreEqual(Text(baseline), Text(result.Model));
            int line = text.Split('\n').Length;
            Assert.IsTrue(result.Report.Entries.Any(entry => entry.Subject == "NO_GYRO_BUTTON" && entry.Line == line),
                result.Report.Render());
        }

        // ---- GYRO_SPACE ---------------------------------------------------------------------------

        [TestMethod]
        [DataRow("LOCAL", "LocalSpace")]
        [DataRow("PLAYER_TURN", "PlayerTurn")]
        [DataRow("PLAYER_LEAN", "PlayerLean")]
        [DataRow("WORLD_TURN", "WorldTurn")]
        [DataRow("WORLD_LEAN", "WorldLean")]
        public void GyroSpace_EveryOfficialValueMaps(string value, string expected)
        {
            // Start from another space, so LOCAL is shown to be written rather than left as is.
            string other = value == "WORLD_LEAN" ? "PLAYER_TURN" : "WORLD_LEAN";
            UniversalProfile before = Merge(WithUiGyroAction(), "GYRO_SENS = 1\nGYRO_SPACE = " + other).Model;

            JsmMergeResult result = MergeWithIdentity(before, "GYRO_SENS = 1\nGYRO_SPACE = " + value);

            Assert.AreEqual(expected, (string)GyroSettings(result.Model)["GyroSpace"]);
        }

        [TestMethod]
        [DataRow("GYRO_SPACE = FOO")]
        [DataRow("GYRO_SPACE = local")]
        [DataRow("GYRO_SPACE = PLAYER")]
        [DataRow("GYRO_SPACE = ")]
        public void GyroSpace_UnknownValues_AreRejectedByTheParserAndNeverReachTheProjection(string line)
        {
            // The value parser (run by the interpreter) rejects it with an error and stores nothing.
            JsmInterpretResult interpreted = JsmInterpreter.Run(JsmDocument.Parse(line, JsmCommandTable.Default), null, null);
            Assert.IsTrue(interpreted.Diagnostics.Any(d => d.Line == 1 && d.Severity == JsmSeverity.Error), line);
            Assert.IsFalse(interpreted.State.Settings.TryGetExplicit("GYRO_SPACE", JsmButton.NONE, out _), line);

            // The rejected line keeps the value before it: WORLD_TURN, not a LocalSpace fallback.
            JsmScriptState state = State("GYRO_SENS = 1\nGYRO_SPACE = WORLD_TURN\n" + line);
            JsmMergeResult result = JsmMergeCompiler.Merge(WithUiGyroAction(), state);
            Assert.IsTrue(result.Succeeded);
            Assert.AreEqual("WorldTurn", (string)GyroSettings(result.Model)["GyroSpace"]);
        }

        // YAW_PLUS_ROLL is a JSM-CC value (official JSM at bb69784 has no such GyroSpace). The app
        // holds it as a horizontal YawPlusRoll source: all of the yaw and ROLL_CONTRIBUTION percent
        // of the roll, with pitch on the vertical axis (JsmccGyroProjectionTests has the rest).
        [TestMethod]
        public void GyroSpace_YawPlusRoll_IsTheYawPlusRollSource()
        {
            UniversalProfile before = Merge(WithUiGyroAction(), "GYRO_SENS = 1\nGYRO_SPACE = WORLD_TURN").Model;

            JsmMergeResult result = MergeWithIdentity(before, "GYRO_SENS = 1\nGYRO_SPACE = YAW_PLUS_ROLL\nROLL_CONTRIBUTION = 25");

            JObject settings = GyroSettings(result.Model);
            Assert.AreEqual("LocalSpace", (string)settings["GyroSpace"]);
            Assert.AreEqual("YawPlusRoll", (string)settings["HorizontalControl"]);
            Assert.AreEqual(25.0, (double)settings["HorizontalRollContribution"]);
            Assert.AreEqual(0, NotMergedOnLine(result, 2).Count(), result.Report.Render());

            JsmMergeResult alone = MergeWithIdentity(Baseline(), "GYRO_SPACE = YAW_PLUS_ROLL");
            Assert.IsNotNull(PayloadOf(alone.Model, UniversalInputId.Gyroscope), "a line that is merged creates the action");
            Assert.AreEqual(0, NotMergedOnLine(alone, 1).Count());
        }

        // ---- GYRO_AXIS_X and GYRO_AXIS_Y ----------------------------------------------------------

        [TestMethod]
        [DataRow("GYRO_AXIS_X", "STANDARD", false)]
        [DataRow("GYRO_AXIS_X", "INVERTED", true)]
        [DataRow("GYRO_AXIS_X", "1", false)]
        [DataRow("GYRO_AXIS_X", "-1", true)]
        [DataRow("GYRO_AXIS_Y", "STANDARD", false)]
        [DataRow("GYRO_AXIS_Y", "INVERTED", true)]
        [DataRow("GYRO_AXIS_Y", "1", false)]
        [DataRow("GYRO_AXIS_Y", "-1", true)]
        public void GyroAxis_SetsTheLocalAndTheSpaceInvert(string key, string value, bool inverted)
        {
            // Start from the opposite, so both directions are written.
            UniversalProfile before = Merge(WithUiGyroAction(),
                "GYRO_SENS = 1\n" + key + " = " + (inverted ? "STANDARD" : "INVERTED")).Model;

            JsmMergeResult result = MergeWithIdentity(before, "GYRO_SENS = 1\n" + key + " = " + value);
            JObject settings = GyroSettings(result.Model);

            bool isX = key == "GYRO_AXIS_X";
            Assert.AreEqual(inverted, (bool)settings[isX ? "HorizontalInvert" : "VerticalInvert"]);
            Assert.AreEqual(inverted, (bool)settings[isX ? "GyroSpaceInvertX" : "GyroSpaceInvertY"]);
            Assert.AreEqual(false, (bool)settings[isX ? "VerticalInvert" : "HorizontalInvert"], "the other axis stays standard");
            Assert.AreEqual(false, (bool)settings[isX ? "GyroSpaceInvertY" : "GyroSpaceInvertX"], "the other axis stays standard");
        }

        // ---- MOUSE_X_FROM_GYRO_AXIS and MOUSE_Y_FROM_GYRO_AXIS (plan 2.5: Y->Yaw, X->Pitch, Z->Roll) -

        [TestMethod]
        [DataRow("MOUSE_X_FROM_GYRO_AXIS", "X", "Pitch")]
        [DataRow("MOUSE_X_FROM_GYRO_AXIS", "Y", "Yaw")]
        [DataRow("MOUSE_X_FROM_GYRO_AXIS", "Z", "Roll")]
        [DataRow("MOUSE_Y_FROM_GYRO_AXIS", "X", "Pitch")]
        [DataRow("MOUSE_Y_FROM_GYRO_AXIS", "Y", "Yaw")]
        [DataRow("MOUSE_Y_FROM_GYRO_AXIS", "Z", "Roll")]
        public void MouseFromGyroAxis_MapsEachAxis(string key, string value, string expected)
        {
            string property = key == "MOUSE_X_FROM_GYRO_AXIS" ? "HorizontalControl" : "VerticalControl";
            string other = value == "Z" ? "X" : "Z";
            UniversalProfile before = Merge(WithUiGyroAction(), "GYRO_SENS = 1\n" + key + " = " + other).Model;

            JsmMergeResult result = MergeWithIdentity(before, "GYRO_SENS = 1\n" + key + " = " + value);

            Assert.AreEqual(expected, (string)GyroSettings(result.Model)[property]);
        }

        // G6: NONE is the app's None source (that output axis stays at 0).
        [TestMethod]
        [DataRow("MOUSE_X_FROM_GYRO_AXIS", "HorizontalControl")]
        [DataRow("MOUSE_Y_FROM_GYRO_AXIS", "VerticalControl")]
        public void MouseFromGyroAxis_None_MergesExactly(string key, string property)
        {
            UniversalProfile before = Merge(WithUiGyroAction(), "GYRO_SENS = 1\n" + key + " = Z").Model;

            JsmMergeResult result = MergeWithIdentity(before, "GYRO_SENS = 1\n" + key + " = NONE");

            Assert.AreEqual("None", (string)GyroSettings(result.Model)[property]);
            Assert.AreEqual(0, NotMergedOnLine(result, 2).Count(), result.Report.Render());
            Assert.AreEqual(0.2, (double)GyroSettings(result.Model)["DeadZone"], 1e-9, "UI residue kept");

            // A non-default value like any other: on a new profile it creates the JSM baseline action.
            JsmMergeResult alone = MergeWithIdentity(Baseline(), key + " = NONE");
            Assert.AreEqual("None", (string)GyroSettings(alone.Model)[property]);
        }

        [TestMethod]
        [DataRow("MOUSE_X_FROM_GYRO_AXIS", "NONE")]
        [DataRow("MOUSE_X_FROM_GYRO_AXIS", "X")]
        [DataRow("MOUSE_X_FROM_GYRO_AXIS", "Z")]
        [DataRow("MOUSE_Y_FROM_GYRO_AXIS", "NONE")]
        [DataRow("MOUSE_Y_FROM_GYRO_AXIS", "Y")]
        [DataRow("MOUSE_Y_FROM_GYRO_AXIS", "Z")]
        public void MouseFromGyroAxis_ReadsBackExactly_AndReadThenWriteIsIdentity(string key, string value)
        {
            UniversalProfile model = Merge(WithUiGyroAction(), "GYRO_SENS = 1\n" + key + " = " + value).Model;

            JsmReadResult read = DS4MapperTest.Jsm.Projection.JsmGyroProjection.ReadAxisSource(model, key);

            Assert.AreEqual(JsmReadKind.Exact, read.Kind, read.ToString());
            Assert.AreEqual(value, read.Value.Text);
            JsmMergeResult written = Merge(model, "GYRO_SENS = 1\n" + key + " = " + read.Value.Text);
            Assert.AreEqual(Text(model), Text(written.Model));
            Assert.IsTrue(written.Report.NoChanges, written.Report.Render());
        }

        [TestMethod]
        public void MouseFromGyroAxis_Read_DefaultsAndUiOnly()
        {
            UniversalProfile defaults = Merge(WithUiGyroAction(), "GYRO_SENS = 1").Model;
            Assert.AreEqual(JsmReadKind.Default, DS4MapperTest.Jsm.Projection.JsmGyroProjection.ReadAxisSource(defaults, "MOUSE_X_FROM_GYRO_AXIS").Kind);
            Assert.AreEqual(JsmReadKind.Default, DS4MapperTest.Jsm.Projection.JsmGyroProjection.ReadAxisSource(defaults, "MOUSE_Y_FROM_GYRO_AXIS").Kind);
            Assert.AreEqual(JsmReadKind.Default, DS4MapperTest.Jsm.Projection.JsmGyroProjection.ReadAxisSource(Baseline(), "MOUSE_X_FROM_GYRO_AXIS").Kind);

            UniversalProfile turn = Merge(WithUiGyroAction(), "GYRO_SENS = 1\nGYRO_SPACE = PLAYER_TURN\nMOUSE_X_FROM_GYRO_AXIS = NONE").Model;
            Assert.AreEqual(JsmReadKind.UiOnly, DS4MapperTest.Jsm.Projection.JsmGyroProjection.ReadAxisSource(turn, "MOUSE_X_FROM_GYRO_AXIS").Kind);

            UniversalProfile yawPlusRoll = Merge(WithUiGyroAction(), "GYRO_SENS = 1").Model;
            GyroSettings(yawPlusRoll)["HorizontalControl"] = "YawPlusRoll";
            // JSM-CC's YAW_PLUS_ROLL (all of the yaw, any roll share, pitch below) is the space's, not the axis source's.
            Assert.AreEqual(JsmReadKind.Default, DS4MapperTest.Jsm.Projection.JsmGyroProjection.ReadAxisSource(yawPlusRoll, "MOUSE_X_FROM_GYRO_AXIS").Kind);
            GyroSettings(yawPlusRoll)["HorizontalYawContribution"] = 60.0;
            Assert.AreEqual(JsmReadKind.UiOnly, DS4MapperTest.Jsm.Projection.JsmGyroProjection.ReadAxisSource(yawPlusRoll, "MOUSE_X_FROM_GYRO_AXIS").Kind);
        }

        // ---- A gyro action of another type --------------------------------------------------------

        [TestMethod]
        [DataRow("GYRO_SENS = 2\nGYRO_SPACE = PLAYER_TURN\nGYRO_AXIS_X = INVERTED\nGYRO_ON = ZR")]
        [DataRow("MIN_GYRO_SENS = 1\nMAX_GYRO_SENS = 2\nGYRO_AXIS_Y = -1\nGYRO_OFF = ZL")]
        [DataRow("GYRO_SENS = 2\nMIN_GYRO_THRESHOLD = 5\nMAX_GYRO_THRESHOLD = 10\nNO_GYRO_BUTTON")]
        // The app's gyro Joystick cannot hold JoyShockMapper's gyro settings (its axes are shaped on their own), so
        // text that states them replaces it with JoyShockMapper's gyro, and Apply asks first (ReplacedUiOnly, as a
        // stick mode change that would lose app settings does). Before this the lines were silently not merged.
        public void OtherGyroActionType_TextReplacesTheGyroJoystickAfterAsking(string text)
        {
            UniversalProfile before = WithGyroJoystickAction();

            JsmMergeResult result = MergeWithIdentity(before, text);

            JsmMergeEntry question = result.Report.Of(JsmMergeEntryKind.ReplacedUiOnly).Single();
            StringAssert.Contains(question.Detail, "gyro Joystick");
            StringAssert.Contains(question.Detail, "full output at");
            Assert.AreEqual("GyroMouseAction", (string)PayloadOf(result.Model, UniversalInputId.Gyroscope)["ActionMode"]);

            // A text with no gyro settings leaves it alone, and the generator says why it writes no gyro line.
            Assert.AreEqual(PayloadOf(before, UniversalInputId.Gyroscope).ToString(), PayloadOf(MergeWithIdentity(before, "E = Q").Model, UniversalInputId.Gyroscope).ToString());
            StringAssert.Contains(JsmGyroProjection.Read(before).Reads[0].Read.Reason, "the app's gyro Joystick: it shapes each axis on its own");
        }

        // ---- Chorded lines never change the base model ---------------------------------------------

        private const string BaseText =
            "GYRO_SENS = 1 2\nMIN_GYRO_THRESHOLD = 5\nGYRO_SPACE = PLAYER_TURN\nGYRO_ON = ZR\nREAL_WORLD_CALIBRATION = 40\nIN_GAME_SENS = 1";

        public static IEnumerable<object[]> ChordedLines()
        {
            yield return new object[] { "ZLF,GYRO_SENS = 0.5 0.4" };
            yield return new object[] { "L,MIN_GYRO_SENS = 3" };
            yield return new object[] { "L,MAX_GYRO_SENS = 150" };
            yield return new object[] { "R,MAX_GYRO_THRESHOLD = 90" };
            yield return new object[] { "L,GYRO_SPACE = WORLD_LEAN" };
            yield return new object[] { "L,GYRO_SPACE = YAW_PLUS_ROLL" };
            yield return new object[] { "R,GYRO_AXIS_X = INVERTED" };
            yield return new object[] { "R,GYRO_AXIS_Y = -1" };
            yield return new object[] { "ZL,GYRO_OFF = NONE\\" };
            yield return new object[] { "ZL,GYRO_ON = R3" };
            yield return new object[] { "ZL,GYRO_ON = LEFT_STICK" };
            yield return new object[] { "L,MOUSE_X_FROM_GYRO_AXIS = Z" };
            yield return new object[] { "L,REAL_WORLD_CALIBRATION = 80" };
            yield return new object[] { "L,IN_GAME_SENS = 3" };
        }

        // The gyro sensitivity modeshifts are the Button Sensitivity Override: they write only
        // its keys, and on a profile with no gyro action the JSM baseline action that holds it.
        private static bool IsSensitivityModeshift(string line)
        {
            return new[] { ",GYRO_SENS ", ",MIN_GYRO_SENS ", ",MAX_GYRO_SENS ", ",MIN_GYRO_THRESHOLD ", ",MAX_GYRO_THRESHOLD " }.Any(line.Contains);
        }

        // A mode shift of a setting the app can shift is stored with the profile, not in the gyro action.
        private static string ShiftedCommand(string line)
        {
            int comma = line.IndexOf(',');
            int space = line.IndexOf(' ', comma + 1);
            return line.Substring(comma + 1, space - comma - 1);
        }

        private static bool IsShiftedSetting(string line) => DS4MapperTest.Jsm.ModeShifts.JsmModeShiftSettings.IsSupported(ShiftedCommand(line));

        private static UniversalProfile WithoutShifts(UniversalProfile profile)
        {
            UniversalProfile copy = profile.Clone();
            copy.ProfileSettings?.Remove("ModeShifts");
            return copy;
        }

        // The profile without the override's keys: what the base model is.
        private static UniversalProfile WithoutOverride(UniversalProfile profile)
        {
            UniversalProfile copy = profile.Clone();
            JObject settings = GyroSettings(copy);
            foreach (JProperty property in settings?.Properties().Where(p => p.Name.StartsWith("ButtonSensitivityOverride", StringComparison.Ordinal)).ToList() ?? new List<JProperty>())
            {
                property.Remove();
            }

            return copy;
        }

        [TestMethod]
        [DynamicData(nameof(ChordedLines))]
        public void ChordedLine_NeverChangesTheBaseModel_AndIsReportedUnlessItIsASensitivityModeshift(string chorded)
        {
            foreach ((string name, UniversalProfile start, string baseText) in new[]
            {
                ("baseline, base lines", Baseline(), BaseText),
                ("UI gyro action, base lines", WithUiGyroAction(), BaseText),
                ("baseline, no base lines", Baseline(), ""),
                ("UI gyro action, no base lines", WithUiGyroAction(), ""),
            })
            {
                string prefix = baseText.Length == 0 ? "" : baseText + "\n";
                int line = prefix.Count(c => c == '\n') + 1;

                JsmMergeResult without = Merge(start.Clone(), baseText);
                JsmMergeResult with = MergeWithIdentity(start.Clone(), prefix + chorded);

                if (IsSensitivityModeshift(chorded))
                {
                    Assert.AreEqual(true, (bool)GyroSettings(with.Model)["ButtonSensitivityOverrideEnabled"], name + ": " + chorded);
                    Assert.AreEqual(0, NotMergedOnLine(with, line).Count(), name + ": " + with.Report.Render());
                    if (GyroSettings(without.Model) != null)
                    {
                        Assert.AreEqual(Text(without.Model), Text(WithoutOverride(with.Model)), name + ": " + chorded);
                    }
                    else
                    {
                        // No gyro action: the JSM baseline one is made to hold the override (GYRO_SENS 0).
                        Assert.AreEqual(0.0, (double)GyroSettings(with.Model)["Sensitivity"], name);
                        Assert.AreEqual(0.0, (double)GyroSettings(with.Model)["MaxAccelXSens"], name);
                        Assert.IsTrue(with.Report.Of(JsmMergeEntryKind.Created).Any(entry => entry.Subject == "Gyroscope"), name);
                    }

                    continue;
                }

                if (IsShiftedSetting(chorded))
                {
                    Assert.AreEqual(Text(without.Model), Text(WithoutShifts(with.Model)), name + ": " + chorded);
                    Assert.AreEqual(0, NotMergedOnLine(with, line).Count(), name + ": " + with.Report.Render());
                    Assert.AreEqual(ShiftedCommand(chorded), (string)with.Model.ProfileSettings["ModeShifts"][0]["Lines"][0]["Command"], name);
                    continue;
                }

                Assert.AreEqual(Text(without.Model), Text(with.Model), name + ": " + chorded);
                // GYRO_SENS writes MIN_ and MAX_GYRO_SENS, so its line has two entries.
                List<JsmMergeEntry> entries = NotMergedOnLine(with, line).ToList();
                Assert.IsTrue(entries.Count > 0, name + ": " + with.Report.Render());
                foreach (JsmMergeEntry entry in entries) StringAssert.Contains(entry.Detail, "not supported yet", name);
                Assert.IsTrue(with.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.Pending && d.Line == line), name + ": a visible diagnostic");
            }
        }

        [TestMethod]
        public void ChordedLines_AllTogether_NeverChangeTheBaseModel()
        {
            string chorded = string.Join("\n", ChordedLines().Select(row => (string)row[0]));

            UniversalProfile start = WithUiGyroAction();
            JsmMergeResult without = Merge(start.Clone(), BaseText);
            JsmMergeResult with = MergeWithIdentity(start.Clone(), BaseText + "\n" + chorded);

            Assert.AreEqual(Text(without.Model), Text(WithoutOverride(WithoutShifts(with.Model))));
        }

        [TestMethod]
        public void ChordedCalibration_WarnsThatItIsProfileWide()
        {
            UniversalProfile baseline = Baseline();
            JsmMergeResult result = Merge(baseline, "L,REAL_WORLD_CALIBRATION = 80\nL,IN_GAME_SENS = 3");

            CollectionAssert.AreEqual(new[] { 1, 2 },
                result.Diagnostics.Where(d => d.Code == JsmDiagnosticCodes.ChordedCalibration).Select(d => d.Line).ToArray());
            Assert.AreEqual(Text(baseline), Text(WithoutShifts(result.Model)));
        }
    }
}

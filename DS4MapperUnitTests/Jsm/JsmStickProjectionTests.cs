using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels.Jsm;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // The stick projections: LEFT_/RIGHT_STICK_MODE, STICK_SENS, the dead zones and
    // the flick settings, read from the model, merged into it, generated and synced.
    [TestClass]
    public class JsmStickProjectionTests
    {
        public TestContext TestContext { get; set; }

        // ---- building models ---------------------------------------------------------------------------

        private static UniversalProfile With(JObject right, JObject left = null)
        {
            UniversalProfile model = JsmMergeTestKit.Baseline();
            if (right != null) model = JsmStickKit.WithAction(model, UniversalInputId.RightStick, right);
            if (left != null) model = JsmStickKit.WithAction(model, UniversalInputId.LeftStick, left);
            return model;
        }

        // JoyShockMapper's AIM stick as the text sets it up, with some settings changed.
        private static JObject Aim(Action<JObject> change = null)
        {
            JObject payload = JsmStickProjection.BaselinePayload(JsmStickProjection.Aim);
            change?.Invoke((JObject)payload["Settings"]);
            return payload;
        }

        private static JObject FlickPayload(string mode = JsmStickProjection.Flick, Action<JObject> change = null)
        {
            JObject payload = JsmStickProjection.BaselinePayload(mode);
            change?.Invoke((JObject)payload["Settings"]);
            return payload;
        }

        private static JObject Pad(Action<JObject> change = null)
        {
            JObject payload = JsmStickProjection.BaselinePayload(JsmStickProjection.NoMouse);
            change?.Invoke((JObject)payload["Settings"]);
            return payload;
        }

        private static JsmProjectionRead ReadEntry(UniversalProfile model, string name)
        {
            JsmProjectionEntry entry = JsmProjectionRegistry.Default.Entries.Single(e => e.Name == name);
            return JsmProjectionRegistry.SafeRead(entry, model, new JsmProjectionContext(model));
        }

        private static string Lines(UniversalProfile model)
        {
            return string.Join(" | ", JsmProjectionRegistry.Default.Entries.Where(entry => entry.Section == JsmProjectionSection.Sticks)
                .Select(entry => JsmProjectionRegistry.SafeRead(entry, model, new JsmProjectionContext(model)))
                .Where(read => read.Kind == JsmReadKind.Exact).SelectMany(read => read.Lines).Select(line => line.ToString()));
        }

        private static JObject Settings(UniversalProfile model, UniversalInputId stick) =>
            (JObject)JsmMergeTestKit.PayloadOf(model, stick)["Settings"];

        private static string Type(UniversalProfile model, UniversalInputId stick) =>
            (string)JsmMergeTestKit.PayloadOf(model, stick)?["ActionMode"];

        // ---- reading: Exact ----------------------------------------------------------------------------

        [TestMethod]
        public void Read_Aim_WritesTheModeAndEveryValue()
        {
            UniversalProfile model = With(Aim(s =>
            {
                s["DegreesPerSecond"] = 450.0;
                s["VerticalScale"] = 0.5;
                s["DeadZone"] = 0.2;
                s["MaxZone"] = JsmStickProjection.OuterEdge(0.05);
            }));
            Assert.AreEqual("RIGHT_STICK_MODE = AIM | STICK_SENS = 450 225 | RIGHT_STICK_DEADZONE_INNER = 0.2 | RIGHT_STICK_DEADZONE_OUTER = 0.05", Lines(model));
        }

        [TestMethod]
        public void Read_TheJsmDefaults_WriteOnlyTheMode()
        {
            Assert.AreEqual("RIGHT_STICK_MODE = AIM", Lines(With(Aim())));
            Assert.AreEqual("RIGHT_STICK_MODE = FLICK", Lines(With(FlickPayload())));
            Assert.AreEqual("RIGHT_STICK_MODE = FLICK_ONLY", Lines(With(FlickPayload(JsmStickProjection.FlickOnly))));
            Assert.AreEqual("RIGHT_STICK_MODE = ROTATE_ONLY", Lines(With(FlickPayload(JsmStickProjection.RotateOnly))));
            Assert.AreEqual(string.Empty, Lines(With(Pad())), "NO_MOUSE is the default mode");
            Assert.AreEqual(JsmReadKind.Default, ReadEntry(With(null), "RIGHT_STICK_MODE").Kind, "an unbound stick is NO_MOUSE");
        }

        [TestMethod]
        public void Read_Flick_WritesEveryFlickSetting()
        {
            UniversalProfile model = With(FlickPayload(JsmStickProjection.Flick, s =>
            {
                s["FlickTime"] = 0.2;
                s["FlickTimeExponent"] = 0.5;
                s["SnapAngle"] = "Ninety";
                s["SnapStrength"] = 0.5;
                s["FrontAngleDeadzone"] = 10.0;
                s["RotateSmoothOverride"] = 0.05;
                s["FlickThreshold"] = JsmStickProjection.OuterEdge(0.2);
                s["ReleaseThreshold"] = JsmStickProjection.ReleaseThreshold(0.1, JsmStickProjection.OuterEdge(0.2));
            }));
            Assert.AreEqual("RIGHT_STICK_MODE = FLICK | RIGHT_STICK_DEADZONE_INNER = 0.1 | RIGHT_STICK_DEADZONE_OUTER = 0.2 | FLICK_TIME = 0.2 | " +
                "FLICK_TIME_EXPONENT = 0.5 | FLICK_SNAP_MODE = FOUR | FLICK_SNAP_STRENGTH = 0.5 | FLICK_DEADZONE_ANGLE = 10 | ROTATE_SMOOTH_OVERRIDE = 0.05",
                Lines(model));

            // A setting the mode does not use is not read: ROTATE_ONLY never flicks.
            model = With(FlickPayload(JsmStickProjection.RotateOnly, s => s["FlickTime"] = 0.00001));
            Assert.AreEqual("RIGHT_STICK_MODE = ROTATE_ONLY", Lines(model));

            // The flick threshold left unset is an inner dead zone equal to the flick threshold.
            model = With(FlickPayload(JsmStickProjection.Flick, s => s.Remove("ReleaseThreshold")));
            Assert.AreEqual("RIGHT_STICK_MODE = FLICK | RIGHT_STICK_DEADZONE_INNER = 0.9", Lines(model));
        }

        [TestMethod]
        public void Read_ANoMouseStick_WritesItsInnerDeadZone()
        {
            Assert.AreEqual("LEFT_STICK_DEADZONE_INNER = 0.2", Lines(With(null, Pad(s => s["DeadZone"] = 0.2))));
        }

        // ---- reading: every condition that makes a stick UI only ----------------------------------------

        private static void AssertUiOnly(JObject right, string reason)
        {
            UniversalProfile model = With(right);
            JsmProjectionRead read = ReadEntry(model, "RIGHT_STICK_MODE");
            Assert.AreEqual(JsmReadKind.UiOnly, read.Kind, reason);
            StringAssert.Contains(read.Reason, reason);
            Assert.AreEqual(string.Empty, Lines(model), "a UI only stick writes no line");
        }

        [TestMethod]
        public void Read_UiOnly_Aim()
        {
            AssertUiOnly(Aim(s => s["OutputCurve"] = "Quadratic"), "output curve Quadratic");
            AssertUiOnly(Aim(s => s["DeltaSettings"]["Enabled"] = true), "delta acceleration");
            AssertUiOnly(Aim(s => s["MultiplierCompensation"] = true), "multiplier compensation");
            AssertUiOnly(Aim(s => s["DeadZone"] = 0.123456789), "dead zone 0.1235");
            AssertUiOnly(Aim(s => s["MaxZone"] = 0.123456789012), "max zone");
            AssertUiOnly(Aim(s => s["VerticalScale"] = 0.777777777), "no JoyShockMapper STICK_SENS");
            AssertUiOnly(Aim(s => s["DeadZone"] = "wide"), "stored in a form");
        }

        [TestMethod]
        public void Read_UiOnly_Flick()
        {
            AssertUiOnly(FlickPayload(change: s => s["ReleaseDampeningSpeed"] = 2.5), "release dampening 2.5");
            AssertUiOnly(FlickPayload(change: s => s.Remove("ReleaseDampeningSpeed")), "release dampening 2.5");
            AssertUiOnly(FlickPayload(change: s => s["SweepSensitivity"] = 2.0), "turns at 2 times");
            AssertUiOnly(FlickPayload(change: s => s["MultiplierCompensation"] = true), "multiplier compensation");
            AssertUiOnly(FlickPayload(change: s => s["ReleaseThreshold"] = 0.5), "ends a flick below 0.5");
            AssertUiOnly(FlickPayload(change: s => s["FlickTime"] = 0.00005), "smallest is 0.0001");
            AssertUiOnly(FlickPayload(change: s => { s["FlickThreshold"] = 0.123456789012; s.Remove("ReleaseThreshold"); }), "flicks from");
            AssertUiOnly(FlickPayload(change: s => s["SubMode"] = 7), "flick stick in its 7 mode");
        }

        [TestMethod]
        public void Read_UiOnly_PadAndOtherActions()
        {
            AssertUiOnly(Pad(s => s["PadMode"] = "EightWay"), "EightWay mode");
            AssertUiOnly(Pad(s => s["Rotation"] = 15), "rotated");
            AssertUiOnly(Pad(s => s["CounterMovementReleasePressEnabled"] = true), "counter movement");
            AssertUiOnly(new JObject { ["ActionMode"] = "StickTranslateAction", ["Settings"] = new JObject() }, "is a Joystick");
            AssertUiOnly(new JObject { ["ActionMode"] = "StickAbsMouseAction", ["Settings"] = new JObject() }, "is a Absolute Mouse");
        }

        // A d-pad ring zone is on whenever its binding has something bound; the text cannot say either ring yet.
        [TestMethod]
        public void Read_UiOnly_PadRingBindings()
        {
            static JObject Ring(string key)
            {
                JObject payload = Pad();
                payload[key] = new JObject { ["Functions"] = new JArray { new JObject { ["Type"] = "NormalPress" } } };
                return payload;
            }

            AssertUiOnly(Ring("OuterRingBinding"), "outer ring binding");
            AssertUiOnly(Ring("InnerRingBinding"), "inner ring binding");
        }

        // ---- one value for both sticks, and the dead zone forms ------------------------------------------

        [TestMethod]
        public void Consensus_TheLeftStickWins_AndADifferentRightStickIsUiOnly()
        {
            UniversalProfile model = With(Aim(s => s["DegreesPerSecond"] = 500.0), Aim(s => s["DegreesPerSecond"] = 400.0));
            Assert.AreEqual("LEFT_STICK_MODE = AIM | STICK_SENS = 400", Lines(model));
            JsmProjectionRead right = ReadEntry(model, "RIGHT_STICK_MODE");
            Assert.AreEqual(JsmReadKind.UiOnly, right.Kind);
            StringAssert.Contains(right.Reason, "STICK_SENS (500) differs from the left stick's (400)");
            Assert.IsNull(JsmExportTestKit.Check(model).Problem);

            // Equal values: one line for both, and the dead zones in their shared form.
            model = With(Aim(s => { s["DegreesPerSecond"] = 400.0; s["DeadZone"] = 0.2; }), Aim(s => { s["DegreesPerSecond"] = 400.0; s["DeadZone"] = 0.2; }));
            Assert.AreEqual("LEFT_STICK_MODE = AIM | RIGHT_STICK_MODE = AIM | STICK_SENS = 400 | STICK_DEADZONE_INNER = 0.2", Lines(model));

            // Different dead zones: one line per stick, none shared.
            model = With(Aim(s => s["DeadZone"] = 0.25), Aim(s => s["DeadZone"] = 0.2));
            Assert.AreEqual("LEFT_STICK_MODE = AIM | RIGHT_STICK_MODE = AIM | LEFT_STICK_DEADZONE_INNER = 0.2 | RIGHT_STICK_DEADZONE_INNER = 0.25", Lines(model));

            // A UI only stick that uses the dead zone: the shared form is UI only, the other stick writes its own.
            model = With(Aim(s => s["DeadZone"] = 0.2), Aim(s => { s["DeadZone"] = 0.2; s["OutputCurve"] = "Quadratic"; }));
            Assert.AreEqual(JsmReadKind.UiOnly, ReadEntry(model, "STICK_DEADZONE_INNER").Kind);
            Assert.AreEqual(JsmReadKind.UiOnly, ReadEntry(model, "LEFT_STICK_DEADZONE_INNER").Kind);
            Assert.AreEqual("RIGHT_STICK_MODE = AIM | RIGHT_STICK_DEADZONE_INNER = 0.2", Lines(model));
            Assert.IsNull(JsmExportTestKit.Check(model).Problem);

            // A setting only UI only sticks use reads UI only (a line left from before stays as it is).
            model = With(Aim(s => { s["DegreesPerSecond"] = 500.0; s["OutputCurve"] = "Quadratic"; }));
            Assert.AreEqual(JsmReadKind.UiOnly, ReadEntry(model, "STICK_SENS").Kind);
        }

        [TestMethod]
        public void Merge_AGlobalValueIsWrittenToEveryStickThatUsesIt_APerStickLineOverridesItsStick()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "LEFT_STICK_MODE = AIM\nRIGHT_STICK_MODE = FLICK\nSTICK_SENS = 400\nFLICK_TIME = 0.2\nSTICK_DEADZONE_INNER = 0.2\nRIGHT_STICK_DEADZONE_INNER = 0.1\nSTICK_DEADZONE_OUTER = 0.05");
            Assert.IsTrue(result.Succeeded);
            JObject left = Settings(result.Model, UniversalInputId.LeftStick), right = Settings(result.Model, UniversalInputId.RightStick);
            Assert.AreEqual(400.0, (double)left["DegreesPerSecond"]);
            Assert.AreEqual(0.2, (double)left["DeadZone"]);
            Assert.AreEqual(JsmStickProjection.OuterEdge(0.05), (double)left["MaxZone"]);
            Assert.IsFalse(left.ContainsKey("CircularDeadZone"));
            Assert.IsFalse(left.ContainsKey("SeparateAxisDeadZones"), "a stick the text sets up has one dead zone");
            Assert.AreEqual(0.2, (double)right["FlickTime"]);
            Assert.AreEqual(JsmStickProjection.OuterEdge(0.05), (double)right["FlickThreshold"]);
            Assert.AreEqual(JsmStickProjection.ReleaseThreshold(0.1, JsmStickProjection.OuterEdge(0.05)), (double)right["ReleaseThreshold"]);
            Assert.AreEqual(0.0, (double)right["ReleaseDampeningSpeed"], "JoyShockMapper has no release dampening");
            Assert.AreEqual(0.0, (double)right["FrontAngleDeadzone"]);
            Assert.IsFalse(left.ContainsKey("FlickTime"), "an Aim stick does not take FLICK_TIME");

            // The text's lines come back exactly from the model.
            Assert.AreEqual("LEFT_STICK_MODE = AIM | RIGHT_STICK_MODE = FLICK | STICK_SENS = 400 | LEFT_STICK_DEADZONE_INNER = 0.2 | " +
                "RIGHT_STICK_DEADZONE_INNER = 0.1 | STICK_DEADZONE_OUTER = 0.05 | FLICK_TIME = 0.2", Lines(result.Model));
        }

        [TestMethod]
        public void Merge_ValuesTheAppCannotTake_AreLimitedOrNotApplied_WithAPlainNote()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "RIGHT_STICK_MODE = AIM\nSTICK_SENS = 9000\nLEFT_STICK_MODE = FLICK\nFLICK_TIME_EXPONENT = 2\nFLICK_DEADZONE_ANGLE = 200");
            Assert.AreEqual(7200.0, (double)Settings(result.Model, UniversalInputId.RightStick)["DegreesPerSecond"]);
            Assert.AreEqual(1.0, (double)Settings(result.Model, UniversalInputId.LeftStick)["FlickTimeExponent"]);
            Assert.AreEqual(180.0, (double)Settings(result.Model, UniversalInputId.LeftStick)["FrontAngleDeadzone"]);
            Assert.AreEqual(3, result.Diagnostics.Count(d => d.Code == JsmDiagnosticCodes.OutOfRange));

            result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "RIGHT_STICK_MODE = AIM\nSTICK_SENS = -360");
            Assert.AreEqual(360.0, (double)Settings(result.Model, UniversalInputId.RightStick)["DegreesPerSecond"], "not applied");
            JsmDiagnostic note = result.Diagnostics.Single(d => d.Code == JsmDiagnosticCodes.Pending);
            Assert.AreEqual("Inverted stick aiming (a negative STICK_SENS) is not supported in the app yet, so this line has no effect.",
                JsmEditorText.Message(new JsmDiagnosticRow(note)));
        }

        // ---- modes the app does not run yet ---------------------------------------------------------------

        [TestMethod]
        public void Merge_ModesNotSupportedYet_LeaveTheStickAlone_WithAPlainNote()
        {
            // The virtual stick modes need a virtual controller (JoyShockMapper's filterMotionStickMode).
            UniversalProfile start = JsmMergeTestKit.Merge(With(Aim(s => s["DegreesPerSecond"] = 500.0)), "VIRTUAL_CONTROLLER = XBOX").Model;
            foreach ((string mode, string shown) in new[]
            {
                ("RIGHT_WIND_X", "This stick mode is not supported in the app yet, so this line has no effect."),
                ("LEFT_ANGLE_TO_X", "This stick mode is not supported in the app yet, so this line has no effect."),
            })
            {
                JsmMergeResult result = JsmMergeTestKit.Merge(start, "VIRTUAL_CONTROLLER = XBOX\nRIGHT_STICK_MODE = " + mode + "\nRIGHT_STICK_DEADZONE_INNER = 0.3");
                Assert.AreEqual(JsmMergeTestKit.Json(start).ToString(), JsmMergeTestKit.Json(result.Model).ToString(), mode);
                Assert.IsTrue(result.Diagnostics.Select(d => JsmEditorText.Message(new JsmDiagnosticRow(d))).Contains(shown), mode);
                Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.NotMerged).Any(e => e.Subject == "RIGHT_STICK_DEADZONE_INNER"), mode);
            }

            // INNER_RING and OUTER_RING are JoyShockMapper's NO_MOUSE that also set the ring mode.
            JsmMergeResult inner = JsmMergeTestKit.Merge(start, "RIGHT_STICK_MODE = INNER_RING\nRUP = W");
            Assert.AreEqual("StickPadAction", Type(inner.Model, UniversalInputId.RightStick));
            Assert.AreEqual("Inner", inner.Model.ProfileSettings.Value<string>("RightStickRingMode"));

            // OUTER_RING is JoyShockMapper's NO_MOUSE with the ring outside (its default ring).
            JsmMergeResult outer = JsmMergeTestKit.Merge(start, "RIGHT_STICK_MODE = OUTER_RING\nRUP = W");
            Assert.AreEqual("StickPadAction", Type(outer.Model, UniversalInputId.RightStick));
            Assert.AreEqual("W", (string)JsmMergeTestKit.PayloadOf(outer.Model, UniversalInputId.RightStick)["Bindings"]["Up"]["Functions"][0]["OutputActions"][0]["Code"]);
        }

        // ---- the mode decides the action ---------------------------------------------------------------------

        [TestMethod]
        public void Merge_AModeChangeReplacesTheAction_AndSaysSo()
        {
            UniversalProfile start = With(FlickPayload());
            JsmMergeResult result = JsmMergeTestKit.Merge(start, "RIGHT_STICK_MODE = AIM");
            Assert.AreEqual("StickMouseAction", Type(result.Model, UniversalInputId.RightStick));
            StringAssert.Contains(result.Report.Render(), "Right stick changed from Flick Stick to Joystick Mouse");
            Assert.AreEqual(0, result.Report.Of(JsmMergeEntryKind.ReplacedUiOnly).Count(), "nothing the text cannot say is lost");
            Assert.IsTrue(UniversalProfileValidator.Validate(result.Model).IsValid);
            int[] ids = result.Model.ActionSets[0].Layers[0].Actions.Select(action => (int)action["id"]).ToArray();
            Assert.AreEqual(ids.Length, ids.Distinct().Count());

            // FLICK to ROTATE_ONLY keeps the action and changes its sub mode.
            result = JsmMergeTestKit.Merge(start, "RIGHT_STICK_MODE = ROTATE_ONLY");
            Assert.AreEqual(2, (int)Settings(result.Model, UniversalInputId.RightStick)["SubMode"]);
            StringAssert.Contains(result.Report.Render(), "Right stick changed from Flick Stick to Flick Stick (rotate only)");
        }

        [TestMethod]
        public void Merge_NoMouse_KeepsTheDirections_AndAnotherModeMakesThemInert()
        {
            UniversalProfile pad = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "LUP = W\nLDOWN = S").Model;
            JsmMergeResult aim = JsmMergeTestKit.Merge(pad, "LEFT_STICK_MODE = AIM\nLUP = W\nLDOWN = S");
            Assert.AreEqual("StickMouseAction", Type(aim.Model, UniversalInputId.LeftStick));
            StringAssert.Contains(aim.Report.Render(), "inert while LEFT_STICK_MODE is AIM");

            JsmMergeResult back = JsmMergeTestKit.Merge(aim.Model, "LUP = W\nLDOWN = S");
            Assert.AreEqual("StickPadAction", Type(back.Model, UniversalInputId.LeftStick));
            JObject bindings = (JObject)JsmMergeTestKit.PayloadOf(back.Model, UniversalInputId.LeftStick)["Bindings"];
            Assert.AreEqual("W", (string)bindings["Up"]["Functions"][0]["OutputActions"][0]["Code"]);
            Assert.AreEqual("S", (string)bindings["Down"]["Functions"][0]["OutputActions"][0]["Code"]);
        }

        // A profile saved while the app still had the "Circular dead zone" option may hold the key, on or off:
        // it means nothing now, the stick reads as any other, and the text neither adds nor changes it.
        [TestMethod]
        public void Merge_ALeftoverCircularDeadZoneKey_IsReadAsAnyStick_AndLeftAlone()
        {
            foreach (bool leftover in new[] { false, true })
            {
                UniversalProfile start = With(Aim(s => { s["CircularDeadZone"] = leftover; s["DegreesPerSecond"] = 500.0; }),
                    Pad(s => { s["CircularDeadZone"] = leftover; s["DeadZone"] = 0.2; }));
                Assert.AreEqual("RIGHT_STICK_MODE = AIM | STICK_SENS = 500 | LEFT_STICK_DEADZONE_INNER = 0.2", Lines(start), "leftover " + leftover);
                Assert.IsNull(JsmExportTestKit.Check(start).Problem);

                JsmMergeResult result = JsmMergeTestKit.Merge(start, "RIGHT_STICK_MODE = AIM\nSTICK_SENS = 400\nLEFT_STICK_DEADZONE_INNER = 0.25");
                Assert.AreEqual(leftover, (bool)Settings(result.Model, UniversalInputId.RightStick)["CircularDeadZone"]);
                Assert.AreEqual(leftover, (bool)Settings(result.Model, UniversalInputId.LeftStick)["CircularDeadZone"]);
                Assert.AreEqual(400.0, (double)Settings(result.Model, UniversalInputId.RightStick)["DegreesPerSecond"]);
                Assert.AreEqual(0.25, (double)Settings(result.Model, UniversalInputId.LeftStick)["DeadZone"]);
                JsmApplySummary summary = new JsmApplySummary(result.Report, result.Diagnostics, null, false);
                Assert.IsFalse(summary.Render().Contains("distance from the centre"), summary.Render());
            }
        }

        // ---- lines that are gone ------------------------------------------------------------------------------

        [TestMethod]
        public void RemovedLines_ResetOnlyWhatTheTextCouldSay()
        {
            UniversalProfile start = With(Aim(s => { s["DegreesPerSecond"] = 400.0; s["DeadZone"] = 0.2; }));
            JsmPayloadName(start, UniversalInputId.RightStick, "aim");

            JsmMergeResult noSens = JsmMergeTestKit.Merge(start, "RIGHT_STICK_MODE = AIM\nRIGHT_STICK_DEADZONE_INNER = 0.2");
            Assert.AreEqual(360.0, (double)Settings(noSens.Model, UniversalInputId.RightStick)["DegreesPerSecond"]);
            CollectionAssert.AreEqual(new[] { "STICK_SENS" }, noSens.Report.ResetBecauseLineGone.ToArray());
            Assert.AreEqual("aim", (string)JsmMergeTestKit.PayloadOf(noSens.Model, UniversalInputId.RightStick)["Name"], "residue kept");

            JsmMergeResult noMode = JsmMergeTestKit.Merge(start, string.Empty);
            Assert.AreEqual("StickPadAction", Type(noMode.Model, UniversalInputId.RightStick));
            CollectionAssert.Contains(noMode.Report.ResetBecauseLineGone.ToList(), "RIGHT_STICK_MODE");

            // A UI only stick is never touched by an empty text.
            UniversalProfile uiOnly = With(Aim(s => s["OutputCurve"] = "Quadratic"));
            Assert.AreEqual(JsmMergeTestKit.Json(uiOnly).ToString(), JsmMergeTestKit.Json(JsmMergeTestKit.Merge(uiOnly, string.Empty).Model).ToString());
        }

        private static void JsmPayloadName(UniversalProfile model, UniversalInputId stick, string name) =>
            JsmMergeTestKit.PayloadOf(model, stick)["Name"] = name;

        // ---- the data-loss guard -------------------------------------------------------------------------------

        [TestMethod]
        public void Apply_AskesBeforeReplacingSettingsTheTextCannotDescribe_AndUndoRestoresThem()
        {
            UniversalProfile start = With(FlickPayload(change: s => { s["ReleaseDampeningSpeed"] = 4.0; s["SweepSensitivity"] = 2.0; }));
            JsmSessionTestKit.FakeRuntime runtime = new JsmSessionTestKit.FakeRuntime(start);
            JsmProfileSession session = JsmSessionTestKit.Session(start, runtime);
            session.SetDraft(session.DraftText + "RIGHT_STICK_MODE = AIM\r\n");

            JsmApplyOutcome asked = session.Apply();
            Assert.AreEqual(JsmApplyStatus.NeedsConfirmation, asked.Status, asked.Message);
            Assert.AreEqual("The right stick is set up as Flick Stick with settings JoyShockMapper cannot describe (release dampening, sweep sensitivity). " +
                "Changing it to Joystick Mouse replaces those settings. Continue?", asked.Message);
            Assert.AreEqual(0, runtime.Switches.Count, "nothing changed");
            Assert.IsFalse(JsmEditorText.HasBannedTerm(asked.Message));

            JsmApplyOutcome applied = session.Apply(confirmResets: true);
            Assert.AreEqual(JsmApplyStatus.Applied, applied.Status, applied.Message);
            Assert.AreEqual("StickMouseAction", Type(runtime.Running, UniversalInputId.RightStick));
            StringAssert.Contains(applied.Summary.Render(), "Right stick changed from Flick Stick to Joystick Mouse");

            JsmApplyOutcome undone = session.UndoApply();
            Assert.AreEqual(JsmApplyStatus.Undone, undone.Status);
            Assert.IsTrue(JsmSessionTestKit.Equivalent(start, runtime.Running), "Undo apply restores the flick stick and its settings");

            // Nothing the text cannot say: no question.
            UniversalProfile plain = With(FlickPayload());
            JsmSessionTestKit.FakeRuntime plainRuntime = new JsmSessionTestKit.FakeRuntime(plain);
            JsmProfileSession plainSession = JsmSessionTestKit.Session(plain, plainRuntime);
            plainSession.SetDraft(plainSession.DraftText.Replace("RIGHT_STICK_MODE = FLICK", "RIGHT_STICK_MODE = AIM"));
            Assert.AreEqual(JsmApplyStatus.Applied, plainSession.Apply().Status);

            // Direction bindings the text cannot describe count too.
            UniversalProfile turbo = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "LUP = W").Model;
            JObject up = (JObject)JsmMergeTestKit.PayloadOf(turbo, UniversalInputId.LeftStick)["Bindings"]["Up"]["Functions"][0];
            up["Settings"] = new JObject { ["TurboEnabled"] = true, ["TurboDurationMs"] = 30 };
            JsmMergeResult replaced = JsmMergeTestKit.Merge(turbo, "LEFT_STICK_MODE = FLICK");
            StringAssert.Contains(replaced.Report.Of(JsmMergeEntryKind.ReplacedUiOnly).Single().Detail, "direction bindings");
        }

        // ---- brand new profiles ----------------------------------------------------------------------------

        [TestMethod]
        public void NewTextProfiles_StartWithJsmsDefaultSticks_ExistingProfilesNever()
        {
            UniversalProfile fresh = JsmBaseline.CreateNewTextProfile("fresh");
            foreach (UniversalInputId stick in new[] { UniversalInputId.LeftStick, UniversalInputId.RightStick })
            {
                JObject settings = Settings(fresh, stick);
                Assert.AreEqual("StickPadAction", Type(fresh, stick));
                Assert.AreEqual(0.15, (double)settings["DeadZone"]);
                Assert.IsNull(settings["CircularDeadZone"]);
                Assert.IsNull(settings["SeparateAxisDeadZones"], "Split Axes off");
                Assert.AreEqual(37, (int)settings["DiagonalRange"]);
            }

            Assert.AreEqual(string.Empty, Lines(fresh), "the defaults write no line");
            Assert.IsNull(JsmExportTestKit.Check(fresh).Problem);
            Assert.IsTrue(UniversalProfileValidator.Validate(fresh).IsValid);

            // An existing profile with a UI stick keeps it whatever the text says about the other stick.
            UniversalProfile existing = With(Aim(s => s["OutputCurve"] = "Quadratic"));
            JsmMergeResult result = JsmMergeTestKit.Merge(existing, "LEFT_STICK_MODE = FLICK");
            Assert.AreEqual(JsmMergeTestKit.PayloadOf(existing, UniversalInputId.RightStick).ToString(),
                JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.RightStick).ToString());
        }

        // ---- a DOOM style config ---------------------------------------------------------------------------

        [TestMethod]
        public void ADoomStyleConfig_Merges_AndItsChordedStickModeIsReported()
        {
            const string text =
                "RESET_MAPPINGS\nLEFT_STICK_MODE = NO_MOUSE\nLUP = W\nLDOWN = S\nLLEFT = A\nLRIGHT = D\n" +
                "RIGHT_STICK_MODE = FLICK\nFLICK_TIME = 0.1\nFLICK_SNAP_MODE = NONE\nSTICK_DEADZONE_INNER = 0.15\nSTICK_DEADZONE_OUTER = 0.1\n" +
                "R,RIGHT_STICK_MODE = AIM\nR,STICK_SENS = 180\nZR = LMOUSE\nZL = RMOUSE\n";
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmBaseline.CreateNewTextProfile("doom"), text);
            Assert.IsTrue(result.Succeeded);
            Assert.AreEqual("StickFlickStickAction", Type(result.Model, UniversalInputId.RightStick));
            Assert.AreEqual("StickPadAction", Type(result.Model, UniversalInputId.LeftStick));
            Assert.AreEqual("W", (string)JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.LeftStick)["Bindings"]["Up"]["Functions"][0]["OutputActions"][0]["Code"]);
            List<string> shown = result.Diagnostics.Where(d => d.Line == 12 || d.Line == 13).Select(d => JsmEditorText.Message(new JsmDiagnosticRow(d))).ToList();
            CollectionAssert.AreEqual(new[]
            {
                "Stick mode shifts are not supported in the app yet. This line is not applied.",
                "Stick mode shifts are not supported in the app yet. This line is not applied.",
            }, shown);

            // The model reads back as the same lines (generation round trip).
            JsmExportTestKit.RoundTrip trip = JsmExportTestKit.Check(result.Model);
            Assert.IsNull(trip.Problem, trip.Text);
            StringAssert.Contains(trip.Text, "RIGHT_STICK_MODE = FLICK");
        }

        // ---- UI to text --------------------------------------------------------------------------------------

        private static string Patch(string text, UniversalProfile before, UniversalProfile after)
        {
            JsmPatchSet patch = JsmLinePatcher.Patch(JsmDocument.Parse(text, JsmCommandTable.Default), before, after);
            Assert.AreEqual(0, patch.Diagnostics.Count(d => d.Code == JsmDiagnosticCodes.InternalError), string.Join("; ", patch.Diagnostics.Select(d => d.Message)));
            return patch.Document.Text;
        }

        [TestMethod]
        public void Sync_PatchesStickLines_ValueSpanOnly()
        {
            const string text = "RIGHT_STICK_MODE = FLICK # turn\r\nFLICK_TIME = 0.1\r\nE = A\r\n";
            UniversalProfile before = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;

            // A changed flick time: only the value span of its line.
            UniversalProfile after = before.Clone();
            Settings(after, UniversalInputId.RightStick)["FlickTime"] = 0.25;
            Assert.AreEqual("RIGHT_STICK_MODE = FLICK # turn\r\nFLICK_TIME = 0.25\r\nE = A\r\n", Patch(text, before, after));

            // The UI switches the stick to an Aim stick the text can say: the mode line takes the new mode.
            after = before.Clone();
            JsmStickKit.WithAction(after, UniversalInputId.RightStick, Aim(s => s["DegreesPerSecond"] = 500.0));
            string patched = Patch(text, before, after);
            StringAssert.StartsWith(patched, "RIGHT_STICK_MODE = AIM # turn\r\n");
            StringAssert.Contains(patched, "STICK_SENS = 500");
            Assert.IsTrue(JsmSessionTestKit.Equivalent(after, JsmMergeTestKit.Merge(before, patched).Model) ||
                Type(JsmMergeTestKit.Merge(before, patched).Model, UniversalInputId.RightStick) == "StickMouseAction");

            // The UI makes the stick UI only: its lines stay as they are.
            after = before.Clone();
            Settings(after, UniversalInputId.RightStick)["ReleaseDampeningSpeed"] = 2.5;
            Assert.AreEqual(text, Patch(text, before, after));
        }

        // ---- laws over the templates and generated sticks ----------------------------------------------------

        private static readonly double[] Degrees = { 360.0, 450.0, 123.4, 1000.0000001, 0.0 };
        private static readonly double[] Scales = { 1.0, 0.5, 2.0, 0.777777777 };
        private static readonly double[] Zones = { 0.15, 0.1, 0.2, 0.0, 0.123456789 };
        private static readonly double[] Edges = { 0.9, 1.0, 0.85, 0.7, 0.87654321 };

        private static T Pick<T>(Random random, params T[] values) => values[random.Next(values.Length)];

        private static void Maybe(Random random, JObject settings, string key, JToken value)
        {
            if (random.Next(4) != 0) settings[key] = value;
        }

        // Split Axes, sometimes: off, on with the two sizes equal to the dead zone (active), or on with sizes of their own.
        private static void MaybeSplit(Random random, JObject settings)
        {
            switch (random.Next(5))
            {
                case 0:
                    settings["SeparateAxisDeadZones"] = true;
                    JToken deadZone = settings["DeadZone"] ?? 0.1;
                    settings["DeadZoneX"] = deadZone.DeepClone();
                    settings["DeadZoneY"] = deadZone.DeepClone();
                    break;
                case 1:
                    settings["SeparateAxisDeadZones"] = true;
                    settings["DeadZoneX"] = Pick(random, Zones);
                    settings["DeadZoneY"] = Pick(random, 0.05, 0.4);
                    break;
                case 2:
                    settings["SeparateAxisDeadZones"] = false;
                    settings["DeadZoneX"] = 0.25;
                    break;
            }
        }

        // A stick payload of any kind the projection reads, readable or not.
        internal static JObject RandomStickPayload(Random random)
        {
            JObject settings = new JObject();
            JObject payload = new JObject { ["Settings"] = settings };
            switch (random.Next(6))
            {
                case 0:
                case 1:
                    payload["ActionMode"] = "StickMouseAction";
                    Maybe(random, settings, "DegreesPerSecond", Pick(random, Degrees));
                    Maybe(random, settings, "VerticalScale", Pick(random, Scales));
                    Maybe(random, settings, "DeadZone", Pick(random, Zones));
                    Maybe(random, settings, "MaxZone", Pick(random, Edges));
                    Maybe(random, settings, "CircularDeadZone", random.Next(4) != 0);
                    if (random.Next(5) == 0) settings["OutputCurve"] = "Quadratic";
                    if (random.Next(6) == 0) settings["DiagonalRange"] = 60;
                    if (random.Next(6) == 0) settings["DeltaSettings"] = new JObject { ["Enabled"] = true };
                    if (random.Next(6) == 0) payload["Name"] = "aim";
                    MaybeSplit(random, settings);
                    break;
                case 2:
                case 3:
                    payload["ActionMode"] = "StickFlickStickAction";
                    Maybe(random, settings, "SubMode", Pick<JToken>(random, 0, 1, 2, "Standard", "FlickOnly", "RotateOnly"));
                    double edge = Pick(random, Edges);
                    Maybe(random, settings, "FlickThreshold", edge);
                    if (random.Next(2) == 0) settings["ReleaseThreshold"] = random.Next(2) == 0 ? JsmStickProjection.ReleaseThreshold(Pick(random, Zones), edge) : 0.8;
                    Maybe(random, settings, "FlickTime", Pick(random, 0.1, 0.2, 0.00005));
                    Maybe(random, settings, "FlickTimeExponent", Pick(random, 0.0, 0.5));
                    Maybe(random, settings, "SnapAngle", Pick(random, "Off", "Ninety", "FortyFive"));
                    Maybe(random, settings, "SnapStrength", Pick(random, 1.0, 0.5));
                    Maybe(random, settings, "FrontAngleDeadzone", Pick(random, 0.0, 7.0, 10.0));
                    Maybe(random, settings, "RotateSmoothOverride", Pick(random, -1.0, 0.05));
                    Maybe(random, settings, "ReleaseDampeningSpeed", Pick(random, 0.0, 0.0, 2.5));
                    if (random.Next(6) == 0) settings["SweepSensitivity"] = 2.0;
                    break;
                case 4:
                    payload["ActionMode"] = "StickPadAction";
                    payload["Bindings"] = random.Next(2) == 0 ? new JObject()
                        : new JObject { ["Up"] = new JObject { ["Functions"] = new JArray(JObject.Parse("{\"Type\":\"NormalPress\",\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"W\"}]}")) } };
                    Maybe(random, settings, "DeadZone", Pick(random, Zones));
                    Maybe(random, settings, "CircularDeadZone", random.Next(4) != 0);
                    Maybe(random, settings, "DiagonalRange", Pick(random, 37, 37, 45));
                    if (random.Next(6) == 0) settings["PadMode"] = "EightWay";
                    MaybeSplit(random, settings);
                    break;
                default:
                    payload["ActionMode"] = Pick(random, "StickNoAction", "StickTranslateAction");
                    break;
            }

            return payload;
        }

        private static readonly string[] StickLines =
        {
            "LEFT_STICK_MODE = AIM", "LEFT_STICK_MODE = FLICK", "LEFT_STICK_MODE = NO_MOUSE", "RIGHT_STICK_MODE = AIM", "RIGHT_STICK_MODE = FLICK_ONLY",
            "RIGHT_STICK_MODE = ROTATE_ONLY", "RIGHT_STICK_MODE = MOUSE_RING", "LEFT_STICK_MODE = OUTER_RING", "STICK_SENS = 400", "STICK_SENS = 450 225",
            "STICK_DEADZONE_INNER = 0.2", "LEFT_STICK_DEADZONE_OUTER = 0.05", "RIGHT_STICK_DEADZONE_INNER = 0.1", "FLICK_TIME = 0.2",
            "FLICK_TIME_EXPONENT = 0.5", "FLICK_SNAP_MODE = EIGHT", "FLICK_SNAP_STRENGTH = 0.25", "FLICK_DEADZONE_ANGLE = 5",
            "ROTATE_SMOOTH_OVERRIDE = 0.1", "LUP = W", "RDOWN = S", "R,RIGHT_STICK_MODE = AIM", "STICK_POWER = 2",
        };

        internal static string RandomStickScript(Random random)
        {
            int count = random.Next(0, 6);
            return string.Join("\n", Enumerable.Range(0, count).Select(_ => Pick(random, StickLines)));
        }

        private static IEnumerable<(string Name, UniversalProfile Profile)> StickProfiles(int count, int seed)
        {
            foreach ((string name, UniversalProfile profile) in JsmMergeTestKit.Templates())
            {
                if (JsmMergeTestKit.Json(profile).ToString().Contains("\"Stick")) yield return (name, profile);
            }

            Random random = new Random(seed);
            for (int i = 0; i < count; i++)
            {
                UniversalProfile model = JsmMergeTestKit.Baseline();
                if (random.Next(5) != 0) model = JsmStickKit.WithAction(model, UniversalInputId.RightStick, RandomStickPayload(random));
                if (random.Next(5) != 0) model = JsmStickKit.WithAction(model, UniversalInputId.LeftStick, RandomStickPayload(random));
                yield return ("generated #" + i, model);
            }
        }

        // Read then write back changes nothing: the generated text merged onto the model is the model.
        [TestMethod]
        public void Law_ReadThenWriteBack_ChangesNothing()
        {
            List<string> failures = new List<string>();
            int exact = 0;
            foreach ((string name, UniversalProfile profile) in StickProfiles(5000, 1201))
            {
                JsmExportTestKit.RoundTrip trip = JsmExportTestKit.Check(profile);
                if (trip.Problem != null) failures.Add(name + ": " + trip.Problem + " <<" + trip.Text + ">>");
                if (trip.Text != null && trip.Text.Contains("_STICK_MODE =")) exact++;
            }

            TestContext.WriteLine(exact + " profiles wrote a stick mode line");
            Assert.AreEqual(0, failures.Count, failures.Count + ": " + string.Join(" || ", failures.Take(3)));
            Assert.IsTrue(exact > 500, "readable sticks generated: " + exact);
        }

        // Writing never changes residue (the keys no stick line owns) of a stick whose action type stays, and
        // a second merge of the same text changes nothing.
        [TestMethod]
        public void Law_WriteKeepsResidue_AndIsIdempotent()
        {
            Dictionary<string, string[]> owned = new Dictionary<string, string[]>
            {
                ["StickMouseAction"] = new[] { "DegreesPerSecond", "VerticalScale", "DeadZone", "MaxZone", "StickPower" },
                ["StickFlickStickAction"] = new[] { "SubMode", "FlickThreshold", "ReleaseThreshold", "FlickTime", "FlickTimeExponent", "SnapAngle", "SnapStrength", "FrontAngleDeadzone", "RotateSmoothOverride" },
                ["StickPadAction"] = new[] { "DeadZone" },
            };
            Random random = new Random(1202);
            List<string> failures = new List<string>();
            foreach ((string name, UniversalProfile profile) in StickProfiles(5000, 1203))
            {
                string script = RandomStickScript(random);
                JsmMergeResult once = JsmMergeTestKit.Merge(profile, script);
                if (!once.Succeeded || !UniversalProfileValidator.Validate(once.Model).IsValid)
                {
                    failures.Add(name + ": does not merge <<" + script + ">>");
                    continue;
                }

                JsmMergeResult twice = JsmMergeTestKit.Merge(once.Model, script);
                if (!JsmModelEquivalence.AreEquivalent(JsmMergeTestKit.Json(once.Model), JsmMergeTestKit.Json(twice.Model)))
                {
                    failures.Add(name + ": not idempotent: " + JsmModelEquivalence.FirstDifference(JsmMergeTestKit.Json(twice.Model), JsmMergeTestKit.Json(once.Model)) + " <<" + script + ">>");
                }

                foreach (UniversalInputId stick in new[] { UniversalInputId.LeftStick, UniversalInputId.RightStick })
                {
                    JObject before = JsmMergeTestKit.PayloadOf(profile, stick), after = JsmMergeTestKit.PayloadOf(once.Model, stick);
                    string type = (string)before?["ActionMode"];
                    if (before == null || after == null || type != (string)after["ActionMode"] || !owned.ContainsKey(type)) continue;
                    foreach (JProperty property in before.Properties().Where(p => p.Name != "Settings" && p.Name != "Bindings"))
                    {
                        if (!JToken.DeepEquals(property.Value, after[property.Name])) failures.Add(name + ": " + property.Name + " changed <<" + script + ">>");
                    }

                    JObject beforeSettings = before["Settings"] as JObject ?? new JObject(), afterSettings = after["Settings"] as JObject ?? new JObject();
                    foreach (string key in beforeSettings.Properties().Select(p => p.Name).Union(afterSettings.Properties().Select(p => p.Name)).Except(owned[type]))
                    {
                        if (!JToken.DeepEquals(beforeSettings[key], afterSettings[key])) failures.Add(name + ": " + stick + " " + key + " changed <<" + script + ">>");
                    }
                }
            }

            Assert.AreEqual(0, failures.Count, failures.Count + ": " + string.Join(" || ", failures.Take(5)));
        }

        // ---- fuzz: never throw, always validate ----------------------------------------------------------------

        [TestMethod]
        public void Fuzz_RandomScriptsAndStickProfiles_NeverThrow_AndValidate()
        {
            Random random = new Random(1204);
            List<string> failures = new List<string>();
            foreach ((string name, UniversalProfile profile) in StickProfiles(2000, 1205).Take(2000))
            {
                string script = RandomStickScript(random) + "\n" + JsmMergeFuzzTests.Script(random);
                try
                {
                    JsmMergeResult result = JsmMergeTestKit.Merge(profile, script);
                    if (!result.Succeeded || !UniversalProfileValidator.Validate(result.Model).IsValid) failures.Add(name + " <<" + script + ">>");
                    foreach (JsmDiagnostic diagnostic in result.Diagnostics)
                    {
                        string shown = JsmEditorText.Message(new JsmDiagnosticRow(diagnostic));
                        if (JsmEditorText.HasBannedTerm(shown)) failures.Add(name + ": not plain: " + shown);
                    }

                    if (!JsmExporter.Generate(result.Model).Report.Succeeded) failures.Add(name + ": the merged model does not generate <<" + script + ">>");
                }
                catch (Exception exception)
                {
                    failures.Add(name + ": " + exception.GetType().Name + " " + exception.Message + " <<" + script + ">>");
                }
            }

            Assert.AreEqual(0, failures.Count, failures.Count + ": " + string.Join(" || ", failures.Take(5)));
        }

        // ---- every new message is plain ------------------------------------------------------------------------

        [TestMethod]
        public void EveryStickMessage_IsPlain()
        {
            foreach (string message in new[]
            {
                JsmMergeCompiler.StickModeShiftMessage,
                "This stick mode is not supported in the app yet, so this line has no effect.",
                "Ring mode INNER is not supported in the app yet, so this line has no effect.",
                "Inverted stick aiming (a negative STICK_SENS) is not supported in the app yet, so this line has no effect.",
                "A vertical stick speed with no horizontal speed is not supported in the app yet, so this line has no effect.",
                "The right stick is set up as Flick Stick with settings JoyShockMapper cannot describe (release dampening). Changing it to Joystick Mouse replaces those settings.",
                "Apply changes an action's mode and replaces settings that JoyShockMapper cannot describe.",
                "Auto apply paused: this change would replace settings that JoyShockMapper cannot describe. Press Apply to confirm.",
                JsmStickProjection.DormantMessage(new[] { JsmStick.Left }),
                JsmStickProjection.DormantMessage(new[] { JsmStick.Right }),
                JsmStickProjection.DormantMessage(new[] { JsmStick.Left, JsmStick.Right }),
                JsmStickProjection.DormantSavedMessage(JsmStick.Left),
                JsmStickProjection.DormantSavedMessage(JsmStick.Right),
            })
            {
                Assert.IsFalse(JsmEditorText.HasBannedTerm(message), message);
            }

            // And every reason a stick is UI only, as the generation report shows it.
            Random random = new Random(1206);
            foreach ((string name, UniversalProfile profile) in StickProfiles(300, 1207))
            {
                foreach (JsmUiOnlyItem item in JsmExporter.Generate(profile).Report.UiOnly.Where(item => item.Feature.Contains("stick")))
                {
                    Assert.IsFalse(JsmEditorText.HasBannedTerm(JsmEditorText.Clean(item.Reason)), name + ": " + item.Reason);
                }
            }
        }
    }
}

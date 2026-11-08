using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.StickActions;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // HYBRID_AIM (JoyShock.cpp processStick, bb69784, lines 1325-1469) with STICK_SENS, STICK_POWER, the dead zones,
    // MOUSELIKE_FACTOR, RETURN_DEADZONE_IS_ACTIVE/_ANGLE/_ANGLE_CUTOFF and EDGE_PUSH_IS_ACTIVE: the real mapper against
    // the single precision port of the C++ (JsmHybridAimReference), and the text.
    [TestClass]
    public class JsmHybridAimTests
    {
        private static UniversalProfile FromText(string text) => JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;

        private static JObject Settings(UniversalProfile model, UniversalInputId stick) => (JObject)JsmMergeTestKit.PayloadOf(model, stick)["Settings"];

        private static float Quantise(double value) => (float)(Math.Round(value * 30000.0) / 30000.0);

        // ---- streams (stick positions, one a poll) -------------------------------------------------------------

        private static IEnumerable<(double, double)> Line(double fromX, double fromY, double toX, double toY, int steps)
        {
            for (int i = 1; i <= steps; i++)
            {
                double t = i / (double)steps;
                yield return (fromX + (toX - fromX) * t, fromY + (toY - fromY) * t);
            }
        }

        private static IEnumerable<(double, double)> Hold(double x, double y, int polls) => Enumerable.Repeat((x, y), polls);

        private static IEnumerable<(double, double)> Circle(double radius, double turns, int polls)
        {
            for (int i = 1; i <= polls; i++)
            {
                double a = 2.0 * Math.PI * turns * i / polls;
                yield return (radius * Math.Cos(a), radius * Math.Sin(a));
            }
        }

        // Slow and fast pushes to the edge, a hold there (edge push), quick and slow returns, small movements near
        // the centre, a diagonal, the left and down directions, a full circle at the rim.
        private static IEnumerable<(string Name, IEnumerable<(double, double)> Polls)> Streams(int rate)
        {
            int s = rate / 125;
            yield return ("stationary", Line(0, 0, 0.6, 0, 4 * s).Concat(Hold(0.6, 0, 100 * s)));
            yield return ("slow push and hold", Line(0, 0, 1, 0, 120 * s).Concat(Hold(1, 0, 60 * s)).Concat(Line(1, 0, 0, 0, 120 * s)));
            yield return ("fast flick and hold", Line(0, 0, 1, 0, 3 * s).Concat(Hold(1, 0, 40 * s)).Concat(Line(1, 0, 0, 0, 3 * s)).Concat(Hold(0, 0, 20 * s)));
            yield return ("left and down", Line(0, 0, -0.7, -0.7, 10 * s).Concat(Hold(-0.7, -0.7, 30 * s)).Concat(Line(-0.7, -0.7, 0, -1, 10 * s)).Concat(Hold(0, -1, 20 * s)));
            yield return ("small near centre", Line(0, 0, 0.2, 0.05, 30 * s).Concat(Line(0.2, 0.05, -0.1, 0.12, 30 * s)).Concat(Line(-0.1, 0.12, 0, 0, 20 * s)));
            yield return ("rim circle", Line(0, 0, 1, 0, 5 * s).Concat(Circle(1.0, 1.0, 120 * s)).Concat(Line(1, 0, 0, 0, 5 * s)));
            yield return ("direction change", Line(0, 0, 0.8, 0.3, 15 * s).Concat(Line(0.8, 0.3, -0.8, -0.3, 6 * s)).Concat(Hold(-0.8, -0.3, 30 * s)).Concat(Line(-0.8, -0.3, 0, 0, 15 * s)));
        }

        // Runs a stream through the app (right stick) and the reference; the totals agree within one count on every poll
        // (the app works in double, JoyShockMapper in float, and each truncates its own remainder).
        private static void AssertParity(string text, JsmHybridAimReference reference, int rate, string name, IEnumerable<(double, double)> polls)
        {
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText(text), rate))
            {
                int poll = 0;
                float deltaTime = 1.0f / rate;
                // The rig's own first, centred poll (JsmStickModeRig's constructor), which the app counts in its history too.
                reference.Poll(0f, 0f, deltaTime);
                foreach ((double x, double y) in polls)
                {
                    rig.Poll(rightX: x, rightY: y);
                    reference.Poll(Quantise(x), Quantise(y), deltaTime);
                    poll++;
                    Assert.IsTrue(Math.Abs(rig.Output.X - reference.X) <= 1 && Math.Abs(rig.Output.Y - reference.Y) <= 1,
                        name + " at " + rate + " Hz, poll " + poll + " (" + x + ", " + y + "): app (" + rig.Output.X + ", " + rig.Output.Y +
                        "), JoyShockMapper (" + reference.X + ", " + reference.Y + ")");
                }
            }
        }

        private static readonly (string Name, string Text, Action<JsmHybridAimReference> Configure)[] Configurations =
        {
            ("defaults", "RIGHT_STICK_MODE = HYBRID_AIM\r\n", r => { }),
            ("return dead zone off", "RIGHT_STICK_MODE = HYBRID_AIM\r\nRETURN_DEADZONE_IS_ACTIVE = OFF\r\n", r => r.ReturnDeadzoneIsActive = false),
            ("edge push off", "RIGHT_STICK_MODE = HYBRID_AIM\r\nEDGE_PUSH_IS_ACTIVE = OFF\r\n", r => r.EdgePushIsActive = false),
            ("angles 30 60", "RIGHT_STICK_MODE = HYBRID_AIM\r\nRETURN_DEADZONE_ANGLE = 30\r\nRETURN_DEADZONE_ANGLE_CUTOFF = 60\r\n",
                r => { r.ReturnDeadzoneAngle = 30f; r.ReturnDeadzoneAngleCutoff = 60f; }),
            ("tuned", "RIGHT_STICK_MODE = HYBRID_AIM\r\nSTICK_SENS = 900 450\r\nMOUSELIKE_FACTOR = 400 300\r\nSTICK_POWER = 2\r\n" +
                "RIGHT_STICK_DEADZONE_INNER = 0.1\r\nRIGHT_STICK_DEADZONE_OUTER = 0.05\r\n",
                r => { r.SensX = 900f; r.SensY = 450f; r.MouselikeX = 400f; r.MouselikeY = 300f; r.Power = 2f; r.InnerDeadzone = 0.1f; r.OuterDeadzone = 0.05f; }),
        };

        [TestMethod]
        public void Runtime_MatchesJoyShockMapper_ForEveryStreamConfigurationAndRate()
        {
            foreach ((string configuration, string text, Action<JsmHybridAimReference> configure) in Configurations)
            {
                foreach (int rate in new[] { 125, 250, 1000 })
                {
                    foreach ((string stream, IEnumerable<(double, double)> polls) in Streams(rate))
                    {
                        JsmHybridAimReference reference = new JsmHybridAimReference();
                        configure(reference);
                        AssertParity(text, reference, rate, configuration + ", " + stream, polls);
                    }
                }
            }
        }

        [TestMethod]
        public void Runtime_TheTwoHalves_StickLikeAndMouseLike()
        {
            // Held still at half way the output is the stick-like term only: STICK_SENS / 2 * magnitude counts a second.
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("RIGHT_STICK_MODE = HYBRID_AIM\r\nRETURN_DEADZONE_IS_ACTIVE = OFF\r\n")))
            {
                foreach ((double x, double y) in Line(0, 0, 0.6, 0, 5)) rig.Poll(rightX: x, rightY: y);
                int start = rig.Output.X;
                foreach ((double x, double y) in Hold(0.6, 0, 1000)) rig.Poll(rightX: x, rightY: y);
                double magnitude = (0.6 - 0.15) / (0.9 - 0.15);
                Assert.AreEqual(180.0 * magnitude, rig.Output.X - start, 1.0, "a second held at 0.6");
            }

            // A quick push to half way moves by MOUSELIKE_FACTOR * 0.5 at once (no time for the stick-like term).
            using (JsmStickModeRig fast = new JsmStickModeRig(FromText("RIGHT_STICK_MODE = HYBRID_AIM\r\nRETURN_DEADZONE_IS_ACTIVE = OFF\r\nSTICK_SENS = 0\r\n")))
            {
                fast.Poll(rightX: 0.5);
                Assert.AreEqual(45, fast.Output.X, 1, "MOUSELIKE_FACTOR 90 times half a stick");
            }
        }

        [TestMethod]
        public void Runtime_LeftAndDownMoveLeftAndDown()
        {
            // Regression: the raw stick was divided by the signed half range, so left and down read as right and up.
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("LEFT_STICK_MODE = HYBRID_AIM\r\n")))
            {
                foreach ((double x, double y) in Line(0, 0, -1, 0, 10).Concat(Hold(-1, 0, 100))) rig.Poll(leftX: x, leftY: y);
                Assert.IsTrue(rig.Output.X < -50, "left: " + rig.Output.X);
                int x0 = rig.Output.X;
                foreach ((double x, double y) in Line(-1, 0, 0, 0, 10).Concat(Line(0, 0, 0, -1, 10)).Concat(Hold(0, -1, 100))) rig.Poll(leftX: x, leftY: y);
                Assert.IsTrue(rig.Output.Y > 50, "down moves the cursor down (positive y): " + rig.Output.Y);
            }
        }

        [TestMethod]
        public void Runtime_TurningTheModeOnWithTheStickPushed_DoesNotJump()
        {
            TestMapper mapper = new TestMapper();
            StickHybridAim hybrid = new StickHybridAim(mapper.KnownStickDefinitions["Stick"]) { Units = HybridAimUnits.Counts, ReturnDeadzoneEnabled = false };
            mapper.SetCurrentLatencyForTest(0.001);
            mapper.PreviousStickAxes = (24000, 0);
            hybrid.Prepare(mapper, 24000, 0);
            Assert.IsFalse(hybrid.active, "no mouse-like jump on the first poll of a held stick; under a count of stick-like movement");
        }

        [TestMethod]
        public void Runtime_ReleaseClearsTheEdgePushHistory()
        {
            // A flick to the edge builds up edge push; after a release (layer, mode or profile change) a hold at the edge
            // only turns at the stick-like speed.
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("RIGHT_STICK_MODE = HYBRID_AIM\r\nRETURN_DEADZONE_IS_ACTIVE = OFF\r\n")))
            {
                // Off the axis: JoyShockMapper builds no edge push exactly on an axis.
                foreach ((double x, double y) in Line(0, 0, 0.95, 0.31, 3).Concat(Hold(0.95, 0.31, 20))) rig.Poll(rightX: x, rightY: y);
                int before = rig.Output.X;
                foreach ((double x, double y) in Hold(0.95, 0.31, 100)) rig.Poll(rightX: x, rightY: y);
                int pushed = rig.Output.X - before;

                rig.Action(UniversalInputId.RightStick).Release(rig.Mapper);
                before = rig.Output.X;
                foreach ((double x, double y) in Hold(0.95, 0.31, 100)) rig.Poll(rightX: x, rightY: y);
                int afterRelease = rig.Output.X - before;
                Assert.IsTrue(pushed > afterRelease + 10, "edge push carried on (" + pushed + ") until the release (" + afterRelease + ")");
                Assert.AreEqual(18.0 * 0.95 / Math.Sqrt(0.95 * 0.95 + 0.31 * 0.31), afterRelease, 1.0, "after the release: STICK_SENS / 2 counts a second at the edge, for 0.1 s");
            }
        }

        [TestMethod]
        public void Runtime_StickPower_AppliesToAim()
        {
            // JoyShockMapper's AIM: pow(length after the dead zones, STICK_POWER) * STICK_SENS * RWC / IN_GAME_SENS counts a second.
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("RIGHT_STICK_MODE = AIM\r\nSTICK_POWER = 2\r\nREAL_WORLD_CALIBRATION = 40\r\nIN_GAME_SENS = 1\r\n")))
            {
                rig.Poll(rightX: 0.6);
                int start = rig.Output.X;
                foreach ((double x, double y) in Hold(0.6, 0, 1000)) rig.Poll(rightX: x, rightY: y);
                double length = (0.6 - 0.15) / (0.9 - 0.15);
                Assert.AreEqual(Math.Pow(length, 2) * 360.0 * 40.0, rig.Output.X - start, 10.0,
                    "a second at 0.6 with STICK_POWER 2 (within the Joystick Mouse's dropped remainder, G18 in JSM_PLAN.md)");
            }
        }

        // ---- reading and generation --------------------------------------------------------------------------

        private static string Lines(UniversalProfile model)
        {
            return string.Join(" | ", JsmProjectionRegistry.Default.Entries.Where(entry => entry.Section == JsmProjectionSection.Sticks)
                .Select(entry => JsmProjectionRegistry.SafeRead(entry, model, new JsmProjectionContext(model)))
                .Where(read => read.Kind == JsmReadKind.Exact).SelectMany(read => read.Lines).Select(line => line.ToString()));
        }

        private static UniversalProfile WithHybrid(Action<JObject> change, UniversalInputId stick = UniversalInputId.RightStick)
        {
            JObject payload = JsmStickProjection.BaselinePayload(JsmStickProjection.HybridAim);
            change?.Invoke((JObject)payload["Settings"]);
            return JsmStickKit.WithAction(JsmMergeTestKit.Baseline(), stick, payload);
        }

        private static JsmProjectionRead ModeRead(UniversalProfile model)
        {
            JsmProjectionEntry entry = JsmProjectionRegistry.Default.Entries.Single(e => e.Name == "RIGHT_STICK_MODE");
            return JsmProjectionRegistry.SafeRead(entry, model, new JsmProjectionContext(model));
        }

        [TestMethod]
        public void Read_HybridAimAndItsSettings()
        {
            Assert.AreEqual("RIGHT_STICK_MODE = HYBRID_AIM", Lines(WithHybrid(null)), "JoyShockMapper's defaults write only the mode");
            Assert.AreEqual("RIGHT_STICK_MODE = HYBRID_AIM | STICK_SENS = 900 450 | RIGHT_STICK_DEADZONE_INNER = 0.1 | RIGHT_STICK_DEADZONE_OUTER = 0.05 | " +
                "STICK_POWER = 2 | MOUSELIKE_FACTOR = 400 300 | RETURN_DEADZONE_IS_ACTIVE = OFF | EDGE_PUSH_IS_ACTIVE = OFF | RETURN_DEADZONE_ANGLE = 30 | " +
                "RETURN_DEADZONE_ANGLE_CUTOFF = 60",
                Lines(WithHybrid(s =>
                {
                    s["DegreesPerSecond"] = 900.0;
                    s["VerticalScale"] = 0.5;
                    s["MouselikeFactor"] = 400.0;
                    s["MouselikeVerticalScale"] = 0.75;
                    s["StickPower"] = 2.0;
                    s["DeadZone"] = 0.1;
                    s["MaxZone"] = JsmStickProjection.OuterEdge(0.05);
                    s["ReturnDeadzoneEnabled"] = false;
                    s["EdgePushEnabled"] = false;
                    s["ReturnDeadzoneAngle"] = 30.0;
                    s["ReturnDeadzoneCutoffAngle"] = 60.0;
                })));
        }

        [TestMethod]
        public void Read_WhatTheTextCannotSay_IsUiOnly()
        {
            JsmProjectionRead read = ModeRead(WithHybrid(s => s["Units"] = "Degrees"));
            Assert.AreEqual(JsmReadKind.UiOnly, read.Kind);
            StringAssert.Contains(read.Reasons.Single().ToString(), "calibrated degrees");

            Assert.AreEqual(JsmReadKind.UiOnly, ModeRead(WithHybrid(s => s.Remove("Units"))).Kind, "a profile saved before Units is in degrees");
            Assert.AreEqual(JsmReadKind.UiOnly, ModeRead(WithHybrid(s => s["OutputCurve"] = "Quadratic")).Kind);
            StringAssert.Contains(ModeRead(WithHybrid(s => s["ReturnDeadzoneAngle"] = 120.0)).Reasons.Single().ToString(), "at most 90");
        }

        [TestMethod]
        public void Read_StickSensAndStickPower_AreSharedWithAim()
        {
            JObject aim = JsmStickProjection.BaselinePayload(JsmStickProjection.Aim);
            aim["Settings"]["DegreesPerSecond"] = 500.0;
            UniversalProfile model = JsmStickKit.WithAction(WithHybrid(s => s["DegreesPerSecond"] = 500.0), UniversalInputId.LeftStick, aim);
            Assert.AreEqual("LEFT_STICK_MODE = AIM | RIGHT_STICK_MODE = HYBRID_AIM | STICK_SENS = 500", Lines(model));

            aim["Settings"]["StickPower"] = 3.0;
            model = JsmStickKit.WithAction(WithHybrid(s => s["DegreesPerSecond"] = 500.0), UniversalInputId.LeftStick, aim);
            StringAssert.Contains(ModeRead(model).Reasons.Single().ToString(), "STICK_POWER (1) differs from the left stick's (3)");
        }

        // ---- Apply, sync, saving --------------------------------------------------------------------------------

        [TestMethod]
        public void Apply_SetsUpHybridAim_RoundTrips_AndRemovedLinesReset()
        {
            const string text = "# aim\r\nRIGHT_STICK_MODE = HYBRID_AIM # hybrid\r\nMOUSELIKE_FACTOR = 120 # drag\r\nRETURN_DEADZONE_ANGLE = 20\r\nSTICK_POWER = 1.5\r\nE = A\r\n";
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text);
            JObject settings = Settings(result.Model, UniversalInputId.RightStick);
            Assert.AreEqual(JsmStickProjection.HybridType, (string)JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.RightStick)["ActionMode"]);
            Assert.AreEqual("Counts", (string)settings["Units"]);
            Assert.AreEqual(120.0, (double)settings["MouselikeFactor"]);
            Assert.AreEqual(20.0, (double)settings["ReturnDeadzoneAngle"]);
            Assert.AreEqual(1.5, (double)settings["StickPower"]);

            JsmExportTestKit.RoundTrip trip = JsmExportTestKit.Check(result.Model);
            Assert.IsNull(trip.Problem, trip.Text);
            UniversalProfile again = JsmMergeTestKit.Merge(result.Model, trip.Text).Model;
            Assert.IsTrue(JsmSessionTestKit.Equivalent(result.Model, again));

            JsmMergeResult removed = JsmMergeTestKit.Merge(result.Model, "RIGHT_STICK_MODE = HYBRID_AIM\r\n");
            settings = Settings(removed.Model, UniversalInputId.RightStick);
            Assert.AreEqual(90.0, (double)settings["MouselikeFactor"]);
            Assert.AreEqual(45.0, (double)settings["ReturnDeadzoneAngle"]);
            Assert.AreEqual(1.0, (double)settings["StickPower"]);

            // A UI change patches its line's value only.
            UniversalProfile after = result.Model.Clone();
            Settings(after, UniversalInputId.RightStick)["MouselikeFactor"] = 150.0;
            JsmPatchSet patch = JsmLinePatcher.Patch(JsmDocument.Parse(text, JsmCommandTable.Default), result.Model, after);
            Assert.AreEqual(text.Replace("= 120 #", "= 150 #"), patch.Document.Text);

            // Switching edge push off in the UI adds its line.
            after = result.Model.Clone();
            Settings(after, UniversalInputId.RightStick)["EdgePushEnabled"] = false;
            patch = JsmLinePatcher.Patch(JsmDocument.Parse(text, JsmCommandTable.Default), result.Model, after);
            StringAssert.Contains(patch.Document.Text, "EDGE_PUSH_IS_ACTIVE = OFF");
            StringAssert.Contains(patch.Document.Text, "# drag");
        }

        [TestMethod]
        public void Apply_AHybridAimInDegrees_IsReplacedOnlyWhenTheTextStatesTheMode_WithConfirmation()
        {
            UniversalProfile degrees = WithHybrid(s =>
            {
                s["Units"] = "Degrees";
                s["MouselikeFactor"] = 180.0;
            });

            // No mode line: the text's numbers are not written into a stick in other units.
            JsmMergeResult result = JsmMergeTestKit.Merge(degrees, "MOUSELIKE_FACTOR = 30\r\n");
            Assert.AreEqual(180.0, (double)Settings(result.Model, UniversalInputId.RightStick)["MouselikeFactor"]);

            // With the mode line: replaced by JoyShockMapper's HYBRID_AIM, asking first.
            result = JsmMergeTestKit.Merge(degrees, "RIGHT_STICK_MODE = HYBRID_AIM\r\nMOUSELIKE_FACTOR = 30\r\n");
            Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.ReplacedUiOnly).Any(entry => entry.Detail.Contains("calibrated degrees")), result.Report.Render());
            Assert.AreEqual("Counts", (string)Settings(result.Model, UniversalInputId.RightStick)["Units"]);
            Assert.AreEqual(30.0, (double)Settings(result.Model, UniversalInputId.RightStick)["MouselikeFactor"]);
        }

        [TestMethod]
        public void Apply_ValuesJoyShockMapperFiltersOrTheAppLimits()
        {
            // RETURN_DEADZONE_ANGLE is clamped to 0..90 by JoyShockMapper; STICK_POWER above 10 applies as 10 with a warning.
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(),
                "RIGHT_STICK_MODE = HYBRID_AIM\r\nRETURN_DEADZONE_ANGLE = 120\r\nSTICK_POWER = 12\r\nMOUSELIKE_FACTOR = -5\r\n");
            JObject settings = Settings(result.Model, UniversalInputId.RightStick);
            Assert.AreEqual(90.0, (double)settings["ReturnDeadzoneAngle"]);
            Assert.AreEqual(10.0, (double)settings["StickPower"]);
            Assert.IsTrue(result.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.OutOfRange), string.Join("; ", result.Diagnostics));
            Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.NotMerged).Any(entry => entry.Subject == "MOUSELIKE_FACTOR"), result.Report.Render());
        }

        [TestMethod]
        public void Save_TheMapperKeepsUnitsPowerAndTheMouselikeScale()
        {
            UniversalProfile model = FromText("RIGHT_STICK_MODE = HYBRID_AIM\r\nMOUSELIKE_FACTOR = 200 100\r\nSTICK_POWER = 1.5\r\n");
            using (JsmStickModeRig rig = new JsmStickModeRig(model))
            {
                StickHybridAim hybrid = (StickHybridAim)rig.Action(UniversalInputId.RightStick);
                Assert.AreEqual(HybridAimUnits.Counts, hybrid.Units);
                Assert.AreEqual(1.5, hybrid.StickPower);
                Assert.AreEqual(0.5, hybrid.EffectiveMouselikeVerticalScale);
                UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(rig.Mapper, rig.Mapper.ActionProfile, model);
                Assert.AreEqual(Lines(model), Lines(saved));
            }
        }
    }
}

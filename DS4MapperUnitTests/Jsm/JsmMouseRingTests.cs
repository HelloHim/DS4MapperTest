using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.StickActions;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // MOUSE_RING (JoyShock.cpp processStick, bb69784, lines 1119-1137) with SCREEN_RESOLUTION_X/Y and
    // MOUSE_RING_RADIUS: the runtime through the real mapper, the projection, Apply, generation, sync and saving.
    [TestClass]
    public class JsmMouseRingTests
    {
        private const double Tolerance = 1e-9;

        // JoyShockMapper's position for a direction (the app's vertical centre uses SCREEN_RESOLUTION_Y; see
        // docs/jsm-compatibility.md): worked out here from the equations, not from the app.
        private static (double X, double Y) Expected(double directionX, double directionY, double width, double height, double radius)
        {
            double length = Math.Sqrt(directionX * directionX + directionY * directionY);
            return ((width * 0.5 + 0.5 + directionX / length * radius) / width, (height * 0.5 + 0.5 - directionY / length * radius) / height);
        }

        private static UniversalProfile FromText(string text) => JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;

        private static JObject Settings(UniversalProfile model, UniversalInputId stick) => (JObject)JsmMergeTestKit.PayloadOf(model, stick)["Settings"];

        private static void AssertAt((double X, double Y) expected, (double X, double Y) actual, string what)
        {
            Assert.AreEqual(expected.X, actual.X, Tolerance, what + " x");
            Assert.AreEqual(expected.Y, actual.Y, Tolerance, what + " y");
        }

        private const string RightRing = "RIGHT_STICK_MODE = MOUSE_RING\r\nSCREEN_RESOLUTION_X = 2560\r\nSCREEN_RESOLUTION_Y = 1440\r\nMOUSE_RING_RADIUS = 200\r\n";

        // ---- runtime ---------------------------------------------------------------------------------------

        [TestMethod]
        public void Runtime_PlacesTheCursorOnTheRing_ForEveryDirection()
        {
            using (JsmStickModeRig.OneMonitor(2560, 1440))
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText(RightRing)))
            {
                (double x, double y, string name)[] directions =
                {
                    (1.0, 0.0, "right"), (-1.0, 0.0, "left"), (0.0, 1.0, "up"), (0.0, -1.0, "down"),
                    (0.6, 0.6, "up right"), (-0.5, -0.8, "down left"), (0.3, 0.0, "small right"),
                };
                foreach ((double x, double y, string name) in directions)
                {
                    rig.Poll(rightX: x, rightY: y);
                    AssertAt(Expected(x, y, 2560, 1440, 200), rig.Output.Absolute.Last(), name);
                }

                // Up is above the centre.
                rig.Poll(rightX: 0.0, rightY: 1.0);
                Assert.IsTrue(rig.Output.Absolute.Last().Y < 0.5);
            }
        }

        [TestMethod]
        public void Runtime_NeutralAndInsideTheDeadZone_LeaveTheCursorWhereItIs()
        {
            using (JsmStickModeRig.OneMonitor())
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("LEFT_STICK_MODE = MOUSE_RING\r\n")))
            {
                rig.Poll();
                Assert.AreEqual(0, rig.Output.Absolute.Count, "a centred stick places nothing");
                rig.Poll(leftX: 1.0);
                AssertAt(Expected(1, 0, 1920, 1080, 128), rig.Output.Absolute.Last(), "left stick, JoyShockMapper's defaults");
                int placed = rig.Output.Absolute.Count;

                // JoyShockMapper's default inner dead zone is 0.15.
                rig.Poll(leftX: 0.14);
                rig.Poll();
                Assert.AreEqual(placed, rig.Output.Absolute.Count, "inside the dead zone the cursor is left alone");
                rig.Poll(leftX: 0.16);
                Assert.AreEqual(placed + 1, rig.Output.Absolute.Count, "just outside it the ring places it");
            }
        }

        [TestMethod]
        public void Runtime_WhileTheRingPlacesTheCursor_AimStickMovementIsIgnored()
        {
            // JoyShockMapper's lockMouse (main.cpp 1118): the gyro and camSpeed (AIM, FLICK) stop while a ring is active.
            using (JsmStickModeRig.OneMonitor())
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("LEFT_STICK_MODE = MOUSE_RING\r\nRIGHT_STICK_MODE = AIM\r\n")))
            {
                int free = 0;
                for (int i = 0; i < 20; i++) free += rig.Poll(rightX: 1.0).X;
                Assert.IsTrue(free > 0, "the AIM stick moves the mouse while the ring is at rest");

                int locked = 0;
                for (int i = 0; i < 20; i++) locked += rig.Poll(leftX: 1.0, rightX: 1.0).X;
                Assert.AreEqual(0, locked, "the AIM stick is ignored while the ring places the cursor");
                Assert.IsTrue(rig.Output.Absolute.Count > 0);

                int again = 0;
                for (int i = 0; i < 20; i++) again += rig.Poll(rightX: 1.0).X;
                Assert.IsTrue(again > 0, "the AIM stick moves the mouse again once the ring is at rest");
            }
        }

        [TestMethod]
        public void Mapper_LockDropsOnlyTheGyroJoystickMouseAndFlickMotion()
        {
            JsmStickModeRig.Recorder output = new JsmStickModeRig.Recorder();
            TestMapper mapper = new TestMapper();
            mapper.AttachVirtualOutputForTest(output, new DS4MapperTest.SendInputMapping());
            mapper.AddLockableRouteRelativeMouseMotion(DS4MapperTest.MouseOutputRoute.Gyro, 5, 0);
            mapper.SetRouteRelativeMouseSync(DS4MapperTest.MouseOutputRoute.Gyro, true);
            mapper.AddRouteRelativeMouseMotion(DS4MapperTest.MouseOutputRoute.Trackpad, 0, 3);
            mapper.SetRouteRelativeMouseSync(DS4MapperTest.MouseOutputRoute.Trackpad, true);
            mapper.LockRelativeMouseForPoll();
            mapper.ProcessSyncEvents();
            Assert.AreEqual(0, output.X, "the gyro is dropped while locked");
            Assert.AreEqual(3, output.Y, "the trackpad is not locked");

            mapper.AddLockableRouteRelativeMouseMotion(DS4MapperTest.MouseOutputRoute.Gyro, 5, 0);
            mapper.SetRouteRelativeMouseSync(DS4MapperTest.MouseOutputRoute.Gyro, true);
            mapper.ProcessSyncEvents();
            Assert.AreEqual(5, output.X, "the lock lasts one poll");
        }

        [TestMethod]
        public void Runtime_TwoRings_TheRightStickIsPlacedLast()
        {
            // JoyShockMapper processes the left stick, then the right; each calls setMouseNorm.
            using (JsmStickModeRig.OneMonitor())
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("LEFT_STICK_MODE = MOUSE_RING\r\nRIGHT_STICK_MODE = MOUSE_RING\r\n")))
            {
                rig.Poll(leftX: -1.0, rightY: 1.0);
                AssertAt(Expected(0, 1, 1920, 1080, 128), rig.Output.Absolute.Last(), "the right stick wins");
                rig.Poll(leftX: -1.0);
                AssertAt(Expected(-1, 0, 1920, 1080, 128), rig.Output.Absolute.Last(), "only the left stick active");
            }
        }

        [TestMethod]
        public void Runtime_SeveralMonitors_TheRingIsOnThePrimaryMonitor()
        {
            // A 1920 x 1080 primary monitor with a second one to its left: the virtual desktop is 3840 wide from -1920.
            using (JsmStickModeRig.Layout(new DesktopGeometry.Layout(-1920, 0, 3840, 1080, 1920, 1080)))
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("RIGHT_STICK_MODE = MOUSE_RING\r\n")))
            {
                rig.Poll(rightX: 1.0);
                (double x, double y) = Expected(1, 0, 1920, 1080, 128);
                AssertAt(((x * 1920 + 1920) / 3840, y), rig.Output.Absolute.Last(), "primary monitor on the virtual desktop");
            }

            // One monitor, whatever this machine has: the check must not read the real desktop.
            using (JsmStickModeRig.OneMonitor())
            {
                Assert.AreEqual((0.0, 1.0), DesktopGeometry.PrimaryToVirtualDesktop(-0.5, 2.0), "a position off the primary monitor is clamped to it (one monitor)");
            }
        }

        [TestMethod]
        public void Runtime_ReplacingTheRing_StopsPlacingAndLocking()
        {
            UniversalProfile model = FromText(RightRing);
            UniversalProfile aim = JsmMergeTestKit.Merge(model, "RIGHT_STICK_MODE = AIM\r\n").Model;
            using (JsmStickModeRig.OneMonitor())
            using (JsmStickModeRig rig = new JsmStickModeRig(aim))
            {
                int moved = 0;
                for (int i = 0; i < 10; i++) moved += rig.Poll(rightX: 1.0).X;
                Assert.AreEqual(0, rig.Output.Absolute.Count);
                Assert.IsTrue(moved > 0);
            }
        }

        // ---- reading and generation --------------------------------------------------------------------------

        private static UniversalProfile WithRing(Action<JObject> change)
        {
            JObject payload = JsmStickProjection.BaselinePayload(JsmStickProjection.MouseRing);
            change?.Invoke((JObject)payload["Settings"]);
            return JsmStickKit.WithAction(JsmMergeTestKit.Baseline(), UniversalInputId.RightStick, payload);
        }

        private static string Lines(UniversalProfile model)
        {
            return string.Join(" | ", JsmProjectionRegistry.Default.Entries.Where(entry => entry.Section == JsmProjectionSection.Sticks)
                .Select(entry => JsmProjectionRegistry.SafeRead(entry, model, new JsmProjectionContext(model)))
                .Where(read => read.Kind == JsmReadKind.Exact).SelectMany(read => read.Lines).Select(line => line.ToString()));
        }

        private static JsmProjectionRead ModeRead(UniversalProfile model)
        {
            JsmProjectionEntry entry = JsmProjectionRegistry.Default.Entries.Single(e => e.Name == "RIGHT_STICK_MODE");
            return JsmProjectionRegistry.SafeRead(entry, model, new JsmProjectionContext(model));
        }

        [TestMethod]
        public void Read_TheRingAndItsSettings()
        {
            Assert.AreEqual("RIGHT_STICK_MODE = MOUSE_RING", Lines(WithRing(null)), "JoyShockMapper's defaults write only the mode");
            Assert.AreEqual("RIGHT_STICK_MODE = MOUSE_RING | RIGHT_STICK_DEADZONE_INNER = 0.2 | SCREEN_RESOLUTION_X = 2560 | SCREEN_RESOLUTION_Y = 1440 | MOUSE_RING_RADIUS = 200",
                Lines(WithRing(s =>
                {
                    s["DeadZone"] = 0.2;
                    s["ScreenResolutionX"] = 2560.0;
                    s["ScreenResolutionY"] = 1440.0;
                    s["RadiusPixels"] = 200.0;
                })));

            // A new Mouse Ring from the stick panel (the app's dead zone 0.1, max zone 1).
            JObject panel = new JObject
            {
                ["Id"] = 0,
                ["ActionMode"] = JsmStickProjection.RingType,
                ["Settings"] = new JObject { ["DeadZone"] = 0.1, ["MaxZone"] = 1.0, ["ScreenResolutionX"] = 1920.0, ["ScreenResolutionY"] = 1080.0, ["RadiusPixels"] = 128.0 },
            };
            Assert.AreEqual("RIGHT_STICK_MODE = MOUSE_RING | RIGHT_STICK_DEADZONE_INNER = 0.1",
                Lines(JsmStickKit.WithAction(JsmMergeTestKit.Baseline(), UniversalInputId.RightStick, panel)));
        }

        [TestMethod]
        public void Read_ARadiusJoyShockMapperCannotHold_IsUiOnly()
        {
            JsmProjectionRead read = ModeRead(WithRing(s => s["RadiusPixels"] = 100.5));
            Assert.AreEqual(JsmReadKind.UiOnly, read.Kind);
            StringAssert.Contains(read.Reasons.Single().ToString(), "whole number of pixels");

            read = ModeRead(WithRing(s => s["RadiusPixels"] = 2000.0));
            Assert.AreEqual(JsmReadKind.UiOnly, read.Kind);
            StringAssert.Contains(read.Reasons.Single().ToString(), "at most SCREEN_RESOLUTION_Y");

            read = ModeRead(WithRing(s => s["DeadZone"] = 0.123456789123));
            Assert.AreEqual(JsmReadKind.UiOnly, read.Kind, "a dead zone no JoyShockMapper float holds");
        }

        [TestMethod]
        public void Read_TwoRingsWithDifferentSettings_TheRightStickIsUiOnly()
        {
            UniversalProfile model = WithRing(s => s["RadiusPixels"] = 200.0);
            JObject left = JsmStickProjection.BaselinePayload(JsmStickProjection.MouseRing);
            left["Settings"]["RadiusPixels"] = 100.0;
            model = JsmStickKit.WithAction(model, UniversalInputId.LeftStick, left);
            Assert.AreEqual("LEFT_STICK_MODE = MOUSE_RING | MOUSE_RING_RADIUS = 100", Lines(model), "one MOUSE_RING_RADIUS for both sticks: the left stick's");
            StringAssert.Contains(ModeRead(model).Reasons.Single().ToString(), "MOUSE_RING_RADIUS (200) differs from the left stick's (100)");
        }

        [TestMethod]
        public void Read_ALegacyFractionRadius_IsReadInPixels()
        {
            UniversalProfile model = WithRing(s =>
            {
                s.Remove("RadiusPixels");
                s["RingRadius"] = 0.15;
            });
            Assert.AreEqual("RIGHT_STICK_MODE = MOUSE_RING | MOUSE_RING_RADIUS = 162", Lines(model));
        }

        // ---- Apply ---------------------------------------------------------------------------------------------

        [TestMethod]
        public void Apply_SetsUpTheRing_AndRoundTripsWithoutDrift()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), RightRing + "RIGHT_STICK_DEADZONE_INNER = 0.25\r\n");
            Assert.AreEqual(JsmStickProjection.RingType, (string)JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.RightStick)["ActionMode"]);
            JObject settings = Settings(result.Model, UniversalInputId.RightStick);
            Assert.AreEqual(2560.0, (double)settings["ScreenResolutionX"]);
            Assert.AreEqual(1440.0, (double)settings["ScreenResolutionY"]);
            Assert.AreEqual(200.0, (double)settings["RadiusPixels"]);
            Assert.AreEqual(0.25, (double)settings["DeadZone"]);
            Assert.IsFalse(result.Diagnostics.Any(d => d.Severity == JsmSeverity.Error || d.Code == JsmDiagnosticCodes.Pending), string.Join("; ", result.Diagnostics));

            JsmExportTestKit.RoundTrip trip = JsmExportTestKit.Check(result.Model);
            Assert.IsNull(trip.Problem, trip.Text);
            UniversalProfile again = JsmMergeTestKit.Merge(result.Model, trip.Text).Model;
            Assert.IsTrue(JsmSessionTestKit.Equivalent(result.Model, again), "a second Apply of the generated text changes nothing");
            Assert.AreEqual(trip.Text, JsmExportTestKit.Check(again).Text, "the generated text is stable");
        }

        [TestMethod]
        public void Apply_JoyShockMapperFiltersTheValues()
        {
            // MOUSE_RING_RADIUS is floored, and kept as it was when larger than SCREEN_RESOLUTION_Y (main.cpp 2408-2409);
            // the screen size must be positive (filterPositive keeps the previous value).
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "RIGHT_STICK_MODE = MOUSE_RING\r\nMOUSE_RING_RADIUS = 150.7\r\nSCREEN_RESOLUTION_X = -5\r\n");
            UniversalProfile model = result.Model;
            Assert.AreEqual(150.0, (double)Settings(model, UniversalInputId.RightStick)["RadiusPixels"]);
            Assert.AreEqual(1920.0, (double)Settings(model, UniversalInputId.RightStick)["ScreenResolutionX"], "JoyShockMapper's 0 would divide by zero: not applied");
            Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.NotMerged).Any(entry => entry.Subject == "SCREEN_RESOLUTION_X"), result.Report.Render());

            model = FromText("RIGHT_STICK_MODE = MOUSE_RING\r\nMOUSE_RING_RADIUS = 2000\r\n");
            Assert.AreEqual(128.0, (double)Settings(model, UniversalInputId.RightStick)["RadiusPixels"]);

            model = FromText("RIGHT_STICK_MODE = MOUSE_RING\r\nSCREEN_RESOLUTION_Y = 2160\r\nMOUSE_RING_RADIUS = 2000\r\n");
            Assert.AreEqual(2000.0, (double)Settings(model, UniversalInputId.RightStick)["RadiusPixels"], "the height comes first");

            model = FromText("RIGHT_STICK_MODE = MOUSE_RING\r\nMOUSE_RING_RADIUS = 100\r\nMOUSE_RING_RADIUS = 300\r\n");
            Assert.AreEqual(300.0, (double)Settings(model, UniversalInputId.RightStick)["RadiusPixels"], "the later line wins");
        }

        [TestMethod]
        public void Apply_RemovedLines_GoBackToTheDefaults()
        {
            UniversalProfile model = FromText(RightRing);
            JsmMergeResult result = JsmMergeTestKit.Merge(model, "RIGHT_STICK_MODE = MOUSE_RING\r\n");
            JObject settings = Settings(result.Model, UniversalInputId.RightStick);
            Assert.AreEqual(1920.0, (double)settings["ScreenResolutionX"]);
            Assert.AreEqual(1080.0, (double)settings["ScreenResolutionY"]);
            Assert.AreEqual(128.0, (double)settings["RadiusPixels"]);
            Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.Reset).Any(entry => entry.Subject == "MOUSE_RING_RADIUS"), result.Report.Render());

            result = JsmMergeTestKit.Merge(model, string.Empty);
            Assert.AreEqual(JsmStickProjection.PadType, (string)JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.RightStick)["ActionMode"],
                "a removed mode line is NO_MOUSE again");
        }

        [TestMethod]
        public void Apply_ARingSettingAsAModeShift_IsAModeShiftAndTheRingKeepsItsRadius()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "RIGHT_STICK_MODE = MOUSE_RING\r\nR,MOUSE_RING_RADIUS = 50\r\n");
            Assert.AreEqual(128.0, (double)Settings(result.Model, UniversalInputId.RightStick)["RadiusPixels"]);
            Assert.AreEqual("MOUSE_RING_RADIUS", (string)result.Model.ProfileSettings["ModeShifts"][0]["Lines"][0]["Command"]);
            Assert.AreEqual("50", (string)result.Model.ProfileSettings["ModeShifts"][0]["Lines"][0]["Value"]);
        }

        [TestMethod]
        public void Apply_RingDirectionsAreInert()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "RIGHT_STICK_MODE = MOUSE_RING\r\nRUP = W\r\n");
            Assert.AreEqual(JsmStickProjection.RingType, (string)JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.RightStick)["ActionMode"]);
            Assert.IsNotNull(result.Model.ProfileSettings["DormantStickDirections"]["RightStick"]["Up"], "kept aside for a mode shift into NO_MOUSE: " + result.Report.Render());
            Assert.IsTrue(DS4MapperTest.Jsm.Interpretation.JsmInterpreter.Run(
                JsmDocument.Parse("RIGHT_STICK_MODE = MOUSE_RING\r\nRUP = W\r\n", JsmCommandTable.Default), null, null).Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.Inert),
                "the line is flagged inert, as JoyShockMapper ignores directions in this mode");
        }

        // ---- UI to text, saving ------------------------------------------------------------------------------

        private static string Patch(string text, UniversalProfile before, UniversalProfile after)
        {
            JsmPatchSet patch = JsmLinePatcher.Patch(JsmDocument.Parse(text, JsmCommandTable.Default), before, after);
            return patch.Document.Text;
        }

        [TestMethod]
        public void Sync_UiEditsReachTheText_KeepingCommentsAndOtherLines()
        {
            const string text = "RIGHT_STICK_MODE = MOUSE_RING # twin stick\r\nMOUSE_RING_RADIUS = 100 # small\r\nMOUSE_RING_RADIUS = 200 # effective\r\nE = A\r\n";
            UniversalProfile before = FromText(text);

            UniversalProfile after = before.Clone();
            Settings(after, UniversalInputId.RightStick)["RadiusPixels"] = 300.0;
            Assert.AreEqual("RIGHT_STICK_MODE = MOUSE_RING # twin stick\r\nMOUSE_RING_RADIUS = 100 # small\r\nMOUSE_RING_RADIUS = 300 # effective\r\nE = A\r\n",
                Patch(text, before, after), "the effective (later) line takes the value");

            after = before.Clone();
            Settings(after, UniversalInputId.RightStick)["ScreenResolutionX"] = 2560.0;
            string patched = Patch(text, before, after);
            StringAssert.Contains(patched, "SCREEN_RESOLUTION_X = 2560");
            StringAssert.Contains(patched, "# twin stick");
            StringAssert.Contains(patched, "E = A");
            Assert.AreEqual(2560.0, (double)Settings(JsmMergeTestKit.Merge(before, patched).Model, UniversalInputId.RightStick)["ScreenResolutionX"]);

            // A radius the text cannot say: the lines stay as they are.
            after = before.Clone();
            Settings(after, UniversalInputId.RightStick)["RadiusPixels"] = 250.5;
            Assert.AreEqual(text, Patch(text, before, after));
        }

        [TestMethod]
        public void Save_TheMapperWritesThePixelSettings_AndALegacyRadiusLoadsInPixels()
        {
            UniversalProfile model = FromText(RightRing);
            using (JsmStickModeRig rig = new JsmStickModeRig(model))
            {
                StickMouseRing ring = (StickMouseRing)rig.Action(UniversalInputId.RightStick);
                Assert.AreEqual(200.0, ring.RadiusPixels);
                Assert.AreEqual(2560.0, ring.ScreenResolutionX);
                Assert.AreEqual(1440.0, ring.ScreenResolutionY);

                UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(rig.Mapper, rig.Mapper.ActionProfile, model);
                JObject settings = Settings(saved, UniversalInputId.RightStick);
                Assert.AreEqual(200.0, (double)settings["RadiusPixels"]);
                Assert.IsNull(settings["RingRadius"], "the fraction is not written any more");
                Assert.IsTrue(JsmSessionTestKit.Equivalent(model, JsmMergeTestKit.Merge(saved, RightRing).Model) ||
                    Lines(saved) == Lines(model), "the saved profile reads as the same text");
            }

            UniversalProfile legacy = WithRing(s =>
            {
                s.Remove("RadiusPixels");
                s.Remove("ScreenResolutionX");
                s.Remove("ScreenResolutionY");
                s["RingRadius"] = 0.15;
            });
            using (JsmStickModeRig rig = new JsmStickModeRig(legacy))
            {
                Assert.AreEqual(162.0, ((StickMouseRing)rig.Action(UniversalInputId.RightStick)).RadiusPixels);
            }
        }
    }
}

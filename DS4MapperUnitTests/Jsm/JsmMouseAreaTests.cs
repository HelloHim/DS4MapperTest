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
    // MOUSE_AREA (JoyShock.cpp processStick, bb69784, lines 1110-1118) with MOUSE_RING_RADIUS: the runtime through
    // the real mapper against JoyShockMapper's equations, and the text.
    [TestClass]
    public class JsmMouseAreaTests
    {
        // JoyShockMapper, worked out here: moveMouse((x - lastX) * r, -(y - lastY) * r) on the raw stick, with one
        // accumulator truncated towards zero. The stick values are what the controller reports (steps of 1/30000).
        private sealed class Reference
        {
            private double lastX, lastY, accX, accY;
            public int X, Y;

            public void Poll(double x, double y, double radius)
            {
                x = Math.Round(x * 30000.0) / 30000.0;
                y = Math.Round(y * 30000.0) / 30000.0;
                accX += (x - lastX) * radius;
                accY += (y - lastY) * -1.0 * radius;
                int sendX = (int)accX, sendY = (int)accY;
                accX -= sendX;
                accY -= sendY;
                X += sendX;
                Y += sendY;
                lastX = x;
                lastY = y;
            }
        }

        private static UniversalProfile FromText(string text) => JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;

        private static JObject Settings(UniversalProfile model, UniversalInputId stick) => (JObject)JsmMergeTestKit.PayloadOf(model, stick)["Settings"];

        private static (int X, int Y) Run(JsmStickModeRig rig, Reference reference, bool left, double radius, IEnumerable<(double X, double Y)> stream)
        {
            foreach ((double x, double y) in stream)
            {
                if (left) rig.Poll(leftX: x, leftY: y); else rig.Poll(rightX: x, rightY: y);
                reference.Poll(x, y, radius);
                Assert.AreEqual((reference.X, reference.Y), (rig.Output.X, rig.Output.Y), "poll at (" + x + ", " + y + ")");
            }

            return (rig.Output.X, rig.Output.Y);
        }

        private static IEnumerable<(double, double)> Line(double fromX, double fromY, double toX, double toY, int steps)
        {
            for (int i = 1; i <= steps; i++)
            {
                double t = i / (double)steps;
                yield return (fromX + (toX - fromX) * t, fromY + (toY - fromY) * t);
            }
        }

        // ---- runtime -------------------------------------------------------------------------------------------

        [TestMethod]
        public void Runtime_OutAndBack_MovesTheCursorOutAndBackAgain()
        {
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("RIGHT_STICK_MODE = MOUSE_AREA\r\n")))
            {
                Reference reference = new Reference();
                (int x, int y) = Run(rig, reference, false, 128, Line(0, 0, 1, 0, 37));
                Assert.AreEqual(128, x, "centre to the right edge is MOUSE_RING_RADIUS pixels");
                Assert.AreEqual(0, y);

                // Held still: nothing moves.
                Assert.AreEqual((128, 0), Run(rig, reference, false, 128, Enumerable.Repeat((1.0, 0.0), 20)));

                // Back to the centre: back where it started.
                Assert.AreEqual((0, 0), Run(rig, reference, false, 128, Line(1, 0, 0, 0, 23)));
            }
        }

        [TestMethod]
        public void Runtime_Directions_LeftStick_AndSmallSteps()
        {
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("LEFT_STICK_MODE = MOUSE_AREA\r\nMOUSE_RING_RADIUS = 300\r\n")))
            {
                Reference reference = new Reference();
                Run(rig, reference, true, 300, Line(0, 0, 0, 1, 10));
                Assert.IsTrue(rig.Output.X == 0 && rig.Output.Y <= -299, "up moves the cursor up (negative y), 300 pixels less what the float steps leave");
                Run(rig, reference, true, 300, Line(0, 1, -0.6, -0.6, 17));
                Run(rig, reference, true, 300, Line(-0.6, -0.6, 0.01, 0.003, 50));

                // No dead zone: a tiny movement near the centre still moves the cursor.
                Run(rig, reference, true, 300, Line(0.01, 0.003, 0.04, 0.003, 30));
                Assert.AreEqual(reference.X, rig.Output.X);
            }
        }

        [TestMethod]
        public void Runtime_FractionsOfAPixelAreCarried()
        {
            // 0.03 pixels a poll: no single poll moves the cursor, a hundred of them move it.
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("RIGHT_STICK_MODE = MOUSE_AREA\r\nMOUSE_RING_RADIUS = 3\r\n")))
            {
                Reference reference = new Reference();
                (int x, _) = Run(rig, reference, false, 3, Line(0, 0, 1, 0, 100));
                Assert.IsTrue(x >= 2, "the fractions add up to whole pixels");
            }
        }

        [TestMethod]
        public void Runtime_TurningTheModeOn_DoesNotJumpTheCursor()
        {
            // JoyShockMapper's previous position is the physical stick's last poll in any mode (main.cpp 868-881):
            // a Mouse Area that starts with the stick already pushed moves nothing until the stick moves.
            TestMapper mapper = new TestMapper();
            StickMouseArea area = new StickMouseArea(mapper.KnownStickDefinitions["Stick"]);
            mapper.PreviousStickAxes = (24000, -12000);
            area.Prepare(mapper, 24000, -12000);
            Assert.IsFalse(area.active, "no movement on the first poll of a held stick");

            mapper.PreviousStickAxes = (24000, -12000);
            area.Prepare(mapper, 27000, -12000);
            Assert.IsTrue(area.active, "it moves once the stick does");
        }

        [TestMethod]
        public void Runtime_AddsToOtherMouseSources_AndARingDoesNotStopIt()
        {
            // AIM on the right stick and MOUSE_AREA on the left: the two add up.
            using (JsmStickModeRig both = new JsmStickModeRig(FromText("LEFT_STICK_MODE = MOUSE_AREA\r\nRIGHT_STICK_MODE = AIM\r\n")))
            using (JsmStickModeRig aimOnly = new JsmStickModeRig(FromText("RIGHT_STICK_MODE = AIM\r\n")))
            {
                Reference reference = new Reference();
                foreach ((double x, double y) in Line(0, 0, 1, 0, 40))
                {
                    both.Poll(leftX: x, leftY: y, rightX: 1.0);
                    aimOnly.Poll(rightX: 1.0);
                    reference.Poll(x, y, 128);
                }

                Assert.AreEqual(aimOnly.Output.X + reference.X, both.Output.X, 1, "the Mouse Area adds to the Joystick Mouse (within the one count the shared remainder can move)");
            }

            // A Mouse Ring locks the gyro and aim movement, not MOUSE_AREA (it calls moveMouse directly).
            using (JsmStickModeRig.OneMonitor())
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("LEFT_STICK_MODE = MOUSE_RING\r\nRIGHT_STICK_MODE = MOUSE_AREA\r\n")))
            {
                foreach ((double x, double y) in Line(0, 0, 1, 0, 20)) rig.Poll(leftX: 1.0, rightX: x, rightY: y);
                Assert.AreEqual(128, rig.Output.X);
                Assert.IsTrue(rig.Output.Absolute.Count > 0);
            }
        }

        [TestMethod]
        public void Runtime_TwoAreasAndAHybridStick_AllAddUp()
        {
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("LEFT_STICK_MODE = MOUSE_AREA\r\nRIGHT_STICK_MODE = MOUSE_AREA\r\n")))
            {
                foreach ((double x, double y) in Line(0, 0, 1, 0, 10)) rig.Poll(leftX: x, rightX: -x);
                Assert.AreEqual(0, rig.Output.X, "opposite movements cancel");
                foreach ((double x, double y) in Line(0, 0, 0.5, 0, 10)) rig.Poll(leftX: 1, leftY: x, rightX: -1, rightY: x);
                Assert.AreEqual(-128, rig.Output.Y, "both sticks up half way: 64 pixels each");
            }
        }

        // ---- reading and generation --------------------------------------------------------------------------

        private static string Lines(UniversalProfile model)
        {
            return string.Join(" | ", JsmProjectionRegistry.Default.Entries.Where(entry => entry.Section == JsmProjectionSection.Sticks)
                .Select(entry => JsmProjectionRegistry.SafeRead(entry, model, new JsmProjectionContext(model)))
                .Where(read => read.Kind == JsmReadKind.Exact).SelectMany(read => read.Lines).Select(line => line.ToString()));
        }

        private static UniversalProfile WithArea(double radius, UniversalInputId stick = UniversalInputId.RightStick, UniversalProfile model = null)
        {
            JObject payload = JsmStickProjection.BaselinePayload(JsmStickProjection.MouseArea);
            payload["Settings"]["RadiusPixels"] = radius;
            return JsmStickKit.WithAction(model ?? JsmMergeTestKit.Baseline(), stick, payload);
        }

        private static JsmProjectionRead ModeRead(UniversalProfile model, string name = "RIGHT_STICK_MODE")
        {
            JsmProjectionEntry entry = JsmProjectionRegistry.Default.Entries.Single(e => e.Name == name);
            return JsmProjectionRegistry.SafeRead(entry, model, new JsmProjectionContext(model));
        }

        [TestMethod]
        public void Read_TheAreaAndItsRadius()
        {
            Assert.AreEqual("RIGHT_STICK_MODE = MOUSE_AREA", Lines(WithArea(128)));
            Assert.AreEqual("RIGHT_STICK_MODE = MOUSE_AREA | MOUSE_RING_RADIUS = 300", Lines(WithArea(300)));

            Assert.AreEqual(JsmReadKind.UiOnly, ModeRead(WithArea(100.5)).Kind, "a fraction of a pixel");
            JsmProjectionRead read = ModeRead(WithArea(2000));
            Assert.AreEqual(JsmReadKind.UiOnly, read.Kind);
            StringAssert.Contains(read.Reasons.Single().ToString(), "larger than the screen height 1080");

            // With a Mouse Ring on the other stick, its height is the limit, and the two share the radius.
            JObject ring = JsmStickProjection.BaselinePayload(JsmStickProjection.MouseRing);
            ring["Settings"]["ScreenResolutionY"] = 2160.0;
            ring["Settings"]["RadiusPixels"] = 2000.0;
            UniversalProfile model = JsmStickKit.WithAction(WithArea(2000), UniversalInputId.LeftStick, ring);
            Assert.AreEqual("LEFT_STICK_MODE = MOUSE_RING | RIGHT_STICK_MODE = MOUSE_AREA | SCREEN_RESOLUTION_Y = 2160 | MOUSE_RING_RADIUS = 2e3", Lines(model));
            ring["Settings"]["RadiusPixels"] = 1000.0;
            model = JsmStickKit.WithAction(WithArea(2000), UniversalInputId.LeftStick, ring);
            StringAssert.Contains(ModeRead(model).Reasons.Single().ToString(), "MOUSE_RING_RADIUS (2e3) differs from the left stick's (1e3)");
        }

        [TestMethod]
        public void Read_TheAbsoluteMouseIsNotMouseArea()
        {
            JObject absolute = new JObject { ["Id"] = 0, ["ActionMode"] = "StickAbsMouseAction", ["Settings"] = new JObject() };
            JsmProjectionRead read = ModeRead(JsmStickKit.WithAction(JsmMergeTestKit.Baseline(), UniversalInputId.RightStick, absolute));
            Assert.AreEqual(JsmReadKind.UiOnly, read.Kind);
            StringAssert.Contains(read.Reasons.Single().ToString(), "Absolute Mouse");
        }

        // ---- Apply, sync, saving --------------------------------------------------------------------------------

        [TestMethod]
        public void Apply_SetsUpTheArea_RoundTrips_AndRemovedLinesReset()
        {
            const string text = "# area\r\nLEFT_STICK_MODE = MOUSE_AREA # wheel\r\nMOUSE_RING_RADIUS = 300\r\nE = A\r\n";
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text);
            Assert.AreEqual(JsmStickProjection.AreaType, (string)JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.LeftStick)["ActionMode"]);
            Assert.AreEqual(300.0, (double)Settings(result.Model, UniversalInputId.LeftStick)["RadiusPixels"]);
            Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.Created).Any(entry => entry.Detail.Contains("Mouse Area")), result.Report.Render());

            JsmExportTestKit.RoundTrip trip = JsmExportTestKit.Check(result.Model);
            Assert.IsNull(trip.Problem, trip.Text);
            UniversalProfile again = JsmMergeTestKit.Merge(result.Model, trip.Text).Model;
            Assert.IsTrue(JsmSessionTestKit.Equivalent(result.Model, again));

            JsmMergeResult removed = JsmMergeTestKit.Merge(result.Model, "LEFT_STICK_MODE = MOUSE_AREA\r\n");
            Assert.AreEqual(128.0, (double)Settings(removed.Model, UniversalInputId.LeftStick)["RadiusPixels"]);
            removed = JsmMergeTestKit.Merge(result.Model, "E = A\r\n");
            Assert.AreEqual(JsmStickProjection.PadType, (string)JsmMergeTestKit.PayloadOf(removed.Model, UniversalInputId.LeftStick)["ActionMode"]);

            // A UI change of the radius patches its line only.
            UniversalProfile after = result.Model.Clone();
            Settings(after, UniversalInputId.LeftStick)["RadiusPixels"] = 400.0;
            JsmPatchSet patch = JsmLinePatcher.Patch(JsmDocument.Parse(text, JsmCommandTable.Default), result.Model, after);
            Assert.AreEqual(text.Replace("= 300", "= 400"), patch.Document.Text);
        }

        [TestMethod]
        public void Apply_AnAbsoluteMouseStick_IsReplacedOnlyWithConfirmation()
        {
            // The app's Absolute Mouse with a box of its own: switching it to MOUSE_AREA loses that, so the editor asks.
            JObject absolute = new JObject
            {
                ["Id"] = 0,
                ["ActionMode"] = "StickAbsMouseAction",
                ["Settings"] = new JObject { ["BoxWidth"] = 0.5 },
            };
            UniversalProfile model = JsmStickKit.WithAction(JsmMergeTestKit.Baseline(), UniversalInputId.RightStick, absolute);
            JsmMergeResult result = JsmMergeTestKit.Merge(model, "RIGHT_STICK_MODE = MOUSE_AREA\r\n");
            Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.ReplacedUiOnly).Any(), result.Report.Render());
            Assert.AreEqual(JsmStickProjection.AreaType, (string)JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.RightStick)["ActionMode"]);
        }

        [TestMethod]
        public void Save_TheMapperKeepsTheRadius()
        {
            UniversalProfile model = FromText("RIGHT_STICK_MODE = MOUSE_AREA\r\nMOUSE_RING_RADIUS = 250\r\n");
            using (JsmStickModeRig rig = new JsmStickModeRig(model))
            {
                Assert.AreEqual(250.0, ((StickMouseArea)rig.Action(UniversalInputId.RightStick)).RadiusPixels);
                UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(rig.Mapper, rig.Mapper.ActionProfile, model);
                Assert.AreEqual(250.0, (double)Settings(saved, UniversalInputId.RightStick)["RadiusPixels"]);
                Assert.AreEqual(Lines(model), Lines(saved));
            }
        }
    }
}

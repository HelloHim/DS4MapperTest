using DS4MapperTest;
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
    // SCROLL_WHEEL with SCROLL_SENS and the LLEFT/LRIGHT (RLEFT/RRIGHT) bindings: the real mapper against a port of
    // JoyShockMapper's ScrollAxis, and the text.
    [TestClass]
    public class JsmStickScrollTests
    {
        // JoyShockMapper bb69784, ported from JoyShock.cpp processDeadZones (769-793) and the SCROLL_WHEEL branch
        // (1138-1158), Stick.cpp ScrollAxis::processScroll and reset, and main.cpp 870-884 (lastX is the raw last poll).
        // Records the press and release of the negative (left) and positive (right) buttons.
        private sealed class ScrollReference
        {
            public float Inner = 0.15f, Outer = 0.1f, Sens = 30f;
            private float rawLastX, rawLastY, leftovers;
            private int pressed; // 0 none, -1 left (negative), 1 right (positive)
            private double clockMs, pressedAtMs;
            public List<string> Events { get; } = new List<string>();

            private void Dead(ref float x, ref float y)
            {
                float outer = 1f - Outer;
                float length = MathF.Sqrt(x * x + y * y);
                if (length <= Inner) { x = 0f; y = 0f; return; }
                if (length >= outer) { x /= length; y /= length; return; }
                float rescale = (length - Inner) / (outer - Inner) / length;
                x *= rescale;
                y *= rescale;
            }

            private void Press(int button)
            {
                if (pressed == button) return;
                Release();
                pressed = button;
                pressedAtMs = clockMs;
                Events.Add(button < 0 ? "left down" : "right down");
            }

            private void Release()
            {
                if (pressed == 0) return;
                Events.Add(pressed < 0 ? "left up" : "right up");
                pressed = 0;
            }

            public void Poll(float stickX, float stickY, double dtMs)
            {
                clockMs += dtMs;
                float x = stickX, y = stickY, lastX = rawLastX, lastY = rawLastY;
                Dead(ref lastX, ref lastY);
                Dead(ref x, ref y);
                if (x == 0 && y == 0)
                {
                    leftovers = 0;
                    Release();
                }
                else if (lastX != 0 && lastY != 0)
                {
                    float lastAngle = MathF.Atan2(lastY, lastX) / MathF.PI * 180f;
                    float angle = MathF.Atan2(y, x) / MathF.PI * 180f;
                    if (((lastAngle > 0) ^ (angle > 0)) && MathF.Abs(angle - lastAngle) > 270f)
                    {
                        lastAngle = lastAngle > 0 ? lastAngle - 360f : lastAngle + 360f;
                    }

                    ProcessScroll(angle - lastAngle);
                }

                rawLastX = stickX;
                rawLastY = stickY;
            }

            private void ProcessScroll(float distance)
            {
                leftovers += distance;
                if (pressed != 0)
                {
                    if (clockMs - pressedAtMs < 40.0) return;
                    Release();
                }
                else if (MathF.Abs(leftovers) > Sens)
                {
                    Press(leftovers > 0 ? -1 : 1);
                    leftovers = leftovers > 0 ? leftovers - Sens : leftovers + Sens;
                }
            }
        }

        private const uint KeyA = 0x41, KeyB = 0x42;

        private static UniversalProfile FromText(string text) => JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;

        private static float Quantise(double value) => (float)(Math.Round(value * 30000.0) / 30000.0);

        private static IEnumerable<(double, double)> Arc(double fromDegrees, double toDegrees, int polls, double radius = 1.0)
        {
            for (int i = 1; i <= polls; i++)
            {
                double a = (fromDegrees + (toDegrees - fromDegrees) * i / polls) * Math.PI / 180.0;
                yield return (radius * Math.Cos(a), radius * Math.Sin(a));
            }
        }

        private static IEnumerable<(double, double)> Hold(double x, double y, int polls) => Enumerable.Repeat((x, y), polls);

        // The app's key presses as the reference's events (A is the left binding, B the right).
        private static List<string> AppEvents(JsmStickModeRig rig) => rig.Output.Events
            .Where(e => e == "down " + KeyA || e == "up " + KeyA || e == "down " + KeyB || e == "up " + KeyB)
            .Select(e => (e.EndsWith(" " + KeyA) ? "left " : "right ") + (e.StartsWith("down") ? "down" : "up")).ToList();

        private static void AssertSameEvents(string text, bool left, IEnumerable<(double, double)> polls, Action<ScrollReference> configure = null, int rate = 1000)
        {
            ScrollReference reference = new ScrollReference();
            configure?.Invoke(reference);
            double dtMs = 1000.0 / rate;
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText(text), rate))
            {
                reference.Poll(0f, 0f, dtMs);
                int poll = 0;
                foreach ((double x, double y) in polls)
                {
                    if (left) rig.Poll(leftX: x, leftY: y); else rig.Poll(rightX: x, rightY: y);
                    reference.Poll(Quantise(x), Quantise(y), dtMs);
                    poll++;
                    CollectionAssert.AreEqual(reference.Events, AppEvents(rig), "poll " + poll + ": app [" + string.Join(", ", AppEvents(rig)) +
                        "], JoyShockMapper [" + string.Join(", ", reference.Events) + "]");
                }

                // Back to the centre: nothing is left held.
                if (left) rig.Poll(); else rig.Poll();
                reference.Poll(0f, 0f, dtMs);
                CollectionAssert.AreEqual(reference.Events, AppEvents(rig));
                Assert.AreEqual(0, rig.Output.KeysDown.Count, "no key is left held");
            }
        }

        private const string RightKeys = "RIGHT_STICK_MODE = SCROLL_WHEEL\r\nRLEFT = A\r\nRRIGHT = B\r\n";
        private const string LeftKeys = "LEFT_STICK_MODE = SCROLL_WHEEL\r\nLLEFT = A\r\nLRIGHT = B\r\n";

        // ---- runtime -------------------------------------------------------------------------------------------

        [TestMethod]
        public void Runtime_KnownTurns_PulseAsJoyShockMapper()
        {
            // A slow counter-clockwise turn (left) and a clockwise one (right), on both sticks.
            AssertSameEvents(RightKeys, false, Arc(10, 370, 360));
            AssertSameEvents(RightKeys, false, Arc(10, -350, 360));
            AssertSameEvents(LeftKeys, true, Arc(-80, 280, 720));

            // Turns of 25 degrees: no pulse; then 10 more: one.
            AssertSameEvents(RightKeys, false, Arc(10, 35, 25).Concat(Hold(Math.Cos(35 * Math.PI / 180), Math.Sin(35 * Math.PI / 180), 50)));
            AssertSameEvents(RightKeys, false, Arc(10, 35, 25).Concat(Arc(35, 45, 10)).Concat(Hold(Math.Cos(Math.PI / 4), Math.Sin(Math.PI / 4), 60)));
        }

        [TestMethod]
        public void Runtime_WraparoundReversalFastSpinsAndTheDeadZone()
        {
            // Across +-180 degrees both ways.
            AssertSameEvents(RightKeys, false, Arc(150, 230, 80).Concat(Arc(230, 130, 100)));

            // A reversal: 50 degrees one way, then back 100.
            AssertSameEvents(RightKeys, false, Arc(20, 70, 50).Concat(Arc(70, -30, 100)));

            // A fast spin: 30 degrees a poll; one pulse at a time, each held 40 ms.
            AssertSameEvents(RightKeys, false, Arc(5, 5 + 30 * 120, 120));

            // Out of the dead zone and back in mid pulse, then a new start somewhere else: no pulse from the jump.
            AssertSameEvents(RightKeys, false, Arc(20, 70, 50).Concat(Hold(0.1, 0.0, 5)).Concat(Arc(200, 210, 10)).Concat(Arc(210, 260, 50)));

            // A small circle inside the dead zone does nothing; just outside it, the angle counts.
            AssertSameEvents(RightKeys, false, Arc(10, 370, 200, 0.14).Concat(Arc(10, 370, 200, 0.2)));

            // At 125 Hz.
            AssertSameEvents(RightKeys, false, Arc(10, 370, 90), rate: 125);
        }

        [TestMethod]
        public void Runtime_ScrollSens_IsDegreesPerPulse()
        {
            string text = RightKeys + "SCROLL_SENS = 90\r\n";
            AssertSameEvents(text, false, Arc(10, 370, 360), r => r.Sens = 90f);
            // One rig at a time: test builds keep pressed keys in one shared table.
            int Pulses(string script)
            {
                using (JsmStickModeRig rig = new JsmStickModeRig(FromText(script)))
                {
                    foreach ((double x, double y) in Arc(10, 370, 2000)) rig.Poll(rightX: x, rightY: y);
                    return AppEvents(rig).Count(e => e == "left down");
                }
            }

            {
                int finePulses = Pulses(RightKeys + "SCROLL_SENS = 15\r\n"), coarsePulses = Pulses(text);
                // A pulse needs strictly more than SCROLL_SENS (Stick.cpp: fabsf(_leftovers) > sens), and the first poll, from the centre,
                // adds nothing: a turn of just under 360 degrees.
                Assert.AreEqual(23, finePulses, "a slow full turn at 15 degrees a pulse");
                Assert.AreEqual(3, coarsePulses, "and at 90 degrees a pulse: a larger value gives fewer pulses");
            }
        }

        [TestMethod]
        public void Runtime_WheelBindings_ScrollOneStepAPulse()
        {
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText("RIGHT_STICK_MODE = SCROLL_WHEEL\r\nRLEFT = SCROLLUP\r\nRRIGHT = SCROLLDOWN\r\n")))
            {
                foreach ((double x, double y) in Arc(10, 370, 2000)) rig.Poll(rightX: x, rightY: y);
                List<string> wheel = rig.Output.Events.Where(e => e.StartsWith("wheel")).ToList();
                Assert.AreEqual(11, wheel.Count, "a slow counter-clockwise turn of just under 360 degrees: eleven pulses of more than 30 degrees");
                Assert.IsTrue(rig.Output.WheelVertical > 0, "counter-clockwise is the left binding, scrolling up");

                int before = rig.Output.Events.Count;
                foreach ((double x, double y) in Arc(370, 10, 2000)) rig.Poll(rightX: x, rightY: y);
                List<string> back = rig.Output.Events.Skip(before).Where(e => e.StartsWith("wheel")).ToList();
                Assert.IsTrue(back.Count >= 10 && back.All(e => e.StartsWith("wheel -")), "clockwise is the right binding, scrolling down: " + string.Join(", ", back));
            }
        }

        [TestMethod]
        public void Runtime_ReleasingTheActionMidPulse_ReleasesTheKey()
        {
            using (JsmStickModeRig rig = new JsmStickModeRig(FromText(RightKeys)))
            {
                foreach ((double x, double y) in Arc(10, 45, 35)) rig.Poll(rightX: x, rightY: y);
                Assert.IsTrue(rig.Output.KeysDown.Contains(KeyA), "a pulse is held");
                rig.Action(UniversalInputId.RightStick).Release(rig.Mapper);
                rig.Mapper.ProcessSyncEvents();
                rig.RecordKeys();
                Assert.IsFalse(rig.Output.KeysDown.Contains(KeyA), "a layer, mode or profile change releases it");
            }
        }

        [TestMethod]
        public void Runtime_TheAppsTicksAreUnchanged()
        {
            // The app's own Circular (ticks): every 30 degrees, several at once when fast; not JoyShockMapper's pulses.
            StickCircular ticks = new StickCircular();
            Assert.AreEqual(StickCircular.CircularOutputMode.Ticks, ticks.OutputMode);
            Assert.AreEqual(StickCircular.DEFAULT_DEADZONE, ticks.DeadMod.DeadZone);
        }

        // ---- reading and generation --------------------------------------------------------------------------

        private static string Lines(UniversalProfile model)
        {
            string sticks = string.Join(" | ", JsmProjectionRegistry.Default.Entries.Where(entry => entry.Section == JsmProjectionSection.Sticks)
                .Select(entry => JsmProjectionRegistry.SafeRead(entry, model, new JsmProjectionContext(model)))
                .Where(read => read.Kind == JsmReadKind.Exact).SelectMany(read => read.Lines).Select(line => line.ToString()));
            return sticks;
        }

        private static JsmProjectionRead ModeRead(UniversalProfile model)
        {
            JsmProjectionEntry entry = JsmProjectionRegistry.Default.Entries.Single(e => e.Name == "RIGHT_STICK_MODE");
            return JsmProjectionRegistry.SafeRead(entry, model, new JsmProjectionContext(model));
        }

        [TestMethod]
        public void Read_AndGenerate_TheModeTheSensAndTheBindings()
        {
            UniversalProfile model = FromText(RightKeys + "SCROLL_SENS = 45\r\nRIGHT_STICK_DEADZONE_INNER = 0.3\r\n");
            Assert.AreEqual("RIGHT_STICK_MODE = SCROLL_WHEEL | RIGHT_STICK_DEADZONE_INNER = 0.3 | SCROLL_SENS = 45", Lines(model));
            JsmExportTestKit.RoundTrip trip = JsmExportTestKit.Check(model);
            Assert.IsNull(trip.Problem, trip.Text);
            StringAssert.Contains(trip.Text, "RLEFT = A");
            StringAssert.Contains(trip.Text, "RRIGHT = B");
            UniversalProfile again = JsmMergeTestKit.Merge(model, trip.Text).Model;
            Assert.IsTrue(JsmSessionTestKit.Equivalent(model, again), "a second Apply changes nothing");

            JObject payload = JsmMergeTestKit.PayloadOf(model, UniversalInputId.RightStick);
            Assert.AreEqual("JsmPulses", (string)payload["Settings"]["OutputMode"]);
            Assert.AreEqual(1, ((JArray)payload["CounterClockwise"]["Functions"]).Count, "RLEFT is the counter-clockwise binding");
            Assert.AreEqual(1, ((JArray)payload["Clockwise"]["Functions"]).Count, "RRIGHT is the clockwise binding");
        }

        [TestMethod]
        public void Read_TheAppsTicks_AreUiOnly_AndASensPairUsesItsFirstValue()
        {
            JObject ticks = JsmStickProjection.BaselinePayload(JsmStickProjection.ScrollWheel);
            ticks["Settings"]["OutputMode"] = "Ticks";
            JsmProjectionRead read = ModeRead(JsmStickKit.WithAction(JsmMergeTestKit.Baseline(), UniversalInputId.RightStick, ticks));
            Assert.AreEqual(JsmReadKind.UiOnly, read.Kind);
            StringAssert.Contains(read.Reasons.Single().ToString(), "ticks");

            // JoyShockMapper's sticks read only SCROLL_SENS's first value.
            UniversalProfile model = FromText("RIGHT_STICK_MODE = SCROLL_WHEEL\r\nSCROLL_SENS = 20 50\r\n");
            Assert.AreEqual(20.0, (double)JsmMergeTestKit.PayloadOf(model, UniversalInputId.RightStick)["Settings"]["DegreesPerPulse"]);
        }

        // ---- Apply, sync, saving --------------------------------------------------------------------------------

        [TestMethod]
        public void Apply_UpAndDownAreInert_RemovedLinesReset_AndInvalidSensIsReported()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), RightKeys + "RUP = W\r\nSCROLL_SENS = 0\r\n");
            Assert.IsNotNull(result.Model.ProfileSettings["DormantStickDirections"]["RightStick"]["Up"], "RUP does nothing while scrolling, and is kept aside");
            Assert.IsFalse(result.Report.Of(JsmMergeEntryKind.NotMerged).Any(entry => entry.Subject == "RLEFT"), result.Report.Render());
            Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.NotMerged).Any(entry => entry.Subject == "SCROLL_SENS"), result.Report.Render());
            Assert.AreEqual(30.0, (double)JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.RightStick)["Settings"]["DegreesPerPulse"]);

            IReadOnlyList<JsmDiagnostic> diagnostics = DS4MapperTest.Jsm.Interpretation.JsmInterpreter.Run(
                JsmDocument.Parse(RightKeys + "RUP = W\r\n", JsmCommandTable.Default), null, null).Diagnostics;
            Assert.AreEqual(1, diagnostics.Count(d => d.Code == JsmDiagnosticCodes.Inert), "RUP is inert, RLEFT and RRIGHT are not");

            // The RLEFT line is gone: its binding goes with it.
            UniversalProfile removed = JsmMergeTestKit.Merge(result.Model, "RIGHT_STICK_MODE = SCROLL_WHEEL\r\nRRIGHT = B\r\n").Model;
            JObject payload = JsmMergeTestKit.PayloadOf(removed, UniversalInputId.RightStick);
            Assert.AreEqual(0, ((JArray)payload["CounterClockwise"]?["Functions"] ?? new JArray()).Count);
            Assert.AreEqual(1, ((JArray)payload["Clockwise"]["Functions"]).Count);

            // The mode line is gone: NO_MOUSE.
            removed = JsmMergeTestKit.Merge(result.Model, "E = A\r\n").Model;
            Assert.AreEqual(JsmStickProjection.PadType, (string)JsmMergeTestKit.PayloadOf(removed, UniversalInputId.RightStick)["ActionMode"]);
        }

        [TestMethod]
        public void Apply_ACircularInTicks_IsReplacedOnlyWhenTheTextStatesTheMode_WithConfirmation()
        {
            UniversalProfile model = JsmMergeTestKit.Baseline();
            JObject ticks = JsmStickProjection.BaselinePayload(JsmStickProjection.ScrollWheel);
            ticks["Settings"]["OutputMode"] = "Ticks";
            ticks["Settings"]["Sensitivity"] = 2.0;
            model = JsmStickKit.WithAction(model, UniversalInputId.RightStick, ticks);

            JsmMergeResult result = JsmMergeTestKit.Merge(model, "SCROLL_SENS = 45\r\n");
            Assert.AreEqual("Ticks", (string)JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.RightStick)["Settings"]["OutputMode"], "left as it is");

            result = JsmMergeTestKit.Merge(model, "RIGHT_STICK_MODE = SCROLL_WHEEL\r\nSCROLL_SENS = 45\r\n");
            Assert.IsTrue(result.Report.Of(JsmMergeEntryKind.ReplacedUiOnly).Any(entry => entry.Detail.Contains("ticks")), result.Report.Render());
            Assert.AreEqual("JsmPulses", (string)JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.RightStick)["Settings"]["OutputMode"]);
        }

        [TestMethod]
        public void Sync_UiEditsReachTheText()
        {
            const string text = "RIGHT_STICK_MODE = SCROLL_WHEEL # wheel\r\nSCROLL_SENS = 30 # per pulse\r\nRLEFT = A\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = before.Clone();
            JsmMergeTestKit.PayloadOf(after, UniversalInputId.RightStick)["Settings"]["DegreesPerPulse"] = 60.0;
            JsmPatchSet patch = JsmLinePatcher.Patch(JsmDocument.Parse(text, JsmCommandTable.Default), before, after);
            Assert.AreEqual(text.Replace("= 30 #", "= 60 #"), patch.Document.Text);
        }

        [TestMethod]
        public void Save_TheMapperKeepsThePulseSettingsAndBindings()
        {
            UniversalProfile model = FromText(RightKeys + "SCROLL_SENS = 45\r\n");
            using (JsmStickModeRig rig = new JsmStickModeRig(model))
            {
                StickCircular circular = (StickCircular)rig.Action(UniversalInputId.RightStick);
                Assert.AreEqual(StickCircular.CircularOutputMode.JsmPulses, circular.OutputMode);
                Assert.AreEqual(45.0, circular.DegreesPerPulse);
                Assert.AreEqual(0.15, circular.DeadMod.DeadZone);
                UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(rig.Mapper, rig.Mapper.ActionProfile, model);
                Assert.AreEqual(Lines(model), Lines(saved));
                StringAssert.Contains(JsmExportTestKit.Check(saved).Text, "RLEFT = A");
            }
        }
    }
}

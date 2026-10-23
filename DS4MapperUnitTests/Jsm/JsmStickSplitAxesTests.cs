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
    // Split Axes and the Diagonal Range are the app's own stick settings (JSM_PLAN.md G19, G24). The text
    // never reads or writes them. STICK_DEADZONE_INNER is the action's DeadZone either way; while Split
    // Axes gives the stick sizes of its own, the line is kept but not active, and the line says so.
    [TestClass]
    public class JsmStickSplitAxesTests
    {
        private const string Dormant = JsmDiagnosticCodes.DormantDeadZone;

        private static UniversalProfile With(JObject right, JObject left = null)
        {
            UniversalProfile model = JsmMergeTestKit.Baseline();
            if (right != null) model = JsmStickKit.WithAction(model, UniversalInputId.RightStick, right);
            if (left != null) model = JsmStickKit.WithAction(model, UniversalInputId.LeftStick, left);
            return model;
        }

        private static JObject Payload(string mode, Action<JObject> change = null)
        {
            JObject payload = JsmStickProjection.BaselinePayload(mode);
            change?.Invoke((JObject)payload["Settings"]);
            return payload;
        }

        private static JObject Aim(Action<JObject> change = null) => Payload(JsmStickProjection.Aim, change);

        private static JObject Pad(Action<JObject> change = null) => Payload(JsmStickProjection.NoMouse, change);

        private static Action<JObject> Split(double deadZone, double x, double y) => s =>
        {
            s["DeadZone"] = deadZone;
            s["SeparateAxisDeadZones"] = true;
            s["DeadZoneX"] = x;
            s["DeadZoneY"] = y;
        };

        private static string Lines(UniversalProfile model)
        {
            return string.Join(" | ", JsmProjectionRegistry.Default.Entries.Where(entry => entry.Section == JsmProjectionSection.Sticks)
                .Select(entry => JsmProjectionRegistry.SafeRead(entry, model, new JsmProjectionContext(model)))
                .Where(read => read.Kind == JsmReadKind.Exact).SelectMany(read => read.Lines).Select(line => line.ToString()));
        }

        private static JObject Settings(UniversalProfile model, UniversalInputId stick) =>
            (JObject)JsmMergeTestKit.PayloadOf(model, stick)["Settings"];

        private static string Message(JsmDiagnostic diagnostic) => JsmEditorText.Message(new JsmDiagnosticRow(diagnostic));

        private static string LeftMessage => JsmStickProjection.DormantMessage(new[] { JsmStick.Left });

        // ---- reading -------------------------------------------------------------------------------

        [TestMethod]
        public void SplitAxes_NeverStopsTheTextDescribingTheStick()
        {
            foreach ((double x, double y) in new[] { (0.1, 0.3), (0.2, 0.2), (0.3, 0.3), (0.0, 0.5) })
            {
                UniversalProfile model = With(Aim(Split(0.2, x, y)), Pad(Split(0.25, x, y)));
                Assert.AreEqual("RIGHT_STICK_MODE = AIM | LEFT_STICK_DEADZONE_INNER = 0.25 | RIGHT_STICK_DEADZONE_INNER = 0.2", Lines(model), x + " " + y);
                Assert.IsNull(JsmExportTestKit.Check(model).Problem, x + " " + y);
            }
        }

        // The generation report says when the line is kept but not active; an active split (both sizes equal
        // to the dead zone) is not mentioned.
        [TestMethod]
        public void TheReport_NotesSplitDeadZones_OnlyWhereTheLineIsNotActive()
        {
            JsmGenerationReport report = JsmExporter.Generate(With(Aim(Split(0.2, 0.1, 0.3)), Pad(Split(0.25, 0.25, 0.25)))).Report;
            Assert.IsTrue(report.Succeeded, report.Render());
            JsmUiOnlyItem right = report.UiOnly.Single(item => item.Reason.Contains("Split Axes"));
            Assert.AreEqual("Right stick mode", right.Feature);
            StringAssert.Contains(right.Reason, "the right stick uses separate horizontal and vertical dead zones (0.1 and 0.3)");
            StringAssert.Contains(right.Reason, "STICK_DEADZONE_INNER line is kept for when Split Axes is off");
            Assert.IsTrue(right.AffectsFeelInJsm);
            Assert.IsFalse(JsmEditorText.HasBannedTerm(JsmEditorText.Clean(right.Reason)));
        }

        // ---- the text while Split Axes is on --------------------------------------------------------

        [TestMethod]
        public void ATextValueWhileSplitAxesIsOn_ChangesOnlyTheKeptValue_AndTheLineSaysSo()
        {
            UniversalProfile start = With(null, Pad(Split(0.15, 0.2, 0.4)));
            JsmMergeResult result = JsmMergeTestKit.Merge(start, "LEFT_STICK_DEADZONE_INNER = 0.25");
            JObject settings = Settings(result.Model, UniversalInputId.LeftStick);
            Assert.AreEqual(0.25, (double)settings["DeadZone"]);
            Assert.AreEqual(true, (bool)settings["SeparateAxisDeadZones"]);
            Assert.AreEqual(0.2, (double)settings["DeadZoneX"]);
            Assert.AreEqual(0.4, (double)settings["DeadZoneY"]);

            JsmDiagnostic warning = result.Diagnostics.Single(d => d.Code == Dormant);
            Assert.AreEqual(JsmSeverity.Warning, warning.Severity);
            Assert.AreEqual(1, warning.Line);
            Assert.AreEqual(LeftMessage, Message(warning));
            Assert.AreEqual("Not active right now: the left stick uses separate horizontal and vertical dead zones (Split Axes is on), which takes priority. " +
                "The value is kept and applies again when Split Axes is turned off.", LeftMessage);

            JsmApplySummary summary = new JsmApplySummary(result.Report, result.Diagnostics, null, false);
            Assert.IsTrue(summary.Differences.Any(item => item.StartsWith("Left stick: dead zone saved, but not active while Split Axes is on.", StringComparison.Ordinal)),
                summary.Render());

            // The same value again: still kept and not active, nothing saved, so no summary note.
            JsmMergeResult again = JsmMergeTestKit.Merge(result.Model, "LEFT_STICK_DEADZONE_INNER = 0.25");
            Assert.IsTrue(again.Report.NoChanges, again.Report.Render());
            Assert.AreEqual(1, again.Diagnostics.Count(d => d.Code == Dormant));
            Assert.IsFalse(new JsmApplySummary(again.Report, again.Diagnostics, null, true).Render().Contains("dead zone saved"));
        }

        [TestMethod]
        public void TheRightStickForm_AndAnAimStick_WorkTheSame()
        {
            UniversalProfile start = With(Aim(Split(0.15, 0.05, 0.3)));
            JsmMergeResult result = JsmMergeTestKit.Merge(start, "RIGHT_STICK_MODE = AIM\nRIGHT_STICK_DEADZONE_INNER = 0.2\nRIGHT_STICK_DEADZONE_OUTER = 0.05");
            JObject settings = Settings(result.Model, UniversalInputId.RightStick);
            Assert.AreEqual(0.2, (double)settings["DeadZone"]);
            Assert.AreEqual(JsmStickProjection.OuterEdge(0.05), (double)settings["MaxZone"], "the outer dead zone is not affected");
            Assert.AreEqual(0.05, (double)settings["DeadZoneX"]);
            Assert.AreEqual(0.3, (double)settings["DeadZoneY"]);
            JsmDiagnostic warning = result.Diagnostics.Single(d => d.Code == Dormant);
            Assert.AreEqual(2, warning.Line, "on the inner line, not the outer one");
            Assert.AreEqual(JsmStickProjection.DormantMessage(new[] { JsmStick.Right }), Message(warning));
        }

        // The shared line warns when either stick does not use it, and names that stick (or both).
        [TestMethod]
        public void TheSharedLine_NamesTheSticksThatDoNotUseIt()
        {
            JsmMergeResult one = JsmMergeTestKit.Merge(With(Pad(), Pad(Split(0.15, 0.1, 0.3))), "STICK_DEADZONE_INNER = 0.2");
            Assert.AreEqual(0.2, (double)Settings(one.Model, UniversalInputId.LeftStick)["DeadZone"]);
            Assert.AreEqual(0.2, (double)Settings(one.Model, UniversalInputId.RightStick)["DeadZone"]);
            JsmDiagnostic warning = one.Diagnostics.Single(d => d.Code == Dormant);
            Assert.AreEqual(LeftMessage, Message(warning));

            JsmMergeResult both = JsmMergeTestKit.Merge(With(Pad(Split(0.15, 0.3, 0.1)), Pad(Split(0.15, 0.1, 0.3))), "STICK_DEADZONE_INNER = 0.2");
            Assert.AreEqual("Not active right now: both sticks use separate horizontal and vertical dead zones (Split Axes is on), which takes priority. " +
                "The value is kept and applies again when Split Axes is turned off.", Message(both.Diagnostics.Single(d => d.Code == Dormant)));

            // Both sticks equal: one shared line, written from the kept values.
            UniversalProfile shared = With(Pad(s => s["DeadZone"] = 0.2), Pad(Split(0.2, 0.1, 0.3)));
            Assert.AreEqual("STICK_DEADZONE_INNER = 0.2", Lines(shared));
            Assert.IsNull(JsmExportTestKit.Check(shared).Problem);
        }

        [TestMethod]
        public void NoWarning_WhenTheLineIsActive_OrTheStickTookNoLine()
        {
            // Split Axes off, or on with both sizes equal to the dead zone the line sets.
            Assert.AreEqual(0, JsmMergeTestKit.Merge(With(null, Pad(s => { s["DeadZoneX"] = 0.1; s["DeadZoneY"] = 0.4; })), "LEFT_STICK_DEADZONE_INNER = 0.25")
                .Diagnostics.Count(d => d.Code == Dormant));
            Assert.AreEqual(0, JsmMergeTestKit.Merge(With(null, Pad(Split(0.15, 0.25, 0.25))), "LEFT_STICK_DEADZONE_INNER = 0.25")
                .Diagnostics.Count(d => d.Code == Dormant));

            // No line: nothing to warn about, whatever the stick holds.
            Assert.AreEqual(0, JsmMergeTestKit.Merge(With(null, Pad(Split(0.15, 0.1, 0.4))), "LUP = W").Diagnostics.Count(d => d.Code == Dormant));

            // A stick the text cannot describe and does not change (no mode line) gets the "no effect" warning only.
            JsmMergeResult other = JsmMergeTestKit.Merge(With(Aim(s => { Split(0.15, 0.1, 0.4)(s); s["OutputCurve"] = "Quadratic"; })), "RIGHT_STICK_DEADZONE_INNER = 0.2");
            Assert.AreEqual(0, other.Diagnostics.Count(d => d.Code == Dormant));
            Assert.AreEqual(1, other.Diagnostics.Count(d => d.Code == JsmDiagnosticCodes.Inert));
        }

        // ---- the app's changes and the text ---------------------------------------------------------

        [TestMethod]
        public void TheAppsChanges_OnlyTheDeadZoneWritesALine()
        {
            UniversalProfile start = With(null, Pad(s => s["DeadZone"] = 0.2));
            JsmSessionTestKit.FakeRuntime runtime = new JsmSessionTestKit.FakeRuntime(start);
            JsmProfileSession session = JsmSessionTestKit.Session(start, runtime);
            StringAssert.Contains(session.DraftText, "LEFT_STICK_DEADZONE_INNER = 0.2");

            // Split Axes off: the dead zone is the line.
            runtime.Edit(model => Settings(model, UniversalInputId.LeftStick)["DeadZone"] = 0.3);
            session.SyncWithApp();
            StringAssert.Contains(session.DraftText, "LEFT_STICK_DEADZONE_INNER = 0.3");
            string draft = session.DraftText;

            // Turning Split Axes on and changing the two sizes writes nothing.
            runtime.Edit(model =>
            {
                JObject settings = Settings(model, UniversalInputId.LeftStick);
                settings["SeparateAxisDeadZones"] = true;
                settings["DeadZoneX"] = 0.1;
                settings["DeadZoneY"] = 0.45;
            });
            session.SyncWithApp();
            Assert.AreEqual(draft, session.DraftText);
            runtime.Edit(model => Settings(model, UniversalInputId.LeftStick)["DeadZoneX"] = 0.2);
            session.SyncWithApp();
            Assert.AreEqual(draft, session.DraftText);

            // The dead zone itself still does, Split Axes on or off.
            runtime.Edit(model => Settings(model, UniversalInputId.LeftStick)["DeadZone"] = 0.35);
            session.SyncWithApp();
            StringAssert.Contains(session.DraftText, "LEFT_STICK_DEADZONE_INNER = 0.35");
        }

        // An Apply of the whole text, unrelated lines changed, leaves Split Axes and its sizes as they are.
        [TestMethod]
        public void AnUnrelatedApply_LeavesSplitAxesAlone()
        {
            UniversalProfile start = With(Aim(Split(0.2, 0.1, 0.3)), Pad(Split(0.25, 0.4, 0.05)));
            JsmSessionTestKit.FakeRuntime runtime = new JsmSessionTestKit.FakeRuntime(start);
            JsmProfileSession session = JsmSessionTestKit.Session(start, runtime);
            session.SetDraft(session.DraftText + "STICK_SENS = 400\r\nLUP = W\r\n");
            JsmApplyOutcome applied = session.Apply();
            Assert.AreEqual(JsmApplyStatus.Applied, applied.Status, applied.Message);
            foreach ((UniversalInputId stick, double deadZone, double x, double y) in new[]
            {
                (UniversalInputId.RightStick, 0.2, 0.1, 0.3), (UniversalInputId.LeftStick, 0.25, 0.4, 0.05),
            })
            {
                JObject settings = Settings(runtime.Running, stick);
                Assert.AreEqual(true, (bool)settings["SeparateAxisDeadZones"], stick.ToString());
                Assert.AreEqual(deadZone, (double)settings["DeadZone"], stick.ToString());
                Assert.AreEqual(x, (double)settings["DeadZoneX"], stick.ToString());
                Assert.AreEqual(y, (double)settings["DeadZoneY"], stick.ToString());
            }

            Assert.AreEqual(400.0, (double)Settings(runtime.Running, UniversalInputId.RightStick)["DegreesPerSecond"]);
            Assert.IsFalse(applied.Summary.Render().Contains("dead zone saved"), applied.Summary.Render());
        }

        // Replacing the stick (a new mode) would drop Split Axes: Apply asks first.
        [TestMethod]
        public void AModeChange_AsksBeforeDroppingSplitAxes()
        {
            UniversalProfile start = With(Aim(Split(0.2, 0.1, 0.3)));
            JsmSessionTestKit.FakeRuntime runtime = new JsmSessionTestKit.FakeRuntime(start);
            JsmProfileSession session = JsmSessionTestKit.Session(start, runtime);
            session.SetDraft(session.DraftText.Replace("RIGHT_STICK_MODE = AIM", "RIGHT_STICK_MODE = FLICK"));
            JsmApplyOutcome asked = session.Apply();
            Assert.AreEqual(JsmApplyStatus.NeedsConfirmation, asked.Status, asked.Message);
            StringAssert.Contains(asked.Message, "split axes");
            Assert.AreEqual(0, runtime.Switches.Count);
        }

        // A stick the text sets up has one dead zone.
        [TestMethod]
        public void SticksTheTextSetsUp_HaveSplitAxesOff()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "LEFT_STICK_MODE = AIM\nRUP = W");
            foreach (UniversalInputId stick in new[] { UniversalInputId.LeftStick, UniversalInputId.RightStick })
            {
                Assert.IsNull(Settings(result.Model, stick)["SeparateAxisDeadZones"], stick.ToString());
            }

            UniversalProfile fresh = JsmBaseline.CreateNewTextProfile("fresh");
            Assert.IsNull(Settings(fresh, UniversalInputId.LeftStick)["SeparateAxisDeadZones"]);
        }

        // ---- the diagonal range ----------------------------------------------------------------------

        // Never read or written: any value keeps the stick describable, the text keeps it, and the report
        // lists a value other than JoyShockMapper's (90 for AIM, 37 for NO_MOUSE).
        [TestMethod]
        public void TheDiagonalRange_IsTheAppsOnly()
        {
            UniversalProfile model = With(Aim(s => s["DiagonalRange"] = 60), Pad(s => { s["DiagonalRange"] = 45; s["DeadZone"] = 0.2; }));
            Assert.AreEqual("RIGHT_STICK_MODE = AIM | LEFT_STICK_DEADZONE_INNER = 0.2", Lines(model));
            Assert.IsNull(JsmExportTestKit.Check(model).Problem);

            JsmGenerationReport report = JsmExporter.Generate(model).Report;
            JsmUiOnlyItem aim = report.UiOnly.Single(item => item.Feature == "Right stick mode");
            StringAssert.Contains(aim.Reason, "diagonal range 60 degrees");
            Assert.IsTrue(aim.AffectsFeelInJsm);
            JsmUiOnlyItem pad = report.UiOnly.Single(item => item.Feature == "Left stick mode");
            StringAssert.Contains(pad.Reason, "holds two directions over 45 degrees; JoyShockMapper holds them over 37");
            Assert.IsTrue(pad.AffectsFeelInJsm);

            JsmMergeResult result = JsmMergeTestKit.Merge(model, "RIGHT_STICK_MODE = AIM\nSTICK_SENS = 400\nLEFT_STICK_DEADZONE_INNER = 0.25");
            Assert.AreEqual(60, (int)Settings(result.Model, UniversalInputId.RightStick)["DiagonalRange"]);
            Assert.AreEqual(45, (int)Settings(result.Model, UniversalInputId.LeftStick)["DiagonalRange"]);

            // JoyShockMapper's own values, or none stored: nothing to list.
            foreach (UniversalProfile plain in new[]
            {
                With(Aim(s => s["DiagonalRange"] = 90), Pad(s => s["DiagonalRange"] = 37)),
                With(Aim(s => s.Remove("DiagonalRange")), Pad(s => s.Remove("DiagonalRange"))),
            })
            {
                Assert.IsFalse(JsmExporter.Generate(plain).Report.UiOnly.Any(item => item.Reason.Contains("diagonal") || item.Reason.Contains("two directions")),
                    JsmExporter.Generate(plain).Report.Render());
            }
        }
    }
}

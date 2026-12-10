using DS4MapperTest.ActionUtil;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;

namespace DS4MapperUnitTests.Jsm
{
    // The app's Start/Instant Press is JoyShockMapper's instant press "!K": the key goes down on the
    // press and up again after a fixed 40 ms, even while the button is still held.
    [TestClass]
    public class JsmInstantPressTests
    {
        [TestMethod]
        public void NewStartPress_LastsJsmsFixedInstantTime()
        {
            Assert.AreEqual(JsmTimingSettings.MagicPulseMs, new StartPressFunc().DurationMs);
            Assert.AreEqual(JsmTimingSettings.MagicPulseMs, JsmFuncRoles.StartDurationDefault);
        }

        [TestMethod]
        public void LoneInstantPress_IsWrittenWithoutABackslash()
        {
            JsmMergeResult merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "E = !K");
            (string text, JsmGenerationReport report) = JsmExporter.Generate(merged.Model);

            Assert.IsTrue(report.Succeeded);
            StringAssert.Contains(text, "E = !K");
            Assert.IsFalse(text.Contains("!K\\"), "a lone binding is a start press already, so no backslash is added");
        }

        [TestMethod]
        public void InstantPress_ReadsBackAsTheSameValue()
        {
            JsmMergeResult merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "E = !K");
            JsmExportTestKit.RoundTrip check = JsmExportTestKit.Check(merged.Model);
            Assert.IsNull(check.Problem, check.Problem);
        }

        // The turbo and instant tap spellings: text to model and back to the same text.
        [TestMethod]
        [DataRow("E = A+", "NormalPress", "TurboEnabled")]
        [DataRow("E = ^A+", "NormalPress", "TurboEnabled")]
        [DataRow("E = !A+", "StartPress", "TurboEnabled")]
        [DataRow("E = !A_", "HoldPress", "InstantTap")]
        public void TurboAndInstantTap_RoundTripThroughTheModel(string line, string funcType, string setting)
        {
            JsmMergeResult merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), line);
            Newtonsoft.Json.Linq.JObject payload = JsmMergeTestKit.PayloadOf(merged.Model, DS4MapperTest.Universal.UniversalInputId.FaceButtonEast);
            Newtonsoft.Json.Linq.JToken func = payload["Functions"].Single();
            Assert.AreEqual(funcType, (string)func["Type"]);
            Assert.IsTrue((bool)func["Settings"][setting], line + ": " + func);

            (string text, JsmGenerationReport report) = JsmExporter.Generate(merged.Model);
            Assert.IsTrue(report.Succeeded);
            StringAssert.Contains(text, line);
            JsmExportTestKit.RoundTrip check = JsmExportTestKit.Check(merged.Model);
            Assert.IsNull(check.Problem, check.Problem);
        }

        [TestMethod]
        public void TurboPeriod_IsWrittenAsTheTurboTimeOfTheFunc()
        {
            JsmMergeResult merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "TURBO_PERIOD = 60\nE = A+\nS = !B+");
            Newtonsoft.Json.Linq.JObject east = JsmMergeTestKit.PayloadOf(merged.Model, DS4MapperTest.Universal.UniversalInputId.FaceButtonEast);
            Newtonsoft.Json.Linq.JObject south = JsmMergeTestKit.PayloadOf(merged.Model, DS4MapperTest.Universal.UniversalInputId.FaceButtonSouth);
            Assert.AreEqual(60, (int)east["Functions"][0]["Settings"]["TurboDurationMs"]);
            Assert.AreEqual(60, (int)south["Functions"][0]["Settings"]["TurboDurationMs"]);
            (string text, _) = JsmExporter.Generate(merged.Model);
            StringAssert.Contains(text, "TURBO_PERIOD = 60");
        }

        // "-K" (Release only): text to model and back, and it is not the release press "K/".
        [TestMethod]
        public void ReleaseOnly_RoundTripsThroughTheModel_AndIsNotAReleasePress()
        {
            JsmMergeResult merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "E = -A\nS = !A/");
            Newtonsoft.Json.Linq.JObject east = JsmMergeTestKit.PayloadOf(merged.Model, DS4MapperTest.Universal.UniversalInputId.FaceButtonEast);
            Newtonsoft.Json.Linq.JObject south = JsmMergeTestKit.PayloadOf(merged.Model, DS4MapperTest.Universal.UniversalInputId.FaceButtonSouth);
            Assert.AreEqual("ReleaseOnly", (string)east["Functions"].Single()["Type"]);
            Assert.AreEqual("Release", (string)south["Functions"].Single()["Type"]);

            (string text, JsmGenerationReport report) = JsmExporter.Generate(merged.Model);
            Assert.IsTrue(report.Succeeded);
            StringAssert.Contains(text, "E = -A");
            StringAssert.Contains(text, "S = !A/");
            Assert.IsNull(JsmExportTestKit.Check(merged.Model).Problem);
        }

        // The minus of "-,S = SPACE+" is the Share/Back button, not the release modifier.
        [TestMethod]
        public void LeadingMinus_IsAButtonName_WhenItIsTheChord()
        {
            JsmMergeResult merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "-,S = SPACE+");
            StringAssert.Contains(merged.Report.Render(), "Chorded press");
        }

        // Release only lets go of a key another button holds, clears a toggle of it, and sends no key down.
        [TestMethod]
        public void ReleaseOnly_LetsGoOfAHeldKey_AndClearsItsToggle()
        {
            DS4MapperTest.Universal.UniversalInputId s = DS4MapperTest.Universal.UniversalInputId.FaceButtonSouth;
            DS4MapperTest.Universal.UniversalInputId e = DS4MapperTest.Universal.UniversalInputId.FaceButtonEast;

            string held = JsmRig.FromText("S = A\nE = -A").Run(500, (s, 10, 400), (e, 100, 150)).Describe();
            StringAssert.Contains(held, "A down@10");
            StringAssert.Contains(held, "A up@100", "it goes up at the press of E even though S still holds it: " + held);
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(held, "A down@").Count, held);

            string toggled = JsmRig.FromText("S = ^A\nE = -A").Run(500, (s, 10, 50), (e, 100, 150), (s, 200, 250)).Describe();
            StringAssert.Contains(toggled, "A down@10");
            StringAssert.Contains(toggled, "A up@100", toggled);
            StringAssert.Contains(toggled, "A down@200", "the toggle was cleared, so the next press turns it on again: " + toggled);
        }

        // ---- per-button times: "E,TURBO_PERIOD = 40" and "E,HOLD_PRESS_TIME = 300" ----------------------------------

        [TestMethod]
        public void PerButtonTurboTime_IsTheButtonsOwnFuncTime_AndRoundTrips()
        {
            JsmMergeResult merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "E = A+\nE,TURBO_PERIOD = 40\nS = B+");
            Newtonsoft.Json.Linq.JObject east = JsmMergeTestKit.PayloadOf(merged.Model, DS4MapperTest.Universal.UniversalInputId.FaceButtonEast);
            Newtonsoft.Json.Linq.JObject south = JsmMergeTestKit.PayloadOf(merged.Model, DS4MapperTest.Universal.UniversalInputId.FaceButtonSouth);
            Assert.AreEqual(40, (int)east["Functions"][0]["Settings"]["TurboDurationMs"]);
            Assert.AreEqual(80, (int)south["Functions"][0]["Settings"]["TurboDurationMs"], "another button keeps the global time");

            (string text, JsmGenerationReport report) = JsmExporter.Generate(merged.Model);
            Assert.IsTrue(report.Succeeded);
            StringAssert.Contains(text, "E,TURBO_PERIOD = 40");
            Assert.IsNull(JsmExportTestKit.Check(merged.Model).Problem);
        }

        [TestMethod]
        public void PerButtonHoldTime_IsTheButtonsOwnHoldTime()
        {
            JsmMergeResult merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "E = X A\nE,HOLD_PRESS_TIME = 300");
            Newtonsoft.Json.Linq.JObject east = JsmMergeTestKit.PayloadOf(merged.Model, DS4MapperTest.Universal.UniversalInputId.FaceButtonEast);
            Assert.IsTrue(east["Functions"].Any(func => (string)func["Type"] == "HoldPress" && (int)func["Settings"]["HoldTime"] == 300), east.ToString());
            Assert.IsTrue(east["Functions"].Any(func => (string)func["Type"] == "Release" && (int)func["Settings"]["MaxHoldTimeMs"] == 300), east.ToString());
            Assert.IsNull(JsmExportTestKit.Check(merged.Model).Problem);

            // The press is a tap at 250 ms (the hold time is 300), and a hold at 350 ms.
            DS4MapperTest.Universal.UniversalInputId e = DS4MapperTest.Universal.UniversalInputId.FaceButtonEast;
            string tap = JsmRig.FromText("E = X A\nE,HOLD_PRESS_TIME = 300").Run(800, (e, 10, 260)).Describe();
            StringAssert.Contains(tap, "X down");
            Assert.IsFalse(tap.Contains("A down"), tap);
            string hold = JsmRig.FromText("E = X A\nE,HOLD_PRESS_TIME = 300").Run(800, (e, 10, 400)).Describe();
            StringAssert.Contains(hold, "A down");
            Assert.IsFalse(hold.Contains("X down"), hold);
        }

        [TestMethod]
        public void PerButtonTime_DoesNotChangeOtherButtons_AndItsLineGoingResetsTheTime()
        {
            DS4MapperTest.Universal.UniversalInputId e = DS4MapperTest.Universal.UniversalInputId.FaceButtonEast;
            DS4MapperTest.Universal.UniversalInputId s = DS4MapperTest.Universal.UniversalInputId.FaceButtonSouth;
            string both = JsmRig.FromText("E = A+\nE,TURBO_PERIOD = 40\nS = B+").Run(600, (e, 10, 500), (s, 10, 500)).Describe();
            StringAssert.Contains(both, "A up@50");
            StringAssert.Contains(both, "B up@90");

            JsmMergeResult first = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "E = A+\nE,TURBO_PERIOD = 40");
            JsmMergeResult without = JsmMergeTestKit.Merge(first.Model, "E = A+");
            Newtonsoft.Json.Linq.JObject east = JsmMergeTestKit.PayloadOf(without.Model, DS4MapperTest.Universal.UniversalInputId.FaceButtonEast);
            Assert.AreEqual(80, (int)east["Functions"][0]["Settings"]["TurboDurationMs"], "the line is gone: the global time again");
        }

        // A chorded bind "L,W = A+" takes its turbo time from the chord button's line "L,TURBO_PERIOD".
        [TestMethod]
        public void ChordTurbo_TakesTheChordButtonsTime()
        {
            JsmMergeResult merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "L,W = A+\nL,TURBO_PERIOD = 40");
            Newtonsoft.Json.Linq.JObject west = JsmMergeTestKit.PayloadOf(merged.Model, DS4MapperTest.Universal.UniversalInputId.FaceButtonWest);
            Newtonsoft.Json.Linq.JToken chord = west["Functions"].Single(func => (string)func["Type"] == "ChordedPress");
            Assert.AreEqual(40, (int)chord["Settings"]["TurboDurationMs"], chord.ToString());
            Assert.IsNull(JsmExportTestKit.Check(merged.Model).Problem);
            (string text, _) = JsmExporter.Generate(merged.Model);
            StringAssert.Contains(text, "L,W = A+");
            StringAssert.Contains(text, "L,TURBO_PERIOD = 40");

            DS4MapperTest.Universal.UniversalInputId l = DS4MapperTest.Universal.UniversalInputId.LeftShoulder;
            DS4MapperTest.Universal.UniversalInputId w = DS4MapperTest.Universal.UniversalInputId.FaceButtonWest;
            string timeline = JsmRig.FromText("L,W = A+\nL,TURBO_PERIOD = 40").Run(500, (l, 5, 450), (w, 20, 400)).Describe();
            StringAssert.Contains(timeline, "A down@20");
            StringAssert.Contains(timeline, "A up@60", timeline);
        }

        // The Keybinds page side: turning Hold Press or Turbo on writes the button's time line, editing the time updates it,
        // turning it off removes it, and the JSM text shows it right below the binding.
        [TestMethod]
        public void KeybindsHoldAndTurbo_WriteAndRemoveTheButtonsTimeLines()
        {
            DS4MapperTest.Profile profile = new DS4MapperTest.Profile();
            DS4MapperTest.ButtonActions.ButtonAction action = new DS4MapperTest.ButtonActions.ButtonAction();
            DS4MapperTest.MapperUtil.JoypadActionCodes east = DS4MapperTest.MapperUtil.JoypadActionCodes.BtnEast;

            HoldPressFunc hold = HoldPressFunc.CreateForEditor();
            action.ActionFuncs.Add(hold);
            Assert.IsTrue(DS4MapperTest.ViewModels.PerButtonTimingEditor.Apply(profile, east, action));
            Assert.AreEqual("E", profile.ModeShifts.Single().Button);
            Assert.AreEqual("150", profile.ModeShifts.Single().Lines.Single(line => line.Command == "HOLD_PRESS_TIME").Value, "the default is on the line too");

            hold.DurationMs = 300;
            hold.TurboEnabled = true;
            Assert.IsTrue(DS4MapperTest.ViewModels.PerButtonTimingEditor.Apply(profile, east, action));
            Assert.AreEqual("300", profile.ModeShifts.Single().Lines.Single(line => line.Command == "HOLD_PRESS_TIME").Value);
            Assert.AreEqual("80", profile.ModeShifts.Single().Lines.Single(line => line.Command == "TURBO_PERIOD").Value);

            hold.TurboEnabled = false;
            DS4MapperTest.ViewModels.PerButtonTimingEditor.Apply(profile, east, action);
            Assert.IsFalse(profile.ModeShifts.Single().Lines.Any(line => line.Command == "TURBO_PERIOD"));

            action.ActionFuncs.Clear();
            DS4MapperTest.ViewModels.PerButtonTimingEditor.Apply(profile, east, action);
            Assert.AreEqual(0, profile.ModeShifts.Count, "no hold and no turbo: no line");

            Assert.IsNotNull(DS4MapperTest.ViewModels.PerButtonTimingEditor.NoTextForm(DS4MapperTest.MapperUtil.JoypadActionCodes.Empty),
                "a button with no text form says so");
        }

        // The trigger page writes the lines too: the soft pull (or a trigger in button mode) is ZL, the full pull ZLF.
        [TestMethod]
        public void TriggerHoldAndTurbo_WriteTheTriggersTimeLines()
        {
            DS4MapperTest.Profile profile = new DS4MapperTest.Profile();
            DS4MapperTest.ButtonActions.ButtonAction soft = new DS4MapperTest.ButtonActions.ButtonAction();
            HoldPressFunc hold = HoldPressFunc.CreateForEditor();
            hold.DurationMs = 250;
            soft.ActionFuncs.Add(hold);
            Assert.IsTrue(DS4MapperTest.ViewModels.PerButtonTimingEditor.Apply(profile, DS4MapperTest.MapperUtil.JoypadActionCodes.AxisLTrigger, soft));

            DS4MapperTest.ButtonActions.ButtonAction full = new DS4MapperTest.ButtonActions.ButtonAction();
            full.ActionFuncs.Add(new NormalPressFunc { TurboEnabled = true, TurboDurationMs = 60 });
            Assert.IsTrue(DS4MapperTest.ViewModels.PerButtonTimingEditor.Apply(profile, DS4MapperTest.MapperUtil.JoypadActionCodes.LTFullPull, full));

            Assert.AreEqual("250", profile.ModeShifts.Single(shift => shift.Button == "ZL").Lines.Single(line => line.Command == "HOLD_PRESS_TIME").Value);
            Assert.AreEqual("60", profile.ModeShifts.Single(shift => shift.Button == "ZLF").Lines.Single(line => line.Command == "TURBO_PERIOD").Value);
            Assert.IsNull(DS4MapperTest.ViewModels.PerButtonTimingEditor.NoTextForm(DS4MapperTest.MapperUtil.JoypadActionCodes.AxisRTrigger));
        }

        // The time lines of a button sit directly below its binding, whatever order they were typed in.
        [TestMethod]
        public void PerButtonTimingLines_AreLaidOutBelowTheBinding()
        {
            string laid = JsmccLayout.Normalise("E,TURBO_PERIOD = 40\nS = B\nE = A+\nW = C\nE,HOLD_PRESS_TIME = 200");
            string[] lines = laid.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            int binding = Array.FindIndex(lines, line => line == "E = A+");
            Assert.IsTrue(binding >= 0, laid);
            Assert.AreEqual("E,TURBO_PERIOD = 40", lines[binding + 1], laid);
            Assert.AreEqual("E,HOLD_PRESS_TIME = 200", lines[binding + 2], laid);

            // And it stays put when laid out again.
            Assert.AreEqual(laid, JsmccLayout.Normalise(laid));
        }

        [TestMethod]
        public void HoldPressMadeInTheEditor_StartsAtJsmsDefaults()
        {
            HoldPressFunc hold = HoldPressFunc.CreateForEditor();
            Assert.AreEqual(150, hold.DurationMs);
            Assert.AreEqual(80, hold.TurboDurationMs);
            Assert.AreEqual(80, new StartPressFunc().TurboDurationMs);
        }

        [TestMethod]
        public void InstantPressNextToAnotherItem_KeepsItsBackslash()
        {
            // "K !C\" must stay explicit: without it the second item would be a hold.
            JsmMergeResult merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "E = R !C\\");
            (string text, JsmGenerationReport report) = JsmExporter.Generate(merged.Model);
            Assert.IsTrue(report.Succeeded);
            StringAssert.Contains(text, "!C\\");
        }
    }
}

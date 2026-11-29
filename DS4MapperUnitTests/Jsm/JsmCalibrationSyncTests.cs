using DS4MapperTest.Common;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System.Globalization;
using static DS4MapperUnitTests.Jsm.JsmSessionTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // Angle Calibration and static gyro sensitivity kept in step between the app and the JSM text.
    //
    // The bug these pin: a profile whose calibration panel is in Counts mode (the app's default,
    // stored as no CalibMode key) read as UI only, so no UI edit of Counts, In-Game Sensitivity or
    // RWC ever reached the text, and Apply of the stale REAL_WORLD_CALIBRATION line then put the old
    // value back and moved the panel to RWC mode.
    //
    // The expected numbers come from JoyShockMapper's own formula, not from the code under test:
    // bb69784 main.cpp 1123, mouseCalibration = REAL_WORLD_CALIBRATION / os_mouse_speed / IN_GAME_SENS,
    // multiplied by the gyro velocity times GYRO_SENS. The app's panel states the same thing as
    // Counts = RWC x 360 / In-Game Sensitivity, so for the supplied example
    // 30000 x 0.27 / 360 = 22.5 and the text is REAL_WORLD_CALIBRATION = 22.5, IN_GAME_SENS = 0.27.
    [TestClass]
    public class JsmCalibrationSyncTests
    {
        private const string Example =
            "# my aim\r\n" +
            "REAL_WORLD_CALIBRATION = 40   # from the wiki\r\n" +
            "IN_GAME_SENS = 1\r\n" +
            "\r\n" +
            "GYRO_SENS = 6.25 3\r\n" +
            "GYRO_ON = R\r\n";

        // ---- helpers ------------------------------------------------------------------------------

        // 'text' stored as applied; the model is what the text describes, with the calibration panel
        // in Counts mode (as the app saves it: no CalibMode key) and the same numbers.
        private static (JsmProfileSession Session, FakeRuntime Runtime) Stored(string text = Example, bool countsMode = true)
        {
            UniversalProfile model = JsmLinePatcherTests.FromText(text);
            if (countsMode) model.ProfileSettings.Remove("CalibMode");
            JsmProfileTextStore.Write(model, text, JsmProfileTextStore.Hash(text));
            FakeRuntime runtime = new FakeRuntime(model);
            return (Session(model, runtime), runtime);
        }

        private static JObject Settings(UniversalProfile model) => model.ProfileSettings;

        private static JObject Gyro(UniversalProfile model)
        {
            return (JObject)JsmMergeTestKit.PayloadOf(model, UniversalInputId.Gyroscope)["Settings"];
        }

        // What GyroCalibrationViewModel writes in Counts mode (SyncCalibToProfile, UpdatePresetFromCurrentRwc).
        private static void PanelCounts(FakeRuntime runtime, double counts, double inGameSens)
        {
            runtime.Edit(model =>
            {
                JObject settings = Settings(model);
                double rwc = counts * inGameSens / 360.0;
                settings.Remove("CalibMode");
                settings["CalibRwc"] = rwc;
                settings["CalibInGameSens"] = inGameSens;
                settings["CalibCounts"] = counts;
                settings["CalibPreset"] = (GameCalibPreset.MatchByRwc(rwc) ?? GameCalibPreset.Custom).Name;
            });
        }

        // What it writes in RWC mode.
        private static void PanelRwc(FakeRuntime runtime, double rwc, double inGameSens)
        {
            runtime.Edit(model =>
            {
                JObject settings = Settings(model);
                settings["CalibMode"] = "RwcMode";
                settings["CalibRwc"] = rwc;
                settings["CalibInGameSens"] = inGameSens;
                settings["CalibCounts"] = rwc * 360.0 / inGameSens;
                settings["CalibPreset"] = (GameCalibPreset.MatchByRwc(rwc) ?? GameCalibPreset.Custom).Name;
            });
        }

        private static double Number(JObject settings, string key) => settings[key].Value<double>();

        private static int Count(string text, string part)
        {
            int count = 0;
            for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal)) count++;
            return count;
        }

        private static void AssertApplied(JsmApplyOutcome outcome)
        {
            Assert.AreEqual(JsmApplyStatus.Applied, outcome.Status, outcome.Message);
        }

        // ---- the supplied example -------------------------------------------------------------------

        [TestMethod]
        public void SuppliedExample_CountsModeIsWrittenAndReadBackExactly()
        {
            UniversalProfile model = JsmLinePatcherTests.FromText("GYRO_SENS = 6.25 3");
            FakeRuntime runtime = new FakeRuntime(model);
            PanelCounts(runtime, 30000.0, 0.27);
            model = runtime.GetLiveModel();
            Assert.AreEqual(22.5, Number(Settings(model), "CalibRwc"), 1e-12, "30000 x 0.27 / 360 (the panel computes it in doubles)");

            (string text, JsmGenerationReport report) = JsmExporter.Generate(model);
            Assert.IsTrue(report.Succeeded, report.Render());
            StringAssert.Contains(text, "\r\nREAL_WORLD_CALIBRATION = 22.5\r\nIN_GAME_SENS = 0.27\r\n");
            StringAssert.Contains(text, "\r\nGYRO_SENS = 6.25 3\r\n");
            Assert.IsFalse(report.UiOnly.Any(item => item.Feature == "REAL_WORLD_CALIBRATION"), report.Render());

            // Reapplying the lines changes nothing: Counts mode, 30000 counts, the same gyro.
            JsmMergeResult merged = JsmMergeTestKit.Merge(model, text);
            Assert.IsFalse(merged.Diagnostics.Any(diagnostic => diagnostic.Code == JsmDiagnosticCodes.MergedWithDifference),
                "the stored 22.500000000000004 is double rounding, not a difference worth a note");
            UniversalProfile back = merged.Model;
            Assert.IsTrue(Equivalent(back, model), DS4MapperTest.Jsm.Projection.JsmModelEquivalence.FirstDifference(JsmMergeTestKit.Json(back), JsmMergeTestKit.Json(model)));
            Assert.IsNull(Settings(back)["CalibMode"], "still Counts mode");
            Assert.AreEqual(30000.0, Number(Settings(back), "CalibCounts"));
            Assert.AreEqual(6.25, Number(Gyro(back), "Sensitivity"));
            Assert.AreEqual(3.0, Number(Gyro(back), "VerticalSensitivity"));

            // The effective conversion is unchanged: JSM's counts per degree of real rotation
            // (RWC / IN_GAME_SENS x GYRO_SENS) against the panel's Counts / 360 x sensitivity.
            double rwc = Number(Settings(back), "CalibRwc"), sens = Number(Settings(back), "CalibInGameSens");
            Assert.AreEqual(30000.0 / 360.0 * 6.25, rwc / sens * 6.25, 1e-9);
            Assert.AreEqual(30000.0 / 360.0 * 3.0, rwc / sens * 3.0, 1e-9);
        }

        // The original bug: in Counts mode the UI edit never reached the text and Apply took it back.
        [TestMethod]
        public void CountsModeEdit_ReachesTheUsersText_AndApplyKeepsIt()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            PanelCounts(runtime, 30000.0, 0.27);

            JsmSyncOutcome sync = session.SyncWithApp();
            Assert.AreEqual(JsmSyncStatus.Synced, sync.Status, sync.Message);
            Assert.AreEqual(
                "# my aim\r\n" +
                "REAL_WORLD_CALIBRATION = 22.5   # from the wiki\r\n" +
                "IN_GAME_SENS = 0.27\r\n" +
                "\r\n" +
                "GYRO_SENS = 6.25 3\r\n" +
                "GYRO_ON = R\r\n", session.DraftText);

            AssertApplied(session.Apply());
            JObject settings = Settings(runtime.Running);
            Assert.IsNull(settings["CalibMode"], "Apply must not move the panel out of Counts mode");
            Assert.AreEqual(30000.0, Number(settings, "CalibCounts"));
            Assert.AreEqual(22.5, Number(settings, "CalibRwc"), 1e-12);
            Assert.AreEqual(0.27, Number(settings, "CalibInGameSens"));
        }

        // ---- UI to text ---------------------------------------------------------------------------

        [TestMethod]
        public void CountsChange_UpdatesDerivedRwcInText()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            PanelCounts(runtime, 36000.0, 0.27); // 36000 x 0.27 / 360 = 27
            session.SyncWithApp();
            StringAssert.Contains(session.DraftText, "REAL_WORLD_CALIBRATION = 27   # from the wiki\r\nIN_GAME_SENS = 0.27\r\n");
        }

        [TestMethod]
        public void InGameSensChange_InCountsMode_KeepsCountsAndMovesRwc()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            PanelCounts(runtime, 30000.0, 0.27);
            session.SyncWithApp();
            PanelCounts(runtime, 30000.0, 0.3); // 30000 x 0.3 / 360 = 25
            session.SyncWithApp();
            StringAssert.Contains(session.DraftText, "REAL_WORLD_CALIBRATION = 25   # from the wiki\r\nIN_GAME_SENS = 0.3\r\n");
        }

        [TestMethod]
        public void InGameSensChange_InRwcMode_KeepsRwc()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored(countsMode: false);
            PanelRwc(runtime, 22.5, 0.27);
            session.SyncWithApp();
            PanelRwc(runtime, 22.5, 0.3);
            session.SyncWithApp();
            StringAssert.Contains(session.DraftText, "REAL_WORLD_CALIBRATION = 22.5   # from the wiki\r\nIN_GAME_SENS = 0.3\r\n");
        }

        [TestMethod]
        public void DirectRwcChange_ReachesText()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored(countsMode: false);
            PanelRwc(runtime, 30.0, 0.27);
            session.SyncWithApp();
            StringAssert.Contains(session.DraftText, "REAL_WORLD_CALIBRATION = 30   # from the wiki\r\nIN_GAME_SENS = 0.27\r\n");
            Assert.AreEqual(30.0 * 360.0 / 0.27, Number(Settings(runtime.Running), "CalibCounts"), 1e-6);
        }

        // Switching the panel between Counts and RWC changes how the numbers are typed, not what they are.
        [TestMethod]
        public void InputModeSwitch_ChangesNeitherTextNorEffectiveCalibration()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            PanelCounts(runtime, 30000.0, 0.27);
            session.SyncWithApp();
            string before = session.DraftText;

            runtime.Edit(model => Settings(model)["CalibMode"] = "RwcMode");
            session.SyncWithApp();
            Assert.AreEqual(before, session.DraftText);

            // In RWC mode the panel's 22.500000000000004 is still the text's 22.5, not a UI only value.
            (string generated, JsmGenerationReport report) = JsmExporter.Generate(runtime.GetLiveModel());
            StringAssert.Contains(generated, "\r\nREAL_WORLD_CALIBRATION = 22.5\r\nIN_GAME_SENS = 0.27\r\n");
            Assert.IsFalse(report.UiOnly.Any(item => item.Feature == "REAL_WORLD_CALIBRATION"), report.Render());
            runtime.Edit(model => Settings(model).Remove("CalibMode"));
            session.SyncWithApp();
            Assert.AreEqual(before, session.DraftText);

            AssertApplied(session.Apply());
            Assert.AreEqual(22.5, Number(Settings(runtime.Running), "CalibRwc"), 1e-12);
            Assert.AreEqual(0.27, Number(Settings(runtime.Running), "CalibInGameSens"));
        }

        [TestMethod]
        public void HorizontalAndVerticalEdits_ReachGyroSensLine()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            runtime.Edit(model => Gyro(model)["Sensitivity"] = 7.0);
            session.SyncWithApp();
            StringAssert.Contains(session.DraftText, "\r\nGYRO_SENS = 7 3\r\n");

            runtime.Edit(model => Gyro(model)["VerticalSensitivity"] = 2.5);
            session.SyncWithApp();
            StringAssert.Contains(session.DraftText, "\r\nGYRO_SENS = 7 2.5\r\n");
        }

        [TestMethod]
        public void MissingLines_AreAddedOnce()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored("# only gyro\r\nGYRO_SENS = 6.25 3\r\n");
            PanelCounts(runtime, 30000.0, 0.27);
            session.SyncWithApp();
            Assert.AreEqual(1, Count(session.DraftText, "REAL_WORLD_CALIBRATION = 22.5"), session.DraftText);
            Assert.AreEqual(1, Count(session.DraftText, "IN_GAME_SENS = 0.27"), session.DraftText);
            StringAssert.StartsWith(session.DraftText, "# only gyro\r\nGYRO_SENS = 6.25 3\r\n");
        }

        // JSM keeps the last assignment; only that line is the setting, so only it is patched.
        [TestMethod]
        public void DuplicateLines_OnlyTheEffectiveOneChanges()
        {
            const string text = "REAL_WORLD_CALIBRATION = 10\r\nIN_GAME_SENS = 1\r\nREAL_WORLD_CALIBRATION = 40\r\nGYRO_SENS = 6.25 3\r\n";
            (JsmProfileSession session, FakeRuntime runtime) = Stored(text);
            PanelCounts(runtime, 30000.0, 0.27);
            session.SyncWithApp();
            Assert.AreEqual("REAL_WORLD_CALIBRATION = 10\r\nIN_GAME_SENS = 0.27\r\nREAL_WORLD_CALIBRATION = 22.5\r\nGYRO_SENS = 6.25 3\r\n", session.DraftText);
        }

        // A Counts-mode RWC finer than a JSM float: the text states JSM's float and merging it back keeps
        // the exact counts, with a JSM0411 note, rather than leaving the old line in place.
        [TestMethod]
        public void CountsFinerThanAFloat_TextStatesJsmFloat_AndKeepsTheCounts()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            PanelCounts(runtime, 30001.0, 0.271);
            double exact = 30001.0 * 0.271 / 360.0;
            string jsmFloat = ((float)exact).ToString("R", CultureInfo.InvariantCulture);
            Assert.AreNotEqual(exact.ToString("R", CultureInfo.InvariantCulture), jsmFloat, "the case needs an RWC a float cannot hold");

            session.SyncWithApp();
            StringAssert.Contains(session.DraftText, "REAL_WORLD_CALIBRATION = " + jsmFloat + "   # from the wiki\r\nIN_GAME_SENS = 0.271\r\n");

            UniversalProfile live = runtime.GetLiveModel();
            JsmMergeResult merged = JsmMergeTestKit.Merge(live, session.DraftText);
            Assert.AreEqual(30001.0, Number(Settings(merged.Model), "CalibCounts"));
            Assert.AreEqual(exact, Number(Settings(merged.Model), "CalibRwc"));
            Assert.IsTrue(merged.Diagnostics.Any(diagnostic => diagnostic.Code == JsmDiagnosticCodes.MergedWithDifference &&
                diagnostic.Message.Contains("30001")), string.Join("; ", merged.Diagnostics.Select(d => d.Code + " " + d.Message)));

            AssertApplied(session.Apply());
            Assert.AreEqual(30001.0, Number(Settings(runtime.Running), "CalibCounts"));
        }

        // An RWC typed in RWC mode has no counts behind it: one a float cannot hold stays the app's, as before.
        [TestMethod]
        public void RwcModeValueFinerThanAFloat_StaysUiOnlyWithItsReason()
        {
            UniversalProfile model = JsmLinePatcherTests.FromText("GYRO_SENS = 1");
            FakeRuntime runtime = new FakeRuntime(model);
            PanelRwc(runtime, 22.123456789, 0.27);
            JsmGenerationReport report = JsmExporter.Generate(runtime.GetLiveModel()).Report;
            JsmUiOnlyItem item = report.UiOnly.Single(found => found.Feature == "REAL_WORLD_CALIBRATION");
            StringAssert.Contains(item.Reason, "single precision");
            Assert.IsTrue(item.AffectsFeelInJsm);
        }

        // ---- text to UI ---------------------------------------------------------------------------

        [TestMethod]
        public void TextApply_InCountsMode_KeepsCountsModeAndDerivesCounts()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            session.SetDraft(Example.Replace("= 40 ", "= 25 ").Replace("IN_GAME_SENS = 1", "IN_GAME_SENS = 0.3"));
            AssertApplied(session.Apply());

            JObject settings = Settings(runtime.Running);
            Assert.IsNull(settings["CalibMode"]);
            Assert.AreEqual(25.0, Number(settings, "CalibRwc"));
            Assert.AreEqual(0.3, Number(settings, "CalibInGameSens"));
            Assert.AreEqual(30000.0, Number(settings, "CalibCounts"), 1e-6, "25 x 360 / 0.3");

            // No drift: the text already says what the app has.
            string text = session.DraftText;
            Assert.AreNotEqual(JsmSyncStatus.Synced, session.SyncWithApp().Status);
            Assert.AreEqual(text, session.DraftText);
        }

        [TestMethod]
        public void TextApply_InRwcMode_StaysRwcMode()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored(countsMode: false);
            session.SetDraft(Example.Replace("= 40 ", "= 25 ").Replace("IN_GAME_SENS = 1", "IN_GAME_SENS = 0.3"));
            AssertApplied(session.Apply());
            Assert.AreEqual("RwcMode", (string)Settings(runtime.Running)["CalibMode"]);
            Assert.AreEqual(30000.0, Number(Settings(runtime.Running), "CalibCounts"), 1e-6);
        }

        [TestMethod]
        public void RepeatedRoundTrips_DoNotDrift()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            for (int round = 0; round < 5; round++)
            {
                PanelCounts(runtime, 30000.0, 0.27);
                session.SyncWithApp();
                AssertApplied(session.Apply());
                session.SetDraft(session.DraftText.Replace("REAL_WORLD_CALIBRATION = 22.5", "REAL_WORLD_CALIBRATION = 25")
                    .Replace("IN_GAME_SENS = 0.27", "IN_GAME_SENS = 0.3"));
                AssertApplied(session.Apply());
                Assert.AreEqual(25.0, Number(Settings(runtime.Running), "CalibRwc"));
                Assert.AreEqual(0.3, Number(Settings(runtime.Running), "CalibInGameSens"));
                Assert.IsNull(Settings(runtime.Running)["CalibMode"]);
            }

            PanelCounts(runtime, 30000.0, 0.27);
            session.SyncWithApp();
            AssertApplied(session.Apply());
            string settled = JsmMergeTestKit.Json(runtime.Running).ToString();
            string text = session.DraftText;
            AssertApplied(session.Apply());
            Assert.AreEqual(settled, JsmMergeTestKit.Json(runtime.Running).ToString());
            Assert.AreEqual(text, session.DraftText);
            Assert.AreEqual(30000.0, Number(Settings(runtime.Running), "CalibCounts"));
        }

        [TestMethod]
        public void HorizontalZero_VerticalOnly_ReachesBothControls()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            session.SetDraft(Example.Replace("GYRO_SENS = 6.25 3", "GYRO_SENS = 0 3"));
            AssertApplied(session.Apply());
            Assert.AreEqual(0.0, Number(Gyro(runtime.Running), "Sensitivity"));
            Assert.AreEqual(3.0, Number(Gyro(runtime.Running), "VerticalSensitivity"));
        }

        // A removed line goes back to JoyShockMapper's default; the input mode stays.
        [TestMethod]
        public void RemovedLines_ResetToJsmDefault_InTheSameInputMode()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            PanelCounts(runtime, 30000.0, 0.27);
            session.SyncWithApp();
            session.SetDraft("GYRO_SENS = 6.25 3\r\nGYRO_ON = R\r\n");
            AssertApplied(session.Apply());
            JObject settings = Settings(runtime.Running);
            Assert.IsNull(settings["CalibMode"]);
            Assert.AreEqual(40.0, Number(settings, "CalibRwc"));
            Assert.AreEqual(1.0, Number(settings, "CalibInGameSens"));
            Assert.AreEqual(14400.0, Number(settings, "CalibCounts"));
        }

        [TestMethod]
        public void InGameSensZero_IsFlooredAsJsmDoes_AndInvalidTextChangesNothing()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            session.SetDraft(Example.Replace("= 40 ", "= 22.5 ").Replace("IN_GAME_SENS = 1", "IN_GAME_SENS = 0"));
            AssertApplied(session.Apply());
            Assert.AreEqual(0.0001, Number(Settings(runtime.Running), "CalibInGameSens"), "bb69784 main.cpp: fmaxf(0.0001, value)");
            Assert.AreEqual(22.5 * 360.0 / 0.0001, Number(Settings(runtime.Running), "CalibCounts"), 1e-3);

            string before = JsmMergeTestKit.Json(runtime.Running).ToString();
            session.SetDraft(Example.Replace("IN_GAME_SENS = 1", "IN_GAME_SENS = fast"));
            Assert.AreEqual(JsmApplyStatus.Rejected, session.Apply().Status);
            Assert.AreEqual(before, JsmMergeTestKit.Json(runtime.Running).ToString());
        }

        [TestMethod]
        public void UndoAndAutoApply_KeepCountsMode()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            PanelCounts(runtime, 30000.0, 0.27);
            session.SyncWithApp();
            AssertApplied(session.Apply());
            string before = JsmMergeTestKit.Json(runtime.Running).ToString();

            session.SetDraft(session.DraftText.Replace("= 22.5 ", "= 25 "));
            AssertApplied(session.ApplyAutomatically());
            Assert.AreEqual(25.0, Number(Settings(runtime.Running), "CalibRwc"));
            Assert.AreEqual(25.0 * 360.0 / 0.27, Number(Settings(runtime.Running), "CalibCounts"), 1e-6);
            Assert.IsNull(Settings(runtime.Running)["CalibMode"]);

            Assert.AreEqual(JsmApplyStatus.Undone, session.UndoApply().Status);
            Assert.AreEqual(before, JsmMergeTestKit.Json(runtime.Running).ToString());
        }

        // ---- save and reload ------------------------------------------------------------------------

        [TestMethod]
        public void SaveAndReload_KeepsTextAndModelInAgreement()
        {
            (JsmProfileSession session, FakeRuntime runtime) = Stored();
            PanelCounts(runtime, 30000.0, 0.27);
            session.SyncWithApp();
            AssertApplied(session.Apply());

            UniversalProfile saved = runtime.GetLiveModel();
            session.StampInto(saved);
            UniversalProfile reloaded = UniversalProfileSerializer.Deserialize(UniversalProfileSerializer.Serialize(saved));

            JsmProfileSession reopened = JsmProfileSession.Open(reloaded, new FakeRuntime(reloaded), null);
            Assert.AreEqual(JsmTextTidy.Tidy(JsmTextTidy.Complete(session.DraftText, reloaded), reloaded), reopened.DraftText, "opened again, the text lists every setting");
            Assert.IsFalse(reopened.IsDraftDirty);
            Assert.IsNull(Settings(reloaded)["CalibMode"]);
            Assert.AreEqual(30000.0, Number(Settings(reloaded), "CalibCounts"));
            Assert.AreEqual(22.5, Number(Settings(reloaded), "CalibRwc"), 1e-12);

            // Opening the reloaded profile finds nothing to sync: the text and the model agree.
            Assert.AreNotEqual(JsmSyncStatus.Synced, reopened.SyncWithApp().Status);
            Assert.IsTrue(Equivalent(JsmMergeTestKit.Merge(reloaded, reopened.DraftText).Model, reloaded));
        }
    }
}

using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    // Model to text (JSM_PLAN.md 8.5, 12.4 "Sync"): JsmLinePatcher writes the changes between two
    // models into a text, touching only the value span of the lines whose projection changed.
    // Each case is (input text, model change, expected text); the model change is made on the model
    // the input text describes.
    [TestClass]
    public class JsmLinePatcherTests
    {
        public TestContext TestContext { get; set; }

        // ---- helpers ------------------------------------------------------------------------------

        // The model a text describes: merged onto 'start' (the JSM baseline by default).
        internal static UniversalProfile FromText(string text, UniversalProfile start = null)
        {
            return JsmMergeTestKit.Merge(start ?? JsmMergeTestKit.Baseline(), text).Model;
        }

        internal static JsmPatchSet Patch(string text, UniversalProfile before, UniversalProfile after)
        {
            return JsmLinePatcher.Patch(JsmDocument.Parse(text, JsmCommandTable.Default), before, after);
        }

        internal static UniversalProfile EditGyro(UniversalProfile before, Action<JObject> edit)
        {
            UniversalProfile after = before.Clone();
            edit((JObject)JsmMergeTestKit.PayloadOf(after, UniversalInputId.Gyroscope)["Settings"]);
            return after;
        }

        internal static UniversalProfile EditButton(UniversalProfile before, UniversalInputId input, Action<JObject> edit)
        {
            UniversalProfile after = before.Clone();
            edit(JsmMergeTestKit.PayloadOf(after, input));
            return after;
        }

        // Every projection that reads Exact or Default on 'after' comes back as 'after' has it when the
        // text is merged onto 'after' (the patched text describes the live model).
        internal static string FirstMismatch(UniversalProfile after, string text, ISet<string> except = null)
        {
            JsmMergeResult merged = JsmMergeCompiler.Merge(after, JsmMergeTestKit.State(text));
            if (!merged.Succeeded) return "the text does not merge";
            JsmProjectionContext context = new JsmProjectionContext(after);
            foreach (JsmProjectionEntry entry in JsmProjectionRegistry.Default.Entries)
            {
                if (entry.Region == null || (except != null && except.Contains(entry.Name))) continue;
                if (JsmProjectionRegistry.SafeRead(entry, after, context).Kind == JsmReadKind.UiOnly) continue;
                JToken expected = JsmProjectionRegistry.SafeRegion(entry, after);
                JToken actual = JsmProjectionRegistry.SafeRegion(entry, merged.Model);
                if (!JsmModelEquivalence.AreEquivalent(actual, expected))
                {
                    return entry.Name + ": " + JsmModelEquivalence.FirstDifference(actual, expected);
                }
            }

            return null;
        }

        // For a failure message: every projection whose read changed, and its part of 'after' against
        // the same part once the text is merged onto 'after'.
        internal static string Explain(UniversalProfile before, UniversalProfile after, string text)
        {
            StringBuilder explanation = new StringBuilder();
            JsmMergeResult merged = JsmMergeCompiler.Merge(after, JsmMergeTestKit.State(text));
            JsmProjectionContext beforeContext = new JsmProjectionContext(before);
            JsmProjectionContext afterContext = new JsmProjectionContext(after);
            foreach (JsmProjectionEntry entry in JsmProjectionRegistry.Default.Entries)
            {
                JsmProjectionRead r0 = JsmProjectionRegistry.SafeRead(entry, before, beforeContext);
                JsmProjectionRead r1 = JsmProjectionRegistry.SafeRead(entry, after, afterContext);
                if (r1.SameText(r0)) continue;
                explanation.Append(entry.Name).Append(": ").Append(r0).Append(" -> ").Append(r1);
                if (merged.Succeeded && entry.Region != null)
                {
                    explanation.Append("; after ").Append(JsmProjectionRegistry.SafeRegion(entry, after).ToString(Newtonsoft.Json.Formatting.None))
                        .Append("; merged ").Append(JsmProjectionRegistry.SafeRegion(entry, merged.Model).ToString(Newtonsoft.Json.Formatting.None));
                }

                explanation.Append('\n');
            }

            return explanation.ToString();
        }

        private JsmPatchSet AssertPatched(string text, UniversalProfile before, UniversalProfile after, string expected)
        {
            JsmPatchSet result = Patch(text, before, after);
            TestContext.WriteLine(result.Render());
            Assert.IsFalse(result.Failed, result.Render());
            Assert.AreEqual(expected, result.Document.Text, result.Render());
            Assert.IsNull(FirstMismatch(after, result.Document.Text));
            AssertOnlyPatchedLinesChanged(result);

            // Idempotence: the patched text describes 'after', so patching it again changes nothing.
            JsmPatchSet again = JsmLinePatcher.Patch(result.Document, before, after);
            Assert.AreEqual(result.Document.Text, again.Document.Text, "patching twice");
            Assert.AreEqual(0, again.Diagnostics.Count, again.Render());
            Assert.AreEqual(result.Document.Text, JsmLinePatcher.Patch(result.Document, after, after).Document.Text, "before == after");
            return result;
        }

        // Every line of the original is in the result, in order and byte for byte (its line ending
        // included), except the lines a Replace patch rewrote and the chord or modeshift lines a Delete
        // patch removed; every other line of the result is an inserted one. The one allowed exception:
        // an unterminated last line followed by an insert gets a line ending (JsmDocument.InsertLine).
        internal static void AssertOnlyPatchedLinesChanged(JsmPatchSet result)
        {
            IReadOnlyList<JsmLine> before = result.Original.Lines;
            IReadOnlyList<JsmLine> after = result.Document.Lines;
            Dictionary<int, JsmPatch> byLine = result.Patches.Where(patch => patch.Kind != JsmPatchKind.Delete).ToDictionary(patch => patch.Line);
            ILookup<int, JsmPatch> deletes = result.Patches.Where(patch => patch.Kind == JsmPatchKind.Delete).ToLookup(patch => patch.Line);
            int j = 0;

            void SkipDeleted(int line)
            {
                foreach (JsmPatch deleted in deletes[line])
                {
                    Assert.IsTrue(j < before.Count, "a Delete patch past the end");
                    Assert.AreEqual(before[j].Raw, deleted.OldRaw, "deleted line " + line);
                    // Chord and modeshift lines ("A,B") and simultaneous press lines ("A+B"; the button
                    // named "+" is only a pair when the '+' joins two names).
                    Assert.IsTrue(deleted.CommandKey.Contains(',') || deleted.CommandKey.IndexOf('+', 1) > 0,
                        "only chord, modeshift and simultaneous press lines are deleted: " + deleted.OldRaw);
                    j++;
                }
            }

            for (int k = 0; k < after.Count; k++)
            {
                SkipDeleted(k + 1);
                if (byLine.TryGetValue(k + 1, out JsmPatch patch) && patch.Kind != JsmPatchKind.Replace)
                {
                    Assert.AreEqual(patch.NewRaw, after[k].Raw, "inserted line " + (k + 1));
                    continue;
                }

                Assert.IsTrue(j < before.Count, "line " + (k + 1) + " is new but no patch says so");
                if (patch != null)
                {
                    Assert.AreEqual(before[j].Raw, patch.OldRaw, "line " + (k + 1));
                    Assert.AreEqual(patch.NewRaw, after[k].Raw, "line " + (k + 1));
                }
                else
                {
                    Assert.AreEqual(before[j].Raw, after[k].Raw, "line " + (k + 1) + " changed without a patch");
                }

                bool lastGotEnding = j == before.Count - 1 && before[j].Eol.Length == 0 && k < after.Count - 1;
                if (!lastGotEnding)
                {
                    Assert.AreEqual(before[j].Eol, after[k].Eol, "line ending of line " + (k + 1));
                }

                j++;
            }

            SkipDeleted(after.Count + 1);
            Assert.AreEqual(before.Count, j, "a line was deleted");
        }

        private static UniversalProfile Sens(UniversalProfile before, double value)
        {
            return EditGyro(before, settings =>
            {
                settings["Sensitivity"] = value;
                settings["VerticalSensitivity"] = value;
            });
        }

        // ---- value span replacement ---------------------------------------------------------------

        [TestMethod]
        public void GyroSens_OnlyTheValueSpanChanges_WithCommentsTabsSpacingAndEveryLineEnding()
        {
            foreach (string eol in new[] { "\r\n", "\n" })
            {
                string text = "# my config" + eol + "RESET_MAPPINGS" + eol + eol + "  # gyro below" + eol +
                    "\tGYRO_SENS   =\t2   # aim" + eol + "GYRO_OFF = E" + eol + eol + "S = SPACE # jump" + eol;
                UniversalProfile before = FromText(text);
                string expected = text.Replace("\tGYRO_SENS   =\t2   # aim", "\tGYRO_SENS   =\t3.5   # aim");
                AssertPatched(text, before, Sens(before, 3.5), expected);
            }
        }

        [TestMethod]
        public void GyroSens_MixedLineEndings_AndAnUnterminatedLine_AreKept()
        {
            string text = "RESET_MAPPINGS\nGYRO_SENS = 2\r\nS = SPACE\n# end";
            UniversalProfile before = FromText(text);
            AssertPatched(text, before, Sens(before, 1.25), "RESET_MAPPINGS\nGYRO_SENS = 1.25\r\nS = SPACE\n# end");

            string last = "RESET_MAPPINGS\r\nGYRO_SENS = 2 # no line ending";
            UniversalProfile lastBefore = FromText(last);
            AssertPatched(last, lastBefore, Sens(lastBefore, 4), "RESET_MAPPINGS\r\nGYRO_SENS = 4 # no line ending");
        }

        [TestMethod]
        public void AVerticalSensitivity_WritesTheTwoNumberForm()
        {
            string text = "GYRO_SENS = 2\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = EditGyro(before, settings => settings["VerticalSensitivity"] = 1.5);
            AssertPatched(text, before, after, "GYRO_SENS = 2 1.5\r\n");
        }

        [TestMethod]
        public void ADuplicateLine_OnlyTheWinningOneIsPatched()
        {
            string text = "GYRO_SENS = 1\r\nS = SPACE\r\nGYRO_SENS = 2 # wins\r\n";
            UniversalProfile before = FromText(text);
            AssertPatched(text, before, Sens(before, 3), "GYRO_SENS = 1\r\nS = SPACE\r\nGYRO_SENS = 3 # wins\r\n");
        }

        [TestMethod]
        public void ALineBeforeTheLastResetMappings_IsNotTheWinningLine()
        {
            string text = "GYRO_SENS = 1\r\nRESET_MAPPINGS\r\nGYRO_SENS = 2\r\nS = SPACE\r\n";
            UniversalProfile before = FromText(text);
            AssertPatched(text, before, Sens(before, 3), "GYRO_SENS = 1\r\nRESET_MAPPINGS\r\nGYRO_SENS = 3\r\nS = SPACE\r\n");
        }

        [TestMethod]
        public void AValueBackToTheDefault_IsWrittenIntoItsLine()
        {
            string text = "RESET_MAPPINGS\r\nGYRO_SENS = 2  # aim\r\nS = SPACE\r\n";
            UniversalProfile before = FromText(text);
            AssertPatched(text, before, Sens(before, 0), "RESET_MAPPINGS\r\nGYRO_SENS = 0  # aim\r\nS = SPACE\r\n");
        }

        [TestMethod]
        public void AValueThatIsTheDefault_WithNoLine_WritesNothing()
        {
            // A Cubic curve is UI only (no line); back to no curve and sensitivity 0 is JSM's default.
            string text = "RESET_MAPPINGS\r\nS = SPACE\r\n";
            UniversalProfile before = Sens(FromText("GYRO_SENS = 2\r\nS = SPACE\r\n"), 2);
            before = EditGyro(before, settings => settings["AccelCurve"] = "Cubic");
            before = FromText(text, before);
            UniversalProfile after = EditGyro(before, settings =>
            {
                settings["AccelCurve"] = "None";
                settings["Sensitivity"] = 0.0;
                settings["VerticalSensitivity"] = 0.0;
            });
            JsmPatchSet result = AssertPatched(text, before, after, text);
            CollectionAssert.Contains(result.ChangedProjections.ToList(), "GYRO_SENS");
            Assert.AreEqual(0, result.Patches.Count);
        }

        // ---- inserting ----------------------------------------------------------------------------

        [TestMethod]
        public void ASettingWithNoLine_GoesAfterTheLastLineOfItsCategory()
        {
            string text = "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\nGYRO_OFF = E # hold\r\n\r\nS = SPACE\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = FromText(text + "GYRO_SPACE = PLAYER_TURN\r\n", before);
            JsmPatchSet result = AssertPatched(text, before, after,
                "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\nGYRO_OFF = E # hold\r\nGYRO_SPACE = PLAYER_TURN\r\n\r\nS = SPACE\r\n");
            Assert.AreEqual(JsmPatchKind.Insert, result.Patches.Single().Kind);
            Assert.AreEqual(4, result.Patches.Single().Line);
        }

        [TestMethod]
        public void AnInsert_IsNeverBeforeTheLastResetMappings()
        {
            string text = "GYRO_SPACE = PLAYER_LEAN\r\nRESET_MAPPINGS\r\nGYRO_SENS = 2\r\nS = SPACE\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = FromText("GYRO_SENS = 2\r\nGYRO_SPACE = PLAYER_TURN\r\nS = SPACE\r\n", before);
            AssertPatched(text, before, after, "GYRO_SPACE = PLAYER_LEAN\r\nRESET_MAPPINGS\r\nGYRO_SENS = 2\r\nGYRO_SPACE = PLAYER_TURN\r\nS = SPACE\r\n");
        }

        [TestMethod]
        public void ACategoryWithNoLines_IsAppendedAfterOneBlankLine()
        {
            string text = "RESET_MAPPINGS\r\nS = SPACE\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = FromText(text + "REAL_WORLD_CALIBRATION = 45.4545\r\n", before);
            AssertPatched(text, before, after, "RESET_MAPPINGS\r\nS = SPACE\r\n\r\nREAL_WORLD_CALIBRATION = 45.4545\r\n");

            // A text that already ends with a blank line gets no second one; LF stays LF.
            string blank = "RESET_MAPPINGS\nS = SPACE\n\n";
            UniversalProfile blankBefore = FromText(blank);
            UniversalProfile blankAfter = FromText(blank + "REAL_WORLD_CALIBRATION = 45.4545\n", blankBefore);
            AssertPatched(blank, blankBefore, blankAfter, "RESET_MAPPINGS\nS = SPACE\n\nREAL_WORLD_CALIBRATION = 45.4545\n");

            // An unterminated last line gets a line ending; the new last line has none.
            string open = "RESET_MAPPINGS\r\nS = SPACE";
            UniversalProfile openBefore = FromText(open);
            UniversalProfile openAfter = FromText(open + "\r\nREAL_WORLD_CALIBRATION = 45.4545\r\n", openBefore);
            AssertPatched(open, openBefore, openAfter, "RESET_MAPPINGS\r\nS = SPACE\r\n\r\nREAL_WORLD_CALIBRATION = 45.4545");
        }

        [TestMethod]
        public void AnEmptyText_GetsTheLineWithNoBlankLineBeforeIt()
        {
            UniversalProfile before = JsmMergeTestKit.Baseline();
            UniversalProfile after = FromText("S = SPACE\r\n", before);
            AssertPatched(string.Empty, before, after, "S = SPACE\r\n");
        }

        [TestMethod]
        public void AnInsertThatALaterLineOverrides_GoesToTheEnd()
        {
            // NO_GYRO_BUTTON (a Macros line after the gyro block) would take a GYRO_OFF inserted in the
            // gyro block straight back.
            string text = "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\nNO_GYRO_BUTTON\r\nS = SPACE\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = FromText("GYRO_SENS = 2\r\nGYRO_OFF = E\r\nS = SPACE\r\n", before);
            AssertPatched(text, before, after, "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\nNO_GYRO_BUTTON\r\nS = SPACE\r\n\r\nGYRO_OFF = E\r\n");
        }

        // ---- bindings -----------------------------------------------------------------------------

        [TestMethod]
        public void ABindingChanged_KeepsItsComment()
        {
            string text = "RESET_MAPPINGS\r\nS = SPACE   # jump\r\nE = R\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = FromText("S = Q\r\nE = R\r\n", before);
            AssertPatched(text, before, after, "RESET_MAPPINGS\r\nS = Q   # jump\r\nE = R\r\n");
        }

        [TestMethod]
        public void ANewBinding_GoesAfterTheLastBinding()
        {
            string text = "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\n\r\nS = SPACE\r\nE = R\r\n# end of file\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = FromText("GYRO_SENS = 2\r\nS = SPACE\r\nE = R\r\nW = Q\r\n", before);
            AssertPatched(text, before, after, "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\n\r\nS = SPACE\r\nE = R\r\nW = Q\r\n# end of file\r\n");
        }

        [TestMethod]
        public void AClearedBinding_BecomesNone_WithNoSpaceBeforeTheComment()
        {
            string text = "RESET_MAPPINGS\r\nS = SPACE   # jump\r\nE = R\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = EditButton(before, UniversalInputId.FaceButtonSouth, payload => ((JArray)payload["Functions"]).Clear());
            JsmPatchSet result = AssertPatched(text, before, after, "RESET_MAPPINGS\r\nS = NONE# jump\r\nE = R\r\n");

            JsmScriptState state = JsmMergeTestKit.State(result.Document.Text);
            Assert.AreEqual("NONE", state.Bindings(JsmButton.S).Base.Text.Trim(), "the patched line means NONE");
        }

        [TestMethod]
        public void AClearedDoublePress_IsARemoval_BecauseNoneHasNoSpaceBeforeTheComment()
        {
            string text = "RESET_MAPPINGS\r\nS = SPACE\r\nS,S = Q    # double\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = FromText("S = SPACE\r\n", before);
            JsmPatchSet result = AssertPatched(text, before, after, "RESET_MAPPINGS\r\nS = SPACE\r\nS,S = NONE# double\r\n");

            // JoyShockMapper compares the removal text literally: with the spaces it is not a removal.
            JsmScriptState patched = JsmMergeTestKit.State(result.Document.Text);
            Assert.IsFalse(patched.Bindings(JsmButton.S).Chords.ContainsKey(JsmButton.S), "the double press is removed");
            JsmScriptState spaced = JsmMergeTestKit.State("S = SPACE\r\nS,S = Q\r\nS,S = NONE    # double\r\n");
            Assert.IsTrue(spaced.Bindings(JsmButton.S).Chords.ContainsKey(JsmButton.S), "NONE followed by spaces is a value, not a removal");
        }

        [TestMethod]
        public void AUiOnlyChange_LeavesTheTextAsItIs()
        {
            // A Wait in front of the key is UI only (its order matters); the line keeps saying "E = R".
            string text = "RESET_MAPPINGS\r\nE = R # interact\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = EditButton(before, UniversalInputId.FaceButtonEast, payload =>
                ((JArray)((JArray)payload["Functions"])[0]["OutputActions"]).Insert(0, new JObject { ["Type"] = "Wait", ["Period"] = 20 }));
            Assert.AreEqual(JsmReadKind.UiOnly, JsmMergeCompiler.Read(after, JsmButton.E).Kind);
            JsmPatchSet result = Patch(text, before, after);
            Assert.IsFalse(result.HasChanges, result.Render());
            Assert.AreEqual(0, result.ChangedProjections.Count);

            // A Wait after the key stays next to an exact binding: nothing to write either.
            UniversalProfile trailing = EditButton(before, UniversalInputId.FaceButtonEast, payload =>
                ((JArray)((JArray)payload["Functions"])[0]["OutputActions"]).Add(new JObject { ["Type"] = "Wait", ["Period"] = 20 }));
            Assert.IsFalse(Patch(text, before, trailing).HasChanges);

            // A gyro curve the text cannot name: GYRO_SENS stays as it is.
            string gyro = "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\n";
            UniversalProfile gyroBefore = FromText(gyro);
            UniversalProfile cubic = EditGyro(gyroBefore, settings => settings["AccelCurve"] = "Cubic");
            Assert.AreEqual(gyro, Patch(gyro, gyroBefore, cubic).Document.Text);
        }

        // ---- settings of every kind ---------------------------------------------------------------

        [TestMethod]
        public void Calibration_VirtualController_AndLightBar_ArePatched()
        {
            string text = "RESET_MAPPINGS\r\nVIRTUAL_CONTROLLER = XBOX # pad\r\nLIGHT_BAR = xFF0000\r\n" +
                "REAL_WORLD_CALIBRATION = 45.4545  # valorant\r\nIN_GAME_SENS = 1\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = FromText("VIRTUAL_CONTROLLER = DS4\r\nLIGHT_BAR = x00FF00\r\nREAL_WORLD_CALIBRATION = 14.2857\r\n", before);
            AssertPatched(text, before, after, "RESET_MAPPINGS\r\nVIRTUAL_CONTROLLER = DS4 # pad\r\nLIGHT_BAR = x00FF00\r\n" +
                "REAL_WORLD_CALIBRATION = 14.2857  # valorant\r\nIN_GAME_SENS = 1\r\n");
        }

        [TestMethod]
        public void AGyroButtonOfTheOtherKind_RewritesTheOldLineOnlyWhenItStillCounts()
        {
            // GYRO_ON and GYRO_OFF share one value: a new GYRO_ON line takes it over, so the GYRO_OFF line stays.
            string text = "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\nGYRO_OFF = E\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = FromText("GYRO_SENS = 2\r\nGYRO_ON = S\r\n", before);
            AssertPatched(text, before, after, "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\nGYRO_OFF = E\r\nGYRO_ON = S\r\n");
        }

        [TestMethod]
        public void ALinearCurveTurnedOff_PutsTheThresholdsBackToTheirDefault()
        {
            string text = "RESET_MAPPINGS\r\nMIN_GYRO_SENS = 1\r\nMAX_GYRO_SENS = 3\r\nMIN_GYRO_THRESHOLD = 5\r\nMAX_GYRO_THRESHOLD = 50\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = FromText("GYRO_SENS = 2\r\n", before);
            AssertPatched(text, before, after,
                "RESET_MAPPINGS\r\nMIN_GYRO_SENS = 1\r\nMAX_GYRO_SENS = 3\r\nMIN_GYRO_THRESHOLD = 0\r\nMAX_GYRO_THRESHOLD = 0\r\nGYRO_SENS = 2\r\n");
        }

        [TestMethod]
        public void AHoldTimeChange_PatchesTheTimingLine_AndNoBinding()
        {
            string text = "RESET_MAPPINGS\r\nHOLD_PRESS_TIME = 200\r\n\r\nE = R Q\r\nS = SPACE W # tap and hold\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = FromText(text.Replace("= 200", "= 300"), before);
            JsmPatchSet result = AssertPatched(text, before, after, text.Replace("= 200", "= 300"));
            Assert.AreEqual("HOLD_PRESS_TIME", result.Patches.Single().Projection);
        }

        // ---- what is never touched ----------------------------------------------------------------

        [TestMethod]
        public void LinesOfCommandsNoProjectionOwns_AndUnknownLines_AreNeverTouched()
        {
            string text = "RESET_MAPPINGS\r\nGYRO_CUTOFF_SPEED = 3\r\nTELEPORT_ME = 1\r\nGYRO_SENS = 2\r\nJSM_DIRECTORY\r\n";
            UniversalProfile before = FromText(text.Replace("TELEPORT_ME = 1\r\n", string.Empty));
            JsmPatchSet result = Patch(text, before, Sens(before, 5));
            Assert.AreEqual(text.Replace("GYRO_SENS = 2", "GYRO_SENS = 5"), result.Document.Text, result.Render());
            AssertOnlyPatchedLinesChanged(result);
        }

        [TestMethod]
        public void AWinningLineWithAnError_IsSkippedAndReported()
        {
            string text = "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\nGYRO_SENS = abc\r\n";
            UniversalProfile before = FromText("GYRO_SENS = 2\r\n");
            JsmPatchSet result = Patch(text, before, Sens(before, 3));
            Assert.AreEqual(text, result.Document.Text);
            JsmSkippedPatch skip = result.Skipped.Single();
            Assert.AreEqual(JsmPatchSkipReason.ErrorLine, skip.Reason);
            Assert.AreEqual(3, skip.Line);
        }

        [TestMethod]
        public void AProjectionTheTextSaysDifferently_IsAConflict_AndTheTextWins()
        {
            // The text was edited (GYRO_SENS 4) after it last described the model (2); the UI then set 3.
            string text = "RESET_MAPPINGS\r\nGYRO_SENS = 4 # mine\r\nS = SPACE\r\n";
            UniversalProfile before = FromText("GYRO_SENS = 2\r\nS = SPACE\r\n");
            UniversalProfile after = FromText("GYRO_SENS = 3\r\nS = Q\r\n", before);
            JsmPatchSet result = Patch(text, before, after);
            Assert.AreEqual("RESET_MAPPINGS\r\nGYRO_SENS = 4 # mine\r\nS = Q\r\n", result.Document.Text, result.Render());
            Assert.AreEqual(JsmPatchSkipReason.Conflict, result.Skipped.Single().Reason);
            JsmDiagnostic note = result.Diagnostics.Single();
            Assert.AreEqual(JsmDiagnosticCodes.SyncConflict, note.Code);
            Assert.AreEqual(JsmSeverity.Info, note.Severity);
            Assert.AreEqual(2, note.Line);
            StringAssert.Contains(note.Message, "3");
        }

        // ---- the self check ---------------------------------------------------------------------

        [TestMethod]
        public void ABrokenRead_IsCaughtByTheSelfCheck_AndItsChangeIsLeftOut()
        {
            // The broken read doubles the sensitivity it reports: what it writes does not merge back.
            JsmProjectionRegistry broken = JsmProjectionRegistry.Default.Select(entry => entry.Name != JsmGyroProjection.SensitivityGroup ? entry :
                entry.WithRead(model =>
                {
                    JsmProjectionRead real = entry.Read(model, new JsmProjectionContext(model));
                    return real.Kind != JsmReadKind.Exact ? real : new JsmProjectionRead(JsmReadKind.Exact,
                        real.Lines.Select(line => new JsmSettingLine(line.Command, JsmFormat.Number(double.Parse(line.Value, System.Globalization.CultureInfo.InvariantCulture) * 2))).ToList(), null);
                }));
            string text = "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\nLIGHT_BAR = xFF0000\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = FromText("GYRO_SENS = 3\r\nLIGHT_BAR = x0000FF\r\n", before);

            JsmPatchSet result = JsmLinePatcher.Patch(JsmDocument.Parse(text, JsmCommandTable.Default), before, after, broken, null);
            TestContext.WriteLine(result.Render());
            Assert.IsFalse(result.Failed);
            Assert.AreEqual("RESET_MAPPINGS\r\nGYRO_SENS = 2\r\nLIGHT_BAR = x0000FF\r\n", result.Document.Text, "the broken change is left out, the other is written");
            Assert.AreEqual(JsmPatchSkipReason.SelfCheck, result.Skipped.Single().Reason);
            Assert.AreEqual(JsmDiagnosticCodes.InternalError, result.Diagnostics.Single().Code);

            // The real read writes it.
            Assert.AreEqual("RESET_MAPPINGS\r\nGYRO_SENS = 3\r\nLIGHT_BAR = x0000FF\r\n", Patch(text, before, after).Document.Text);
        }

        [TestMethod]
        public void AMergeThatAlwaysFails_GivesTheOriginalText_AndJsm0700()
        {
            string text = "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\n";
            UniversalProfile before = FromText(text);
            int calls = 0;
            JsmPatchOptions options = new JsmPatchOptions
            {
                Merge = (model, state) => ++calls <= 2 ? JsmMergeCompiler.Merge(model, state) : throw new InvalidOperationException("boom"),
            };
            JsmPatchSet result = JsmLinePatcher.Patch(JsmDocument.Parse(text, JsmCommandTable.Default), before, Sens(before, 3),
                JsmProjectionRegistry.Default, options);
            Assert.IsTrue(result.Failed || result.Skipped.Any(skip => skip.Reason == JsmPatchSkipReason.SelfCheck), result.Render());
            Assert.AreEqual(text, result.Document.Text);
            Assert.IsTrue(result.Diagnostics.Any(diagnostic => diagnostic.Code == JsmDiagnosticCodes.InternalError));
        }

        [TestMethod]
        public void NullModels_OrNothingChanged_ChangeNothing()
        {
            string text = "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\n";
            UniversalProfile model = FromText(text);
            Assert.IsFalse(Patch(text, null, model).HasChanges);
            Assert.IsFalse(Patch(text, model, null).HasChanges);
            JsmPatchSet same = Patch(text, model, model.Clone());
            Assert.IsFalse(same.HasChanges);
            Assert.AreEqual(0, same.Diagnostics.Count);
            Assert.AreEqual(0, same.ChangedProjections.Count);
            Assert.IsFalse(JsmLinePatcher.Patch(null, model, Sens(model, 3)).Failed);
        }

        [TestMethod]
        public void TheSameInputs_GiveTheSameOutput()
        {
            string text = "RESET_MAPPINGS\r\nGYRO_SENS = 2\r\nS = SPACE\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = FromText("GYRO_SENS = 3\r\nGYRO_SPACE = WORLD_TURN\r\nS = Q\r\nE = W\r\nREAL_WORLD_CALIBRATION = 5.3333\r\n", before);
            JsmPatchSet first = Patch(text, before, after);
            JsmPatchSet second = Patch(text, before.Clone(), after.Clone());
            Assert.AreEqual(first.Document.Text, second.Document.Text);
            Assert.AreEqual(first.Render(), second.Render());
            CollectionAssert.AreEqual(first.Patches.Select(patch => patch.Line).ToList(), first.Patches.Select(patch => patch.Line).OrderBy(line => line).ToList());
            Assert.IsNull(FirstMismatch(after, first.Document.Text));
        }

        // ---- property and fuzz tests --------------------------------------------------------------

        private static readonly string[] comments = { "# note", "   # indented note", "#", "# ---- section ----" };
        private static readonly string[] keys = { "Q", "W", "SPACE", "LMOUSE", "R E", "!C\\ !C/", "NONE", "F1", "LSHIFT" };
        private static readonly string[] numbers = { "0", "0.5", "1", "1.5", "2", "3", "4.25", "16", "45.4545", "5.3333" };
        private static readonly string[] extraLines =
        {
            "GYRO_SPACE = PLAYER_TURN", "GYRO_SENS = 3", "W = Q", "N = F", "HOLD_PRESS_TIME = 250", "GYRO_OFF = E",
            "REAL_WORLD_CALIBRATION = 14.2857", "IN_GAME_SENS = 2", "LIGHT_BAR = x123456", "GYRO_AXIS_Y = INVERTED", "MIN_GYRO_THRESHOLD = 5",
            "UP,UP = X", "VIRTUAL_CONTROLLER = XBOX",
        };

        // Generated text with random comments, blank lines, trailing comments, odd spacing and line
        // endings, and lines after RESET_MAPPINGS swapped around.
        internal static string Scramble(string text, Random random)
        {
            List<string> lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            if (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);
            int body = lines.FindIndex(line => line == "RESET_MAPPINGS") + 1;
            for (int swap = random.Next(4); swap > 0 && lines.Count - body > 1; swap--)
            {
                int a = random.Next(body, lines.Count);
                int b = random.Next(body, lines.Count);
                (lines[a], lines[b]) = (lines[b], lines[a]);
            }

            List<string> result = new List<string>();
            foreach (string line in lines)
            {
                if (random.Next(5) == 0) result.Add(comments[random.Next(comments.Length)]);
                if (random.Next(6) == 0) result.Add(random.Next(2) == 0 ? string.Empty : " \t");
                string written = line;
                if (written.Contains(" = ") && random.Next(4) == 0) written = written.Replace(" = ", random.Next(2) == 0 ? "\t=  " : "=");
                if (written.Contains("=") && random.Next(3) == 0) written += random.Next(2) == 0 ? "   # why" : "\t#c";
                if (random.Next(7) == 0) written = "  " + written;
                result.Add(written);
            }

            StringBuilder builder = new StringBuilder();
            string style = random.Next(3) == 0 ? "\n" : "\r\n";
            for (int i = 0; i < result.Count; i++)
            {
                builder.Append(result[i]);
                bool last = i == result.Count - 1;
                if (last && random.Next(5) == 0) break;
                builder.Append(random.Next(10) == 0 ? (style == "\n" ? "\r\n" : "\n") : style);
            }

            return builder.ToString();
        }

        // A UI edit of the model: the model's own generated text with a few values changed, lines
        // removed (back to the default) or added, merged onto it (only what the text can say changes).
        internal static UniversalProfile UiEdit(UniversalProfile model, Random random, out string edits)
        {
            List<string> lines = JsmExporter.Generate(model).Text.Replace("\r\n", "\n").Split('\n').Where(line => line.Length > 0).ToList();
            List<string> done = new List<string>();
            for (int edit = random.Next(1, 4); edit > 0; edit--)
            {
                List<int> settable = Enumerable.Range(0, lines.Count).Where(i => lines[i].Contains(" = ")).ToList();
                switch (random.Next(4))
                {
                    case 0 when settable.Count > 0:
                    {
                        int i = settable[random.Next(settable.Count)];
                        string head = lines[i].Substring(0, lines[i].IndexOf(" = ", StringComparison.Ordinal));
                        bool binding = JsmCommandTable.Default.TryGet(head.Split(',').Last(), out JsmCommand command) && command.Info.Kind == JsmCommandKind.Button;
                        lines[i] = head + " = " + (binding ? keys[random.Next(keys.Length)] : numbers[random.Next(numbers.Length)]);
                        done.Add("set " + lines[i]);
                        break;
                    }

                    case 1 when settable.Count > 0:
                    {
                        int i = settable[random.Next(settable.Count)];
                        done.Add("remove " + lines[i]);
                        lines.RemoveAt(i);
                        break;
                    }

                    default:
                    {
                        string line = extraLines[random.Next(extraLines.Length)];
                        lines.Add(line);
                        done.Add("add " + line);
                        break;
                    }
                }
            }

            edits = string.Join("; ", done);
            JsmMergeResult merged = JsmMergeCompiler.Merge(model, JsmMergeTestKit.State(string.Join("\r\n", lines) + "\r\n"));
            return merged.Succeeded ? merged.Model : model.Clone();
        }

        [TestMethod]
        public void Property_PatchedTextDescribesTheEditedModel_AndOnlyPatchedLinesChange()
        {
            Random random = new Random(20261012);
            List<(string Name, UniversalProfile Profile)> templates = JsmMergeTestKit.Templates().ToList();
            List<JsmSlotCorpus.Slot> slots = JsmSlotCorpus.Generated(500, JsmExportTestKit.GeneratedSeed + 7);
            List<(string, UniversalProfile)> cases = templates.Concat(Enumerable.Range(0, 2000)
                .Select(i => ("random #" + i, JsmExportTestKit.RandomProfile(random, templates, slots)))).ToList();

            List<string> failures = new List<string>();
            int patched = 0, unchanged = 0, skipped = 0, erroredSkips = 0;
            foreach ((string name, UniversalProfile profile) in cases)
            {
                (string generated, JsmGenerationReport report) = JsmExporter.Generate(profile);
                if (!report.Succeeded)
                {
                    skipped++;
                    continue;
                }

                string text = Scramble(generated, random);
                JsmMergeResult described = JsmMergeCompiler.Merge(profile, JsmMergeTestKit.State(text));
                if (!described.Succeeded)
                {
                    skipped++;
                    continue;
                }

                UniversalProfile before = described.Model;
                UniversalProfile after = UiEdit(before, random, out string edits);
                JsmPatchSet result;
                try
                {
                    result = Patch(text, before, after);
                }
                catch (Exception exception)
                {
                    failures.Add(name + ": threw " + exception);
                    continue;
                }

                // The one justified exception: a key whose line already had an error (the scramble can move
                // VIRTUAL_CONTROLLER below the X_ bindings) is not patched (8.5: never touch an errored line).
                HashSet<string> errored = new HashSet<string>(result.Skipped.Where(skip => skip.Reason == JsmPatchSkipReason.ErrorLine)
                    .Select(skip => skip.Projection), StringComparer.Ordinal);
                erroredSkips += errored.Count;
                string problem = result.Failed ? "failed: " + result.Render()
                    : result.Skipped.Count > errored.Count ? "skipped: " + result.Render()
                    : FirstMismatch(after, result.Document.Text, errored);
                if (problem == null)
                {
                    try
                    {
                        AssertOnlyPatchedLinesChanged(result);
                    }
                    catch (AssertFailedException exception)
                    {
                        problem = exception.Message;
                    }
                }

                if (problem != null)
                {
                    failures.Add(name + " (" + edits + "): " + problem + "\n" + Explain(before, after, result.Document.Text) +
                        "\n<<" + text + ">>\n<<" + result.Document.Text + ">>");
                    if (failures.Count >= 5) break;
                    continue;
                }

                if (result.HasChanges) patched++; else unchanged++;
            }

            TestContext.WriteLine("patched " + patched + ", unchanged " + unchanged + ", skipped " + skipped + ", errored lines left alone " + erroredSkips);
            Assert.AreEqual(0, failures.Count, string.Join("\n\n", failures));
            Assert.IsTrue(patched > 1000, "patched " + patched);
        }

        [TestMethod]
        public void Fuzz_RandomTextsAndModels_NeverThrow()
        {
            Random random = new Random(20261013);
            List<(string Name, UniversalProfile Profile)> templates = JsmMergeTestKit.Templates().ToList();
            List<JsmSlotCorpus.Slot> slots = JsmSlotCorpus.Generated(300, JsmExportTestKit.GeneratedSeed + 8);
            List<UniversalProfile> pool = Enumerable.Range(0, 150).Select(i => JsmExportTestKit.RandomProfile(random, templates, slots)).ToList();
            List<string> problems = new List<string>();
            int changed = 0;
            for (int i = 0; i < 5000; i++)
            {
                UniversalProfile before = pool[random.Next(pool.Count)];
                UniversalProfile after = random.Next(3) == 0 ? UiEdit(before, random, out _) : pool[random.Next(pool.Count)];
                string text = random.Next(2) == 0 ? JsmMergeFuzzTests.Script(random) : Scramble(JsmExporter.Generate(before).Text, random);
                try
                {
                    JsmPatchSet result = Patch(text, before, after);
                    Assert.IsNotNull(result.Document);
                    if (result.Failed)
                    {
                        Assert.AreEqual(text, result.Document.Text, "a failed patch keeps the text");
                        if (result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains("internal error")))
                        {
                            problems.Add("#" + i + ": " + result.Render());
                        }
                    }

                    if (result.HasChanges) changed++;
                }
                catch (Exception exception)
                {
                    problems.Add("#" + i + ": " + exception);
                }

                if (problems.Count >= 5) break;
            }

            TestContext.WriteLine("changed " + changed);
            Assert.AreEqual(0, problems.Count, string.Join("\n\n", problems));
        }
    }
}

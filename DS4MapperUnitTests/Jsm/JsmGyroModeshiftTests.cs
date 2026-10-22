using DS4MapperTest.GyroActions;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels.Jsm;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmMergeTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // Gyro sensitivity modeshifts as the Button Sensitivity Override (JSM_PLAN.md, Step 11, lightweight
    // chords): "A,GYRO_SENS = x y" and MIN/MAX_GYRO_SENS, MIN/MAX_GYRO_THRESHOLD at A. One set of values,
    // written in full; the first line's set when buttons need different ones.
    [TestClass]
    public class JsmGyroModeshiftTests
    {
        public TestContext TestContext { get; set; }

        private const UniversalInputId L = UniversalInputId.LeftShoulder;
        private const UniversalInputId R = UniversalInputId.RightShoulder;
        private const string Prefix = "ButtonSensitivityOverride";

        private static readonly string[] ValueKeys =
        {
            "AccelCurve", "Sensitivity", "VerticalSensitivity", "MinAccelXSens", "MaxAccelXSens", "MinAccelYSens", "MaxAccelYSens",
            "MinGyroThreshold", "MaxGyroThreshold", "PowerVRef", "PowerExponent", "NaturalVHalf",
        };

        private static JObject Gyro(UniversalProfile model) => (JObject)PayloadOf(model, UniversalInputId.Gyroscope)?["Settings"];

        private static string Override(UniversalProfile model)
        {
            JObject settings = Gyro(model);
            return new JObject(settings.Properties().Where(p => p.Name.StartsWith(Prefix, StringComparison.Ordinal))
                .Select(p => new JProperty(p.Name.Substring(Prefix.Length), p.Value.DeepClone()))).ToString(Formatting.None);
        }

        private static List<string> MessagesOn(JsmMergeResult result, int line)
        {
            return result.Diagnostics.Where(diagnostic => diagnostic.Line == line).Select(diagnostic => diagnostic.Message).ToList();
        }

        // ---- merge ------------------------------------------------------------------------------------

        [TestMethod]
        public void TheReadmeAdsExample_IsTheOverrideOnZlf_WrittenInFull()
        {
            JsmMergeResult result = Merge(Baseline(), "GYRO_SENS = 1\nZLF,GYRO_SENS = 0.5 0.4");
            Assert.AreEqual(0, result.Diagnostics.Count, string.Join("; ", result.Diagnostics.Select(d => d.Message)));
            Assert.AreEqual("{\"Enabled\":true,\"Buttons\":\"LTFullPull\",\"EvalCond\":\"Or\",\"Customised\":true,\"AccelCurve\":\"None\"," +
                "\"Sensitivity\":0.5,\"VerticalSensitivity\":0.4,\"MinAccelXSens\":0.5,\"MaxAccelXSens\":0.5,\"MinAccelYSens\":0.4,\"MaxAccelYSens\":0.4," +
                "\"MinGyroThreshold\":0.0,\"MaxGyroThreshold\":0.0,\"PowerVRef\":1.0,\"PowerExponent\":1.0,\"NaturalVHalf\":20.0}", Override(result.Model));
            StringAssert.Contains(result.Report.Render(), "Changed Gyro mode shifts [Gyroscope]: the button sensitivity override, held by ZLF: ZLF,GYRO_SENS = 0.5 0.4");
            Assert.IsTrue(Merge(result.Model, "GYRO_SENS = 1\nZLF,GYRO_SENS = 0.5 0.4").Report.NoChanges, "settled");

            JsmMergeResult zl = Merge(Baseline(), "GYRO_SENS = 1\nZL,GYRO_SENS = 0.5");
            StringAssert.Contains(Override(zl.Model), "\"Buttons\":\"X360_LT\"");
            Assert.AreEqual("ZL,GYRO_SENS = 0.5", JsmGyroProjection.ReadModeshifts(zl.Model).Lines.Single().ToString(), "the name reads back as ZL");
            StringAssert.Contains(Override(zl.Model), "\"Sensitivity\":0.5,\"VerticalSensitivity\":0.5");
        }

        [TestMethod]
        public void NoValueIsZeroByOmission()
        {
            foreach (string text in new[] { "GYRO_SENS = 1\nL,GYRO_SENS = 2", "MIN_GYRO_SENS = 1\nMAX_GYRO_SENS = 3\nMAX_GYRO_THRESHOLD = 180\nL,MIN_GYRO_SENS = 2", "L,GYRO_SENS = 2" })
            {
                JObject settings = Gyro(Merge(Baseline(), text).Model);
                foreach (string key in ValueKeys)
                {
                    Assert.IsNotNull(settings[Prefix + key], text + ": " + key + " is written");
                }

                Assert.AreEqual(1.0, (double)settings[Prefix + "PowerVRef"], text);
                Assert.AreEqual(1.0, (double)settings[Prefix + "PowerExponent"], text);
                Assert.AreEqual(20.0, (double)settings[Prefix + "NaturalVHalf"], text);
            }
        }

        [TestMethod]
        public void SeveralButtons_WithTheSameValues_ShareTheOverride()
        {
            JsmMergeResult result = Merge(Baseline(), "GYRO_SENS = 1\nL,GYRO_SENS = 2\nR,GYRO_SENS = 2\nZRF,GYRO_SENS = 2 2");
            StringAssert.Contains(Override(result.Model), "\"Buttons\":[\"X360_LB\",\"X360_RB\",\"Btn25\"]");
            Assert.AreEqual(0, result.Diagnostics.Count);
        }

        [TestMethod]
        public void DifferentValueSets_TheFirstLinesSetIsApplied_TheOthersAreReported()
        {
            JsmMergeResult result = Merge(Baseline(), "GYRO_SENS = 1\nL,GYRO_SENS = 2\nR,GYRO_SENS = 3\nN,GYRO_SENS = 2");
            StringAssert.Contains(Override(result.Model), "\"Buttons\":[\"X360_LB\",\"X360_Y\"]");
            StringAssert.Contains(Override(result.Model), "\"Sensitivity\":2.0");
            CollectionAssert.AreEqual(new[] { JsmGyroProjection.OneSetMessage }, MessagesOn(result, 3));
            Assert.AreEqual(0, MessagesOn(result, 2).Count + MessagesOn(result, 4).Count);

            JsmMergeResult swapped = Merge(Baseline(), "GYRO_SENS = 1\nR,GYRO_SENS = 3\nL,GYRO_SENS = 2");
            StringAssert.Contains(Override(swapped.Model), "\"Buttons\":\"X360_RB\"");
            CollectionAssert.AreEqual(new[] { JsmGyroProjection.OneSetMessage }, MessagesOn(swapped, 3));
        }

        [TestMethod]
        public void MinMaxAndThresholdModeshifts_ReplaceOnlyTheirValues()
        {
            const string Accel = "MIN_GYRO_SENS = 1\nMAX_GYRO_SENS = 3\nMIN_GYRO_THRESHOLD = 0\nMAX_GYRO_THRESHOLD = 180\n";
            string both = Override(Merge(Baseline(), Accel + "L,MIN_GYRO_SENS = 2\nL,MAX_GYRO_SENS = 6").Model);
            StringAssert.Contains(both, "\"AccelCurve\":\"Linear\"");
            StringAssert.Contains(both, "\"MinAccelXSens\":2.0,\"MaxAccelXSens\":6.0,\"MinAccelYSens\":2.0,\"MaxAccelYSens\":6.0,\"MinGyroThreshold\":0.0,\"MaxGyroThreshold\":180.0");

            string threshold = Override(Merge(Baseline(), Accel + "L,MAX_GYRO_THRESHOLD = 90").Model);
            StringAssert.Contains(threshold, "\"MinAccelXSens\":1.0,\"MaxAccelXSens\":3.0,\"MinAccelYSens\":1.0,\"MaxAccelYSens\":3.0,\"MinGyroThreshold\":0.0,\"MaxGyroThreshold\":90.0");

            string flat = Override(Merge(Baseline(), Accel + "L,GYRO_SENS = 2").Model);
            StringAssert.Contains(flat, "\"AccelCurve\":\"None\",\"Sensitivity\":2.0,\"VerticalSensitivity\":2.0");

            JsmMergeResult clamped = Merge(Baseline(), "GYRO_SENS = 1\nL,MAX_GYRO_SENS = 150");
            StringAssert.Contains(Override(clamped.Model), "\"MaxAccelXSens\":100.0");
            Assert.IsTrue(clamped.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.OutOfRange && d.Line == 2));
        }

        [TestMethod]
        public void LinesTheOverrideCannotTake_AreReported()
        {
            foreach (string chord in new[] { "UP", "LUP", "MIC" })
            {
                JsmMergeResult result = Merge(Baseline(), "GYRO_SENS = 1\n" + chord + ",GYRO_SENS = 2");
                CollectionAssert.AreEqual(new[] { "This button cannot change the gyro sensitivity while held in the app." }, MessagesOn(result, 2), chord);
                Assert.IsNull(Gyro(result.Model)[Prefix + "Enabled"], chord);
            }

            UniversalProfile joystick = Baseline();
            JsmExportTestKit.SetPayload(joystick, UniversalInputId.Gyroscope, JObject.Parse("{\"ActionMode\":\"GyroMouseJoystickAction\",\"Settings\":{}}"));
            CollectionAssert.AreEqual(new[] { "This mode shift has no effect, because the gyro is set up differently on the app's other pages." },
                MessagesOn(Merge(joystick, "L,GYRO_SENS = 2"), 1));

            UniversalProfile cubic = Merge(Baseline(), "GYRO_SENS = 1").Model;
            Gyro(cubic)["AccelCurve"] = "Cubic";
            CollectionAssert.AreEqual(new[] { "This mode shift needs a gyro sensitivity that JoyShockMapper can describe, so it is not applied." },
                MessagesOn(Merge(cubic, "L,GYRO_SENS = 2"), 1));

            JsmMergeResult other = Merge(Baseline(), "L,GYRO_SPACE = WORLD_TURN\nL,STICK_SENS = 2");
            Assert.AreEqual(2, other.Diagnostics.Count(d => d.Code == JsmDiagnosticCodes.Pending));
            foreach (JsmDiagnostic diagnostic in other.Diagnostics)
            {
                // Stick settings have their own message since Step 12a.
                string shown = JsmEditorText.Message(new JsmDiagnosticRow(diagnostic));
                Assert.AreEqual(diagnostic.Line == 2
                    ? "Stick mode shifts are not supported in the app yet. This line is not applied."
                    : "The app cannot change this setting while a button is held yet, so this line has no effect.", shown);
                Assert.IsFalse(JsmEditorText.HasBannedTerm(shown));
            }
        }

        // ---- ownership --------------------------------------------------------------------------------

        [TestMethod]
        public void ATextOwnedOverride_IsSwitchedOffWhenItsLinesGo_AUiOnlyOneIsNeverTouched()
        {
            UniversalProfile owned = Merge(Baseline(), "GYRO_SENS = 1\nL,GYRO_SENS = 2").Model;
            Assert.AreEqual(JsmReadKind.Exact, JsmGyroProjection.ReadModeshifts(owned).Kind);
            JsmMergeResult removed = Merge(owned, "GYRO_SENS = 1");
            Assert.AreEqual(false, (bool)Gyro(removed.Model)[Prefix + "Enabled"]);
            Assert.AreEqual(Override(owned).Replace("\"Enabled\":true", "\"Enabled\":false"), Override(removed.Model), "only switched off");
            CollectionAssert.Contains(removed.Report.ResetBecauseLineGone.ToArray(), JsmGyroProjection.ModeshiftProjection);

            foreach ((string name, Action<JObject> edit) in new (string, Action<JObject>)[]
            {
                ("And with two buttons", s => { s[Prefix + "Buttons"] = new JArray("X360_LB", "X360_RB"); s[Prefix + "EvalCond"] = "And"; }),
                ("a paddle", s => s[Prefix + "Buttons"] = "BtnLGrip"),
                ("not customised", s => s[Prefix + "Customised"] = false),
                ("a cubic curve", s => s[Prefix + "AccelCurve"] = "Cubic"),
            })
            {
                UniversalProfile ui = owned.Clone();
                edit(Gyro(ui));
                Assert.AreEqual(JsmReadKind.UiOnly, JsmGyroProjection.ReadModeshifts(ui).Kind, name);
                foreach (string script in new[] { "GYRO_SENS = 1", "", "GYRO_SENS = 2\nE = X" })
                {
                    Assert.AreEqual(Override(ui), Override(Merge(ui, script).Model), name + " after '" + script + "'");
                }

                (string text, JsmGenerationReport report) = JsmExporter.Generate(ui);
                Assert.IsFalse(text.Contains("L,GYRO_SENS"), name);
                Assert.IsTrue(report.UiOnly.Any(item => item.Feature == "Button sensitivity override"), name + ": " + report.Render());
            }
        }

        // ---- runtime ----------------------------------------------------------------------------------

        private static int Counts(UniversalProfile model, double yaw, Action<JsmRig> hold)
        {
            JsmRig rig = JsmRig.FromModel(model).SetGyro(yaw, 0, 0);
            rig.Tick(100);
            hold?.Invoke(rig);
            rig.Tick(2);
            int before = rig.MouseX;
            rig.Tick(100);
            return rig.MouseX - before;
        }

        // 90 deg/s, 100 reports: 360 counts at GYRO_SENS = 1, 720 with L held at 2 (JsmLightweightChordSpikeTests).
        [TestMethod]
        public void Runtime_TheGyroMovesAfterApply_AndTheSensitivitySwitchesWhileTheButtonIsHeld()
        {
            UniversalProfile model = Merge(Baseline(), "GYRO_SENS = 1\nL,GYRO_SENS = 2").Model;
            Assert.AreEqual("360/720", Counts(model, Math.PI / 2, null) + "/" + Counts(model, Math.PI / 2, r => r.Press(L)));
            Assert.AreEqual(360, Counts(model, Math.PI / 2, r => r.Press(R)), "another button changes nothing");

            UniversalProfile only = Merge(Baseline(), "L,GYRO_SENS = 1").Model;
            Assert.AreEqual("0/359", Counts(only, Math.PI / 2, null) + "/" + Counts(only, Math.PI / 2, r => r.Press(L)), "JSM's base GYRO_SENS is 0");

            // The switch happens in the report of the press and of the release; JoyShockMapper applies a
            // modeshift from the poll after the press, so the app is one report early.
            JsmRig rig = JsmRig.FromModel(model).SetGyro(Math.PI / 2, 0, 0);
            rig.Tick(200);
            List<int> perReport = new List<int>();
            for (int i = 0; i < 12; i++)
            {
                if (i == 4) rig.Press(L);
                if (i == 8) rig.Release(L);
                int before = rig.MouseX;
                rig.Tick(1);
                perReport.Add(rig.MouseX - before);
            }

            Assert.AreEqual("4,4,3,4,7,7,7,8,3,4,3,4", string.Join(",", perReport), "L down in the 5th report, up in the 9th");
        }

        // ---- generator and sync -----------------------------------------------------------------------

        [TestMethod]
        public void TheGenerator_WritesTheModeshiftsAfterTheBaseGyroLines()
        {
            UniversalProfile model = Merge(Baseline(), "GYRO_SENS = 1\nGYRO_ON = R\nE = A\nZLF,GYRO_SENS = 0.5 0.4\nZL,GYRO_SENS = 0.5 0.4").Model;
            JsmExportTestKit.RoundTrip check = JsmExportTestKit.Check(model);
            Assert.IsNull(check.Problem, check.Problem + "\n" + check.Text);
            List<string> lines = check.Text.Split("\r\n").ToList();
            int zlf = lines.IndexOf("ZLF,GYRO_SENS = 0.5 0.4");
            int zl = lines.IndexOf("ZL,GYRO_SENS = 0.5 0.4");
            Assert.IsTrue(zlf > lines.IndexOf("GYRO_SENS = 1") && zlf > lines.IndexOf("GYRO_ON = R") && zl == zlf + 1 && zl < lines.IndexOf("E = A"), check.Text);
        }

        private JsmPatchSet AssertPatched(string text, UniversalProfile before, UniversalProfile after, string expected)
        {
            JsmPatchSet result = JsmLinePatcherTests.Patch(text, before, after);
            TestContext.WriteLine(result.Render());
            Assert.IsFalse(result.Failed, result.Render());
            Assert.AreEqual(expected, result.Document.Text, result.Render());
            Assert.IsNull(JsmLinePatcherTests.FirstMismatch(after, result.Document.Text));
            JsmLinePatcherTests.AssertOnlyPatchedLinesChanged(result);
            Assert.AreEqual(result.Document.Text, JsmLinePatcher.Patch(result.Document, before, after).Document.Text, "patching twice");
            return result;
        }

        private static UniversalProfile EditGyro(UniversalProfile before, Action<JObject> edit) => JsmLinePatcherTests.EditGyro(before, edit);

        [TestMethod]
        public void Sync_UiEditsOfTheOverride_PatchTheLines()
        {
            const string Text = "GYRO_SENS = 1\r\nL,GYRO_SENS = 2\r\nE = A\r\n";
            UniversalProfile before = JsmLinePatcherTests.FromText(Text);

            AssertPatched(Text, before, EditGyro(before, s => s[Prefix + "Sensitivity"] = 2.5), "GYRO_SENS = 1\r\nL,GYRO_SENS = 2.5 2\r\nE = A\r\n");
            AssertPatched(Text, before, EditGyro(before, s => s[Prefix + "Buttons"] = new JArray("X360_LB", "X360_RB")),
                "GYRO_SENS = 1\r\nL,GYRO_SENS = 2\r\nR,GYRO_SENS = 2\r\nE = A\r\n");

            JsmPatchSet off = AssertPatched(Text, before, EditGyro(before, s => s[Prefix + "Enabled"] = false), "GYRO_SENS = 1\r\nE = A\r\n");
            Assert.AreEqual(JsmPatchKind.Delete, off.Patches.Single().Kind);
            AssertPatched("GYRO_SENS = 1\r\nL,GYRO_SENS = 2 # ads\r\nE = A\r\n", before, EditGyro(before, s => s[Prefix + "Enabled"] = false),
                "GYRO_SENS = 1\r\nL,GYRO_SENS = NONE# ads\r\nE = A\r\n");

            UniversalProfile two = JsmLinePatcherTests.FromText("GYRO_SENS = 1\nL,GYRO_SENS = 2\nR,GYRO_SENS = 2");
            AssertPatched("GYRO_SENS = 1\r\nL,GYRO_SENS = 2\r\nR,GYRO_SENS = 2\r\n", two, EditGyro(two, s => s[Prefix + "Buttons"] = "X360_RB"),
                "GYRO_SENS = 1\r\nR,GYRO_SENS = 2\r\n");
        }

        [TestMethod]
        public void Sync_EnablingTheOverrideInTheUi_InsertsItsLinesAfterTheLastGyroLine()
        {
            const string Text = "GYRO_SENS = 1\r\nGYRO_ON = R\r\nE = A\r\n";
            UniversalProfile before = JsmLinePatcherTests.FromText(Text);
            UniversalProfile after = EditGyro(before, s =>
            {
                s[Prefix + "Enabled"] = true;
                s[Prefix + "Buttons"] = "LTFullPull";
                s[Prefix + "Customised"] = true;
                s[Prefix + "AccelCurve"] = "None";
                s[Prefix + "Sensitivity"] = 0.5;
                s[Prefix + "VerticalSensitivity"] = 0.4;
            });
            AssertPatched(Text, before, after, "GYRO_SENS = 1\r\nGYRO_ON = R\r\nZLF,GYRO_SENS = 0.5 0.4\r\nE = A\r\n");
        }

        // The override does not follow later base edits: a line is always the override's own value.
        [TestMethod]
        public void Sync_ABaseEditLeavesTheOverrideAlone_AndTheLineSaysTheOverridesValue()
        {
            const string Text = "GYRO_SENS = 1\r\nL,GYRO_SENS = 2\r\n";
            UniversalProfile before = JsmLinePatcherTests.FromText(Text);
            UniversalProfile after = EditGyro(before, s => { s["Sensitivity"] = 3.0; s["VerticalSensitivity"] = 3.0; });
            JsmPatchSet result = AssertPatched(Text, before, after, "GYRO_SENS = 3\r\nL,GYRO_SENS = 2\r\n");
            Assert.AreEqual(2.0, (double)Gyro(Merge(after, result.Document.Text).Model)[Prefix + "Sensitivity"], "2, never 2 + 2");

            // Thresholds of a linear base: the override's own value appears once it differs from the base.
            const string Accel = "MIN_GYRO_SENS = 1\r\nMAX_GYRO_SENS = 3\r\nMAX_GYRO_THRESHOLD = 180\r\nL,MIN_GYRO_SENS = 2\r\n";
            UniversalProfile linear = JsmLinePatcherTests.FromText(Accel);
            UniversalProfile edited = EditGyro(linear, s => s["MaxGyroThreshold"] = 90.0);
            AssertPatched(Accel, linear, edited, "MIN_GYRO_SENS = 1\r\nMAX_GYRO_SENS = 3\r\nMAX_GYRO_THRESHOLD = 90\r\nL,MIN_GYRO_SENS = 2\r\nL,MAX_GYRO_THRESHOLD = 180\r\n");
        }

        // ---- properties -------------------------------------------------------------------------------

        [TestMethod]
        public void Property_GeneratedProfiles_OwnedOverridesAreWritten_UiOnlyOnesAreNeverTouched()
        {
            Random random = new Random(20261023);
            List<(string Name, UniversalProfile Profile)> templates = Templates().ToList();
            List<JsmSlotCorpus.Slot> slots = JsmSlotCorpus.Generated(200, JsmExportTestKit.GeneratedSeed + 23);
            string[] chords = { "L", "R", "ZL", "ZLF", "N", "-", "L3" };
            string[] commands = { "GYRO_SENS", "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD" };
            string[] values = { "0.5", "2", "1 0.5", "3", "90", "0" };
            List<string> failures = new List<string>();
            int owned = 0, uiOnly = 0;
            for (int i = 0; i < 300 && failures.Count < 5; i++)
            {
                UniversalProfile profile = JsmExportTestKit.RandomProfile(random, templates, slots);
                string modeshifts = string.Join("\n", Enumerable.Range(0, random.Next(4)).Select(_ =>
                    chords[random.Next(chords.Length)] + "," + commands[random.Next(commands.Length)] + " = " + values[random.Next(values.Length)]));
                if (modeshifts.Length > 0)
                {
                    string baseText = JsmExporter.Generate(profile).Text;
                    JsmMergeResult merged = Merge(profile, baseText + "\r\n" + modeshifts);
                    if (merged.Succeeded) profile = merged.Model;
                }

                if (random.Next(4) == 0 && Gyro(profile) != null)
                {
                    Gyro(profile)[Prefix + "Buttons"] = random.Next(2) == 0 ? "BtnLGrip" : (JToken)new JArray("X360_LB", "X360_RB");
                    Gyro(profile)[Prefix + "EvalCond"] = "And";
                }

                JsmSettingRead read = JsmGyroProjection.ReadModeshifts(profile);
                JsmExportTestKit.RoundTrip check = JsmExportTestKit.Check(profile);
                if (check.Problem != null)
                {
                    failures.Add("#" + i + " (" + modeshifts.Replace("\n", "; ") + "): " + check.Problem);
                    continue;
                }

                if (read.Kind == JsmReadKind.Exact)
                {
                    owned++;
                    foreach (JsmSettingLine line in read.Lines)
                    {
                        if (!check.Text.Contains("\r\n" + line + "\r\n")) failures.Add("#" + i + ": " + line + " is not written");
                    }
                }
                else if (read.Kind == JsmReadKind.UiOnly)
                {
                    uiOnly++;
                    foreach (string script in new[] { check.Text, "", "GYRO_SENS = 2" })
                    {
                        string after = Override(Merge(profile, script).Model);
                        if (after != Override(profile))
                        {
                            failures.Add("#" + i + ": a UI only override (" + read.Reasons.FirstOrDefault() + ") was touched by '" + script.Replace("\r\n", "; ") + "': " +
                                Override(profile) + " -> " + after);
                        }
                    }
                }
            }

            TestContext.WriteLine("owned " + owned + ", UI only " + uiOnly);
            Assert.AreEqual(0, failures.Count, string.Join("\n", failures));
            Assert.IsTrue(owned > 20 && uiOnly > 10, owned + " / " + uiOnly);
        }

        [TestMethod]
        public void Fuzz_ModeshiftScripts_NeverThrow_AlwaysValidate_AndSettle()
        {
            Random random = new Random(20261024);
            List<(string Name, UniversalProfile Profile)> templates = Templates().ToList();
            string[] heads = { "L", "R", "ZL", "ZLF", "ZRF", "N", "E", "-", "+", "HOME", "L3", "UP", "LUP", "MIC", "SL", "T1" };
            string[] commands = { "GYRO_SENS", "MIN_GYRO_SENS", "MAX_GYRO_SENS", "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD", "GYRO_SPACE", "GYRO_ON", "STICK_SENS" };
            string[] values = { "0", "0.5", "2 1", "150", "1e40", "NONE", "-1", "PLAYER_TURN", "R", "abc", "90" };
            string[] bases = { "", "GYRO_SENS = 1", "MIN_GYRO_SENS = 1\nMAX_GYRO_SENS = 3\nMAX_GYRO_THRESHOLD = 100", "GYRO_ON = R" };
            List<string> failures = new List<string>();
            for (int i = 0; i < 2000 && failures.Count < 5; i++)
            {
                UniversalProfile start = random.Next(3) == 0 ? Baseline() : templates[random.Next(templates.Count)].Profile.Clone();
                List<string> lines = new List<string> { bases[random.Next(bases.Length)] };
                for (int n = random.Next(1, 6); n > 0; n--)
                {
                    lines.Add(heads[random.Next(heads.Length)] + "," + commands[random.Next(commands.Length)] + " = " + values[random.Next(values.Length)]);
                }

                string script = string.Join("\n", lines);
                try
                {
                    JsmMergeResult result = Merge(start, script);
                    if (!result.Succeeded || !UniversalProfileValidator.Validate(result.Model).IsValid)
                    {
                        failures.Add(script + ": does not validate");
                        continue;
                    }

                    JsmMergeResult again = Merge(result.Model, script);
                    if (!JToken.DeepEquals(JsmGyroProjection.ModeshiftRegion(result.Model), JsmGyroProjection.ModeshiftRegion(again.Model)))
                    {
                        failures.Add(script + ": the override changes on a second merge");
                    }

                    foreach (JsmDiagnostic diagnostic in result.Diagnostics)
                    {
                        if (JsmEditorText.HasBannedTerm(JsmEditorText.Message(new JsmDiagnosticRow(diagnostic)))) failures.Add(script + ": not plain: " + diagnostic.Message);
                    }

                    JsmExporter.Generate(result.Model);
                }
                catch (Exception exception)
                {
                    failures.Add(script + ": threw " + exception);
                }
            }

            Assert.AreEqual(0, failures.Count, string.Join("\n", failures));
        }

        [TestMethod]
        public void TheNewMessages_ArePlain()
        {
            foreach (string message in new[]
            {
                JsmGyroProjection.OneSetMessage,
                "This button cannot change the gyro sensitivity while held in the app.",
                "This mode shift has no effect, because the gyro is set up differently on the app's other pages.",
                "This mode shift needs a gyro sensitivity that JoyShockMapper can describe, so it is not applied.",
                "The app cannot change this setting while a button is held yet, so this line has no effect.",
            })
            {
                Assert.IsFalse(JsmEditorText.HasBannedTerm(message), message);
            }
        }
    }
}

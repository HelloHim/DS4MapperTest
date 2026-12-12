using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmMergeTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // A line removed from the text: an Exact (or Default) projection with no
    // line goes back to JSM's default, touching only its expressible part; a UiOnly projection with
    // no line is left alone; the merge report lists what was reset only because its line is gone.
    [TestClass]
    public class JsmRemovedLineTests
    {
        public TestContext TestContext { get; set; }

        private static string F(string type, string outputs, string settings = null) => JsmButtonSlotTests.F(type, outputs, settings);
        private static string K(string code) => JsmButtonSlotTests.K(code);

        private static string Show(JToken token) => token?.ToString(Formatting.None) ?? "missing";

        private static JObject Gyro(UniversalProfile profile) => (JObject)PayloadOf(profile, UniversalInputId.Gyroscope)["Settings"];

        private static void AddButton(UniversalProfile profile, UniversalInputId input, string functions)
        {
            JsmExportTestKit.SetPayload(profile, input, JObject.Parse("{\"ActionMode\":\"ButtonAction\",\"Functions\":[" + functions + "]}"));
        }

        // The UI only gyro settings an unsaved UI edit typically leaves (residue of the gyro action).
        internal const string GyroResidue =
            "\"DeadZone\":0.2,\"JitterCompensation\":true,\"UseMouseOffset\":true,\"SmoothingEnabled\":true,\"MinThreshold\":0.5," +
            "\"ButtonSensitivityOverrideEnabled\":true,\"Unknown\":{\"kept\":1}";

        internal static readonly string[] GyroResidueKeys =
        {
            "DeadZone", "JitterCompensation", "UseMouseOffset", "SmoothingEnabled", "MinThreshold", "ButtonSensitivityOverrideEnabled", "Unknown",
        };

        private static UniversalProfile WithGyro(string settings)
        {
            UniversalProfile profile = Baseline();
            JsmExportTestKit.SetPayload(profile, UniversalInputId.Gyroscope,
                new JObject { ["ActionMode"] = "GyroMouseAction", ["Settings"] = JObject.Parse(settings) });
            return profile;
        }

        private static void AssertResets(JsmMergeResult result, params string[] expected)
        {
            Assert.AreEqual(string.Join(", ", expected), string.Join(", ", result.Report.ResetBecauseLineGone), result.Report.Render());
        }

        // ---- 8.6(c), row by row -------------------------------------------------------------------

        [TestMethod]
        public void Row_Setting_GyroSens_RevertsToZero_KeepsTheTypeAndEveryOtherKey()
        {
            UniversalProfile profile = WithGyro("{\"AccelCurve\":\"None\",\"Sensitivity\":2.0,\"VerticalSensitivity\":2.0,\"TriggerButtons\":\"AlwaysOn\"," +
                "\"MinAccelXSens\":3.0,\"GyroSpace\":\"LocalSpace\",\"HorizontalControl\":\"Yaw\",\"VerticalControl\":\"Pitch\"," + GyroResidue + "}");
            Assert.AreEqual(JsmReadKind.Exact, JsmGyroProjection.Read(profile).Reads.Single(r => r.Group == "GYRO_SENS").Read.Kind);
            Assert.IsTrue(Merge(profile, "GYRO_SENS = 2").Report.NoChanges, "the line as it stands changes nothing");

            JObject before = (JObject)Gyro(profile).DeepClone();
            JsmMergeResult result = Merge(profile, "");
            JObject after = Gyro(result.Model);

            Assert.AreEqual("GyroMouseAction", (string)PayloadOf(result.Model, UniversalInputId.Gyroscope)["ActionMode"], "GYRO_SENS = 0 never changes the type");
            Assert.AreEqual(0.0, (double)after["Sensitivity"]);
            Assert.AreEqual(0.0, (double)after["VerticalSensitivity"]);
            foreach (JProperty property in before.Properties().Where(p => p.Name != "Sensitivity" && p.Name != "VerticalSensitivity"))
            {
                Assert.IsTrue(JToken.DeepEquals(property.Value, after[property.Name]), property.Name + ": " + Show(after[property.Name]));
            }

            // The other groups read Default and have no line, so they are written with JSM's default
            // too (8.6(c)): that can only add their own keys, with the values the loader uses anyway.
            string[] owned = JsmGyroProjection.OwnedKeys.Values.SelectMany(keys => keys).Distinct().ToArray();
            foreach (JProperty added in after.Properties().Where(p => before[p.Name] == null))
            {
                CollectionAssert.Contains(owned, added.Name, "only owned keys may be added: " + Show(after));
            }

            UniversalProfile expected = profile.Clone();
            Gyro(expected)["Sensitivity"] = 0.0;
            Gyro(expected)["VerticalSensitivity"] = 0.0;
            Assert.IsTrue(JsmModelEquivalence.AreEquivalent(Json(result.Model), Json(expected)),
                JsmModelEquivalence.FirstDifference(Json(result.Model), Json(expected)));
            AssertResets(result, "GYRO_SENS");
        }

        [TestMethod]
        [DataRow("GYRO_SENS = 1.5\nGYRO_SPACE = PLAYER_TURN\nGYRO_AXIS_X = INVERTED\nGYRO_ON = R")]
        [DataRow("MIN_GYRO_SENS = 1\nMAX_GYRO_SENS = 3\nMAX_GYRO_THRESHOLD = 50\nGYRO_AXIS_Y = INVERTED\nMOUSE_Y_FROM_GYRO_AXIS = Z\nMOUSE_X_FROM_GYRO_AXIS = X\nGYRO_OFF = ZL")]
        public void Row_Setting_EveryGyroGroup_RevertsAlone(string text)
        {
            UniversalProfile profile = Merge(Baseline(), text).Model;
            JObject settings = Gyro(profile);
            foreach (JProperty property in JObject.Parse("{" + GyroResidue + "}").Properties()) settings[property.Name] = property.Value;
            Assert.IsTrue(Merge(profile, text).Report.NoChanges);

            string[] lines = text.Split('\n');
            Dictionary<string, JsmReadKind> kinds = JsmGyroProjection.Read(profile).Reads.ToDictionary(r => r.Group, r => r.Read.Kind);
            string[] groups = lines.Select(OwnerOf).ToArray();
            for (int i = 0; i < lines.Length; i++)
            {
                string remaining = string.Join("\n", lines.Where((_, index) => index != i));
                JsmMergeResult result = Merge(profile, remaining);
                if (groups.Count(group => group == groups[i]) > 1)
                {
                    // One of several lines of the group: the group still has a line, so it is
                    // written (changed), not reset.
                    AssertResets(result);
                    continue;
                }

                AssertResets(result, groups[i]);
                // Only the removed group's keys change. (Reads are not compared: whether the axis
                // sources read Exact depends on the gyro space, so removing GYRO_SPACE changes them.)
                Assert.AreEqual(JsmReadKind.Default, JsmGyroProjection.Read(result.Model).Reads.Single(r => r.Group == groups[i]).Read.Kind, lines[i]);
                Assert.AreEqual(JsmReadKind.Exact, kinds[groups[i]], lines[i] + " read Exact before");
                Assert.IsFalse(JToken.DeepEquals(JsmGyroProjection.Region(profile, groups[i]), JsmGyroProjection.Region(result.Model, groups[i])), lines[i]);
                foreach (string group in JsmGyroProjection.Groups.Where(g => !JsmGyroProjection.OwnedKeys[g].Intersect(JsmGyroProjection.OwnedKeys[groups[i]]).Any()))
                {
                    Assert.IsTrue(JToken.DeepEquals(JsmGyroProjection.Region(profile, group), JsmGyroProjection.Region(result.Model, group)),
                        lines[i] + " removed: " + group + " " + Show(JsmGyroProjection.Region(result.Model, group)));
                }

                foreach (string key in GyroResidueKeys)
                {
                    Assert.IsTrue(JToken.DeepEquals(settings[key], Gyro(result.Model)[key]), lines[i] + " removed: " + key);
                }
            }
        }

        [TestMethod]
        public void Row_UiOnly_AnAxisSourceOutsideLocalSpace_IsLeftAlone()
        {
            // The axis sources are exact only in LOCAL space, so in PLAYER_TURN the source reads
            // UiOnly and removing its line changes nothing.
            const string text = "GYRO_SENS = 1\nGYRO_SPACE = PLAYER_TURN\nMOUSE_Y_FROM_GYRO_AXIS = Z";
            UniversalProfile profile = Merge(Baseline(), text).Model;
            Assert.AreEqual(JsmReadKind.UiOnly, JsmGyroProjection.Read(profile).Reads.Single(r => r.Group == "MOUSE_Y_FROM_GYRO_AXIS").Read.Kind);
            JsmMergeResult result = Merge(profile, "GYRO_SENS = 1\nGYRO_SPACE = PLAYER_TURN");
            AssertResets(result);
            Assert.AreEqual("Roll", (string)Gyro(result.Model)["VerticalControl"]);
        }

        [TestMethod]
        public void Row_Binding_RemovesTheJsmFuncs_KeepsResidueFuncs_ButtonNoActionWhenNothingIsLeft()
        {
            UniversalProfile profile = Baseline();
            string residue = F("ChordedPress", K("C"), "{\"Trigger\":\"BtnLGrip\"}");
            AddButton(profile, UniversalInputId.FaceButtonEast, F("NormalPress", K("A")) + "," + residue);
            AddButton(profile, UniversalInputId.FaceButtonWest, F("NormalPress", K("B")));
            Assert.AreEqual(JsmReadKind.Exact, JsmMergeCompiler.Read(profile, JsmButton.E).Kind);
            Assert.AreEqual(JsmReadKind.Exact, JsmMergeCompiler.Read(profile, JsmButton.W).Kind);
            Assert.IsTrue(Merge(profile, "E = A\nW = B").Report.NoChanges);

            JsmMergeResult result = Merge(profile, "");
            Assert.AreEqual("[" + residue + "]", Show(FuncsOf(result.Model, UniversalInputId.FaceButtonEast)));
            Assert.AreEqual("ButtonNoAction", (string)PayloadOf(result.Model, UniversalInputId.FaceButtonWest)["ActionMode"]);
            AssertResets(result, "E", "W");
        }

        [TestMethod]
        [DataRow("UP = A", "UP")]
        [DataRow("ZL = B", "ZL")]
        [DataRow("ZRF = C", "ZRF")]
        [DataRow("LUP = D", "LUP")]
        [DataRow("RLEFT = F", "RLEFT")]
        [DataRow("E = G", "E")]
        [DataRow("N,N = H", "N")]
        public void Row_Binding_EverySlotKind_ResetsAlone(string line, string projection)
        {
            const string text = "ZR_MODE = NO_SKIP\nUP = A\nZL = B\nZRF = C\nLUP = D\nRLEFT = F\nE = G\nN,N = H";
            UniversalProfile profile = Merge(Baseline(), text).Model;
            Assert.IsTrue(Merge(profile, text).Report.NoChanges);

            string remaining = string.Join("\n", text.Split('\n').Where(l => l != line));
            JsmMergeResult result = Merge(profile, remaining);
            AssertResets(result, projection);
            foreach (JsmButtonTarget target in JsmButtonMap.Targets)
            {
                JsmButtonRead read = JsmMergeCompiler.Read(result.Model, target.Button);
                bool expectedLine = remaining.Split('\n').Any(l => l.StartsWith(target.Name + " ", StringComparison.Ordinal) ||
                    l.StartsWith(target.Name + ",", StringComparison.Ordinal));
                Assert.AreEqual(expectedLine ? JsmReadKind.Exact : JsmReadKind.Default, read.Kind, line + " removed: " + target.Name + " " + read);
            }
        }

        [TestMethod]
        public void Row_Timing_RevertsForTheFuncsThatHaveLines_UiOnlyBindingsKeepTheirTimes()
        {
            UniversalProfile profile = Merge(Baseline(), "HOLD_PRESS_TIME = 200\nE = R E\nS = S_\nDBL_PRESS_WINDOW = 300\nN,N = X").Model;
            AddButton(profile, UniversalInputId.FaceButtonWest, F("HoldPress", K("W"), "{\"HoldTime\":450}"));
            Assert.AreEqual(200, JsmMergeCompiler.Consensus(profile).HoldPressTimeMs);
            Assert.AreEqual(JsmReadKind.UiOnly, JsmMergeCompiler.Read(profile, JsmButton.W).Kind);
            Assert.IsTrue(Merge(profile, "HOLD_PRESS_TIME = 200\nE = R E\nS = S_\nDBL_PRESS_WINDOW = 300\nN,N = X").Report.NoChanges);
            string west = Show(PayloadOf(profile, UniversalInputId.FaceButtonWest));

            JsmMergeResult result = Merge(profile, "E = R E\nS = S_\nN,N = X");
            Assert.AreEqual(150, JsmMergeCompiler.Consensus(result.Model).HoldPressTimeMs, Show(FuncsOf(result.Model, UniversalInputId.FaceButtonSouth)));
            Assert.AreEqual(150, (int)FuncsOf(result.Model, UniversalInputId.FaceButtonSouth).Single()["Settings"]["HoldTime"]);
            Assert.AreEqual(150, JsmMergeCompiler.Consensus(result.Model).DblPressWindowMs);
            Assert.AreEqual(west, Show(PayloadOf(result.Model, UniversalInputId.FaceButtonWest)), "the UI only binding keeps 450");
            CollectionAssert.IsSubsetOf(new[] { "HOLD_PRESS_TIME", "DBL_PRESS_WINDOW" }, result.Report.ResetBecauseLineGone.ToArray(), result.Report.Render());
            CollectionAssert.DoesNotContain(result.Report.ResetBecauseLineGone.ToArray(), "E", "E still has its line: it changed, it was not reset");
        }

        [TestMethod]
        public void Row_Calibration_RevertsTo40And1()
        {
            UniversalProfile profile = Merge(Baseline(), "REAL_WORLD_CALIBRATION = 5.3333\nIN_GAME_SENS = 2").Model;
            JsmMergeResult result = Merge(profile, "");
            Assert.AreEqual(40.0, (double)result.Model.ProfileSettings["CalibRwc"]);
            Assert.AreEqual(1.0, (double)result.Model.ProfileSettings["CalibInGameSens"]);
            Assert.AreEqual(JsmReadKind.Default, JsmProfileSettingsProjection.Read(result.Model).Single(r => r.Projection == "REAL_WORLD_CALIBRATION").Read.Kind);
            AssertResets(result, "REAL_WORLD_CALIBRATION");

            JsmMergeResult partly = Merge(profile, "IN_GAME_SENS = 2");
            Assert.AreEqual(40.0, (double)partly.Model.ProfileSettings["CalibRwc"]);
            Assert.AreEqual(2.0, (double)partly.Model.ProfileSettings["CalibInGameSens"]);
            AssertResets(partly);
        }

        [TestMethod]
        public void Row_VirtualController_IsDisabled_KeepingItsOtherSettings()
        {
            UniversalProfile profile = Baseline();
            profile.ProfileSettings["OutputGamepadSettings"] = new JObject { ["Enabled"] = true, ["OutputGamepad"] = "DualShock4", ["ForceFeedbackEnabled"] = true };
            Assert.IsTrue(Merge(profile, "VIRTUAL_CONTROLLER = DS4").Report.NoChanges);

            JsmMergeResult result = Merge(profile, "");
            Assert.AreEqual("{\"Enabled\":false,\"OutputGamepad\":\"DualShock4\",\"ForceFeedbackEnabled\":true}",
                Show(result.Model.ProfileSettings["OutputGamepadSettings"]));
            AssertResets(result, "VIRTUAL_CONTROLLER");
        }

        [TestMethod]
        public void Row_LightBar_RevertsToWhite_KeepingItsOtherSettings()
        {
            UniversalProfile profile = Baseline();
            profile.ProfileSettings["LightbarSettings"] = new JObject
            {
                ["Mode"] = "SolidColor", ["SolidColor"] = new JObject { ["red"] = 0, ["green"] = 255, ["blue"] = 0 }, ["RainbowSecondsCycle"] = 5,
            };
            Assert.IsTrue(Merge(profile, "LIGHT_BAR = x00FF00").Report.NoChanges);

            JsmMergeResult result = Merge(profile, "");
            Assert.AreEqual("{\"Mode\":\"SolidColor\",\"SolidColor\":{\"red\":255,\"green\":255,\"blue\":255},\"RainbowSecondsCycle\":5}",
                Show(result.Model.ProfileSettings["LightbarSettings"]));
            AssertResets(result, "LIGHT_BAR");
        }

        [TestMethod]
        public void Row_UiOnlyWithNoLine_NothingHappens()
        {
            UniversalProfile profile = WithGyro("{\"AccelCurve\":\"Cubic\",\"Sensitivity\":3.0,\"TriggerButtons\":[]," + GyroResidue + "}");
            profile.ProfileSettings["CalibRwc"] = 5.3333;
            profile.ProfileSettings["CalibInGameSens"] = 1.0;
            profile.ProfileSettings["CalibCounts"] = 30303.0;
            profile.ProfileSettings["CalibMode"] = "CountsMode";
            // Vibration on: JoyShockMapper's RUMBLE default, so it writes no line either.
            profile.ProfileSettings["OutputGamepadSettings"] = new JObject { ["Enabled"] = true, ["OutputGamepad"] = "DualSense", ["ForceFeedbackEnabled"] = true };
            profile.ProfileSettings["LightbarSettings"] = new JObject { ["Mode"] = "Rainbow", ["RainbowSecondsCycle"] = 5 };
            AddButton(profile, UniversalInputId.FaceButtonEast, F("HoldPress", K("A"), "{\"HoldTime\":150,\"TurboEnabled\":true,\"TurboDurationMs\":30}"));
            Assert.AreEqual(0, JsmExporter.Generate(profile).Report.LinesWritten, "everything reads UiOnly or Default");

            JObject before = Json(profile);
            JsmMergeResult result = Merge(profile, "");
            JObject after = Json(result.Model);
            AssertResets(result);
            Assert.IsTrue(result.Report.NoChanges, result.Report.Render());
            Assert.IsTrue(JsmModelEquivalence.AreEquivalent(after, before), JsmModelEquivalence.FirstDifference(after, before));

            // Everything UI only is byte equal. The gyro groups that read Default (space, axes) are
            // written with their default, which may only fill in their own keys (8.6(c)).
            Assert.AreEqual(Show(before["profileSettings"]), Show(after["profileSettings"]));
            Assert.AreEqual(Show(PayloadOf(profile, UniversalInputId.FaceButtonEast)), Show(PayloadOf(result.Model, UniversalInputId.FaceButtonEast)));
            Assert.AreEqual(Show(JsmGyroProjection.Region(profile, "GYRO_SENS")), Show(JsmGyroProjection.Region(result.Model, "GYRO_SENS")));
            Assert.AreEqual(Show(JsmGyroProjection.Region(profile, "GYRO_ON")), Show(JsmGyroProjection.Region(result.Model, "GYRO_ON")));
            JObject gyroBefore = (JObject)Gyro(profile);
            foreach (JProperty property in gyroBefore.Properties())
            {
                Assert.IsTrue(JToken.DeepEquals(property.Value, Gyro(result.Model)[property.Name]), property.Name);
            }
        }

        [TestMethod]
        public void Row_ResetMappingsLine_HasNoEffectInItself()
        {
            foreach ((string name, UniversalProfile profile) in Templates().Take(6))
            {
                string with = Json(Merge(profile, "RESET_MAPPINGS\nE = A\nGYRO_SENS = 2").Model).ToString(Formatting.None);
                string without = Json(Merge(profile, "E = A\nGYRO_SENS = 2").Model).ToString(Formatting.None);
                Assert.AreEqual(with, without, name);
            }
        }

        [TestMethod]
        public void Rows_ARemovedStickModeResetsToNoMouse_AChordLineRemovesOnlyItsChordedPress()
        {
            // A stick mode line sets the stick up; with its line gone the stick the text could
            // describe goes back to JoyShockMapper's default NO_MOUSE (8.6(c)).
            UniversalProfile profile = Merge(Baseline(), "E = A").Model;
            JsmMergeResult mode = Merge(profile, "E = A\nRIGHT_STICK_MODE = FLICK");
            Assert.AreEqual("StickFlickStickAction", (string)JsmMergeTestKit.PayloadOf(mode.Model, UniversalInputId.RightStick)["ActionMode"]);
            JsmMergeResult modeGone = Merge(mode.Model, "E = A");
            CollectionAssert.AreEqual(new[] { "RIGHT_STICK_MODE" }, modeGone.Report.ResetBecauseLineGone.ToArray(), modeGone.Report.Render());
            Assert.AreEqual("StickPadAction", (string)JsmMergeTestKit.PayloadOf(modeGone.Model, UniversalInputId.RightStick)["ActionMode"]);

            // A chord line is the Chorded press on its button; removing the line removes only that func.
            JsmMergeResult chord = Merge(profile, "E = A\nW = Q\nL,W = B");
            Assert.IsTrue(chord.Report.Of(JsmMergeEntryKind.Changed).Any(entry => entry.Subject == "L,W"), chord.Report.Render());
            JsmMergeResult removed = Merge(chord.Model, "E = A\nW = Q");
            CollectionAssert.AreEqual(new[] { "L,W" }, removed.Report.ResetBecauseLineGone.ToArray(), removed.Report.Render());
            Assert.AreEqual("[" + F("NormalPress", K("Q"), "{\"Interruptable\":false}") + "]", Show(FuncsOf(removed.Model, UniversalInputId.FaceButtonWest)));
        }

        // ---- empty text -----------------------------------------------------------------------------

        // A profile with something in every projection, Exact and UiOnly, plus UI only content.
        internal static UniversalProfile Rich(UniversalProfile start)
        {
            UniversalProfile profile = Merge(start, "VIRTUAL_CONTROLLER = XBOX\nLIGHT_BAR = x112233\nREAL_WORLD_CALIBRATION = 5.3333\n" +
                "GYRO_SENS = 2\nGYRO_SPACE = PLAYER_TURN\nGYRO_ON = R\nHOLD_PRESS_TIME = 200\nE = R E\nS = X_A\nUP = SCROLLUP\nZL = RMOUSE\nZRF = LMOUSE\nLUP = W\nN,N = Q").Model;
            JObject gyro = Gyro(profile);
            foreach (JProperty property in JObject.Parse("{" + GyroResidue + "}").Properties()) gyro[property.Name] = property.Value;
            AddButton(profile, UniversalInputId.FaceButtonWest, F("HoldPress", K("T"), "{\"HoldTime\":150,\"TurboEnabled\":true,\"TurboDurationMs\":30}"));
            // A Chorded press the text cannot say (its trigger has no JSM name) stays UI only; one it can
            // say is the line "S,R = C".
            AddButton(profile, UniversalInputId.LeftShoulder, F("NormalPress", K("A")) + "," + F("ChordedPress", K("C"), "{\"Trigger\":\"BtnLGrip\"}"));
            AddButton(profile, UniversalInputId.RightShoulder, F("NormalPress", K("B"), "{\"Interruptable\":false}") + "," + F("ChordedPress", K("C"), "{\"Trigger\":\"BtnSouth\"}"));
            profile.ExtensionData["mine"] = new JObject { ["kept"] = true };
            profile.ActionSets[0].Layers.Add(new UniversalProfileActionLayer { Index = 1, Name = "UI layer" });
            return profile;
        }

        [TestMethod]
        public void EmptyText_ResetsEveryExpressibleProjection_AndKeepsAllUiOnlyContent()
        {
            foreach (UniversalProfile start in new[] { Baseline() }.Concat(Templates().Take(8).Select(t => t.Profile)))
            {
                UniversalProfile profile = Rich(start);
                (string text, JsmGenerationReport report) = JsmExporter.Generate(profile);
                Assert.IsTrue(report.Succeeded, report.Render());
                List<string> exactBefore = ExactProjections(profile);
                Assert.IsTrue(exactBefore.Count > 10, string.Join(", ", exactBefore));

                JsmMergeResult result = Merge(profile, "");
                List<string> exactAfter = ExactProjections(result.Model);
                Assert.AreEqual(0, exactAfter.Count, "still Exact after an empty text: " + string.Join(", ", exactAfter));
                CollectionAssert.IsSubsetOf(exactBefore.Where(name => !name.StartsWith("timing ", StringComparison.Ordinal)).ToArray(),
                    result.Report.ResetBecauseLineGone.ToArray(), result.Report.Render());

                foreach (string key in GyroResidueKeys)
                {
                    Assert.IsTrue(JToken.DeepEquals(Gyro(profile)[key], Gyro(result.Model)[key]), key);
                }

                Assert.AreEqual(Show(PayloadOf(profile, UniversalInputId.FaceButtonWest)), Show(PayloadOf(result.Model, UniversalInputId.FaceButtonWest)), "turbo binding");
                Assert.AreEqual("[" + F("ChordedPress", K("C"), "{\"Trigger\":\"BtnLGrip\"}") + "]", Show(FuncsOf(result.Model, UniversalInputId.LeftShoulder)));
                Assert.AreEqual("ButtonNoAction", (string)PayloadOf(result.Model, UniversalInputId.RightShoulder)["ActionMode"], "the text's chord and binding are gone");
                CollectionAssert.IsSubsetOf(new[] { "R", "S,R" }, result.Report.ResetBecauseLineGone.ToArray(), result.Report.Render());
                Assert.AreEqual(Show(Json(profile)["extensionData"]), Show(Json(result.Model)["extensionData"]));
                Assert.AreEqual(Show(Json(profile)["actionSets"][0]["layers"][1]), Show(Json(result.Model)["actionSets"][0]["layers"][1]));
                Assert.AreEqual("GyroMouseAction", (string)PayloadOf(result.Model, UniversalInputId.Gyroscope)["ActionMode"]);
            }
        }

        [TestMethod]
        public void TextWithOnlyResetMappings_IsTheEmptyText()
        {
            foreach (UniversalProfile start in new[] { Baseline() }.Concat(Templates().Take(8).Select(t => t.Profile)))
            {
                UniversalProfile profile = Rich(start);
                JsmMergeResult empty = Merge(profile, "");
                JsmMergeResult reset = Merge(profile, "RESET_MAPPINGS\n# nothing else\n");
                Assert.AreEqual(Json(empty.Model).ToString(Formatting.None), Json(reset.Model).ToString(Formatting.None));
                CollectionAssert.AreEqual(empty.Report.ResetBecauseLineGone.ToArray(), reset.Report.ResetBecauseLineGone.ToArray());
            }
        }

        // The projections that read Exact, by their merge report names.
        private static List<string> ExactProjections(UniversalProfile profile)
        {
            List<string> names = new List<string>();
            names.AddRange(JsmProfileSettingsProjection.Read(profile).Where(r => r.Read.Kind == JsmReadKind.Exact).Select(r => r.Projection));
            names.AddRange(JsmGyroProjection.Read(profile).Reads.Where(r => r.Read.Kind == JsmReadKind.Exact).Select(r => r.Group));
            JsmTimingSettings consensus = JsmMergeCompiler.Consensus(profile);
            names.AddRange(JsmButtonMap.Targets.Where(t => JsmMergeCompiler.Read(profile, t.Button, consensus).Kind == JsmReadKind.Exact).Select(t => t.Name));
            names.AddRange(JsmTimingSettings.Commands.Where(c => consensus.ValueOf(c) != JsmTimingSettings.JsmDefaults.ValueOf(c)).Select(c => "timing " + c));
            return names;
        }

        // ---- unsaved style residue ------------------------------------------------------------------

        [TestMethod]
        public void UnsavedStyleResidue_SurvivesTheRemovalOfEveryLine()
        {
            UniversalProfile profile = Rich(Baseline());
            AddButton(profile, UniversalInputId.FaceButtonNorth, F("NormalPress", K("N")) + "," + F("HoldPress", K("M"), "{\"HoldTime\":200,\"TurboEnabled\":true,\"TurboDurationMs\":40}"));
            (string text, _) = JsmExporter.Generate(profile);
            List<string> lines = text.Split("\r\n").Where(line => line.Length > 0 && !line.StartsWith("#", StringComparison.Ordinal)).ToList();
            string turbo = Show(PayloadOf(profile, UniversalInputId.FaceButtonNorth));

            for (int count = lines.Count; count >= 0; count--)
            {
                JsmMergeResult result = Merge(profile, string.Join("\n", lines.Take(count)));
                foreach (string key in GyroResidueKeys)
                {
                    Assert.IsTrue(JToken.DeepEquals(Gyro(profile)[key], Gyro(result.Model)[key]), count + " lines: " + key);
                }

                Assert.AreEqual(turbo, Show(PayloadOf(result.Model, UniversalInputId.FaceButtonNorth)), count + " lines: turbo hold binding (UI only)");
                Assert.AreEqual(Show(PayloadOf(profile, UniversalInputId.FaceButtonWest)), Show(PayloadOf(result.Model, UniversalInputId.FaceButtonWest)));
                Assert.AreEqual("ChordedPress", (string)FuncsOf(result.Model, UniversalInputId.LeftShoulder).Last()["Type"], count + " lines: residue func");
            }
        }

        // ---- generated text, one line removed at a time ---------------------------------------------

        // Which projection a generated line belongs to (the merge report's name for it).
        private static string OwnerOf(string line)
        {
            string head = line.Substring(0, line.IndexOf('=')).Trim();
            if (head.Contains(','))
            {
                // A chord "S,R" is its own projection; a double press "N,N" is the button's.
                string first = head.Substring(0, head.IndexOf(','));
                return first == head.Substring(head.IndexOf(',') + 1) ? first : head;
            }

            switch (head)
            {
                case "MIN_GYRO_SENS":
                case "MAX_GYRO_SENS":
                case "MIN_GYRO_THRESHOLD":
                case "MAX_GYRO_THRESHOLD":
                case "ACCEL_CURVE":
                case "ACCEL_NATURAL_VHALF":
                case "ACCEL_POWER_VREF":
                case "ACCEL_POWER_EXPONENT":
                case "ACCEL_SIGMOID_MID":
                case "ACCEL_SIGMOID_WIDTH":
                case "ACCEL_JUMP_TAU":
                    return "GYRO_SENS";
                case "ROLL_CONTRIBUTION":
                    return "GYRO_SPACE";
                case "GYRO_SMOOTH_TIME":
                    return "GYRO_SMOOTH_THRESHOLD";
                case "GYRO_CUTOFF_RECOVERY":
                    return "GYRO_CUTOFF_SPEED";
                case "ONE_EURO_SPEED_COEFF":
                    return "ONE_EURO_MIN_CUTOFF";
                case "GYRO_ANGLE_SNAP_EASE":
                    return "GYRO_ANGLE_SNAP";
                case "DECEL_BRAKE_THRESHOLD":
                    return "DECEL_BRAKE_STRENGTH";
                case "GYRO_OFF":
                case "NO_GYRO_BUTTON":
                    return "GYRO_ON";
                case "IN_GAME_SENS":
                    return "REAL_WORLD_CALIBRATION";
                default:
                    return head;
            }
        }

        [TestMethod]
        public void GeneratedText_RemovingEachLine_ChangesOnlyThatProjection()
        {
            Random random = new Random(JsmExportTestKit.GeneratedSeed + 8);
            List<(string Name, UniversalProfile Profile)> templates = Templates().ToList();
            List<JsmSlotCorpus.Slot> slots = JsmSlotCorpus.Generated(300, JsmExportTestKit.GeneratedSeed + 8);
            IEnumerable<(string Name, UniversalProfile Profile)> profiles = templates
                .Concat(Enumerable.Range(0, 60).Select(i => ("random #" + i, JsmExportTestKit.RandomProfile(random, templates, slots))))
                .Concat(new[] { ("rich", Rich(Baseline())) });

            List<string> failures = new List<string>();
            int removed = 0, dependent = 0, profileCount = 0;
            foreach ((string name, UniversalProfile profile) in profiles)
            {
                profileCount++;
                (string text, JsmGenerationReport report) = JsmExporter.Generate(profile);
                Assert.IsTrue(report.Succeeded, name + ": " + report.Render());
                string[] lines = text.Split("\r\n");
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal) || line == "RESET_MAPPINGS" || line.StartsWith("TELEMETRY_", StringComparison.Ordinal) ||
                        JsmTimingSettings.Commands.Any(command => line.StartsWith(command + " ", StringComparison.Ordinal)))
                    {
                        continue;
                    }

                    string remaining = string.Join("\r\n", lines.Where((_, index) => index != i));
                    JsmInterpretResult run = JsmInterpreter.Run(JsmDocument.Parse(remaining, JsmCommandTable.Default), null, null);
                    if (run.HasErrors)
                    {
                        // Removing VIRTUAL_CONTROLLER makes the X_* lines errors (JSM0408): Apply would refuse it.
                        if (!line.StartsWith("VIRTUAL_CONTROLLER", StringComparison.Ordinal))
                        {
                            failures.Add(name + ": removing '" + line + "' leaves errors");
                        }

                        dependent++;
                        continue;
                    }

                    removed++;
                    JsmMergeResult result = JsmMergeCompiler.Merge(profile, run.State);
                    if (!result.Succeeded)
                    {
                        failures.Add(name + ": removing '" + line + "' does not merge");
                        continue;
                    }

                    // The strong check: the merged model generates exactly the remaining lines, so every
                    // other projection still reads as it did and the removed one reads Default.
                    // One known dependency: the axis sources are exact only in LOCAL space, so removing
                    // GYRO_SPACE can make an unchanged source say itself (its keys are checked equal).
                    string again = JsmExporter.Generate(result.Model).Text;
                    // The section headings are the layout's (JsmccLayout), not a projection's.
                    List<string> expected = remaining.Split("\r\n").Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal)).ToList();
                    List<string> actual = again.Split("\r\n").Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal)).ToList();
                    List<string> extra = actual.Where(l => !expected.Contains(l)).ToList();
                    List<string> missing = expected.Where(l => !actual.Contains(l)).ToList();
                    // RUMBLE relays through the virtual controller: with VIRTUAL_CONTROLLER removed there is none,
                    // the app does not keep the vibration option, and RUMBLE reads its default.
                    if (line.StartsWith("VIRTUAL_CONTROLLER ", StringComparison.Ordinal)) missing.RemoveAll(l => l.StartsWith("RUMBLE ", StringComparison.Ordinal));
                    // A YawPlusRoll horizontal source the app made in another space is the same: in LOCAL space it is
                    // GYRO_SPACE = YAW_PLUS_ROLL. And ROLL_CONTRIBUTION says nothing without that space, so it goes with it.
                    if (line.StartsWith("GYRO_SPACE ", StringComparison.Ordinal))
                    {
                        missing.RemoveAll(l => l.StartsWith("ROLL_CONTRIBUTION ", StringComparison.Ordinal));
                    }

                    bool dependentSource = line.StartsWith("GYRO_SPACE ", StringComparison.Ordinal) && missing.Count == 0 &&
                        extra.All(l => l.StartsWith("MOUSE_X_FROM_GYRO_AXIS ", StringComparison.Ordinal) || l.StartsWith("MOUSE_Y_FROM_GYRO_AXIS ", StringComparison.Ordinal) ||
                            l.StartsWith("GYRO_SPACE = YAW_PLUS_ROLL", StringComparison.Ordinal) || l.StartsWith("ROLL_CONTRIBUTION ", StringComparison.Ordinal)) &&
                        new[] { "MOUSE_X_FROM_GYRO_AXIS", "MOUSE_Y_FROM_GYRO_AXIS" }.All(g =>
                            JToken.DeepEquals(JsmGyroProjection.Region(profile, g), JsmGyroProjection.Region(result.Model, g)));
                    // Two more follow from the projection itself: removing the last binding that used a
                    // timing value drops that timing line (the generator writes it only for a binding
                    // that uses it), and removing one of several lines of a projection (MAX_GYRO_THRESHOLD
                    // next to MIN_GYRO_SENS) rewrites that projection, which may then read differently.
                    string owner = OwnerOf(line);
                    bool ownerHasOtherLines = lines.Where((l, index) => index != i && l.Contains('=') && !l.StartsWith("#", StringComparison.Ordinal))
                        .Any(l => OwnerOf(l) == owner);
                    bool isBinding = JsmButtonMap.Targets.Any(target => target.Name == owner);
                    missing.RemoveAll(l => (isBinding && JsmTimingSettings.Commands.Contains(OwnerOf(l))) || (ownerHasOtherLines && OwnerOf(l) == owner));
                    extra.RemoveAll(l => ownerHasOtherLines && OwnerOf(l) == owner);
                    // And the stick modes: removing a stick's mode line makes it NO_MOUSE, which uses only the inner
                    // dead zone, so that stick's other setting lines (its own or a shared form) may go or change
                    // form; every other line stays, and the other stick is left exactly as it was.
                    bool stickMode = owner == "LEFT_STICK_MODE" || owner == "RIGHT_STICK_MODE";
                    if (stickMode)
                    {
                        bool StickSetting(string l) => JsmStickProjection.ImplementedCommands.Contains(OwnerOf(l)) && !OwnerOf(l).EndsWith("_STICK_MODE", StringComparison.Ordinal);
                        missing.RemoveAll(StickSetting);
                        extra.RemoveAll(StickSetting);
                        UniversalInputId other = owner == "LEFT_STICK_MODE" ? UniversalInputId.RightStick : UniversalInputId.LeftStick;
                        if (!JToken.DeepEquals(PayloadOf(profile, other), PayloadOf(result.Model, other)))
                        {
                            failures.Add(name + ": removing '" + line + "' changes the other stick");
                        }
                    }

                    bool? triggerReset = null;
                    if (owner == "ZL_MODE" || owner == "ZR_MODE")
                    {
                        JsmTrigger side = owner == "ZL_MODE" ? JsmTrigger.Left : JsmTrigger.Right;
                        JsmTrigger other = side == JsmTrigger.Left ? JsmTrigger.Right : JsmTrigger.Left;
                        Assert.AreEqual("NO_FULL", JsmTriggerProjection.ReadTrigger(result.Model, side).Mode, name + ": " + line);
                        Assert.IsTrue(JToken.DeepEquals(JsmTriggerProjection.Action(profile, other), JsmTriggerProjection.Action(result.Model, other)), name + ": the other trigger stays unchanged");
                        triggerReset = JsmTriggerProjection.ReadTrigger(profile, side).Mode != "NO_FULL";
                        extra.RemoveAll(l => l == owner + " = NO_FULL");
                        // The new NO_FULL action uses the threshold, and no longer uses the skip delay.
                        bool SharedTriggerSetting(string l) => OwnerOf(l) == "TRIGGER_THRESHOLD" || OwnerOf(l) == "TRIGGER_SKIP_DELAY";
                        missing.RemoveAll(SharedTriggerSetting);
                        extra.RemoveAll(SharedTriggerSetting);
                        string full = side == JsmTrigger.Left ? "ZLF" : "ZRF";
                        missing.RemoveAll(l => OwnerOf(l) == full);
                    }
                    else if (owner == "TRIGGER_THRESHOLD" || owner == "TRIGGER_SKIP_DELAY")
                    {
                        string value = owner == "TRIGGER_THRESHOLD" ? "0.02" : "150";
                        extra.RemoveAll(l => l == owner + " = " + value);
                        var users = JsmTriggerProjection.Read(result.Model).Where(read => read.Readable && JsmTriggerProjection.Uses(read.Mode, owner)).ToArray();
                        Assert.IsTrue(users.Length > 0, name + ": setting still has a user");
                        foreach (var user in users) Assert.AreEqual(value, user.Values[owner], name + ": removed " + line);
                        triggerReset = JsmTriggerProjection.Read(profile).Any(read => read.Readable && JsmTriggerProjection.Uses(read.Mode, owner) && read.Values[owner] != value);
                    }

                    if ((extra.Count > 0 || missing.Count > 0) && !dependentSource)
                    {
                        failures.Add(name + ": removing '" + line + "' regenerates extra [" + string.Join(" | ", extra) + "], missing [" + string.Join(" | ", missing) + "]");
                        continue;
                    }

                    string[] resets = result.Report.ResetBecauseLineGone.ToArray();
                    string[] expectedResets = ownerHasOtherLines || triggerReset == false ? Array.Empty<string>() : new[] { owner };
                    if (!resets.SequenceEqual(expectedResets))
                    {
                        failures.Add(name + ": removing '" + line + "' reports resets [" + string.Join(", ", resets) + "], expected [" + string.Join(", ", expectedResets) + "]");
                    }
                }
            }

            foreach (string failure in failures) TestContext.WriteLine(failure);
            TestContext.WriteLine(profileCount + " profiles, " + removed + " lines removed one at a time, " + dependent + " skipped (VIRTUAL_CONTROLLER with X_* lines)");
            Assert.IsTrue(removed > 300, "lines checked: " + removed);
            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures.Take(5)));
        }
    }
}

using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmMergeTestKit;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmButtonMergeTests
    {
        // A profile with one ButtonAction on the East face button.
        private static UniversalProfile WithEast(string functions, string extraPayload = "")
        {
            UniversalProfile profile = Baseline();
            JObject payload = JObject.Parse("{\"Id\":5,\"ActionMode\":\"ButtonAction\"" + extraPayload + ",\"Functions\":[" + functions + "]}");
            profile.ActionSets[0].Layers[0].Actions.Add(new JObject { ["id"] = 5, ["type"] = "ButtonAction", ["payload"] = payload });
            profile.Bindings.Add(new UniversalProfileBinding { Input = UniversalInputId.FaceButtonEast, ValueKind = UniversalInputValueKind.DigitalButton, Action = 5 });
            return profile;
        }

        private static string F(string type, string outputs, string settings = null) => JsmButtonSlotTests.F(type, outputs, settings);
        private static string K(string code) => JsmButtonSlotTests.K(code);

        private static string Funcs(UniversalProfile profile, UniversalInputId input) => FuncsOf(profile, input)?.ToString(Formatting.None);

        // ---- the before-coding facts ----------------------------------------------------------

        [TestMethod]
        public void TwoInputsMaySharAnActionInTheValidator_ButCaptureWritesOneActionPerInput()
        {
            UniversalProfile shared = WithEast(F("NormalPress", K("A")));
            shared.Bindings.Add(new UniversalProfileBinding { Input = UniversalInputId.FaceButtonWest, ValueKind = UniversalInputValueKind.DigitalButton, Action = 5 });
            Assert.IsTrue(UniversalProfileValidator.Validate(shared).IsValid, "the validator allows sharing");

            UniversalProfile merged = Merge(Baseline(), "CAPTURE = K").Model;
            UniversalProfileBinding capture = merged.Bindings.Single(b => b.Input == UniversalInputId.Capture);
            UniversalProfileBinding click = merged.Bindings.Single(b => b.Input == UniversalInputId.PrimaryTouchSurfaceClick);
            Assert.AreNotEqual(capture.Action, click.Action);
            Assert.AreEqual(Funcs(merged, UniversalInputId.Capture), Funcs(merged, UniversalInputId.PrimaryTouchSurfaceClick));
        }

        [TestMethod]
        public void WritingASharedButtonAction_CopiesItFirst()
        {
            UniversalProfile shared = WithEast(F("NormalPress", K("A")));
            shared.Bindings.Add(new UniversalProfileBinding { Input = UniversalInputId.FaceButtonWest, ValueKind = UniversalInputValueKind.DigitalButton, Action = 5 });
            UniversalProfile merged = Merge(shared, "E = B\nW = A").Model;
            Assert.AreEqual("[{\"Type\":\"Keyboard\",\"Code\":\"B\"}]", FuncsOf(merged, UniversalInputId.FaceButtonEast)[0]["OutputActions"].ToString(Formatting.None));
            Assert.AreEqual("[{\"Type\":\"Keyboard\",\"Code\":\"A\"}]", FuncsOf(merged, UniversalInputId.FaceButtonWest)[0]["OutputActions"].ToString(Formatting.None));
        }

        // ---- the merge decision table ---------------------------------------

        [TestMethod]
        public void ExactAndEqual_LeavesTheActionByteEqual()
        {
            // Explicit default keys and a residue output: a rewrite would normalise them.
            UniversalProfile profile = WithEast("{\"Type\":\"NormalPress\",\"OutputActions\":[" + K("A") + ",{\"Type\":\"Wait\",\"Period\":5}],\"Settings\":{\"Toggle\":false}}");
            string before = Json(profile).ToString(Formatting.None);
            JsmMergeResult result = Merge(profile, "E = A");
            Assert.AreEqual(before, Json(result.Model).ToString(Formatting.None));
            Assert.IsTrue(result.Report.NoChanges, result.Report.Render());
        }

        [TestMethod]
        public void Different_JoinsTheTextAndKeepsTheResidue()
        {
            UniversalProfile profile = WithEast(
                "{\"Type\":\"NormalPress\",\"Note\":\"kept\",\"OutputActions\":[" + K("A") + ",{\"Type\":\"CameraTurn\",\"Angle\":90,\"Duration\":50}],\"Settings\":{\"FireDelayMs\":0,\"Zz\":1}}," +
                F("ChordedPress", K("C"), "{\"Trigger\":\"BtnLGrip\"}"), ",\"Name\":\"mine\",\"Extra\":{\"x\":1}");
            JsmMergeResult result = Merge(profile, "E = B");
            JObject payload = PayloadOf(result.Model, UniversalInputId.FaceButtonEast);
            Assert.AreEqual("mine", (string)payload["Name"]);
            Assert.AreEqual(1, (int)payload["Extra"]["x"]);
            JObject press = (JObject)payload["Functions"][0];
            Assert.AreEqual("kept", (string)press["Note"]);
            Assert.AreEqual(1, (int)press["Settings"]["Zz"]);
            Assert.AreEqual("[{\"Type\":\"Keyboard\",\"Code\":\"B\"},{\"Type\":\"CameraTurn\",\"Angle\":90,\"Duration\":50}]", press["OutputActions"].ToString(Formatting.None));
            Assert.AreEqual("ChordedPress", (string)payload["Functions"][1]["Type"]);
            StringAssert.Contains(result.Report.Render(), "Changed E [FaceButtonEast]: now B");
        }

        [TestMethod]
        public void NoLine_ResetsOnlyTheJsmFuncs()
        {
            UniversalProfile profile = WithEast(F("NormalPress", K("A")) + "," + F("ChordedPress", K("C"), "{\"Trigger\":\"BtnLGrip\"}"));
            JsmMergeResult result = Merge(profile, "");
            Assert.AreEqual("[" + F("ChordedPress", K("C"), "{\"Trigger\":\"BtnLGrip\"}") + "]", Funcs(result.Model, UniversalInputId.FaceButtonEast));
            StringAssert.Contains(result.Report.Render(), "Reset E [FaceButtonEast]");

            JsmMergeResult emptied = Merge(WithEast(F("NormalPress", K("A"))), "");
            Assert.AreEqual("ButtonNoAction", (string)PayloadOf(emptied.Model, UniversalInputId.FaceButtonEast)["ActionMode"]);
            Assert.AreEqual("ButtonNoAction", (string)emptied.Model.ActionSets[0].Layers[0].Actions.Single()["type"]);
        }

        [TestMethod]
        public void UiOnlyWithoutALine_IsLeftAlone()
        {
            UniversalProfile profile = WithEast(F("HoldPress", K("A"), "{\"HoldTime\":150,\"TurboEnabled\":true,\"TurboDurationMs\":30}"));
            string before = Json(profile).ToString(Formatting.None);
            JsmMergeResult result = Merge(profile, "");
            Assert.AreEqual(before, Json(result.Model).ToString(Formatting.None));
        }

        [TestMethod]
        public void UiOnlyWithALine_WritesTheJsmPartAndKeepsTheResidue()
        {
            UniversalProfile profile = WithEast(F("NormalPress", K("A"), "{\"FireDelayMs\":20}") + "," + F("HoldPress", K("E"), "{\"HoldTime\":150}"));
            JsmMergeResult result = Merge(profile, "E = B");
            JArray funcs = FuncsOf(result.Model, UniversalInputId.FaceButtonEast);
            Assert.AreEqual(1, funcs.Count, funcs.ToString(Formatting.None));
            Assert.AreEqual(20, (int)funcs[0]["Settings"]["FireDelayMs"], "fire delay is residue and stays");
            StringAssert.Contains(result.Report.Render(), "KeptUiOnly E [FaceButtonEast]: UI only content kept next to the line");
        }

        [TestMethod]
        public void ConsensusDeviation_MakesOnlyThatBindingUiOnly()
        {
            UniversalProfile profile = WithEast(F("HoldPress", K("A"), "{\"HoldTime\":300}"));
            AddButton(profile, UniversalInputId.FaceButtonSouth, 6, F("HoldPress", K("S"), "{\"HoldTime\":200}"));
            AddButton(profile, UniversalInputId.FaceButtonWest, 7, F("HoldPress", K("W"), "{\"HoldTime\":200}"));
            Assert.AreEqual(200, JsmMergeCompiler.Consensus(profile).HoldPressTimeMs);
            Assert.AreEqual(JsmReadKind.UiOnly, JsmMergeCompiler.Read(profile, DS4MapperTest.Jsm.Commands.JsmButton.E).Kind);
            Assert.AreEqual(JsmReadKind.Exact, JsmMergeCompiler.Read(profile, DS4MapperTest.Jsm.Commands.JsmButton.S).Kind);

            // No line for E: its UI only binding stays; S and W are written by their lines.
            JsmMergeResult result = Merge(profile, "HOLD_PRESS_TIME = 200\nS = S_\nW = W_");
            Assert.AreEqual(300, (int)FuncsOf(result.Model, UniversalInputId.FaceButtonEast)[0]["Settings"]["HoldTime"]);
            Assert.IsTrue(result.Report.NoChanges, result.Report.Render());
        }

        private static void AddButton(UniversalProfile profile, UniversalInputId input, int id, string functions)
        {
            JObject payload = JObject.Parse("{\"Id\":" + id + ",\"ActionMode\":\"ButtonAction\",\"Functions\":[" + functions + "]}");
            profile.ActionSets[0].Layers[0].Actions.Add(new JObject { ["id"] = id, ["type"] = "ButtonAction", ["payload"] = payload });
            profile.Bindings.Add(new UniversalProfileBinding { Input = input, ValueKind = UniversalInputValueKind.DigitalButton, Action = id });
        }

        // ---- containers -----------------------------------------------------------------------

        [TestMethod]
        public void SlAndSr_WriteBothSideButtons()
        {
            JsmMergeResult result = Merge(Baseline(), "SL = A\nSR = B");
            Assert.AreEqual("[" + F("NormalPress", K("A"), "{\"Interruptable\":false}") + "]", Funcs(result.Model, UniversalInputId.LeftSidePrimary));
            Assert.AreEqual("[" + F("NormalPress", K("A"), "{\"Interruptable\":false}") + "]", Funcs(result.Model, UniversalInputId.RightSidePrimary));
            Assert.AreEqual("[" + F("NormalPress", K("B"), "{\"Interruptable\":false}") + "]", Funcs(result.Model, UniversalInputId.LeftSideSecondary));
            Assert.AreEqual("[" + F("NormalPress", K("B"), "{\"Interruptable\":false}") + "]", Funcs(result.Model, UniversalInputId.RightSideSecondary));
            StringAssert.Contains(result.Report.Render(), "the app cannot drive LeftSidePrimary yet");
            Assert.IsTrue(result.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.MergedWithDifference && d.Line == 1));
        }

        [TestMethod]
        public void DPad_WritesIntoOneDPadActionForTheFourInputs()
        {
            JsmMergeResult result = Merge(Baseline(), "UP = W\nLEFT = A");
            int[] ids = new[] { UniversalInputId.DPadUp, UniversalInputId.DPadDown, UniversalInputId.DPadLeft, UniversalInputId.DPadRight }
                .Select(input => result.Model.Bindings.Single(b => b.Input == input).Action).Distinct().ToArray();
            Assert.AreEqual(1, ids.Length);
            JObject payload = PayloadOf(result.Model, UniversalInputId.DPadUp);
            Assert.AreEqual("DPadAction", (string)payload["ActionMode"]);
            Assert.AreEqual("W", (string)payload["Bindings"]["Up"]["Functions"][0]["OutputActions"][0]["Code"]);
            Assert.AreEqual("A", (string)payload["Bindings"]["Left"]["Functions"][0]["OutputActions"][0]["Code"]);
            Assert.IsNull(payload["Bindings"]["Down"]);

            // A translate D-pad is another mode: not touched.
            UniversalProfile translate = Baseline();
            translate.ActionSets[0].Layers[0].Actions.Add(JObject.Parse("{\"id\":1,\"type\":\"DPadTranslateAction\",\"payload\":{\"Id\":1,\"ActionMode\":\"DPadTranslateAction\"}}"));
            foreach (UniversalInputId input in new[] { UniversalInputId.DPadUp, UniversalInputId.DPadDown, UniversalInputId.DPadLeft, UniversalInputId.DPadRight })
            {
                translate.Bindings.Add(new UniversalProfileBinding { Input = input, ValueKind = UniversalInputValueKind.DigitalButton, Action = 1 });
            }

            JsmMergeResult blocked = Merge(translate, "UP = W");
            Assert.IsTrue(blocked.Report.NoChanges);
            StringAssert.Contains(blocked.Report.Render(), "the D-pad is a DPadTranslateAction");
            Assert.IsTrue(blocked.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.Inert));
        }

        [TestMethod]
        public void Triggers_SoftPullAndFullPull()
        {
            JsmMergeResult created = Merge(Baseline(), "ZL = RMOUSE\nZLF = LMOUSE");
            JObject soft = PayloadOf(created.Model, UniversalInputId.LeftTrigger);
            Assert.AreEqual("TriggerButtonAction", (string)soft["ActionMode"]);
            Assert.AreEqual("RightButton", (string)soft["Functions"][0]["OutputActions"][0]["Code"]);
            Assert.IsFalse(created.Model.Bindings.Any(binding => binding.Input == UniversalInputId.LeftTriggerFullPull));
            Assert.AreEqual(0.02, (double)soft["Settings"]["DeadZone"]);
            StringAssert.Contains(created.Report.Render(), "ZLF has no effect while ZL_MODE is NO_FULL");

            UniversalProfile dual = Baseline();
            dual.ActionSets[0].Layers[0].Actions.Add(JObject.Parse("{\"id\":1,\"type\":\"TriggerDualStageAction\",\"payload\":{\"Id\":1,\"ActionMode\":\"TriggerDualStageAction\",\"SoftPull\":{\"Functions\":[]},\"Settings\":{\"DualStageMode\":\"Threshold\"}}}"));
            dual.Bindings.Add(new UniversalProfileBinding { Input = UniversalInputId.LeftTrigger, ValueKind = UniversalInputValueKind.AnalogAxis1D, Action = 1 });
            JObject merged = PayloadOf(Merge(dual, "ZL_MODE = MAY_SKIP\nZL = RMOUSE\nZLF = LMOUSE").Model, UniversalInputId.LeftTrigger);
            Assert.AreEqual("RightButton", (string)merged["SoftPull"]["Functions"][0]["OutputActions"][0]["Code"]);
            Assert.AreEqual("LeftButton", (string)merged["FullPull"]["Functions"][0]["OutputActions"][0]["Code"]);
            Assert.AreEqual("MaySkip", (string)merged["Settings"]["DualStageMode"], "the text owns the trigger mode");
        }

        [TestMethod]
        public void StickDirections_CreateAStickPadOnlyInNoMouseMode()
        {
            JsmMergeResult created = Merge(Baseline(), "LUP = W\nLLEFT = A");
            JObject pad = PayloadOf(created.Model, UniversalInputId.LeftStick);
            Assert.AreEqual("StickPadAction", (string)pad["ActionMode"]);
            Assert.AreEqual("W", (string)pad["Bindings"]["Up"]["Functions"][0]["OutputActions"][0]["Code"]);
            // A later step: the stick merge sets the pad up as JoyShockMapper's NO_MOUSE stick (it was the app's defaults).
            StringAssert.Contains(created.Report.Render(), "Created Left stick [LeftStick]: a Directional Pad set up as JoyShockMapper's NO_MOUSE");
            Assert.AreEqual(0.15, (double)pad["Settings"]["DeadZone"]);
            Assert.IsNull(pad["Settings"]["CircularDeadZone"]);
            Assert.AreEqual(37, (int)pad["Settings"]["DiagonalRange"]);

            // In AIM the stick is a Joystick Mouse and the direction lines change nothing.
            JsmMergeResult otherMode = Merge(Baseline(), "LEFT_STICK_MODE = AIM\nLUP = W");
            Assert.AreEqual("StickMouseAction", (string)PayloadOf(otherMode.Model, UniversalInputId.LeftStick)["ActionMode"]);
            // They do not go to waste: a mode shift into NO_MOUSE finds them where the profile keeps them aside.
            Assert.AreEqual("W", (string)otherMode.Model.ProfileSettings["DormantStickDirections"]["LeftStick"]["Up"]["Functions"][0]["OutputActions"][0]["Code"]);

            UniversalProfile mouse = Baseline();
            mouse.ActionSets[0].Layers[0].Actions.Add(JObject.Parse("{\"id\":1,\"type\":\"StickMouseAction\",\"payload\":{\"Id\":1,\"ActionMode\":\"StickMouseAction\",\"Settings\":{\"OutputCurve\":\"Quadratic\"}}}"));
            mouse.Bindings.Add(new UniversalProfileBinding { Input = UniversalInputId.LeftStick, ValueKind = UniversalInputValueKind.Stick2D, Action = 1 });
            JsmMergeResult blocked = Merge(mouse, "LUP = W");
            Assert.IsTrue(blocked.Report.NoChanges);
            StringAssert.Contains(blocked.Report.Render(), "the line is valid but the left stick is a StickMouseAction in the profile");
        }

        [TestMethod]
        public void Simultaneous_IsWrittenMirroredOnBothButtons()
        {
            JsmMergeResult result = Merge(Baseline(), "L = LSHIFT\nR = E\nL+R = Q");
            JArray left = FuncsOf(result.Model, UniversalInputId.LeftShoulder);
            JArray right = FuncsOf(result.Model, UniversalInputId.RightShoulder);
            JObject leftSim = left.OfType<JObject>().Single(f => (string)f["Type"] == "SimultaneousPress");
            JObject rightSim = right.OfType<JObject>().Single(f => (string)f["Type"] == "SimultaneousPress");
            Assert.AreEqual(DS4MapperTest.MapperUtil.JoypadActionCodes.BtnRShoulder, Enum.Parse<DS4MapperTest.MapperUtil.JoypadActionCodes>((string)leftSim["Settings"]["Trigger"]));
            Assert.AreEqual(DS4MapperTest.MapperUtil.JoypadActionCodes.BtnLShoulder, Enum.Parse<DS4MapperTest.MapperUtil.JoypadActionCodes>((string)rightSim["Settings"]["Trigger"]));
            Assert.AreEqual(50, (int)leftSim["Settings"]["SimultaneousPressTimeMs"]);
            Assert.AreEqual("Q", (string)leftSim["OutputActions"][0]["Code"]);
            // The pairing now follows JSM (JsmSimultaneousParityTests): no difference note, and
            // both halves read Exact; the lower button writes the "L+R" line.
            Assert.IsFalse(result.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.MergedWithDifference));
            JsmButtonRead read = JsmMergeCompiler.Read(result.Model, DS4MapperTest.Jsm.Commands.JsmButton.L);
            Assert.AreEqual(JsmReadKind.Exact, read.Kind, read.Reason);
            Assert.AreEqual("Q", read.Simultaneous.Single().Text);
            Assert.AreEqual(JsmReadKind.Exact, JsmMergeCompiler.Read(result.Model, DS4MapperTest.Jsm.Commands.JsmButton.R).Kind);
            Assert.AreEqual(0, JsmMergeCompiler.Read(result.Model, DS4MapperTest.Jsm.Commands.JsmButton.R).Simultaneous.Count);
        }

        [TestMethod]
        public void Simultaneous_WithAPartnerTheAppCannotWatch_IsDroppedWithAWarning()
        {
            JsmMergeResult result = Merge(Baseline(), "S+MIC = Q");
            Assert.IsNull(PayloadOf(result.Model, UniversalInputId.FaceButtonSouth));
            Assert.IsNull(PayloadOf(result.Model, UniversalInputId.Mute));
            JsmDiagnostic[] warnings = result.Diagnostics.Where(d => d.Code == JsmDiagnosticCodes.Inert).ToArray();
            Assert.AreEqual(2, warnings.Length, "one for each side of the pair");
            Assert.IsTrue(warnings.All(w => w.Severity == JsmSeverity.Warning && w.Line == 1));
            StringAssert.Contains(result.Report.Render(), "NotMerged S+MIC: the app cannot watch MIC for a simultaneous press");
        }

        [TestMethod]
        public void DoublePress_WritesADoublePress_AndNotesAnyRegularPress()
        {
            JsmMergeResult alone = Merge(Baseline(), "N,N = X");
            Assert.AreEqual("[" + F("DoublePress", K("X"), "{\"FirstPressLimitMs\":150,\"DurationMs\":150}") + "]", Funcs(alone.Model, UniversalInputId.FaceButtonNorth));
            Assert.IsFalse(alone.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.MergedWithDifference));

            // Next to a regular press the double press now behaves as JSM (JsmDoublePressParityTests).
            JsmMergeResult withPress = Merge(Baseline(), "N = A\nN,N = X");
            Assert.IsFalse(withPress.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.MergedWithDifference));
        }

        [TestMethod]
        public void Diagonals_AreReportedNotMerged_AButtonChordAndAGyroModeshiftAreMerged()
        {
            JsmMergeResult result = Merge(Baseline(), "L,W = 3\nUP*RIGHT = 2\nZLF,GYRO_SENS = 0.5\nLMINI = A");
            string text = result.Report.Render();
            StringAssert.Contains(text, "Changed L,W [FaceButtonWest]: now a Chorded press on L sending 3");
            StringAssert.Contains(text, "NotMerged UP*RIGHT: a diagonal press needs a new func");
            Assert.IsFalse(text.Contains("RIGHT*UP"), "a diagonal is reported once");
            StringAssert.Contains(text, "Changed Gyro mode shifts [Gyroscope]: the button sensitivity override, held by ZLF: ZLF,GYRO_SENS = 0.5");
            Assert.AreEqual("[" + F("ChordedPress", "{\"Type\":\"Keyboard\",\"Code\":\"N3\"}", "{\"Trigger\":\"X360_LB\"}") + "]",
                Funcs(result.Model, UniversalInputId.FaceButtonWest), "the chord is W's Chorded press on L");
            Assert.IsFalse(result.Diagnostics.Any(d => d.Line == 1), "a merged chord is not flagged");
            Assert.AreEqual(1, result.Diagnostics.Count(d => d.Code == JsmDiagnosticCodes.Pending), "UP*RIGHT, reported once");
        }

        [TestMethod]
        public void PartsWithoutAnAppFunc_AreReported_AndTheRestMerged()
        {
            JsmMergeResult result = Merge(Baseline(), "E = ESC SMALL_RUMBLE\nS = CALIBRATE");
            StringAssert.Contains(Funcs(result.Model, UniversalInputId.FaceButtonEast), "Escape");
            Assert.IsNull(PayloadOf(result.Model, UniversalInputId.FaceButtonSouth), "a line with nothing mergeable leaves the slot alone");
            Assert.AreEqual(2, result.Diagnostics.Count(d => d.Code == JsmDiagnosticCodes.Preserved));
        }

        [TestMethod]
        public void PadOutputs_NeedTheVirtualController()
        {
            JsmMergeResult result = Merge(Baseline(), "VIRTUAL_CONTROLLER = XBOX\nS = X_A");
            Assert.AreEqual("X360_A", (string)FuncsOf(result.Model, UniversalInputId.FaceButtonSouth)[0]["OutputActions"][0]["PadOutput"]);
            Assert.IsNull(PayloadOf(Merge(Baseline(), "S = X_A").Model, UniversalInputId.FaceButtonSouth), "rejected by the interpreter (JSM0408)");
        }

        // ---- properties -------------------------------------------------------------------------

        [TestMethod]
        public void Merge_NeverChangesItsInput_IsDeterministic_AndIdempotent()
        {
            const string script = "W = R E\nE = !C\\ !C/\nN,N = X\nL+R = Q\nZL = ^RMOUSE\\ RMOUSE_\nUP = !1\\ 1\nR3 = !1\\ LMOUSE+ !Q/\nCAPTURE = F12\nLUP = W";
            foreach ((string name, UniversalProfile profile) in Templates().Take(6).Append(("baseline", Baseline())))
            {
                string before = Json(profile).ToString(Formatting.None);
                JsmMergeResult first = Merge(profile, script);
                JsmMergeResult second = Merge(profile, script);
                Assert.AreEqual(before, Json(profile).ToString(Formatting.None), name + ": input changed");
                Assert.AreEqual(Json(first.Model).ToString(Formatting.None), Json(second.Model).ToString(Formatting.None), name + ": not deterministic");
                Assert.AreEqual(first.Report.Render(), second.Report.Render());

                JsmMergeResult again = Merge(first.Model, script);
                Assert.AreEqual(Json(first.Model).ToString(Formatting.None), Json(again.Model).ToString(Formatting.None), name + ": not idempotent");
                Assert.IsTrue(again.Report.NoChanges, name + ": " + again.Report.Render());
            }
        }

        [TestMethod]
        public void Residue_OutsideTheButtonSlots_IsNeverTouched()
        {
            foreach ((string name, UniversalProfile profile) in Templates())
            {
                profile.ExtensionData["mine"] = new JObject { ["kept"] = true };
                // The profile settings the text can say are said, so only the two lines change anything.
                JsmMergeResult result = Merge(profile, ExactSettingLines(profile) + "E = A\nUP = B");
                JObject before = Json(profile);
                JObject after = Json(result.Model);
                Assert.IsTrue(JToken.DeepEquals(before["profileSettings"], after["profileSettings"]), name);
                Assert.IsTrue(JToken.DeepEquals(before["extensionData"], after["extensionData"]), name);
                Assert.IsTrue(JToken.DeepEquals(OtherLayers(before), OtherLayers(after)), name + ": other layers");
                foreach (UniversalProfileBinding binding in profile.Bindings.Where(b => b.ActionSet != 0 || b.ActionLayer != 0))
                {
                    Assert.IsTrue(result.Model.Bindings.Any(b => b.ActionSet == binding.ActionSet && b.ActionLayer == binding.ActionLayer && b.Input == binding.Input && b.Action == binding.Action), name);
                }
            }
        }

        private static JArray OtherLayers(JObject profile)
        {
            JArray layers = new JArray();
            foreach (JObject set in profile["actionSets"].OfType<JObject>())
            {
                foreach (JObject layer in set["layers"].OfType<JObject>())
                {
                    if ((int)set["index"] != 0 || (int)layer["index"] != 0) layers.Add(layer.DeepClone());
                }
            }

            return layers;
        }

        [TestMethod]
        public void TheBaseline_HasOneSetAndLayer_AndAnEmptyScriptChangesNothing()
        {
            UniversalProfile baseline = Baseline();
            Assert.AreEqual(1, baseline.ActionSets.Count);
            Assert.AreEqual(1, baseline.ActionSets[0].Layers.Count);
            Assert.AreEqual(0, baseline.Bindings.Count);
            Assert.IsTrue(UniversalProfileValidator.Validate(baseline).IsValid);
            JsmMergeResult result = Merge(baseline, "");
            Assert.AreEqual(Json(baseline).ToString(Formatting.None), Json(result.Model).ToString(Formatting.None));
            Assert.IsTrue(result.Report.NoChanges);
        }

        [TestMethod]
        public void AFailedValidation_IsAnInternalError_AndNoModel()
        {
            UniversalProfile broken = Baseline();
            broken.DisplayName = string.Empty;
            JsmMergeResult result = JsmMergeCompiler.Merge(broken, State("E = A"));
            Assert.IsNull(result.Model);
            Assert.AreEqual(JsmDiagnosticCodes.InternalError, result.Diagnostics.Single(d => d.Severity == JsmSeverity.Error).Code);
        }
    }
}

using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using System.Text;
using static DS4MapperUnitTests.Jsm.JsmInterpreterTestKit;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmInterpreterTests
    {
        private static JsmDiagnostic Single(JsmInterpretResult result, string code)
        {
            return With(result, code).Single();
        }

        private static string Lines(params string[] lines)
        {
            return string.Join("\r\n", lines);
        }

        // ---- Later lines win -----------------------------------------------------------------------

        [TestMethod]
        public void Rebinding_LaterLineWins_Everywhere()
        {
            JsmInterpretResult result = Run(Lines(
                "E = A", "E = B",
                "L,E = C", "L,E = D",
                "L+R = Q", "L+R = X",
                "UP*RIGHT = 1", "UP*RIGHT = 2",
                "HOLD_PRESS_TIME = 100", "HOLD_PRESS_TIME = 200",
                "L,GYRO_SENS = 1", "L,GYRO_SENS = 2"));

            Assert.AreEqual("B", Binding(result, JsmButton.E));
            Assert.AreEqual("D", Binding(result, JsmButton.E, JsmChordKind.Chord, JsmButton.L));
            Assert.AreEqual("X", Binding(result, JsmButton.L, JsmChordKind.Simultaneous, JsmButton.R));
            Assert.AreEqual("X", Binding(result, JsmButton.R, JsmChordKind.Simultaneous, JsmButton.L));
            Assert.AreEqual("2", Binding(result, JsmButton.UP, JsmChordKind.Diagonal, JsmButton.RIGHT));
            Assert.AreEqual("200", Explicit(result, "HOLD_PRESS_TIME"));
            Assert.AreEqual("2", Explicit(result, "MAX_GYRO_SENS", JsmButton.L));
        }

        [TestMethod]
        public void LaterWins_AlsoAcrossDifferentSpellingsOfTheSameChord()
        {
            JsmInterpretResult result = Run(Lines("L+R = Q", "R+L = X", "UP*RIGHT = 1", "RIGHT*UP = 2"));

            Assert.AreEqual("X", Binding(result, JsmButton.L, JsmChordKind.Simultaneous, JsmButton.R));
            Assert.AreEqual("X", Binding(result, JsmButton.R, JsmChordKind.Simultaneous, JsmButton.L));
            Assert.AreEqual("2", Binding(result, JsmButton.UP, JsmChordKind.Diagonal, JsmButton.RIGHT));
            Assert.AreEqual("2", Binding(result, JsmButton.RIGHT, JsmChordKind.Diagonal, JsmButton.UP));
        }

        [TestMethod]
        public void Overridden_Jsm0401_IsOnTheLoser()
        {
            JsmInterpretResult result = Run(Lines("E = A", "W = Z", "E = B"));

            JsmDiagnostic diagnostic = Single(result, JsmDiagnosticCodes.Overridden);
            Assert.AreEqual(1, diagnostic.Line);
            Assert.IsNull(diagnostic.File);
            Assert.AreEqual(JsmSeverity.Info, diagnostic.Severity);
            StringAssert.Contains(diagnostic.Message, "line 3");
            Assert.AreEqual(1, result.Diagnostics.Count);
            Assert.IsTrue(result.Origins.TryGetButton(JsmButton.E, JsmChordKind.None, JsmButton.NONE, out JsmOrigin origin));
            Assert.AreEqual(3, origin.Line);
        }

        [TestMethod]
        public void Overridden_AWriterOfTwoVariablesIsOverriddenOnlyWhenBothAreReplaced()
        {
            // GYRO_SENS writes MIN_GYRO_SENS and MAX_GYRO_SENS.
            JsmInterpretResult partly = Run(Lines("GYRO_SENS = 1", "MAX_GYRO_SENS = 2"));
            Assert.AreEqual(0, With(partly, JsmDiagnosticCodes.Overridden).Length, "line 1 still wins MIN_GYRO_SENS");

            JsmInterpretResult fully = Run(Lines("GYRO_SENS = 1", "MAX_GYRO_SENS = 2", "MIN_GYRO_SENS = 3"));
            Assert.AreEqual(1, Single(fully, JsmDiagnosticCodes.Overridden).Line);
        }

        [TestMethod]
        public void Overridden_ByADefaultLine()
        {
            JsmInterpretResult result = Run(Lines("HOLD_PRESS_TIME = 200", "HOLD_PRESS_TIME = DEFAULT"));

            Assert.IsNull(Explicit(result, "HOLD_PRESS_TIME"));
            Assert.AreEqual(1, Single(result, JsmDiagnosticCodes.Overridden).Line);
        }

        // ---- RESET_MAPPINGS --------------------------------------------------------------------------

        [TestMethod]
        public void ResetMappings_DiscardsEarlierState_AndMarksEarlierLines()
        {
            JsmInterpretResult result = Run(Lines("E = A", "L,W = B", "HOLD_PRESS_TIME = 200", "RESET_MAPPINGS", "S = C"));

            Assert.IsNull(Binding(result, JsmButton.E));
            Assert.IsNull(Binding(result, JsmButton.W, JsmChordKind.Chord, JsmButton.L));
            Assert.IsNull(Explicit(result, "HOLD_PRESS_TIME"));
            Assert.AreEqual("C", Binding(result, JsmButton.S));
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, With(result, JsmDiagnosticCodes.Overridden).Select(item => item.Line).ToArray());
            Assert.IsTrue(With(result, JsmDiagnosticCodes.Overridden).All(item => item.Message.Contains("line 4")));
        }

        [TestMethod]
        public void ResetMappings_KeepsTheSettingsJoyShockMapperKeeps()
        {
            JsmInterpretResult result = Run(Lines("VIRTUAL_CONTROLLER = XBOX", "RUMBLE = OFF", "ADAPTIVE_TRIGGER = OFF", "HIDE_MINIMIZED = ON",
                "GYRO_SENS = 4", "RESET_MAPPINGS"));

            Assert.AreEqual("XBOX", Explicit(result, "VIRTUAL_CONTROLLER"));
            Assert.AreEqual("OFF", Explicit(result, "RUMBLE"));
            Assert.AreEqual("OFF", Explicit(result, "ADAPTIVE_TRIGGER"));
            Assert.AreEqual("ON", Explicit(result, "HIDE_MINIMIZED"));
            Assert.IsNull(Explicit(result, "MAX_GYRO_SENS"));
            Assert.AreEqual(1, With(result, JsmDiagnosticCodes.Overridden).Length, "only the GYRO_SENS line is overridden");
            Assert.AreEqual(5, Single(result, JsmDiagnosticCodes.Overridden).Line);
        }

        [TestMethod]
        public void ResetMappings_RunsTheOnResetText_BeforeLineOne_AndAfterEveryReset()
        {
            JsmInterpretResult before = Run("S = C", null, "E = Z\r\nHOME = CALIBRATE CALIBRATE");
            Assert.AreEqual("Z", Binding(before, JsmButton.E));
            Assert.IsTrue(before.Origins.TryGetButton(JsmButton.E, JsmChordKind.None, JsmButton.NONE, out JsmOrigin origin));
            Assert.AreEqual(JsmInterpreter.OnResetName, origin.File);
            Assert.AreEqual(1, origin.Line);

            JsmInterpretResult after = Run(Lines("E = A", "RESET_MAPPINGS", "W = B"), null, "E = Z");
            Assert.AreEqual("Z", Binding(after, JsmButton.E), "OnReset ran again after the reset");
            Assert.AreEqual("B", Binding(after, JsmButton.W));
            Assert.IsTrue(With(after, JsmDiagnosticCodes.Overridden).Any(item => item.File == JsmInterpreter.OnResetName && item.Line == 1),
                "the first OnReset run is overridden by the reset");
        }

        [TestMethod]
        public void ResetMappings_InsideOnReset_IsACycleNotAnEndlessLoop()
        {
            JsmInterpretResult result = Run("RESET_MAPPINGS", null, "RESET_MAPPINGS");

            Assert.IsTrue(With(result, JsmDiagnosticCodes.IncludeCycle).Length >= 1);
        }

        [TestMethod]
        public void ResetMappings_ForgetsTheMacros()
        {
            JsmInterpretResult result = Run(Lines("COUNTER_OS_MOUSE_SPEED", "RESET_MAPPINGS"));

            Assert.AreEqual(0, result.State.Macros.Count);
        }

        // ---- NONE removes a chord -------------------------------------------------------------------------

        [TestMethod]
        public void ChordRemoval_ByNone_ForButtons()
        {
            JsmInterpretResult result = Run(Lines("L,W = 3", "L,W = NONE", "R,W = 4"));

            Assert.IsNull(Binding(result, JsmButton.W, JsmChordKind.Chord, JsmButton.L));
            Assert.AreEqual("4", Binding(result, JsmButton.W, JsmChordKind.Chord, JsmButton.R));
            Assert.AreEqual(0, With(result, JsmDiagnosticCodes.ChordRemovalOfNothing).Length);
            Assert.AreEqual(1, Single(result, JsmDiagnosticCodes.Overridden).Line);
        }

        [TestMethod]
        public void ChordRemoval_ByNone_ForSettings()
        {
            JsmInterpretResult result = Run(Lines("L,STICK_SENS = 100", "L,STICK_SENS = NONE", "STICK_SENS = 360"));

            Assert.IsNull(Explicit(result, "STICK_SENS", JsmButton.L));
            Assert.AreEqual("360", Explicit(result, "STICK_SENS"));
            Assert.AreEqual(0, result.State.Settings.ChordsOf("STICK_SENS").Count);
        }

        [TestMethod]
        public void ChordRemoval_OfAChordThatDoesNotExist_IsJsm0406()
        {
            JsmInterpretResult buttons = Run("L,W = NONE");
            JsmDiagnostic diagnostic = Single(buttons, JsmDiagnosticCodes.ChordRemovalOfNothing);
            Assert.AreEqual(JsmSeverity.Info, diagnostic.Severity);
            Assert.AreEqual(1, diagnostic.Line);

            Assert.AreEqual(1, With(Run("L,STICK_SENS = NONE"), JsmDiagnosticCodes.ChordRemovalOfNothing).Length);
            Assert.AreEqual(1, With(Run("L+R = NONE"), JsmDiagnosticCodes.ChordRemovalOfNothing).Length);
        }

        [TestMethod]
        public void ChordRemoval_NoneWithSpacesBeforeTheComment_IsNotARemoval_LikeJoyShockMapper()
        {
            // JoyShockMapper compares the text it receives ("NONE   ") with "NONE".
            JsmInterpretResult result = Run(Lines("L,W = 3", "L,W = NONE   # undo"));

            Assert.AreEqual("NONE", Binding(result, JsmButton.W, JsmChordKind.Chord, JsmButton.L), "the chord now holds the NONE binding");

            JsmInterpretResult trimmed = Run(Lines("L,W = 3", "L,W = NONE# undo", "R,W = 4", "R,W = NONE"));
            Assert.IsNull(Binding(trimmed, JsmButton.W, JsmChordKind.Chord, JsmButton.L));
            Assert.IsNull(Binding(trimmed, JsmButton.W, JsmChordKind.Chord, JsmButton.R));
        }

        [TestMethod]
        public void ChordRemoval_NoneBackslash_AssignsNoButtonToTheGyroSetting()
        {
            JsmInterpretResult result = Run(Lines("GYRO_OFF = R3", "ZLF,GYRO_OFF = NONE\\"));

            Assert.AreEqual("R3", Explicit(result, JsmSettingKeys.GyroButton));
            Assert.AreEqual("NONE\\", Explicit(result, JsmSettingKeys.GyroButton, JsmButton.ZLF));

            JsmInterpretResult removed = Run(Lines("GYRO_OFF = R3", "ZLF,GYRO_OFF = NONE\\", "ZLF,GYRO_OFF = NONE"));
            Assert.IsNull(Explicit(removed, JsmSettingKeys.GyroButton, JsmButton.ZLF), "plain NONE removes the modeshift");
        }

        [TestMethod]
        public void BaseValue_NoneOnAGyroButton_IsNoButton_NotARemoval()
        {
            JsmInterpretResult result = Run("GYRO_ON = NONE");

            Assert.AreEqual("NONE", Explicit(result, JsmSettingKeys.GyroButton));
        }

        // ---- GYRO_ON and GYRO_OFF -------------------------------------------------------------------

        [TestMethod]
        public void GyroOnAndGyroOff_ReplaceEachOther()
        {
            JsmInterpretResult result = Run(Lines("GYRO_ON = L3", "GYRO_OFF = R3"));

            Assert.AreEqual("R3", Explicit(result, JsmSettingKeys.GyroButton));
            Assert.IsTrue(result.State.Settings.TryGetExplicit(JsmSettingKeys.GyroButton, JsmButton.NONE, out JsmValue value));
            Assert.AreEqual("GYRO_OFF", value.Name);
            Assert.AreEqual(1, Single(result, JsmDiagnosticCodes.Overridden).Line);
            Assert.IsNull(Explicit(result, "GYRO_ON"), "there is no separate GYRO_ON variable");

            JsmInterpretResult reverse = Run(Lines("GYRO_OFF = R3", "GYRO_ON = L3"));
            Assert.IsTrue(reverse.State.Settings.TryGetExplicit(JsmSettingKeys.GyroButton, JsmButton.NONE, out JsmValue on));
            Assert.AreEqual("GYRO_ON", on.Name);
            Assert.AreEqual("L3", on.Format());
        }

        [TestMethod]
        public void GyroButton_AcceptsSticks_AndNoGyroButtonResetsIt()
        {
            Assert.AreEqual("RIGHT_STICK", Explicit(Run("GYRO_OFF = RIGHT_STICK"), JsmSettingKeys.GyroButton));

            JsmInterpretResult result = Run(Lines("GYRO_OFF = R3", "L,GYRO_ON = L3", "NO_GYRO_BUTTON"));
            Assert.IsNull(Explicit(result, JsmSettingKeys.GyroButton));
            Assert.IsNull(Explicit(result, JsmSettingKeys.GyroButton, JsmButton.L), "do_NO_GYRO_BUTTON resets the variable and its chords");
            Assert.AreEqual(2, With(result, JsmDiagnosticCodes.Overridden).Length);
        }

        // ---- Simultaneous and diagonal presses -----------------------------------------------------------

        [TestMethod]
        public void SimultaneousPress_IsStoredUnderBothButtons()
        {
            JsmInterpretResult result = Run("L+R = Q");

            Assert.AreEqual("Q", Binding(result, JsmButton.R, JsmChordKind.Simultaneous, JsmButton.L));
            Assert.AreEqual("Q", Binding(result, JsmButton.L, JsmChordKind.Simultaneous, JsmButton.R));
            Assert.IsNull(Binding(result, JsmButton.L), "the buttons themselves stay unbound");
            Assert.IsTrue(result.Origins.TryGetButton(JsmButton.L, JsmChordKind.Simultaneous, JsmButton.R, out _));
            Assert.IsTrue(result.Origins.TryGetButton(JsmButton.R, JsmChordKind.Simultaneous, JsmButton.L, out _));
        }

        [TestMethod]
        public void DiagonalPress_IsStoredUnderBothButtons()
        {
            JsmInterpretResult result = Run("UP*RIGHT = 2");

            Assert.AreEqual("2", Binding(result, JsmButton.RIGHT, JsmChordKind.Diagonal, JsmButton.UP));
            Assert.AreEqual("2", Binding(result, JsmButton.UP, JsmChordKind.Diagonal, JsmButton.RIGHT));
        }

        [TestMethod]
        public void DoublePress_IsAChordKeyedByTheButtonItself()
        {
            JsmInterpretResult result = Run("N,N = X");

            Assert.AreEqual("X", Binding(result, JsmButton.N, JsmChordKind.Chord, JsmButton.N));

            JsmInterpretResult removed = Run(Lines("N,N = X", "N,N = NONE"));
            Assert.IsNull(Binding(removed, JsmButton.N, JsmChordKind.Chord, JsmButton.N));
        }

        [TestMethod]
        public void SimultaneousPress_RemovedByNone_LeavesTheNoneBindingOnThePartner_LikeJoyShockMapper()
        {
            // "L+R = NONE" runs on R: R's variable is erased, but the listener already gave L's variable "NONE".
            JsmInterpretResult result = Run(Lines("L+R = Q", "L+R = NONE"));

            Assert.IsNull(Binding(result, JsmButton.R, JsmChordKind.Simultaneous, JsmButton.L));
            Assert.AreEqual("NONE", Binding(result, JsmButton.L, JsmChordKind.Simultaneous, JsmButton.R));
        }

        // ---- SL and SR ---------------------------------------------------------------------------------------

        [TestMethod]
        public void SlAndSr_WriteBothUnderlyingButtons()
        {
            JsmInterpretResult result = Run(Lines("SL = A", "SR = B"));

            Assert.AreEqual("A", Binding(result, JsmButton.LSL));
            Assert.AreEqual("A", Binding(result, JsmButton.RSL));
            Assert.AreEqual("B", Binding(result, JsmButton.LSR));
            Assert.AreEqual("B", Binding(result, JsmButton.RSR));
            Assert.IsNull(Binding(result, JsmButton.L));
        }

        [TestMethod]
        public void SlAndSr_InAChord_AndAsChordButtons()
        {
            JsmInterpretResult chorded = Run("E,SL = A");
            Assert.AreEqual("A", Binding(chorded, JsmButton.LSL, JsmChordKind.Chord, JsmButton.E));
            Assert.AreEqual("A", Binding(chorded, JsmButton.RSL, JsmChordKind.Chord, JsmButton.E));

            JsmInterpretResult asChord = Run("SL,E = A");
            Assert.AreEqual("A", Binding(asChord, JsmButton.E, JsmChordKind.Chord, JsmButton.LSL));
            Assert.AreEqual("A", Binding(asChord, JsmButton.E, JsmChordKind.Chord, JsmButton.RSL));

            JsmInterpretResult setting = Run("SL,GYRO_SENS = 2");
            Assert.AreEqual("2", Explicit(setting, "MAX_GYRO_SENS", JsmButton.LSL));
            Assert.AreEqual("2", Explicit(setting, "MAX_GYRO_SENS", JsmButton.RSL));
        }

        [TestMethod]
        public void SlPlusSr_PairsLslWithLsrAndRslWithRsr()
        {
            // The shipped xbox_joycons.txt has "SL+SR = X_RS" (see JsmSideButtonTests for the rest).
            JsmInterpretResult result = Run(Lines("VIRTUAL_CONTROLLER = XBOX", "SL+SR = X_RS"));

            Assert.AreEqual("X_RS", Binding(result, JsmButton.LSL, JsmChordKind.Simultaneous, JsmButton.LSR));
            Assert.AreEqual("X_RS", Binding(result, JsmButton.LSR, JsmChordKind.Simultaneous, JsmButton.LSL));
            Assert.AreEqual("X_RS", Binding(result, JsmButton.RSL, JsmChordKind.Simultaneous, JsmButton.RSR));
            Assert.IsNull(Binding(result, JsmButton.LSL, JsmChordKind.Simultaneous, JsmButton.RSR), "no pairing across the two sides");
        }

        // ---- Includes ----------------------------------------------------------------------------------------

        [TestMethod]
        public void Include_RunsAsIfPastedAtThatPoint()
        {
            JsmInMemoryIncludeResolver resolver = new JsmInMemoryIncludeResolver().Add("inc.txt", "E = B\r\nW = W1");

            JsmInterpretResult between = Run(Lines("E = A", "inc.txt", "W = Y"), resolver);
            Assert.AreEqual("B", Binding(between, JsmButton.E), "the include came after line 1");
            Assert.AreEqual("Y", Binding(between, JsmButton.W), "line 3 came after the include");

            JsmInterpretResult before = Run(Lines("inc.txt", "E = A"), resolver);
            Assert.AreEqual("A", Binding(before, JsmButton.E));
        }

        [TestMethod]
        public void Include_OriginsCarryTheFileName_AndOverridesAreReportedInThatFile()
        {
            JsmInMemoryIncludeResolver resolver = new JsmInMemoryIncludeResolver().Add("GyroConfigs/Base.txt", "E = B\r\n# c\r\nS = C");

            JsmInterpretResult result = Run(Lines("inc_not_used = 1", "GyroConfigs/Base.txt", "E = A"), resolver);

            Assert.IsTrue(result.Origins.TryGetButton(JsmButton.S, JsmChordKind.None, JsmButton.NONE, out JsmOrigin origin));
            Assert.AreEqual("base", origin.File);
            Assert.AreEqual(3, origin.Line);
            JsmDiagnostic overridden = Single(result, JsmDiagnosticCodes.Overridden);
            Assert.AreEqual("base", overridden.File);
            Assert.AreEqual(1, overridden.Line);
            StringAssert.Contains(overridden.Message, "line 3");
        }

        [TestMethod]
        public void Include_FindsFilesByNameOnly()
        {
            JsmInMemoryIncludeResolver resolver = new JsmInMemoryIncludeResolver().Add("GyroConfigs/_3Dmouse.txt", "E = B");

            foreach (string path in new[] { "_3dmouse.txt", "GyroConfigs\\_3DMOUSE.TXT", "Other/Folder/_3Dmouse.txt", "\"GyroConfigs/_3Dmouse.txt\"" })
            {
                Assert.AreEqual("B", Binding(Run(path, resolver), JsmButton.E), path);
            }
        }

        [TestMethod]
        public void Include_NotFound_IsJsm0601()
        {
            JsmInterpretResult result = Run(Lines("E = A", "GyroConfigs/missing.txt", "W = B"));

            JsmDiagnostic diagnostic = Single(result, JsmDiagnosticCodes.IncludeNotFound);
            Assert.AreEqual(JsmSeverity.Error, diagnostic.Severity);
            Assert.AreEqual(2, diagnostic.Line);
            Assert.AreEqual("A", Binding(result, JsmButton.E), "the script goes on");
            Assert.AreEqual("B", Binding(result, JsmButton.W));
        }

        [TestMethod]
        public void Include_Cycle_IsJsm0602()
        {
            JsmInMemoryIncludeResolver resolver = new JsmInMemoryIncludeResolver()
                .Add("a.txt", "E = A\r\nb.txt").Add("b.txt", "W = B\r\na.txt").Add("self.txt", "self.txt");

            JsmInterpretResult result = Run("a.txt", resolver);
            JsmDiagnostic cycle = Single(result, JsmDiagnosticCodes.IncludeCycle);
            Assert.AreEqual(JsmSeverity.Error, cycle.Severity);
            Assert.AreEqual("b", cycle.File);
            Assert.AreEqual(2, cycle.Line);
            Assert.AreEqual("A", Binding(result, JsmButton.E));
            Assert.AreEqual("B", Binding(result, JsmButton.W));

            Assert.AreEqual(1, With(Run("self.txt", resolver), JsmDiagnosticCodes.IncludeCycle).Length);
        }

        [TestMethod]
        public void Include_Depth16Works_And17Fails()
        {
            // main -> f1 -> f2 -> ... ; f(n) sets a marker button and includes f(n+1).
            JsmButton[] markers = { JsmButton.UP, JsmButton.DOWN, JsmButton.LEFT, JsmButton.RIGHT, JsmButton.L, JsmButton.ZL, JsmButton.E,
                JsmButton.S, JsmButton.N, JsmButton.W, JsmButton.R, JsmButton.ZR, JsmButton.HOME, JsmButton.LSL, JsmButton.LSR, JsmButton.RSL, JsmButton.RSR };
            JsmInMemoryIncludeResolver resolver = new JsmInMemoryIncludeResolver();
            for (int i = 1; i <= 17; i++)
            {
                string next = i < 17 ? "\r\nf" + (i + 1) + ".txt" : string.Empty;
                resolver.Add("f" + i, JsmButtons.NameOf(markers[i - 1]) + " = X" + next);
            }

            JsmInterpretResult result = Run("f1.txt", resolver);

            for (int i = 1; i <= 16; i++)
            {
                Assert.AreEqual("X", Binding(result, markers[i - 1]), "file f" + i + " ran");
            }

            Assert.IsNull(Binding(result, markers[16]), "f17 is deeper than 16 and does not run");
            JsmDiagnostic diagnostic = Single(result, JsmDiagnosticCodes.IncludeCycle);
            Assert.AreEqual("f16", diagnostic.File);
            StringAssert.Contains(diagnostic.Message, "f17");

            // Sixteen levels deep exactly is fine.
            JsmInMemoryIncludeResolver shorter = new JsmInMemoryIncludeResolver();
            for (int i = 1; i <= 16; i++)
            {
                shorter.Add("f" + i, i < 16 ? "f" + (i + 1) + ".txt" : "E = X");
            }

            JsmInterpretResult fine = Run("f1.txt", shorter);
            Assert.AreEqual("X", Binding(fine, JsmButton.E));
            Assert.AreEqual(0, fine.Diagnostics.Count);
        }

        [TestMethod]
        public void Include_WithoutAResolver_IsNotFound()
        {
            Assert.AreEqual(1, With(JsmInterpreter.Run(JsmDocument.Parse("GyroConfigs/x.txt", Table)), JsmDiagnosticCodes.IncludeNotFound).Length);
        }

        // ---- The virtual controller order --------------------------------------------------------------------

        [TestMethod]
        public void VirtualControllerButtons_AreRejectedBeforeVirtualController_AndAcceptedAfter()
        {
            JsmInterpretResult before = Run(Lines("E = X_A", "VIRTUAL_CONTROLLER = XBOX"));
            Assert.IsNull(Binding(before, JsmButton.E));
            JsmDiagnostic rejected = Single(before, JsmDiagnosticCodes.NeedsVirtualController);
            Assert.AreEqual(JsmSeverity.Error, rejected.Severity);
            Assert.AreEqual(1, rejected.Line);

            JsmInterpretResult after = Run(Lines("VIRTUAL_CONTROLLER = XBOX", "E = X_A"));
            Assert.AreEqual("X_A", Binding(after, JsmButton.E));
            Assert.AreEqual(0, after.Diagnostics.Count);

            Assert.AreEqual("PS_CROSS", Binding(Run(Lines("VIRTUAL_CONTROLLER = DS4", "E = PS_CROSS")), JsmButton.E));
            Assert.IsNull(Binding(Run(Lines("VIRTUAL_CONTROLLER = NONE", "E = PS_CROSS")), JsmButton.E));
        }

        [TestMethod]
        public void VirtualControllerButtons_AlsoInChordsAndSimultaneousPresses()
        {
            Assert.IsNull(Binding(Run("L,E = X_A"), JsmButton.E, JsmChordKind.Chord, JsmButton.L));
            Assert.IsNull(Binding(Run("L+R = X_A"), JsmButton.L, JsmChordKind.Simultaneous, JsmButton.R));
            Assert.AreEqual("X_A", Binding(Run(Lines("VIRTUAL_CONTROLLER = XBOX", "L,E = X_A")), JsmButton.E, JsmChordKind.Chord, JsmButton.L));
        }

        [TestMethod]
        public void ModesThatNeedAVirtualController_AreRejectedUntilItIsSet()
        {
            JsmInterpretResult result = Run(Lines("ZL_MODE = X_LT", "LEFT_STICK_MODE = RIGHT_STICK", "GYRO_OUTPUT = PS_MOTION",
                "VIRTUAL_CONTROLLER = XBOX", "ZL_MODE = X_LT", "LEFT_STICK_MODE = RIGHT_STICK", "GYRO_OUTPUT = PS_MOTION"));

            Assert.AreEqual("X_LT", Explicit(result, "ZL_MODE"));
            Assert.AreEqual("RIGHT_STICK", Explicit(result, "LEFT_STICK_MODE"));
            Assert.IsNull(Explicit(result, "GYRO_OUTPUT"), "PS_MOTION needs VIRTUAL_CONTROLLER = DS4, not XBOX");
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 7 }, With(result, JsmDiagnosticCodes.NeedsVirtualController).Select(item => item.Line).ToArray());
        }

        [TestMethod]
        public void ModesNotNeedingAVirtualController_AreFine()
        {
            JsmInterpretResult result = Run(Lines("ZL_MODE = NO_SKIP", "LEFT_STICK_MODE = AIM", "GYRO_OUTPUT = MOUSE", "RIGHT_STICK_MODE = HYBRID_AIM"));

            Assert.AreEqual(0, result.Diagnostics.Count);
            Assert.AreEqual("HYBRID_AIM", Explicit(result, "RIGHT_STICK_MODE"));
        }

        // ---- Filters ------------------------------------------------------------------------------------------------

        [TestMethod]
        public void FilterRejection_KeepsTheCurrentValue()
        {
            // SIM_PRESS_WINDOW is 50 ms; HOLD_PRESS_TIME must be above it.
            JsmInterpretResult result = Run(Lines("HOLD_PRESS_TIME = 200", "HOLD_PRESS_TIME = 30"));

            Assert.AreEqual("200", Explicit(result, "HOLD_PRESS_TIME"));
            Assert.AreEqual(1, With(result, JsmDiagnosticCodes.OutOfRange).Length);
            Assert.AreEqual(0, With(result, JsmDiagnosticCodes.Overridden).Length, "the rejected line wrote nothing");

            JsmInterpretResult fresh = Run("HOLD_PRESS_TIME = 30");
            Assert.IsNull(Explicit(fresh, "HOLD_PRESS_TIME"), "nothing was stored");
        }

        [TestMethod]
        public void FilterOrderMatters_HoldPressTimeSeesTheSimPressWindowSetSoFar()
        {
            Assert.IsNull(Explicit(Run(Lines("SIM_PRESS_WINDOW = 120", "HOLD_PRESS_TIME = 100")), "HOLD_PRESS_TIME"));
            Assert.AreEqual("100", Explicit(Run(Lines("HOLD_PRESS_TIME = 100", "SIM_PRESS_WINDOW = 120")), "HOLD_PRESS_TIME"));
        }

        [TestMethod]
        public void Filters_ClampLikeJoyShockMapper()
        {
            JsmInterpretResult result = Run(Lines("LEFT_STICK_DEADZONE_INNER = 2", "FLICK_SNAP_STRENGTH = -1", "GYRO_CUTOFF_SPEED = -5",
                "IN_GAME_SENS = 0", "GRID_SIZE = 9 9", "GRID_SIZE = 2.7 3.2", "RETURN_DEADZONE_ANGLE = 200", "TICK_TIME = 500"));

            Assert.AreEqual("1", Explicit(result, "LEFT_STICK_DEADZONE_INNER"));
            Assert.AreEqual("0", Explicit(result, "FLICK_SNAP_STRENGTH"));
            Assert.AreEqual("0", Explicit(result, "GYRO_CUTOFF_SPEED"));
            Assert.AreEqual("0.0001", Explicit(result, "IN_GAME_SENS"));
            Assert.AreEqual("2 3", Explicit(result, "GRID_SIZE"), "9x9 is rejected, 2.7x3.2 is floored");
            Assert.AreEqual("90", Explicit(result, "RETURN_DEADZONE_ANGLE"));
            Assert.AreEqual("100", Explicit(result, "TICK_TIME"));
            Assert.AreEqual(1, With(result, JsmDiagnosticCodes.OutOfRange).Count(item => item.Line == 5), "rejected GRID_SIZE");
        }

        [TestMethod]
        public void UnreadableValues_ChangeNothing()
        {
            JsmInterpretResult result = Run(Lines("STICK_SENS = 100", "STICK_SENS = abc", "STICK_SENS = nan", "LEFT_STICK_MODE = FLICKY", "RUMBLE = maybe"));

            Assert.AreEqual("100", Explicit(result, "STICK_SENS"));
            Assert.IsNull(Explicit(result, "LEFT_STICK_MODE"));
            Assert.IsNull(Explicit(result, "RUMBLE"));
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.ExpectedNumber, JsmDiagnosticCodes.NotFinite, JsmDiagnosticCodes.NotAllowedValue, JsmDiagnosticCodes.NotAllowedValue },
                Codes(result));
        }

        [TestMethod]
        public void Values_AreStoredAs32BitFloats_AndEnumSpellingsAreNormalised()
        {
            JsmInterpretResult result = Run(Lines("VIRTUAL_CONTROLLER = XBOX", "REAL_WORLD_CALIBRATION = 5.3333", "GYRO_AXIS_X = -1", "GYRO_AXIS_Y = 1", "ZL_MODE = PS_L2", "FLICK_SNAP_MODE = 8"));

            Assert.AreEqual("5.3333", Explicit(result, "REAL_WORLD_CALIBRATION"));
            Assert.AreEqual("INVERTED", Explicit(result, "GYRO_AXIS_X"));
            Assert.AreEqual("STANDARD", Explicit(result, "GYRO_AXIS_Y"));
            Assert.AreEqual("X_LT", Explicit(result, "ZL_MODE"));
            Assert.AreEqual("EIGHT", Explicit(result, "FLICK_SNAP_MODE"));
        }

        // ---- DEFAULT ---------------------------------------------------------------------------------------------------

        [TestMethod]
        public void Default_OnTheBaseValue_ResetsItAndDropsEveryChordOfTheVariable()
        {
            JsmInterpretResult result = Run(Lines("STICK_SENS = 200", "L,STICK_SENS = 300", "R,STICK_SENS = 400", "STICK_SENS = DEFAULT", "FLICK_TIME = 1"));

            Assert.IsNull(Explicit(result, "STICK_SENS"));
            Assert.AreEqual(0, result.State.Settings.ChordsOf("STICK_SENS").Count);
            Assert.AreEqual("1", Explicit(result, "FLICK_TIME"));
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, With(result, JsmDiagnosticCodes.Overridden).Select(item => item.Line).ToArray());
        }

        [TestMethod]
        public void Default_OnAChordedSetting_SetsTheChordToTheDefault_ItDoesNotRemoveIt()
        {
            JsmInterpretResult result = Run(Lines("STICK_SENS = 200", "L,STICK_SENS = 300", "L,STICK_SENS = DEFAULT"));

            Assert.AreEqual("200", Explicit(result, "STICK_SENS"));
            Assert.AreEqual("360", Explicit(result, "STICK_SENS", JsmButton.L), "the chord variable holds the JSM default");
        }

        [TestMethod]
        public void Default_OnAButton_ClearsItsOwnTables_ButNotThePartnersEntries()
        {
            JsmInterpretResult result = Run(Lines("E = A", "L,E = B", "E+W = C", "W,W = D", "E = DEFAULT"));

            Assert.IsNull(Binding(result, JsmButton.E));
            Assert.IsNull(Binding(result, JsmButton.E, JsmChordKind.Chord, JsmButton.L));
            Assert.IsNull(Binding(result, JsmButton.E, JsmChordKind.Simultaneous, JsmButton.W), "E's own simultaneous table is cleared");
            Assert.AreEqual("C", Binding(result, JsmButton.W, JsmChordKind.Simultaneous, JsmButton.E), "W keeps its entry for E+W");
            Assert.AreEqual("D", Binding(result, JsmButton.W, JsmChordKind.Chord, JsmButton.W));
        }

        [TestMethod]
        public void Default_OnAChordedButton_RemovesTheChord_OnlyThatOne()
        {
            JsmInterpretResult result = Run(Lines("E = A", "L,E = B", "R,E = C", "L,E = DEFAULT"));

            Assert.AreEqual("A", Binding(result, JsmButton.E));
            Assert.IsNull(Binding(result, JsmButton.E, JsmChordKind.Chord, JsmButton.L));
            Assert.AreEqual("C", Binding(result, JsmButton.E, JsmChordKind.Chord, JsmButton.R));
        }

        [TestMethod]
        public void Default_BaseAndChordAreSeparate_ForGyroSensitivity()
        {
            JsmInterpretResult result = Run(Lines("GYRO_SENS = 2", "ZLF,GYRO_SENS = 1", "GYRO_SENS = DEFAULT"));

            Assert.IsNull(Explicit(result, "MAX_GYRO_SENS"));
            Assert.IsNull(Explicit(result, "MAX_GYRO_SENS", JsmButton.ZLF), "resetting GYRO_SENS resets MIN_ and MAX_GYRO_SENS and their chords");
        }

        // ---- Lines that must change nothing -----------------------------------------------------------------------------

        [TestMethod]
        public void AnErroredLine_LeavesTheStateUnchanged()
        {
            JsmInterpretResult result = Run(Lines("E = A", "E = A/", "W = Z B C", "S = LMOSE", "N = R e"));

            Assert.AreEqual("A", Binding(result, JsmButton.E));
            Assert.IsNull(Binding(result, JsmButton.W));
            Assert.IsNull(Binding(result, JsmButton.S));
            Assert.AreEqual("R e", Binding(result, JsmButton.N), "trailing text is only a warning, so the line applies");
        }

        [TestMethod]
        public void UnknownCommands_LeaveTheStateUnchanged()
        {
            JsmInterpretResult result = Run(Lines("E = A", "GYRO_SENSE = 5", "FOO", "L,FOO = 1", "@Reload = R E", "GYRO_SENS 3"));

            Assert.AreEqual("A", Binding(result, JsmButton.E));
            Assert.AreEqual(1, result.State.Origins.Count);
            Assert.AreEqual(0, result.Diagnostics.Count, "the unknown names are the document's diagnostics, not the interpreter's");
        }

        [TestMethod]
        public void AtSignInAKey_IsJsm0301_AndChangesNothing()
        {
            JsmDocument document = JsmDocument.Parse("E = @Reload\r\nW = R E", Table);
            JsmInterpretResult result = JsmInterpreter.Run(document);

            CollectionAssert.Contains(document.Diagnostics.Select(item => item.Code).ToArray(), JsmDiagnosticCodes.UnknownKey);
            Assert.AreEqual(JsmLineStatus.Error, document.Lines[0].Status);
            Assert.IsNull(Binding(result, JsmButton.E));
            Assert.AreEqual("R E", Binding(result, JsmButton.W));
        }

        [TestMethod]
        public void LongBindingValues_AreRejectedByJoyShockMapper_Jsm0308()
        {
            string ok = "E = A" + new string(' ', 126) + "# c";
            string tooLong = "E = A" + new string(' ', 127) + "# c";

            Assert.AreEqual("A", Binding(Run(ok), JsmButton.E));
            JsmDocument document = JsmDocument.Parse(tooLong, Table);
            CollectionAssert.Contains(document.Diagnostics.Select(item => item.Code).ToArray(), JsmDiagnosticCodes.BindingTooLong);
            Assert.AreEqual(JsmLineStatus.Error, document.Lines[0].Status);
            Assert.IsNull(Binding(JsmInterpreter.Run(document), JsmButton.E));
        }

        [TestMethod]
        public void ABadValueOnAChordedSetting_LeavesTheChordHoldingTheDefault_LikeJoyShockMapper()
        {
            // The chord variable exists before the value is read and is not removed when the value is rejected.
            JsmInterpretResult result = Run(Lines("STICK_SENS = 200", "L,STICK_SENS = oops", "R,HOLD_PRESS_TIME = 10"));

            Assert.AreEqual("360", Explicit(result, "STICK_SENS", JsmButton.L));
            Assert.AreEqual("150", Explicit(result, "HOLD_PRESS_TIME", JsmButton.R), "rejected by the filter, still created");
            Assert.AreEqual("200", Explicit(result, "STICK_SENS"));
        }

        // ---- Variables that JoyShockMapper links -------------------------------------------------------------------------

        [TestMethod]
        public void GyroSens_WritesMinAndMax_AndStickDeadzoneWritesBothSticks()
        {
            JsmInterpretResult result = Run(Lines("GYRO_SENS = 3 2", "STICK_DEADZONE_INNER = 0.2", "R,STICK_DEADZONE_OUTER = 0.3"));

            Assert.AreEqual("3 2", Explicit(result, "MIN_GYRO_SENS"));
            Assert.AreEqual("3 2", Explicit(result, "MAX_GYRO_SENS"));
            Assert.AreEqual("0.2", Explicit(result, "LEFT_STICK_DEADZONE_INNER"));
            Assert.AreEqual("0.2", Explicit(result, "RIGHT_STICK_DEADZONE_INNER"));
            Assert.AreEqual("0.3", Explicit(result, "LEFT_STICK_DEADZONE_OUTER", JsmButton.R));
            Assert.AreEqual("0.3", Explicit(result, "RIGHT_STICK_DEADZONE_OUTER", JsmButton.R));
        }

        [TestMethod]
        public void RingModesStickModes_SetTheRingMode_OnlyWhenTheBaseValueChanges()
        {
            JsmInterpretResult inner = Run("LEFT_STICK_MODE = INNER_RING");
            Assert.AreEqual("INNER_RING", Explicit(inner, "LEFT_STICK_MODE"), "the stick mode keeps the value it was given");
            Assert.AreEqual("INNER", Explicit(inner, "LEFT_RING_MODE"));

            Assert.AreEqual("OUTER", Explicit(Run("RIGHT_STICK_MODE = OUTER_RING"), "RIGHT_RING_MODE"));
            Assert.IsNull(Explicit(Run("L,LEFT_STICK_MODE = INNER_RING"), "LEFT_RING_MODE"), "a chord variable has no listener");
            Assert.IsNull(Explicit(Run("LEFT_STICK_MODE = AIM"), "LEFT_RING_MODE"));

            JsmInterpretResult overridden = Run(Lines("LEFT_STICK_MODE = INNER_RING", "LEFT_RING_MODE = OUTER", "LEFT_STICK_MODE = INNER_RING"));
            Assert.AreEqual("OUTER", Explicit(overridden, "LEFT_RING_MODE"), "no change of the stick mode, so no listener call");
        }

        [TestMethod]
        public void LegacyStickAxis_WritesIntoTheAxisPairs()
        {
            JsmInterpretResult result = Run(Lines("STICK_AXIS_X = INVERTED", "STICK_AXIS_Y = -1"));

            foreach (string key in new[] { "LEFT_STICK_AXIS", "RIGHT_STICK_AXIS", "MOTION_STICK_AXIS", "TOUCH_STICK_AXIS" })
            {
                Assert.AreEqual("INVERTED", Explicit(result, key), key);
            }

            Assert.AreEqual("INVERTED", Explicit(result, "STICK_AXIS_X"));

            JsmInterpretResult once = Run("STICK_AXIS_Y = INVERTED");
            Assert.AreEqual("STANDARD INVERTED", Explicit(once, "LEFT_STICK_AXIS"));
            Assert.IsNull(Explicit(Run("STICK_AXIS_X = STANDARD"), "LEFT_STICK_AXIS"), "no change of the value, so no listener call");
        }

        // ---- Macros -------------------------------------------------------------------------------------------------------

        [TestMethod]
        public void Macros_OnlyTheOnesThatMatterLeaveAMark()
        {
            JsmInterpretResult result = Run(Lines("HELP", "QUIT", "SLEEP 2", "CLEAR", "README", "RECONNECT_CONTROLLERS SPLIT", "WHITELIST_ADD",
                "COUNTER_OS_MOUSE_SPEED", "ONE_EURO_FILTER", "CALIBRATE_TRIGGERS"));

            CollectionAssert.AreEqual(new[] { "CALIBRATE_TRIGGERS", "COUNTER_OS_MOUSE_SPEED", "ONE_EURO_FILTER" }, result.State.Macros.Keys.OrderBy(name => name, StringComparer.Ordinal).ToArray());

            JsmInterpretResult ignored = Run(Lines("COUNTER_OS_MOUSE_SPEED", "IGNORE_OS_MOUSE_SPEED"));
            Assert.AreEqual(0, ignored.State.Macros.Count, "the later of the two wins and IGNORE is the default");
            Assert.AreEqual(1, Single(ignored, JsmDiagnosticCodes.Overridden).Line);
        }

        [TestMethod]
        public void MacroCalls_WithAnEqualsSign_AreIgnored()
        {
            JsmInterpretResult result = Run(Lines("E = A", "RESET_MAPPINGS = 1"));

            Assert.AreEqual("A", Binding(result, JsmButton.E));
        }

        // ---- Diagnostics ----------------------------------------------------------------------------------------------------

        [TestMethod]
        public void Jsm0402_StickDirectionsInAModeThatIgnoresThem()
        {
            JsmInterpretResult aim = Run(Lines("LEFT_STICK_MODE = AIM", "LUP = W", "LRING = Q", "RUP = E"));
            JsmDiagnostic diagnostic = Single(aim, JsmDiagnosticCodes.Inert);
            Assert.AreEqual(2, diagnostic.Line);
            Assert.AreEqual(JsmSeverity.Warning, diagnostic.Severity);
            Assert.AreEqual("W", Binding(aim, JsmButton.LUP), "the value is still stored");

            Assert.AreEqual(0, With(Run(Lines("LEFT_STICK_MODE = NO_MOUSE", "LUP = W")), JsmDiagnosticCodes.Inert).Length);
            Assert.AreEqual(0, With(Run(Lines("LEFT_STICK_MODE = OUTER_RING", "LUP = W")), JsmDiagnosticCodes.Inert).Length);
            Assert.AreEqual(0, With(Run("LUP = W"), JsmDiagnosticCodes.Inert).Length);
            Assert.AreEqual(1, With(Run(Lines("LUP = W", "LEFT_STICK_MODE = FLICK")), JsmDiagnosticCodes.Inert).Length, "judged on the final mode");
            Assert.AreEqual(1, With(Run(Lines("RIGHT_STICK_MODE = FLICK", "L,RLEFT = A")), JsmDiagnosticCodes.Inert).Length, "a chord on a direction too");
            Assert.AreEqual(2, With(Run(Lines("LEFT_STICK_MODE = AIM", "LUP = W", "LDOWN = S")), JsmDiagnosticCodes.Inert).Length);
        }

        [TestMethod]
        public void Jsm0405_ChordedCalibration_IsAWarning_AndTheValueIsStored()
        {
            JsmInterpretResult result = Run(Lines("REAL_WORLD_CALIBRATION = 40", "L,REAL_WORLD_CALIBRATION = 30", "R,IN_GAME_SENS = 2", "L,GYRO_SENS = 1"));

            Assert.AreEqual(2, With(result, JsmDiagnosticCodes.ChordedCalibration).Length);
            Assert.IsTrue(With(result, JsmDiagnosticCodes.ChordedCalibration).All(item => item.Severity == JsmSeverity.Warning));
            Assert.AreEqual("30", Explicit(result, "REAL_WORLD_CALIBRATION", JsmButton.L));
            Assert.AreEqual("2", Explicit(result, "IN_GAME_SENS", JsmButton.R));
            CollectionAssert.AreEqual(new[] { 2, 3 }, With(result, JsmDiagnosticCodes.ChordedCalibration).Select(item => item.Line).ToArray());
        }

        // ---- Defaults, repeatability, immutability -------------------------------------------------------------------------

        [TestMethod]
        public void AlwaysStartsFromTheJsmDefaults_EvenWhenRunTwice()
        {
            JsmDocument first = JsmDocument.Parse("E = A\r\nSTICK_SENS = 100", Table);
            JsmDocument second = JsmDocument.Parse("W = B", Table);

            JsmInterpretResult a = JsmInterpreter.Run(first);
            JsmInterpretResult b = JsmInterpreter.Run(second);
            JsmInterpretResult c = JsmInterpreter.Run(first);

            Assert.IsNull(Binding(b, JsmButton.E));
            Assert.IsNull(Explicit(b, "STICK_SENS"));
            Assert.AreNotSame(a.State, c.State);
            Assert.AreEqual(JsmStateDump.Dump(a), JsmStateDump.Dump(c));
            Assert.AreEqual("360", a.State.Defaults.TryGet("STICK_SENS", out JsmValue value) ? value.Format() : null);
            Assert.AreEqual("100", a.State.Settings.Get("STICK_SENS").Format());
            Assert.AreEqual("360", b.State.Settings.Get("STICK_SENS").Format(), "an unset setting reads as its default");
            Assert.AreEqual("150", b.State.Settings.Get("HOLD_PRESS_TIME").Format());
        }

        [TestMethod]
        public void TheInterpreter_NeverChangesTheDocument()
        {
            JsmDocument document = JsmDocument.Parse("E = A\r\nL,E = B\r\nGYRO_SENSE = 1\r\nfile.txt\r\nRESET_MAPPINGS\r\n", Table);
            JsmLine[] lines = document.Lines.ToArray();
            string text = document.Text;
            int diagnostics = document.Diagnostics.Count;
            JsmLineStatus[] statuses = document.Lines.Select(line => line.Status).ToArray();

            JsmInterpreter.Run(document, new JsmInMemoryIncludeResolver().Add("file", "E = Z"));

            Assert.AreEqual(text, document.Text);
            Assert.AreEqual(diagnostics, document.Diagnostics.Count);
            for (int i = 0; i < lines.Length; i++)
            {
                Assert.AreSame(lines[i], document.Lines[i]);
                Assert.AreEqual(statuses[i], document.Lines[i].Status);
            }
        }

        [TestMethod]
        public void ADocumentWithoutATable_IsReadWithTheDefaultTable()
        {
            JsmInterpretResult result = JsmInterpreter.Run(JsmDocument.Parse("E = A"));

            Assert.AreEqual("A", Binding(result, JsmButton.E));
            Assert.IsNull(JsmInterpreter.Run(null).State.ButtonOrNull(JsmButton.E));
        }

        [TestMethod]
        public void StateDump_IsStable_AndShowsTheOrigins()
        {
            string text = Lines("STICK_SENS = 100", "L,E = B", "E = A", "N,N = X", "L+R = Q", "GYRO_OFF = R3", "COUNTER_OS_MOUSE_SPEED");
            string first = JsmStateDump.Dump(Run(text));
            string second = JsmStateDump.Dump(Run(text));

            Assert.AreEqual(first, second);
            StringAssert.Contains(first, "STICK_SENS = 100");
            StringAssert.Contains(first, "# line 1");
            StringAssert.Contains(first, "L,E = B");
            Assert.IsTrue(first.IndexOf("\nE = A", StringComparison.Ordinal) < first.IndexOf("\nL,E = B", StringComparison.Ordinal), "base binding before chords");
            StringAssert.Contains(first, "GYRO_OFF = R3");
            StringAssert.Contains(first, "L+R = Q");
            StringAssert.Contains(first, "R+L = Q");
            StringAssert.Contains(first, "COUNTER_OS_MOUSE_SPEED");
            Assert.IsFalse(first.Contains("\r"));
        }

        [TestMethod]
        public void StateDump_PrintsOnlyExplicitlySetValues()
        {
            string dump = JsmStateDump.Dump(Run("# nothing set\r\n"));

            Assert.AreEqual("[settings]\n[buttons]\n[macros]\n", dump);
            StringAssert.Contains(JsmStateDump.Dump(Run("HOLD_PRESS_TIME = 150")), "HOLD_PRESS_TIME = 150", "a value equal to the default is shown when written");
        }

        // ---- Fuzz -----------------------------------------------------------------------------------------------------------

        [TestMethod]
        public void Fuzz_RandomDocuments_NeverThrow_AreDeterministic_AndKeepTheDocumentIntact()
        {
            string[] names =
            {
                "GYRO_SENS", "MIN_GYRO_SENS", "STICK_SENS", "HOLD_PRESS_TIME", "SIM_PRESS_WINDOW", "LEFT_STICK_MODE", "RIGHT_STICK_MODE",
                "ZL_MODE", "GYRO_ON", "GYRO_OFF", "VIRTUAL_CONTROLLER", "REAL_WORLD_CALIBRATION", "STICK_AXIS_X", "GRID_SIZE", "LIGHT_BAR",
                "RESET_MAPPINGS", "NO_GYRO_BUTTON", "COUNTER_OS_MOUSE_SPEED", "HELP", "SLEEP", "FOO",
            };
            string[] buttons = { "E", "S", "N", "W", "L", "R", "ZL", "ZLF", "UP", "RIGHT", "LUP", "-", "+", "SL", "SR", "LSL", "HOME", "T1", "TUP", "MIC" };
            string[] values = { "NONE", "DEFAULT", "1", "0.5 2", "AIM", "FLICK", "XBOX", "X_A", "R E", "A\\", "!B", "LMOUSE", "NONE\\", "x", "-1", "SCROLL_WHEEL", "INNER_RING", "nan", "R3" };
            string[] operators = { ",", "+", "*", "=", " = ", ", ", "=" };
            string[] glue = { "\r\n", "\n", " ", "#", "# c", "\t", "inc.txt", "other.txt", "GyroConfigs/inc.txt" };

            JsmInMemoryIncludeResolver resolver = new JsmInMemoryIncludeResolver()
                .Add("inc", "E = INC\r\nother.txt")
                .Add("other", "W = OTHER\r\ninc.txt");
            Random random = new Random(JsmTestHelpers.FuzzSeed + 11);
            for (int i = 0; i < JsmTestHelpers.FuzzCases; i++)
            {
                StringBuilder text = new StringBuilder();
                int count = random.Next(1, 10);
                for (int p = 0; p < count; p++)
                {
                    switch (random.Next(5))
                    {
                        case 0: text.Append(names[random.Next(names.Length)]); break;
                        case 1: text.Append(buttons[random.Next(buttons.Length)]); break;
                        case 2: text.Append(operators[random.Next(operators.Length)]); break;
                        case 3: text.Append(values[random.Next(values.Length)]); break;
                        default: text.Append(glue[random.Next(glue.Length)]); break;
                    }

                    if (random.Next(3) == 0) text.Append(' ');
                }

                string source = text.ToString();
                JsmDocument document = JsmDocument.Parse(source, Table);
                string onReset = random.Next(4) == 0 ? "E = RESET" : null;

                JsmInterpretResult one = JsmInterpreter.Run(document, resolver, onReset);
                JsmInterpretResult two = JsmInterpreter.Run(document, resolver, onReset);

                Assert.AreEqual(JsmStateDump.Dump(one), JsmStateDump.Dump(two), source);
                CollectionAssert.AreEqual(one.Diagnostics.Select(item => item.ToString()).ToArray(), two.Diagnostics.Select(item => item.ToString()).ToArray(), source);
                Assert.AreEqual(source, document.Text);
                CollectionAssert.DoesNotContain(Codes(one), JsmDiagnosticCodes.InternalError, source);
                foreach (JsmDiagnostic diagnostic in one.Diagnostics)
                {
                    Assert.IsTrue(diagnostic.Line >= 1, source);
                }
            }
        }
    }
}

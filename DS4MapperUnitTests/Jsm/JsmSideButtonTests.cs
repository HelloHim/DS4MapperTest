using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Universal;
using static DS4MapperUnitTests.Jsm.JsmInterpreterTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // SL and SR: names for two side buttons each (JsmSideButtons).
    [TestClass]
    public class JsmSideButtonTests
    {
        private static string Lines(params string[] lines)
        {
            return string.Join("\r\n", lines);
        }

        // ---- The names -------------------------------------------------------------------------

        [TestMethod]
        public void Names_ExpandToTheirSideButtons()
        {
            CollectionAssert.AreEqual(new[] { JsmButton.LSL, JsmButton.RSL }, JsmSideButtons.Expand("SL").ToArray());
            CollectionAssert.AreEqual(new[] { JsmButton.LSR, JsmButton.RSR }, JsmSideButtons.Expand("SR").ToArray());
            Assert.AreEqual(0, JsmSideButtons.Expand("L").Count);
            Assert.IsTrue(JsmSideButtons.IsAlias("SL"));
            Assert.IsFalse(JsmSideButtons.IsAlias("LSL"));
            Assert.IsTrue(JsmSideButtons.SameSide(JsmButton.LSL, JsmButton.LSR));
            Assert.IsFalse(JsmSideButtons.SameSide(JsmButton.LSL, JsmButton.RSR));
            Assert.IsFalse(JsmSideButtons.SameSide(JsmButton.L, JsmButton.LSR));
        }

        [TestMethod]
        public void Inputs_AreTheAppsSideInputs()
        {
            Assert.AreEqual(UniversalInputId.LeftSidePrimary, JsmSideButtons.InputOf(JsmButton.LSL));
            Assert.AreEqual(UniversalInputId.LeftSideSecondary, JsmSideButtons.InputOf(JsmButton.LSR));
            Assert.AreEqual(UniversalInputId.RightSidePrimary, JsmSideButtons.InputOf(JsmButton.RSL));
            Assert.AreEqual(UniversalInputId.RightSideSecondary, JsmSideButtons.InputOf(JsmButton.RSR));
            Assert.IsNull(JsmSideButtons.InputOf(JsmButton.L));
        }

        // ---- A binding written on SL or SR --------------------------------------------------------

        [TestMethod]
        public void Binding_OnSlAndSr_WritesBothSideButtons()
        {
            JsmInterpretResult result = Run(Lines("SL = X", "SR = Y"));

            Assert.AreEqual("X", Binding(result, JsmButton.LSL));
            Assert.AreEqual("X", Binding(result, JsmButton.RSL));
            Assert.AreEqual("Y", Binding(result, JsmButton.LSR));
            Assert.AreEqual("Y", Binding(result, JsmButton.RSR));
            Assert.IsTrue(result.Origins.TryGetButton(JsmButton.RSL, JsmChordKind.None, JsmButton.NONE, out JsmOrigin origin));
            Assert.AreEqual(1, origin.Line);
            Assert.IsFalse(JsmStateDump.Dump(result).Contains("\nSL "), "the dump names the real buttons");
        }

        [TestMethod]
        public void Binding_OnSl_IsOverriddenByALaterLsl()
        {
            JsmInterpretResult result = Run(Lines("SL = X", "LSL = Y"));

            Assert.AreEqual("Y", Binding(result, JsmButton.LSL));
            Assert.AreEqual("X", Binding(result, JsmButton.RSL));
            Assert.AreEqual(0, With(result, JsmDiagnosticCodes.Overridden).Length, "the SL line still wins RSL");
        }

        // ---- SL as the chord part, SL as the target ----------------------------------------------

        [TestMethod]
        public void Chord_SlAsTheChordButton()
        {
            JsmInterpretResult result = Run("SL,E = Y");

            Assert.AreEqual("Y", Binding(result, JsmButton.E, JsmChordKind.Chord, JsmButton.LSL));
            Assert.AreEqual("Y", Binding(result, JsmButton.E, JsmChordKind.Chord, JsmButton.RSL));
        }

        [TestMethod]
        public void Chord_SlAsTheTarget()
        {
            JsmInterpretResult result = Run("E,SL = Y");

            Assert.AreEqual("Y", Binding(result, JsmButton.LSL, JsmChordKind.Chord, JsmButton.E));
            Assert.AreEqual("Y", Binding(result, JsmButton.RSL, JsmChordKind.Chord, JsmButton.E));
            Assert.IsNull(Binding(result, JsmButton.E, JsmChordKind.Chord, JsmButton.LSL));
        }

        [TestMethod]
        public void Chord_SlWithSr_PairsTheSameSide()
        {
            JsmInterpretResult result = Run("SL,SR = Y");

            Assert.AreEqual("Y", Binding(result, JsmButton.LSR, JsmChordKind.Chord, JsmButton.LSL));
            Assert.AreEqual("Y", Binding(result, JsmButton.RSR, JsmChordKind.Chord, JsmButton.RSL));
            Assert.IsNull(Binding(result, JsmButton.RSR, JsmChordKind.Chord, JsmButton.LSL));
            Assert.IsNull(Binding(result, JsmButton.LSR, JsmChordKind.Chord, JsmButton.RSL));
        }

        [TestMethod]
        public void Chord_SlAsAModeshiftOfASetting()
        {
            JsmInterpretResult result = Run(Lines("SL,GYRO_SENS = 2", "SR,STICK_SENS = 100"));

            Assert.AreEqual("2", Explicit(result, "MAX_GYRO_SENS", JsmButton.LSL));
            Assert.AreEqual("2", Explicit(result, "MAX_GYRO_SENS", JsmButton.RSL));
            Assert.AreEqual("100", Explicit(result, "STICK_SENS", JsmButton.LSR));
            Assert.AreEqual("100", Explicit(result, "STICK_SENS", JsmButton.RSR));
        }

        [TestMethod]
        public void Chord_DoublePressOfSl_IsOnePerSide()
        {
            JsmInterpretResult result = Run("SL,SL = X");

            Assert.AreEqual("X", Binding(result, JsmButton.LSL, JsmChordKind.Chord, JsmButton.LSL));
            Assert.AreEqual("X", Binding(result, JsmButton.RSL, JsmChordKind.Chord, JsmButton.RSL));
            Assert.IsNull(Binding(result, JsmButton.RSL, JsmChordKind.Chord, JsmButton.LSL));
        }

        // ---- Simultaneous and diagonal presses --------------------------------------------------------

        [TestMethod]
        public void Simultaneous_SlPlusSr_PairsLslWithLsrAndRslWithRsr_StoredUnderBothButtons()
        {
            JsmInterpretResult result = Run("SL+SR = X");

            foreach ((JsmButton a, JsmButton b) in new[] { (JsmButton.LSL, JsmButton.LSR), (JsmButton.RSL, JsmButton.RSR) })
            {
                Assert.AreEqual("X", Binding(result, a, JsmChordKind.Simultaneous, b), a + "+" + b);
                Assert.AreEqual("X", Binding(result, b, JsmChordKind.Simultaneous, a), b + "+" + a);
            }

            Assert.IsNull(Binding(result, JsmButton.LSL, JsmChordKind.Simultaneous, JsmButton.RSR), "no pair across the two sides");
            Assert.IsNull(Binding(result, JsmButton.RSL, JsmChordKind.Simultaneous, JsmButton.LSR));
            Assert.AreEqual(4, result.Origins.Count);
        }

        [TestMethod]
        public void Simultaneous_SrPlusSl_IsTheSameCombination()
        {
            JsmInterpretResult result = Run(Lines("SL+SR = X", "SR+SL = Y"));

            Assert.AreEqual("Y", Binding(result, JsmButton.LSL, JsmChordKind.Simultaneous, JsmButton.LSR));
            Assert.AreEqual("Y", Binding(result, JsmButton.RSR, JsmChordKind.Simultaneous, JsmButton.RSL));
            Assert.AreEqual(1, With(result, JsmDiagnosticCodes.Overridden).Length, "line 1 is replaced everywhere");
        }

        [TestMethod]
        public void Simultaneous_SlWithAnOrdinaryButton()
        {
            JsmInterpretResult result = Run(Lines("SL+E = X", "E+SR = Y"));

            Assert.AreEqual("X", Binding(result, JsmButton.LSL, JsmChordKind.Simultaneous, JsmButton.E));
            Assert.AreEqual("X", Binding(result, JsmButton.RSL, JsmChordKind.Simultaneous, JsmButton.E));
            Assert.AreEqual("X", Binding(result, JsmButton.E, JsmChordKind.Simultaneous, JsmButton.LSL));
            Assert.AreEqual("Y", Binding(result, JsmButton.LSR, JsmChordKind.Simultaneous, JsmButton.E));
            Assert.AreEqual("Y", Binding(result, JsmButton.RSR, JsmChordKind.Simultaneous, JsmButton.E));
        }

        [TestMethod]
        public void Diagonal_SlWithSr_AndWithAnOrdinaryButton()
        {
            JsmInterpretResult result = Run(Lines("SL*SR = X", "SL*UP = Y"));

            Assert.AreEqual("X", Binding(result, JsmButton.LSR, JsmChordKind.Diagonal, JsmButton.LSL));
            Assert.AreEqual("X", Binding(result, JsmButton.RSL, JsmChordKind.Diagonal, JsmButton.RSR));
            Assert.IsNull(Binding(result, JsmButton.RSR, JsmChordKind.Diagonal, JsmButton.LSL));
            Assert.AreEqual("Y", Binding(result, JsmButton.UP, JsmChordKind.Diagonal, JsmButton.RSL));
        }

        [TestMethod]
        public void ExplicitSideButtonWithAnAlias_ExpandsTheAlias()
        {
            JsmInterpretResult result = Run("LSL+SR = X");

            Assert.AreEqual("X", Binding(result, JsmButton.LSR, JsmChordKind.Simultaneous, JsmButton.LSL));
            Assert.AreEqual("X", Binding(result, JsmButton.RSR, JsmChordKind.Simultaneous, JsmButton.LSL));
        }

        // ---- The exact lines from the README and the shipped configuration -----------------------------------

        [TestMethod]
        public void ReadmeLine_SlPlusSrWithSpaces_GyroOffGyroInvert()
        {
            JsmDocument document = JsmDocument.Parse(JsmCorpus.Get("readme-snippets/16_s1.7.txt").Text, Table);
            JsmLine line = document.Lines.First(item => item.Raw.StartsWith("SL + SR"));

            Assert.AreEqual(JsmLineStatus.Pending, line.Status);
            Assert.AreEqual(0, line.Diagnostics.Count(item => item.Severity == JsmSeverity.Error));
            Assert.AreEqual("SL+SR", line.CommandKey);

            JsmInterpretResult result = JsmInterpreter.Run(document);
            Assert.AreEqual("GYRO_OFF GYRO_INVERT", Binding(result, JsmButton.LSL, JsmChordKind.Simultaneous, JsmButton.LSR));
            Assert.AreEqual("GYRO_OFF GYRO_INVERT", Binding(result, JsmButton.RSR, JsmChordKind.Simultaneous, JsmButton.RSL));
            Assert.AreEqual(0, result.Diagnostics.Count);
        }

        [TestMethod]
        public void ReadmeLine_ExactText()
        {
            JsmInterpretResult result = Run("SL + SR = GYRO_OFF GYRO_INVERT  # Disable for .5s / Invert axis on simultaneous bumper hold");

            Assert.AreEqual("GYRO_OFF GYRO_INVERT", Binding(result, JsmButton.LSL, JsmChordKind.Simultaneous, JsmButton.LSR));
            Assert.AreEqual("GYRO_OFF GYRO_INVERT", Binding(result, JsmButton.RSL, JsmChordKind.Simultaneous, JsmButton.RSR));
            Assert.AreEqual(4, result.Origins.Count);
            Assert.AreEqual(0, result.Diagnostics.Count);
        }

        [TestMethod]
        public void ShippedXboxJoycons_Line26()
        {
            JsmCorpusFile file = JsmCorpus.Get("GyroConfigs/xbox_joycons.txt");
            JsmDocument document = JsmDocument.Parse(file.Text, Table);
            JsmLine line = document.Lines.First(item => item.Raw.StartsWith("SL+SR"));

            Assert.AreNotEqual(JsmLineStatus.Error, line.Status);
            JsmInterpretResult result = JsmInterpreter.Run(document, CorpusResolver());
            Assert.AreEqual("X_RS", Binding(result, JsmButton.LSL, JsmChordKind.Simultaneous, JsmButton.LSR));
            Assert.AreEqual("X_RS", Binding(result, JsmButton.RSL, JsmChordKind.Simultaneous, JsmButton.RSR));
            Assert.AreEqual("X_LB", Binding(result, JsmButton.LSL));
            Assert.AreEqual("X_LB", Binding(result, JsmButton.RSL));
            Assert.AreEqual("X_RB", Binding(result, JsmButton.LSR));
            Assert.AreEqual("X_RB", Binding(result, JsmButton.RSR));
            Assert.AreEqual(0, result.Diagnostics.Count(item => item.Severity == JsmSeverity.Error));
        }

        // ---- Diagnostics -------------------------------------------------------------------------------------

        [TestMethod]
        public void NoDiagnosticAboutSlOrSr_InAnyPosition()
        {
            foreach (string raw in new[] { "SL = X", "SR = X", "SL,E = X", "E,SL = X", "SL+SR = X", "SL + SR = X", "SL*SR = X", "SL+E = X", "E*SR = X",
                "SL,SR = X", "SL,GYRO_SENS = 1", "sl = X" })
            {
                JsmLine line = JsmDocument.Parse(raw, Table).Lines[0];

                Assert.AreNotEqual(JsmLineStatus.Error, line.Status, raw);
                CollectionAssert.DoesNotContain(JsmTestHelpers.Codes(line.Diagnostics), JsmDiagnosticCodes.ChordNotAButton, raw);
                CollectionAssert.DoesNotContain(JsmTestHelpers.Codes(line.Diagnostics), JsmDiagnosticCodes.UnknownCommand, raw);
            }
        }

        [TestMethod]
        public void NoneAndSettingsAreStillNotChordButtons()
        {
            CollectionAssert.Contains(JsmTestHelpers.Codes(JsmDocument.Parse("NONE+SR = X", Table).Lines[0].Diagnostics), JsmDiagnosticCodes.ChordNotAButton);
            CollectionAssert.Contains(JsmTestHelpers.Codes(JsmDocument.Parse("GYRO_SENS,SL = X", Table).Lines[0].Diagnostics), JsmDiagnosticCodes.ChordNotAButton);
        }

        [TestMethod]
        public void RemovingASlChord_RemovesItOnBothSides()
        {
            JsmInterpretResult result = Run(Lines("SL,E = X", "SL,E = NONE"));

            Assert.IsNull(Binding(result, JsmButton.E, JsmChordKind.Chord, JsmButton.LSL));
            Assert.IsNull(Binding(result, JsmButton.E, JsmChordKind.Chord, JsmButton.RSL));
            Assert.AreEqual(0, With(result, JsmDiagnosticCodes.ChordRemovalOfNothing).Length);
        }
    }
}

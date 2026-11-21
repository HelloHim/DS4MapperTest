using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmCommandResolutionTests
    {
        private static JsmCommandTable Table => JsmCommandTable.Default;

        private static JsmLine Line(string raw)
        {
            JsmDocument document = JsmDocument.Parse(raw, Table);
            Assert.AreEqual(1, document.Lines.Count, raw);
            return document.Lines[0];
        }

        private static string[] Codes(string raw)
        {
            return JsmTestHelpers.Codes(Line(raw).Diagnostics);
        }

        private static JsmDiagnostic Single(string raw, string code)
        {
            return Line(raw).Diagnostics.Single(item => item.Code == code);
        }

        // ---- Status per Support kind ---------------------------------------------

        [TestMethod]
        public void Status_Pending_NamesTheStep()
        {
            JsmLine line = Line("TOUCHPAD_SENS = 1");

            Assert.AreEqual(JsmLineStatus.Pending, line.Status);
            Assert.AreEqual("Not supported yet.", line.StatusReason);
            Assert.AreEqual("TOUCHPAD_SENS", line.Command.Name);
            Assert.AreSame(line.Command, line.CommandHandler.Info);
            JsmDiagnostic diagnostic = Single("TOUCHPAD_SENS = 1", JsmDiagnosticCodes.Pending);
            Assert.AreEqual(JsmSeverity.Info, diagnostic.Severity);
            StringAssert.Contains(diagnostic.Message, "15");
            Assert.AreEqual(Line("TOUCHPAD_SENS = 1").Name, diagnostic.Span);
        }

        // A later step projects these (the gyro axis sources since Part 2, with NONE).
        [TestMethod]
        [DataRow("MOUSE_X_FROM_GYRO_AXIS = NONE")]
        [DataRow("MOUSE_Y_FROM_GYRO_AXIS = NONE")]
        [DataRow("GYRO_SPACE = LOCAL")]
        [DataRow("GYRO_AXIS_X = INVERTED")]
        [DataRow("GYRO_AXIS_Y = STANDARD")]
        [DataRow("GYRO_ON = ZR")]
        [DataRow("GYRO_OFF = ZL")]
        [DataRow("NO_GYRO_BUTTON")]
        public void Status_GyroSettingsOfStep6Part1_AreOk(string text)
        {
            JsmLine line = Line(text);

            Assert.AreEqual(JsmLineStatus.Ok, line.Status);
            CollectionAssert.DoesNotContain(Codes(text), JsmDiagnosticCodes.Pending, text);
            Assert.AreEqual(JsmLineStatus.Ok, Line("MOUSE_Y_FROM_GYRO_AXIS = X").Status);
        }

        [TestMethod]
        public void Status_Preserved_HasAWarningWithTheReason()
        {
            JsmLine line = Line("MOTION_STICK_MODE = AIM");

            Assert.AreEqual(JsmLineStatus.Preserved, line.Status);
            StringAssert.Contains(line.StatusReason, "motion stick");
            JsmDiagnostic diagnostic = Single("MOTION_STICK_MODE = AIM", JsmDiagnosticCodes.Preserved);
            Assert.AreEqual(JsmSeverity.Warning, diagnostic.Severity);
            Assert.AreEqual(line.StatusReason, diagnostic.Detail);
        }

        [TestMethod]
        public void Status_Ignored_NamesTheOwner()
        {
            JsmLine line = Line("TICK_TIME = 3");

            Assert.AreEqual(JsmLineStatus.Ignored, line.Status);
            StringAssert.Contains(line.StatusReason, "Polling Rate panel");
            Assert.AreEqual(JsmSeverity.Info, Single("TICK_TIME = 3", JsmDiagnosticCodes.Ignored).Severity);
        }

        [TestMethod]
        public void Status_Macro_FollowsItsSupport()
        {
            Assert.AreEqual(JsmLineStatus.Ok, Line("RESET_MAPPINGS").Status);
            Assert.AreEqual(0, Line("RESET_MAPPINGS").Diagnostics.Count);
            Assert.AreEqual(JsmLineStatus.Ok, Line("NO_GYRO_BUTTON").Status);
            Assert.AreEqual(JsmLineStatus.Ignored, Line("RECONNECT_CONTROLLERS SPLIT").Status);
            Assert.AreEqual(JsmLineStatus.Ignored, Line("SLEEP 2").Status);
            Assert.AreEqual("RECONNECT_CONTROLLERS", Line("RECONNECT_CONTROLLERS SPLIT").Command.Name);
            Assert.AreEqual(JsmLineStatus.Preserved, Line("CALIBRATE_TRIGGERS").Status);
        }

        [TestMethod]
        public void Status_ButtonBindingsResolveToButtonCommands()
        {
            JsmLine line = Line("E = R E");

            Assert.AreEqual(JsmCommandKind.Button, line.Command.Kind);
            Assert.AreEqual(JsmLineStatus.Ok, line.Status);
            Assert.AreEqual(0, line.Diagnostics.Count);
            Assert.IsNotNull(line.Binding);

            Assert.AreEqual("-", Line("- = X").Command.Name);
            Assert.AreEqual("+", Line("+ = LALT\\ !TAB\\").Command.Name);
            Assert.AreEqual("SL", Line("SL = X").Command.Name);
            Assert.AreEqual(JsmLineStatus.Preserved, Line("TUP = X").Status);
            Assert.AreEqual(JsmLineStatus.Pending, Line("T7 = X").Status);
            Assert.AreEqual(JsmLineStatus.Pending, Line("LRING = X").Status);
            Assert.AreEqual(JsmLineStatus.Ok, Line("SL = X").Status);
        }

        [TestMethod]
        public void Status_Error_BeatsTheSupport()
        {
            JsmLine line = Line("E = A/");

            Assert.AreEqual(JsmLineStatus.Error, line.Status);
            Assert.AreEqual(Line("E = A/").Diagnostics.First(item => item.Severity == JsmSeverity.Error).Message, line.StatusReason);
            CollectionAssert.DoesNotContain(Codes("E = A/"), JsmDiagnosticCodes.Pending, "no support note next to an error");
            Assert.AreEqual(JsmLineStatus.Error, Line("GYRO_SENSE = 2").Status);
        }

        [TestMethod]
        public void Status_WarningsKeepTheCommandStatus()
        {
            JsmLine line = Line("E = R e");

            CollectionAssert.DoesNotContain(JsmTestHelpers.Codes(line.Diagnostics), JsmDiagnosticCodes.NameNotUpperCase);
            Assert.AreEqual(JsmLineStatus.Ok, Line("e = X").Status, "a lower case name still resolves");
            Assert.AreEqual(JsmLineStatus.Pending, Line("t7 = X").Status, "and keeps the support of the command");
            CollectionAssert.Contains(Codes("e = X"), JsmDiagnosticCodes.NameNotUpperCase);
            CollectionAssert.Contains(JsmTestHelpers.Codes(line.Diagnostics), JsmDiagnosticCodes.TrailingTextIgnored);
            Assert.AreEqual(JsmLineStatus.Ok, line.Status);
        }

        [TestMethod]
        public void Status_QueryAndHelpLinesAreOk()
        {
            Assert.AreEqual(JsmLineStatus.Ok, Line("GYRO_SENS").Status);
            Assert.AreEqual(JsmLineStatus.Ok, Line("GYRO_SENS HELP").Status);
            Assert.AreEqual("GYRO_SENS", Line("GYRO_SENS").Command.Name);
            Assert.AreEqual(JsmLineStatus.Error, Line("GYRO_SENSE").Status, "an unknown name is still an error");
        }

        [TestMethod]
        public void Status_ResetValueUsesTheCommandStatus()
        {
            JsmLine line = Line("GYRO_SENS = DEFAULT");

            Assert.IsTrue(line.IsReset);
            Assert.AreEqual(JsmLineStatus.Ok, line.Status);
        }

        [TestMethod]
        public void Status_BlankCommentIncludeAndMalformedLinesAreUnaffected()
        {
            Assert.AreEqual(JsmLineStatus.Ok, Line("   ").Status);
            Assert.AreEqual(JsmLineStatus.Ok, Line("# GYRO_SENS = 2").Status);
            Assert.IsNull(Line("# GYRO_SENS = 2").Command);
            Assert.AreEqual(0, Line("# GYRO_SENS = 2").Diagnostics.Count);
            JsmLine include = Line("GyroConfigs/_3Dmouse.txt");
            Assert.AreEqual(JsmLineKind.Include, include.Kind);
            Assert.AreEqual(JsmLineStatus.Ok, include.Status);
            Assert.IsNull(include.Command);
            JsmLine malformed = Line("GYRO_SENS 2");
            Assert.AreEqual(JsmLineStatus.Error, malformed.Status);
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.ExpectedEquals }, JsmTestHelpers.Codes(malformed.Diagnostics));
        }

        [TestMethod]
        public void Status_EveryLineOfADocumentHasAStatus()
        {
            JsmDocument document = JsmDocument.Parse("# c\r\nGYRO_SENS = 1\r\n\r\nE = X\r\nFOO = 1\r\nTICK_TIME = 3\r\nMOTION_STICK_MODE = AIM\r\nT7 = X\r\n", Table);

            CollectionAssert.AreEqual(
                new[] { JsmLineStatus.Ok, JsmLineStatus.Ok, JsmLineStatus.Ok, JsmLineStatus.Ok, JsmLineStatus.Error, JsmLineStatus.Ignored, JsmLineStatus.Preserved, JsmLineStatus.Pending },
                document.Lines.Select(line => line.Status).ToArray());
        }

        // ---- JSM0101 and suggestions --------------------------------------------

        [TestMethod]
        public void Jsm0101_UnknownCommand_SuggestsNearestNames()
        {
            JsmDiagnostic diagnostic = Single("GYRO_SENSE = 2", JsmDiagnosticCodes.UnknownCommand);

            Assert.AreEqual(JsmSeverity.Error, diagnostic.Severity);
            CollectionAssert.Contains(diagnostic.Suggestions.ToArray(), "GYRO_SENS");
            Assert.AreEqual(new JsmSpan(0, 10), diagnostic.Span);
            Assert.IsNull(Line("GYRO_SENSE = 2").Command);

            CollectionAssert.Contains(Single("HOLD_PRES_TIME = 100", JsmDiagnosticCodes.UnknownCommand).Suggestions.ToArray(), "HOLD_PRESS_TIME");
            CollectionAssert.Contains(Single("LEFT_STIK_MODE = AIM", JsmDiagnosticCodes.UnknownCommand).Suggestions.ToArray(), "LEFT_STICK_MODE");
            Assert.IsTrue(Single("GYRO_SENSE = 2", JsmDiagnosticCodes.UnknownCommand).Suggestions.Count <= 5);
        }

        [TestMethod]
        public void Jsm0101_NamesThatAreNotCommands()
        {
            foreach (string raw in new[] { "FOO = 1", "BTN_SOUTH = X", "T26 = X", "MINUS = X", "NONE = X", "DEFAULT = 1", "CAMERA_TURN = 1" })
            {
                CollectionAssert.Contains(Codes(raw), JsmDiagnosticCodes.UnknownCommand, raw);
            }
        }

        [TestMethod]
        public void Jsm0101_UnknownCommandInAQueryAndWithNoSuggestions()
        {
            CollectionAssert.Contains(Codes("FOO"), JsmDiagnosticCodes.UnknownCommand);
            Assert.AreEqual(0, Single("QQQQQQQQQQQQQQQQ = 1", JsmDiagnosticCodes.UnknownCommand).Suggestions.Count);
        }

        // ---- JSM0102 ---------------------------------------------------------------

        [TestMethod]
        public void Jsm0102_NotUpperCase_IsAWarningWithTheUpperCaseForm()
        {
            JsmDiagnostic diagnostic = Single("gyro_sens = 2", JsmDiagnosticCodes.NameNotUpperCase);

            Assert.AreEqual(JsmSeverity.Warning, diagnostic.Severity);
            CollectionAssert.AreEqual(new[] { "GYRO_SENS" }, diagnostic.Suggestions.ToArray());
            Assert.AreEqual("GYRO_SENS", Line("gyro_sens = 2").Command.Name);
            Assert.AreEqual(JsmLineStatus.Ok, Line("gyro_sens = 2").Status);
            CollectionAssert.DoesNotContain(Codes("gyro_sens = 2"), JsmDiagnosticCodes.UnknownCommand);
            CollectionAssert.Contains(Codes("e = X"), JsmDiagnosticCodes.NameNotUpperCase);
            CollectionAssert.Contains(Codes("l,E = X"), JsmDiagnosticCodes.NameNotUpperCase, "the chord button too");
            CollectionAssert.DoesNotContain(Codes("GYRO_SENS = 2"), JsmDiagnosticCodes.NameNotUpperCase);
        }

        // ---- JSM0103 ---------------------------------------------------------------

        [TestMethod]
        public void Jsm0103_CommandCannotBeChorded()
        {
            foreach (string name in new[] { "SIM_PRESS_WINDOW", "TICK_TIME", "GRID_SIZE", "AUTOLOAD", "JSM_DIRECTORY", "HIDE_MINIMIZED", "VIRTUAL_CONTROLLER" })
            {
                string raw = "L," + name + " = 1";
                JsmDiagnostic diagnostic = Single(raw, JsmDiagnosticCodes.CommandCannotBeChorded);
                Assert.AreEqual(JsmSeverity.Error, diagnostic.Severity, raw);
                Assert.AreEqual(JsmLineStatus.Error, Line(raw).Status, raw);
            }

            CollectionAssert.DoesNotContain(Codes("L,GYRO_SENS = 1"), JsmDiagnosticCodes.CommandCannotBeChorded);
            CollectionAssert.DoesNotContain(Codes("ZLF,HOLD_PRESS_TIME = 100"), JsmDiagnosticCodes.CommandCannotBeChorded);
            CollectionAssert.Contains(Codes("L,RESET_MAPPINGS"), JsmDiagnosticCodes.CommandCannotBeChorded, "a macro cannot be chorded");
        }

        // ---- JSM0104 ---------------------------------------------------------------

        [TestMethod]
        public void Jsm0104_ChordButtonIsNotAButton()
        {
            foreach (string raw in new[] { "NONE,GYRO_SENS = 1", "GYRO_SENS,E = X", "FOO,GYRO_SENS = 1", "NONE+E = X" })
            {
                Assert.AreEqual(JsmSeverity.Error, Single(raw, JsmDiagnosticCodes.ChordNotAButton).Severity, raw);
                Assert.AreEqual(JsmLineStatus.Error, Line(raw).Status, raw);
            }

            StringAssert.Contains(Single("NONE,GYRO_SENS = 1", JsmDiagnosticCodes.ChordNotAButton).Detail, "no button");
            Assert.AreEqual(new JsmSpan(0, 4), Single("NONE,GYRO_SENS = 1", JsmDiagnosticCodes.ChordNotAButton).Span);
            CollectionAssert.DoesNotContain(Codes("FOO,GYRO_SENS = 1"), JsmDiagnosticCodes.UnknownCommand, "unknown chord parts are JSM0104, not JSM0101");
            CollectionAssert.DoesNotContain(Codes("ZLF,GYRO_SENS = 1"), JsmDiagnosticCodes.ChordNotAButton);
            CollectionAssert.DoesNotContain(Codes("-,S = X"), JsmDiagnosticCodes.ChordNotAButton);
            CollectionAssert.DoesNotContain(Codes("SL+SR = X_RS"), JsmDiagnosticCodes.ChordNotAButton, "shipped xbox_joycons.txt");
        }

        // ---- JSM0105 ---------------------------------------------------------------

        [TestMethod]
        public void Jsm0105_OperatorOnASetting()
        {
            JsmDiagnostic plus = Single("L+GYRO_SENS = 1", JsmDiagnosticCodes.OperatorOnSetting);
            Assert.AreEqual(JsmSeverity.Error, plus.Severity);
            Assert.AreEqual(new JsmSpan(1, 1), plus.Span, "points at the operator");
            StringAssert.Contains(plus.Message, "+");
            CollectionAssert.Contains(Codes("L*GYRO_SENS = 1"), JsmDiagnosticCodes.OperatorOnSetting);
            CollectionAssert.Contains(Codes("L + HOLD_PRESS_TIME = 1"), JsmDiagnosticCodes.OperatorOnSetting);
            Assert.AreEqual(new JsmSpan(2, 1), Single("L + HOLD_PRESS_TIME = 1", JsmDiagnosticCodes.OperatorOnSetting).Span);

            CollectionAssert.DoesNotContain(Codes("L+R = Q"), JsmDiagnosticCodes.OperatorOnSetting);
            CollectionAssert.DoesNotContain(Codes("UP*RIGHT = 2"), JsmDiagnosticCodes.OperatorOnSetting);
            CollectionAssert.DoesNotContain(Codes("N,N = X"), JsmDiagnosticCodes.OperatorOnSetting);
        }

        // ---- JSM0106 ---------------------------------------------------------------

        [TestMethod]
        public void Jsm0106_TouchStickDirectionsHaveNoPartners()
        {
            CollectionAssert.Contains(Codes("TUP+E = X"), JsmDiagnosticCodes.NoPartnerSupport);
            CollectionAssert.Contains(Codes("E+TUP = X"), JsmDiagnosticCodes.NoPartnerSupport);
            CollectionAssert.Contains(Codes("E*TLEFT = X"), JsmDiagnosticCodes.NoPartnerSupport);
            CollectionAssert.Contains(Codes("TRING,GYRO_SENS = 1"), JsmDiagnosticCodes.NoPartnerSupport);
            Assert.AreEqual(JsmLineStatus.Error, Line("TUP+E = X").Status);
            CollectionAssert.DoesNotContain(Codes("T1+E = X"), JsmDiagnosticCodes.NoPartnerSupport);
            CollectionAssert.DoesNotContain(Codes("L+E = X"), JsmDiagnosticCodes.NoPartnerSupport);
            CollectionAssert.DoesNotContain(Codes("TUP = X"), JsmDiagnosticCodes.NoPartnerSupport);
        }

        // ---- JSM0407 ---------------------------------------------------------------

        [TestMethod]
        public void Jsm0407_LegacyNames()
        {
            JsmDiagnostic diagnostic = Single("STICK_AXIS_X = INVERTED", JsmDiagnosticCodes.LegacyName);

            Assert.AreEqual(JsmSeverity.Info, diagnostic.Severity);
            Assert.AreEqual("STICK_AXIS_X", Line("STICK_AXIS_X = INVERTED").Command.Name);
            Assert.AreEqual(JsmLineStatus.Pending, Line("STICK_AXIS_X = INVERTED").Status);
            CollectionAssert.Contains(Codes("STICK_AXIS_Y = STANDARD"), JsmDiagnosticCodes.LegacyName);
            CollectionAssert.DoesNotContain(Codes("LEFT_STICK_AXIS = STANDARD"), JsmDiagnosticCodes.LegacyName);
        }

        // ---- Chords on valid combinations -------------------------------------------

        [TestMethod]
        public void ValidChordForms_HaveNoCommandErrors()
        {
            foreach (string raw in new[]
            {
                "ZLF,GYRO_SENS = 0.5", "L,W = 3", "N,N = X", "L+R = Q", "UP*RIGHT = 2", "-,S = SPACE+", "+,E = R E",
                "L,GYRO_ON = NONE\\", "ZL,E = X",
            })
            {
                JsmTestHelpers.AssertHasNoErrors(raw);
                Assert.IsNotNull(Line(raw).Command, raw);
            }
        }

        // ---- Document behaviour -----------------------------------------------------

        [TestMethod]
        public void Parse_WithoutATable_BehavesAsBefore()
        {
            JsmDocument document = JsmDocument.Parse("GYRO_SENSE = 2\r\nGYRO_SENS = 2\r\n");

            Assert.IsNull(document.Table);
            Assert.IsTrue(document.Lines.All(line => line.Command == null && line.CommandHandler == null));
            Assert.IsTrue(document.Lines.All(line => line.Status == JsmLineStatus.Ok));
            Assert.AreEqual(0, document.Diagnostics.Count);
        }

        [TestMethod]
        public void Parse_WithATable_StaysLosslessAndPlacesDiagnostics()
        {
            string text = "# t\r\nGYRO_SENSE = 2\n\nE = R e\r\nL+GYRO_SENS = 1";
            JsmDocument document = JsmDocument.Parse(text, Table);

            JsmTestHelpers.AssertWellFormed(document, text);
            Assert.AreSame(Table, document.Table);
            CollectionAssert.AreEqual(new[] { 2, 4, 5 }, document.Diagnostics
                .Where(item => item.Severity != JsmSeverity.Info).Select(item => item.Line).Distinct().ToArray());
            Assert.IsTrue(document.Diagnostics.Select(item => item.Line).SequenceEqual(document.Diagnostics.Select(item => item.Line).OrderBy(n => n)));
        }

        [TestMethod]
        public void Edits_KeepTheTable_AndReuseLines()
        {
            JsmDocument original = JsmDocument.Parse("A\r\nGYRO_SENS = 1\r\nE = X\r\nFOO = 1\r\n", Table);

            JsmDocument edited = original.WithText("A\r\nGYRO_SENS = 2\r\nE = X\r\nFOO = 1\r\n");
            Assert.AreSame(Table, edited.Table);
            JsmTestHelpers.AssertSameInstances(original, 0, edited, 0, 1);
            JsmTestHelpers.AssertSameInstances(original, 2, edited, 2, 2);
            Assert.AreNotSame(original.Lines[1], edited.Lines[1]);
            Assert.AreEqual(JsmLineStatus.Ok, edited.Lines[1].Status);

            JsmDocument replaced = original.ReplaceLine(3, "FOO_BAR = 2");
            Assert.AreSame(Table, replaced.Table);
            Assert.AreEqual(JsmLineStatus.Error, replaced.Lines[3].Status);
            Assert.AreEqual(JsmLineStatus.Ok, original.InsertLine(1, "TURBO_PERIOD = 90").Lines[1].Status);
            Assert.AreEqual(JsmLineStatus.Pending, original.InsertLine(1, "STICK_ACCELERATION_RATE = 2").Lines[1].Status);
            Assert.AreEqual(JsmLineStatus.Ok, original.RemoveLine(0).Lines[0].Status);
            Assert.AreSame(Table, original.RemoveLine(0).Table);
            Assert.AreEqual(JsmLineStatus.Error, original.Lines[3].Status, "the original is unchanged");
        }

        [TestMethod]
        public void Parse_WithATable_NeverThrows_AndStaysLossless()
        {
            Random random = new Random(JsmTestHelpers.FuzzSeed + 8);
            string[] pieces =
            {
                "GYRO_SENS", "E", "L,", "+", "*", "=", " ", "\t", "#", "x", "NONE", "SL", "-", "T1", "TUP", "tick_time", "\r\n", "\n",
                "R", "e", "\"", "!", "^", "DEFAULT", "HELP", "RESET_MAPPINGS", ",",
            };
            for (int i = 0; i < JsmTestHelpers.FuzzCases; i++)
            {
                int count = random.Next(0, 8);
                string text = string.Concat(Enumerable.Range(0, count).Select(_ => pieces[random.Next(pieces.Length)]));

                JsmDocument document = JsmDocument.Parse(text, Table);

                Assert.AreEqual(text, document.Text);
                Assert.AreEqual(text, document.WithText(text + "x").WithText(text).Text);
                foreach (JsmLine line in document.Lines)
                {
                    bool hasError = line.Diagnostics.Any(item => item.Severity == JsmSeverity.Error);
                    Assert.AreEqual(hasError, line.Status == JsmLineStatus.Error, "[" + line.Raw + "]");
                    foreach (JsmDiagnostic diagnostic in line.Diagnostics)
                    {
                        Assert.IsTrue(diagnostic.Span.Start >= 0 && diagnostic.Span.End <= line.Raw.Length, "[" + line.Raw + "] " + diagnostic.Code);
                    }
                }
            }
        }
    }
}

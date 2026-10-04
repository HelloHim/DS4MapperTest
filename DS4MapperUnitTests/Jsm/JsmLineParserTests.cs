using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Parsing;
using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmLineParserTests
    {
        private sealed class HeadCase
        {
            public string Raw;
            public string Combo;
            public char Op;
            public string Name;
            public string Value;
            public string Key;
            public JsmLineForm Form = JsmLineForm.Assignment;
        }

        private static readonly HeadCase[] HeadCases =
        {
            // The buttons "+" and "-" work as the first token (JSM_PLAN.md 4.1 fact 2).
            new HeadCase { Raw = "+ = LALT\\ !TAB\\", Combo = "", Op = '\0', Name = "+", Value = "LALT\\ !TAB\\", Key = "+" },
            new HeadCase { Raw = "- = CONTROL\\ LWINDOWS\\ O\\", Combo = "", Op = '\0', Name = "-", Value = "CONTROL\\ LWINDOWS\\ O\\", Key = "-" },
            new HeadCase { Raw = "-,S = SPACE+", Combo = "-", Op = ',', Name = "S", Value = "SPACE+", Key = "-,S" },
            new HeadCase { Raw = "L+R = Q", Combo = "L", Op = '+', Name = "R", Value = "Q", Key = "L+R" },
            new HeadCase { Raw = "UP*RIGHT = 2", Combo = "UP", Op = '*', Name = "RIGHT", Value = "2", Key = "UP*RIGHT" },
            new HeadCase { Raw = "N,N = X", Combo = "N", Op = ',', Name = "N", Value = "X", Key = "N,N" },
            new HeadCase { Raw = "ZLF,GYRO_SENS = 0.5 0.4", Combo = "ZLF", Op = ',', Name = "GYRO_SENS", Value = "0.5 0.4", Key = "ZLF,GYRO_SENS" },
            new HeadCase { Raw = "HOME = \"GyroConfigs/x.txt\"", Combo = "", Op = '\0', Name = "HOME", Value = "\"GyroConfigs/x.txt\"", Key = "HOME" },
            new HeadCase { Raw = "SL + SR = GYRO_OFF GYRO_INVERT", Combo = "SL", Op = '+', Name = "SR", Value = "GYRO_OFF GYRO_INVERT", Key = "SL+SR" },
            new HeadCase { Raw = "  L , W   =   3  ", Combo = "L", Op = ',', Name = "W", Value = "3", Key = "L,W" },
            new HeadCase { Raw = "GYRO_SENS = 2", Combo = "", Op = '\0', Name = "GYRO_SENS", Value = "2", Key = "GYRO_SENS" },
            new HeadCase { Raw = "GYRO_SENS=2", Combo = "", Op = '\0', Name = "GYRO_SENS", Value = "2", Key = "GYRO_SENS" },
            new HeadCase { Raw = "GYRO_SENS", Combo = "", Op = '\0', Name = "GYRO_SENS", Value = "", Key = "GYRO_SENS", Form = JsmLineForm.Query },
            new HeadCase { Raw = "ZLF,GYRO_SENS", Combo = "ZLF", Op = ',', Name = "GYRO_SENS", Value = "", Key = "ZLF,GYRO_SENS", Form = JsmLineForm.Query },
            new HeadCase { Raw = "GYRO_SENS HELP", Combo = "", Op = '\0', Name = "GYRO_SENS", Value = "", Key = "GYRO_SENS", Form = JsmLineForm.Help },
        };

        [TestMethod]
        public void Head_Forms_AreSplitIntoSpans()
        {
            foreach (HeadCase c in HeadCases)
            {
                JsmLine line = JsmTestHelpers.ParseLine(c.Raw);

                Assert.AreEqual(JsmLineKind.Command, line.Kind, c.Raw);
                Assert.AreEqual(c.Form, line.Form, c.Raw);
                Assert.AreEqual(c.Combo, JsmTestHelpers.TextOf(line, line.Combo), "combo of " + c.Raw);
                Assert.AreEqual(c.Op, line.ComboOp, "operator of " + c.Raw);
                Assert.AreEqual(c.Name, JsmTestHelpers.TextOf(line, line.Name), "name of " + c.Raw);
                Assert.AreEqual(c.Value, JsmTestHelpers.TextOf(line, line.Value), "value of " + c.Raw);
                Assert.AreEqual(c.Key, line.CommandKey, "key of " + c.Raw);
                if (c.Form == JsmLineForm.Assignment)
                {
                    Assert.AreEqual("=", JsmTestHelpers.TextOf(line, line.Assign), "assign of " + c.Raw);
                }
                else
                {
                    Assert.AreEqual(0, line.Assign.Length, c.Raw);
                }

                JsmTestHelpers.AssertHasNoErrors(c.Raw);
            }
        }

        [TestMethod]
        public void Spans_AreColumnsOfRaw_WithTabsAndSurroundingWhitespace()
        {
            JsmLine line = JsmTestHelpers.ParseLine("\t GYRO_SENS\t=\t 2.5 \t# aim  ");

            Assert.AreEqual(new JsmSpan(2, 9), line.Name);
            Assert.AreEqual(new JsmSpan(12, 1), line.Assign);
            Assert.AreEqual(new JsmSpan(15, 3), line.Value);
            Assert.AreEqual("2.5", JsmTestHelpers.TextOf(line, line.Value));
            Assert.AreEqual(new JsmSpan(20, 7), line.Comment);
            Assert.AreEqual("aim  ", line.Label, "the label is kept verbatim after '#' and its spaces");
        }

        [TestMethod]
        public void Spans_AreTheSameInACrLfDocument()
        {
            JsmDocument document = JsmDocument.Parse("A = 1\r\n  L,W = 3 # c\r\n");

            JsmLine second = document.Lines[1];
            Assert.AreEqual("\r\n", second.Eol);
            Assert.AreEqual("L", JsmTestHelpers.TextOf(second, second.Combo));
            Assert.AreEqual("W", JsmTestHelpers.TextOf(second, second.Name));
            Assert.AreEqual("3", JsmTestHelpers.TextOf(second, second.Value));
            Assert.AreEqual("# c", JsmTestHelpers.TextOf(second, second.Comment));
            Assert.AreEqual("L,W", second.CommandKey);
        }

        [TestMethod]
        public void CarriageReturnInsideALine_IsWhitespace()
        {
            JsmLine line = JsmTestHelpers.ParseLine("A =\r1\r");

            Assert.AreEqual("A", JsmTestHelpers.TextOf(line, line.Name));
            Assert.AreEqual("1", JsmTestHelpers.TextOf(line, line.Value));
        }

        [TestMethod]
        public void Names_AreCaseSensitiveAndNeverChanged()
        {
            JsmLine lower = JsmTestHelpers.ParseLine("gyro_sens = 2");

            Assert.AreEqual("gyro_sens", JsmTestHelpers.TextOf(lower, lower.Name));
            Assert.AreEqual("gyro_sens", lower.CommandKey, "no upper casing");
            Assert.AreEqual(0, lower.Diagnostics.Count, "whether the name is a command is Step 3");
        }

        [TestMethod]
        public void EmptyName_RecordsTheStructure()
        {
            JsmLine line = JsmTestHelpers.ParseLine("= 5");

            Assert.AreEqual(JsmLineKind.Command, line.Kind);
            Assert.AreEqual(JsmLineForm.Assignment, line.Form);
            Assert.AreEqual(0, line.Name.Length);
            Assert.AreEqual("=", JsmTestHelpers.TextOf(line, line.Assign));
            Assert.AreEqual("5", JsmTestHelpers.TextOf(line, line.Value));
            Assert.AreEqual("", line.CommandKey);
        }

        [TestMethod]
        public void Query_HelpAndDefault_Forms()
        {
            Assert.AreEqual(JsmLineForm.Query, JsmTestHelpers.ParseLine("GYRO_SENS   # current value?").Form);
            Assert.AreEqual(JsmLineForm.Help, JsmTestHelpers.ParseLine("GYRO_SENS HELP").Form);
            Assert.AreEqual(JsmLineForm.Help, JsmTestHelpers.ParseLine("GYRO_SENS HELPER").Form,
                "JSM compares only the first four characters of the arguments");

            Assert.IsTrue(JsmTestHelpers.ParseLine("GYRO_SENS = DEFAULT").IsReset);
            Assert.IsTrue(JsmTestHelpers.ParseLine("GYRO_SENS = DEFAULTS").IsReset, "a prefix match, like rfind(\"DEFAULT\", 0)");
            Assert.IsTrue(JsmTestHelpers.ParseLine("E = DEFAULT # back to nothing").IsReset);
            Assert.IsFalse(JsmTestHelpers.ParseLine("GYRO_SENS = default").IsReset, "case sensitive");
            Assert.IsFalse(JsmTestHelpers.ParseLine("GYRO_SENS = 2").IsReset);

            JsmLine reset = JsmTestHelpers.ParseLine("E = DEFAULT");
            Assert.IsNull(reset.Binding, "a reset has no binding value to parse");
        }

        [TestMethod]
        public void HashInsideAQuote_StillStartsTheComment()
        {
            JsmLine line = JsmTestHelpers.ParseLine("S = \"a#b\"");

            Assert.AreEqual(new JsmSpan(6, 3), line.Comment);
            Assert.AreEqual("\"a", JsmTestHelpers.TextOf(line, line.Value));
            CollectionAssert.Contains(JsmTestHelpers.Codes(line.Diagnostics), JsmDiagnosticCodes.UnterminatedQuote);
        }

        [TestMethod]
        public void MalformedAfterTheName_IsExpectedEquals()
        {
            foreach (string raw in new[] { "GYRO_SENS 5", "GYRO_SENS 0.5", "GYRO_SENS ? 5", "A B", "GYRO_SENS: 2" })
            {
                JsmLine line = JsmTestHelpers.ParseLine(raw);

                Assert.AreEqual(JsmLineForm.Malformed, line.Form, raw);
                CollectionAssert.Contains(JsmTestHelpers.Codes(line.Diagnostics), JsmDiagnosticCodes.ExpectedEquals, raw);
                Assert.AreEqual(JsmLineStatus.Error, line.Status, raw);
                Assert.AreNotEqual("", line.StatusReason, raw);
            }
        }

        [TestMethod]
        public void LinesThatNameAFile_AreIncludeLines()
        {
            (string raw, string path)[] cases =
            {
                ("GyroConfigs/_3Dmouse.txt", "GyroConfigs/_3Dmouse.txt"),
                ("GyroConfigs/xbox.txt # load the generic xbox mapping", "GyroConfigs/xbox.txt"),
                ("  Autoload\\GTA5\\walk.txt  ", "Autoload\\GTA5\\walk.txt"),
                ("C:\\JSM\\my config.txt", "C:\\JSM\\my config.txt"),
                ("\"C:\\JSM\\my config.txt\"", "C:\\JSM\\my config.txt"),
                ("xbox.txt", "xbox.txt"),
            };

            foreach ((string raw, string path) in cases)
            {
                JsmLine line = JsmTestHelpers.ParseLine(raw);

                Assert.AreEqual(JsmLineKind.Include, line.Kind, raw);
                Assert.AreEqual(JsmLineForm.Include, line.Form, raw);
                Assert.AreEqual(path, line.IncludePath, raw);
                Assert.AreEqual(0, line.Diagnostics.Count, raw);
                Assert.AreEqual("", line.CommandKey, raw);
            }
        }

        [TestMethod]
        public void MacroCalls_TakeArgumentsWithoutAnEquals()
        {
            (string raw, string arguments)[] cases =
            {
                ("SLEEP 2", "2"),
                ("RECONNECT_CONTROLLERS SPLIT # Each joycon is its own controller", "SPLIT"),
                ("HELP STICK", "STICK"),
                ("CALCULATE_REAL_WORLD_CALIBRATION 10", "10"),
            };

            foreach ((string raw, string arguments) in cases)
            {
                JsmLine line = JsmTestHelpers.ParseLine(raw);

                Assert.AreEqual(JsmLineForm.MacroCall, line.Form, raw);
                Assert.AreEqual(arguments, JsmTestHelpers.TextOf(line, line.Value), raw);
                Assert.AreEqual(0, line.Diagnostics.Count, raw);
            }

            JsmTestHelpers.AssertHasCode("L,SLEEP 2", JsmDiagnosticCodes.ExpectedEquals);
        }

        [TestMethod]
        public void BlankAndCommentLines_AreNotParsedAsCommands()
        {
            JsmLine comment = JsmTestHelpers.ParseLine("   # RESET_MAPPINGS = nonsense \u0001");

            Assert.AreEqual(JsmLineKind.Comment, comment.Kind);
            Assert.AreEqual(JsmLineForm.None, comment.Form);
            Assert.AreEqual(0, comment.Diagnostics.Count, "nothing in a comment is checked");
            Assert.AreEqual("RESET_MAPPINGS = nonsense \u0001", comment.Label);
            Assert.AreEqual(JsmLineKind.Blank, JsmTestHelpers.ParseLine("  \t ").Kind);
        }

        [TestMethod]
        public void Comment_IsFoundAfterACommand()
        {
            JsmLine line = JsmTestHelpers.ParseLine("E = C   # crouch");

            Assert.AreEqual("# crouch", JsmTestHelpers.TextOf(line, line.Comment));
            Assert.AreEqual("crouch", line.Label);
            Assert.AreEqual("C", JsmTestHelpers.TextOf(line, line.Value));
        }

        [TestMethod]
        public void ControlCharacters_AreReportedOutsideTheComment()
        {
            JsmLine line = JsmTestHelpers.ParseLine("A\u0001 = 1\u007F # \u0007 fine here");

            JsmDiagnostic[] control = line.Diagnostics.Where(d => d.Code == JsmDiagnosticCodes.ControlCharacter).ToArray();
            Assert.AreEqual(2, control.Length);
            Assert.AreEqual(1, control[0].Span.Start);
            Assert.AreEqual(1, control[0].Span.Length);
            Assert.AreEqual(6, control[1].Span.Start);
            Assert.AreEqual(JsmLineStatus.Error, line.Status);

            Assert.AreEqual(0, JsmTestHelpers.ParseLine("A = \t1\v\f\r").Diagnostics.Count, "whitespace is not a control character");
        }

        [TestMethod]
        public void Status_IsErrorOnlyWhenADiagnosticIsAnError()
        {
            Assert.AreEqual(JsmLineStatus.Ok, JsmTestHelpers.ParseLine("GYRO_SENS = 2").Status);
            Assert.AreEqual(JsmLineStatus.Error, JsmTestHelpers.ParseLine("GYRO_SENS 2").Status);
            Assert.AreEqual(JsmLineStatus.Error, JsmTestHelpers.ParseLine("E = FOO").Status);
            Assert.AreEqual(JsmLineStatus.Ok, JsmTestHelpers.ParseLine("E = C").Status);
        }

        [TestMethod]
        public void ButtonAssignments_GetAStructuralBindingValue()
        {
            JsmLine line = JsmTestHelpers.ParseLine("W = R E");

            Assert.IsNotNull(line.Binding);
            CollectionAssert.AreEqual(new[] { "None|R|TapPress", "None|E|HoldPress" }, JsmTestHelpers.Describe(line.Binding));

            Assert.IsNotNull(JsmTestHelpers.ParseLine("L,W = 3").Binding, "the name after a chord is the button");
            Assert.IsNotNull(JsmTestHelpers.ParseLine("+ = LALT\\").Binding);
            Assert.IsNotNull(JsmTestHelpers.ParseLine("SL = A").Binding);
            Assert.IsNotNull(JsmTestHelpers.ParseLine("T25 = A").Binding);
            Assert.IsNull(JsmTestHelpers.ParseLine("GYRO_SENS = 2").Binding, "settings are parsed by their value kind in Step 3");
            Assert.IsNull(JsmTestHelpers.ParseLine("W").Binding);
        }

        // ---- Never throws, never loses a byte ---------------------------------

        [TestMethod]
        public void Parser_Fuzz_NeverThrowsAndSpansStayInsideTheLine()
        {
            char[] alphabet =
            {
                '#', '=', ',', '+', '*', '-', '!', '^', '\\', '/', '\'', '_', '"', '@', ':',
                ' ', '\t', 'a', 'b', 'Z', 'L', 'R', '0', '5', '.', 'x', 'D', 'E', 'F', 'A', 'U', 'T', 'H', 'P', '\r',
            };
            Random random = new Random(JsmTestHelpers.FuzzSeed + 3);
            for (int i = 0; i < JsmTestHelpers.FuzzCases; i++)
            {
                int length = random.Next(0, 40);
                StringBuilder builder = new StringBuilder(length);
                for (int c = 0; c < length; c++)
                {
                    builder.Append(alphabet[random.Next(alphabet.Length)]);
                }

                string raw = builder.ToString();
                JsmDocument document = JsmDocument.Parse(raw + "\n");

                Assert.AreEqual(raw + "\n", document.Text);
                JsmLine line = document.Lines[0];
                AssertInside(line, line.Combo, raw);
                AssertInside(line, line.Name, raw);
                AssertInside(line, line.Assign, raw);
                AssertInside(line, line.Value, raw);
                AssertInside(line, line.Comment, raw);
                foreach (JsmDiagnostic diagnostic in line.Diagnostics)
                {
                    Assert.AreEqual(0, diagnostic.Line);
                    AssertInside(line, diagnostic.Span, raw);
                }

                if (line.Binding != null)
                {
                    foreach (JsmBindingItem item in line.Binding.Items)
                    {
                        AssertInside(line, item.Span, raw);
                        AssertInside(line, item.KeySpan, raw);
                    }
                }

                bool anyError = line.Diagnostics.Any(d => d.Severity == JsmSeverity.Error);
                Assert.AreEqual(anyError ? JsmLineStatus.Error : JsmLineStatus.Ok, line.Status, raw);
            }
        }

        [TestMethod]
        public void Parser_Fuzz_WholeDocumentsStayLosslessWithTheParserAttached()
        {
            Random random = new Random(JsmTestHelpers.FuzzSeed + 4);
            for (int i = 0; i < JsmTestHelpers.FuzzCases; i++)
            {
                string text = JsmTestHelpers.RandomText(random, 80);
                JsmDocument document = JsmDocument.Parse(text);

                JsmTestHelpers.AssertWellFormed(document, text);
                foreach (JsmDiagnostic diagnostic in document.Diagnostics)
                {
                    Assert.IsTrue(diagnostic.Line >= 1 && diagnostic.Line <= document.Lines.Count);
                }
            }
        }

        private static void AssertInside(JsmLine line, JsmSpan span, string raw)
        {
            Assert.IsTrue(span.Start >= 0 && span.End <= line.Raw.Length, $"span {span} outside \"{raw}\"");
        }

        // ---- Document level ------------------------------------------------

        [TestMethod]
        public void Document_Diagnostics_HaveLineNumbersAndAreSorted()
        {
            JsmDocument document = JsmDocument.Parse("A = C\nGYRO_SENS 5\n# comment\nE = FOO BAR\n");

            JsmDiagnostic[] diagnostics = document.Diagnostics.ToArray();

            Assert.IsTrue(diagnostics.Length >= 3);
            Assert.AreEqual(2, diagnostics[0].Line);
            Assert.AreEqual(JsmDiagnosticCodes.ExpectedEquals, diagnostics[0].Code);
            Assert.IsTrue(diagnostics.Skip(1).All(d => d.Line == 4));
            for (int i = 1; i < diagnostics.Length; i++)
            {
                Assert.IsTrue(JsmDiagnostic.Compare(diagnostics[i - 1], diagnostics[i]) <= 0, "sorted by line, column, code");
            }
        }

        [TestMethod]
        public void Document_Diagnostics_FollowSharedLinesToTheirNewPosition()
        {
            JsmDocument old = JsmDocument.Parse("A = C\nGYRO_SENS 5\n");

            JsmDocument updated = old.InsertLine(0, "# new first line");

            Assert.AreSame(old.Lines[1], updated.Lines[2]);
            Assert.AreEqual(2, old.Diagnostics[0].Line);
            Assert.AreEqual(3, updated.Diagnostics[0].Line, "the same JsmLine, one line further down");
        }
    }
}

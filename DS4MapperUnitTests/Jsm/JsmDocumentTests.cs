using DS4MapperTest.Jsm.Document;
using System.Reflection;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmDocumentTests
    {
        private static readonly string[] RoundTripCases =
        {
            "",
            "\n",
            "\r\n",
            "\n\n\n",
            "\r\n\r\n\r\n",
            "\r",
            "\r\r",
            "a\rb",
            "a\r\r\nb",
            "a\nb\r\nc\nd\r\n",
            "a\r\nb\nc",
            "GYRO_SENS = 2\r\nZL = RMOUSE\r\n",
            "GYRO_SENS = 2\nZL = RMOUSE",
            "\tGYRO_SENS\t=\t2\t# tabs\n",
            "GYRO_SENS = 2   \n   \nZL = RMOUSE\t \t\n",
            "# only a comment",
            "# comment\n   # indented comment\n#\n",
            "\n\nGYRO_SENS = 2\n\n\nZL = RMOUSE\n\n",
            "﻿GYRO_SENS = 2\nZL = ﻿ RMOUSE\n",
            "abc﻿\ndef",
            "no line ending at all",
            "trailing spaces   ",
            "x\n",
            "x",
        };

        // ---- Round trip --------------------------------------------------

        [TestMethod]
        public void Document_RoundTrip_IsIdentity()
        {
            foreach (string text in RoundTripCases)
            {
                JsmDocument document = JsmDocument.Parse(text);
                JsmTestHelpers.AssertWellFormed(document, text);
            }
        }

        [TestMethod]
        public void Document_RoundTrip_IsIdentity_VeryLongLine()
        {
            string longLine = new string('x', 1_000_000);
            string text = "first\n" + longLine + "\r\nlast";

            JsmDocument document = JsmDocument.Parse(text);

            JsmTestHelpers.AssertWellFormed(document, text);
            Assert.AreEqual(longLine, document.Lines[1].Raw);
            Assert.AreEqual("\r\n", document.Lines[1].Eol);
        }

        [TestMethod]
        public void Document_RoundTrip_IsIdentity_Fuzz()
        {
            Random random = new Random(JsmTestHelpers.FuzzSeed);
            for (int i = 0; i < JsmTestHelpers.FuzzCases; i++)
            {
                string text = JsmTestHelpers.RandomText(random, 80);
                JsmDocument document = JsmDocument.Parse(text);
                JsmTestHelpers.AssertWellFormed(document, text);
            }
        }

        [TestMethod]
        public void Parse_Null_IsEmpty()
        {
            JsmDocument document = JsmDocument.Parse(null);

            Assert.AreEqual("", document.Text);
            Assert.AreEqual(0, document.Lines.Count);
            Assert.AreEqual("\r\n", document.DominantEol);
        }

        [TestMethod]
        public void Parse_SplitsOnCrLfAndLfOnly()
        {
            JsmTestHelpers.AssertLines(JsmDocument.Parse(""));
            JsmTestHelpers.AssertLines(JsmDocument.Parse("\n"), "", "\n");
            JsmTestHelpers.AssertLines(JsmDocument.Parse("\r\n"), "", "\r\n");
            JsmTestHelpers.AssertLines(JsmDocument.Parse("a\r\nb\nc"), "a", "\r\n", "b", "\n", "c", "");
            JsmTestHelpers.AssertLines(JsmDocument.Parse("a\n"), "a", "\n");
            JsmTestHelpers.AssertLines(JsmDocument.Parse("a\n\n"), "a", "\n", "", "\n");
        }

        [TestMethod]
        public void Parse_LoneCarriageReturnStaysInsideTheLine()
        {
            JsmTestHelpers.AssertLines(JsmDocument.Parse("a\rb"), "a\rb", "");
            JsmTestHelpers.AssertLines(JsmDocument.Parse("a\r"), "a\r", "");
            JsmTestHelpers.AssertLines(JsmDocument.Parse("\r"), "\r", "");
            JsmTestHelpers.AssertLines(JsmDocument.Parse("a\r\r\nb"), "a\r", "\r\n", "b", "");
            JsmTestHelpers.AssertLines(JsmDocument.Parse("a\rb\nc"), "a\rb", "\n", "c", "");
        }

        [TestMethod]
        public void Parse_DoesNotNormaliseAnything()
        {
            string text = "\t GYRO_SENS\t= 2 \t# c  \n  \n﻿# x\r\n";

            JsmDocument document = JsmDocument.Parse(text);

            JsmTestHelpers.AssertLines(document,
                "\t GYRO_SENS\t= 2 \t# c  ", "\n",
                "  ", "\n",
                "﻿# x", "\r\n");
            Assert.AreEqual(text, document.Text);
        }

        // ---- Line kind ----------------------------------------------------

        [TestMethod]
        public void LineKind_Classification()
        {
            (string raw, JsmLineKind kind)[] cases =
            {
                ("", JsmLineKind.Blank),
                (" ", JsmLineKind.Blank),
                ("   ", JsmLineKind.Blank),
                ("\t", JsmLineKind.Blank),
                (" \t \t ", JsmLineKind.Blank),
                ("\r", JsmLineKind.Blank),
                ("# comment", JsmLineKind.Comment),
                ("#", JsmLineKind.Comment),
                ("   # indented comment", JsmLineKind.Comment),
                ("\t# tab indented", JsmLineKind.Comment),
                ("#GYRO_SENS = 2", JsmLineKind.Comment),
                ("GYRO_SENS = 2", JsmLineKind.Command),
                ("  GYRO_SENS = 2  ", JsmLineKind.Command),
                ("GYRO_SENS = 2 # trailing comment", JsmLineKind.Command),
                ("a#b", JsmLineKind.Command),
                ("=", JsmLineKind.Command),
                ("+ = LALT\\", JsmLineKind.Command),
                ("﻿# not a comment to JSM", JsmLineKind.Command),
            };

            foreach ((string raw, JsmLineKind kind) in cases)
            {
                JsmDocument document = JsmDocument.Parse(raw + "\n");
                Assert.AreEqual(1, document.Lines.Count, raw);
                Assert.AreEqual(kind, document.Lines[0].Kind, $"\"{raw}\"");
            }
        }

        [TestMethod]
        public void LineKind_BlankLineBetweenLinesIsBlank()
        {
            JsmDocument document = JsmDocument.Parse("A = 1\n\n   \n# c\nB = 2");

            Assert.AreEqual(JsmLineKind.Command, document.Lines[0].Kind);
            Assert.AreEqual(JsmLineKind.Blank, document.Lines[1].Kind);
            Assert.AreEqual(JsmLineKind.Blank, document.Lines[2].Kind);
            Assert.AreEqual(JsmLineKind.Comment, document.Lines[3].Kind);
            Assert.AreEqual(JsmLineKind.Command, document.Lines[4].Kind);
        }

        [TestMethod]
        public void Line_BlankLinesHaveNoCommandParts()
        {
            // A later step asserted empty placeholders for every line. a later step fills the
            // command parts in for command lines (JsmLineParserTests), so only
            // the lines that have no command keep the empty defaults.
            foreach (string raw in new[] { "", "   ", "\t" })
            {
                JsmLine line = JsmDocument.Parse(raw + "\n").Lines[0];

                Assert.AreEqual(JsmLineKind.Blank, line.Kind);
                Assert.AreEqual(JsmSpan.Empty, line.Combo);
                Assert.AreEqual('\0', line.ComboOp);
                Assert.AreEqual(JsmSpan.Empty, line.Name);
                Assert.AreEqual(JsmSpan.Empty, line.Assign);
                Assert.AreEqual(JsmSpan.Empty, line.Value);
                Assert.AreEqual(JsmSpan.Empty, line.Comment);
                Assert.AreEqual("", line.Label);
                Assert.AreEqual("", line.CommandKey);
                Assert.AreEqual(JsmLineStatus.Ok, line.Status);
                Assert.AreEqual("", line.StatusReason);
                Assert.AreEqual(0, line.Diagnostics.Count);
            }
        }

        [TestMethod]
        public void Line_CommentLinesHaveACommentButNoCommandParts()
        {
            JsmLine line = JsmDocument.Parse("  # hello there").Lines[0];

            Assert.AreEqual(JsmLineKind.Comment, line.Kind);
            Assert.AreEqual(new JsmSpan(2, 13), line.Comment);
            Assert.AreEqual("hello there", line.Label);
            Assert.AreEqual(JsmSpan.Empty, line.Name);
            Assert.AreEqual("", line.CommandKey);
            Assert.AreEqual(0, line.Diagnostics.Count);
        }

        [TestMethod]
        public void Span_BasicBehaviour()
        {
            JsmSpan span = new JsmSpan(3, 4);

            Assert.AreEqual(7, span.End);
            Assert.IsFalse(span.IsEmpty);
            Assert.IsTrue(JsmSpan.Empty.IsEmpty);
            Assert.AreEqual(new JsmSpan(3, 4), span);
            Assert.AreNotEqual(new JsmSpan(3, 5), span);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new JsmSpan(-1, 0));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new JsmSpan(0, -1));
        }

        // ---- DominantEol --------------------------------------------------

        [TestMethod]
        public void DominantEol_Cases()
        {
            (string text, string expected)[] cases =
            {
                ("", "\r\n"),
                ("no line ending", "\r\n"),
                ("a\rb", "\r\n"),
                ("a\nb\n", "\n"),
                ("a\r\nb\r\n", "\r\n"),
                ("a\nb\nc\r\n", "\n"),
                ("a\r\nb\r\nc\n", "\r\n"),
                ("a\r\nb\n", "\r\n"),
                ("a\nb\r\n", "\r\n"),
                ("a\nb\nc", "\n"),
                ("a\rb\n", "\n"),
                ("\n", "\n"),
                ("\r\n", "\r\n"),
            };

            foreach ((string text, string expected) in cases)
            {
                Assert.AreEqual(expected, JsmDocument.Parse(text).DominantEol, $"\"{text}\"");
            }
        }

        // ---- WithText -----------------------------------------------------

        [TestMethod]
        public void WithText_ReusesUnchangedLines_EditAtStart()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\nc\nd\n");

            JsmDocument updated = old.WithText("A\nb\nc\nd\n");

            Assert.AreEqual("A\nb\nc\nd\n", updated.Text);
            Assert.AreNotSame(old.Lines[0], updated.Lines[0]);
            JsmTestHelpers.AssertSameInstances(old, 1, updated, 1, 3);
        }

        [TestMethod]
        public void WithText_ReusesUnchangedLines_EditInMiddle()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\nc\nd\n");

            JsmDocument updated = old.WithText("a\nb\nC\nd\n");

            Assert.AreEqual("a\nb\nC\nd\n", updated.Text);
            JsmTestHelpers.AssertSameInstances(old, 0, updated, 0, 2);
            Assert.AreNotSame(old.Lines[2], updated.Lines[2]);
            JsmTestHelpers.AssertSameInstances(old, 3, updated, 3, 1);
        }

        [TestMethod]
        public void WithText_ReusesUnchangedLines_EditAtEnd()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\nc\nd\n");

            JsmDocument updated = old.WithText("a\nb\nc\nD\n");

            JsmTestHelpers.AssertSameInstances(old, 0, updated, 0, 3);
            Assert.AreNotSame(old.Lines[3], updated.Lines[3]);
            Assert.AreEqual("a\nb\nc\nD\n", updated.Text);
        }

        [TestMethod]
        public void WithText_ReusesUnchangedLines_InsertedLines()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\nc\nd\n");

            JsmDocument updated = old.WithText("a\nb\nx\ny\nc\nd\n");

            Assert.AreEqual(6, updated.Lines.Count);
            JsmTestHelpers.AssertSameInstances(old, 0, updated, 0, 2);
            JsmTestHelpers.AssertSameInstances(old, 2, updated, 4, 2);
            Assert.AreEqual("x", updated.Lines[2].Raw);
            Assert.AreEqual("y", updated.Lines[3].Raw);
        }

        [TestMethod]
        public void WithText_ReusesUnchangedLines_InsertedAtStartAndEnd()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\n");

            JsmDocument atStart = old.WithText("new\na\nb\n");
            JsmDocument atEnd = old.WithText("a\nb\nnew\n");

            JsmTestHelpers.AssertSameInstances(old, 0, atStart, 1, 2);
            JsmTestHelpers.AssertSameInstances(old, 0, atEnd, 0, 2);
            Assert.AreEqual(3, atStart.Lines.Count);
            Assert.AreEqual(3, atEnd.Lines.Count);
        }

        [TestMethod]
        public void WithText_ReusesUnchangedLines_RemovedLines()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\nc\nd\ne\n");

            JsmDocument updated = old.WithText("a\nb\ne\n");

            Assert.AreEqual("a\nb\ne\n", updated.Text);
            JsmTestHelpers.AssertSameInstances(old, 0, updated, 0, 2);
            JsmTestHelpers.AssertSameInstances(old, 4, updated, 2, 1);
        }

        [TestMethod]
        public void WithText_ReusesUnchangedLines_RemovedFirstAndLast()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\nc\n");

            JsmDocument withoutFirst = old.WithText("b\nc\n");
            JsmDocument withoutLast = old.WithText("a\nb\n");

            JsmTestHelpers.AssertSameInstances(old, 1, withoutFirst, 0, 2);
            JsmTestHelpers.AssertSameInstances(old, 0, withoutLast, 0, 2);
        }

        [TestMethod]
        public void WithText_LineEndingChangeIsAChangedLine()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\nc\n");

            JsmDocument updated = old.WithText("a\r\nb\nc\n");

            Assert.AreNotSame(old.Lines[0], updated.Lines[0]);
            Assert.AreEqual("\r\n", updated.Lines[0].Eol);
            JsmTestHelpers.AssertSameInstances(old, 1, updated, 1, 2);
        }

        [TestMethod]
        public void WithText_UnterminatedFinalLineGainingAnEolIsAChangedLine()
        {
            JsmDocument old = JsmDocument.Parse("a\nb");

            JsmDocument updated = old.WithText("a\nb\n");

            Assert.AreSame(old.Lines[0], updated.Lines[0]);
            Assert.AreNotSame(old.Lines[1], updated.Lines[1]);
            Assert.AreEqual("\n", updated.Lines[1].Eol);
        }

        [TestMethod]
        public void WithText_IdenticalText_ReusesEveryLineButReturnsANewDocument()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\nc");

            JsmDocument updated = old.WithText("a\nb\nc");

            Assert.AreNotSame(old, updated);
            Assert.AreEqual(old.Text, updated.Text);
            JsmTestHelpers.AssertSameInstances(old, 0, updated, 0, 3);
        }

        [TestMethod]
        public void WithText_RepeatedIdenticalLines_StillCorrect()
        {
            JsmDocument old = JsmDocument.Parse("x\nx\nx\nx\n");

            JsmDocument updated = old.WithText("x\nx\nx\n");

            Assert.AreEqual("x\nx\nx\n", updated.Text);
            Assert.AreEqual(3, updated.Lines.Count);
            JsmTestHelpers.AssertSameInstances(old, 0, updated, 0, 3);
        }

        [TestMethod]
        public void WithText_NullAndEmpty()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\n");

            Assert.AreEqual("", old.WithText(null).Text);
            Assert.AreEqual(0, old.WithText("").Lines.Count);
            Assert.AreEqual("a\nb\n", JsmDocument.Parse("").WithText("a\nb\n").Text);
        }

        [TestMethod]
        public void WithText_Fuzz_MatchesParseAndReusesPrefixAndSuffix()
        {
            Random random = new Random(JsmTestHelpers.FuzzSeed + 1);
            for (int i = 0; i < JsmTestHelpers.FuzzCases; i++)
            {
                string before = JsmTestHelpers.RandomText(random, 60);
                string after = random.Next(3) == 0
                    ? JsmTestHelpers.RandomText(random, 60)
                    : MutateSlightly(random, before);

                JsmDocument old = JsmDocument.Parse(before);
                JsmDocument updated = old.WithText(after);
                JsmDocument expected = JsmDocument.Parse(after);

                JsmTestHelpers.AssertWellFormed(updated, after);
                Assert.AreEqual(expected.Lines.Count, updated.Lines.Count);
                for (int line = 0; line < expected.Lines.Count; line++)
                {
                    Assert.AreEqual(expected.Lines[line].Raw, updated.Lines[line].Raw);
                    Assert.AreEqual(expected.Lines[line].Eol, updated.Lines[line].Eol);
                    Assert.AreEqual(expected.Lines[line].Kind, updated.Lines[line].Kind);
                }

                AssertPrefixAndSuffixReused(old, updated);
            }
        }

        private static string MutateSlightly(Random random, string text)
        {
            if (text.Length == 0)
            {
                return JsmTestHelpers.RandomText(random, 10);
            }

            int position = random.Next(text.Length);
            switch (random.Next(3))
            {
                case 0:
                    return text.Remove(position, 1);
                case 1:
                    return text.Insert(position, JsmTestHelpers.RandomText(random, 6));
                default:
                    return text.Substring(0, position) +
                        JsmTestHelpers.FuzzAlphabet[random.Next(JsmTestHelpers.FuzzAlphabet.Length)] +
                        text.Substring(position + 1);
            }
        }

        // Independent of the implementation: count equal lines from each end
        // and require those exact instances to be shared.
        private static void AssertPrefixAndSuffixReused(JsmDocument old, JsmDocument updated)
        {
            int shortest = Math.Min(old.Lines.Count, updated.Lines.Count);

            int prefix = 0;
            while (prefix < shortest && Equal(old.Lines[prefix], updated.Lines[prefix]))
            {
                prefix++;
            }

            int suffix = 0;
            while (suffix < shortest - prefix &&
                Equal(old.Lines[old.Lines.Count - 1 - suffix], updated.Lines[updated.Lines.Count - 1 - suffix]))
            {
                suffix++;
            }

            JsmTestHelpers.AssertSameInstances(old, 0, updated, 0, prefix);
            JsmTestHelpers.AssertSameInstances(old, old.Lines.Count - suffix,
                updated, updated.Lines.Count - suffix, suffix);
        }

        private static bool Equal(JsmLine a, JsmLine b)
        {
            return a.Raw == b.Raw && a.Eol == b.Eol;
        }

        // ---- ReplaceLine, InsertLine, RemoveLine ---------------------------

        [TestMethod]
        public void ReplaceLine_TouchesOnlyThatLine()
        {
            JsmDocument old = JsmDocument.Parse("a\r\nb\nc\r\nd");

            for (int index = 0; index < old.Lines.Count; index++)
            {
                JsmDocument updated = old.ReplaceLine(index, "NEW");

                Assert.AreEqual(old.Lines.Count, updated.Lines.Count);
                for (int i = 0; i < old.Lines.Count; i++)
                {
                    if (i == index)
                    {
                        Assert.AreEqual("NEW", updated.Lines[i].Raw);
                        Assert.AreEqual(old.Lines[i].Eol, updated.Lines[i].Eol, "Eol of the replaced line is kept");
                    }
                    else
                    {
                        Assert.AreSame(old.Lines[i], updated.Lines[i]);
                        Assert.AreEqual(old.Lines[i].Raw, updated.Lines[i].Raw);
                        Assert.AreEqual(old.Lines[i].Eol, updated.Lines[i].Eol);
                    }
                }
            }
        }

        [TestMethod]
        public void ReplaceLine_UpdatesTextAndKind()
        {
            JsmDocument old = JsmDocument.Parse("A = 1\r\nB = 2\r\n");

            JsmDocument updated = old.ReplaceLine(1, "  # now a comment");

            Assert.AreEqual("A = 1\r\n  # now a comment\r\n", updated.Text);
            Assert.AreEqual(JsmLineKind.Comment, updated.Lines[1].Kind);
        }

        [TestMethod]
        public void ReplaceLine_SameRaw_KeepsTheInstance()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\n");

            JsmDocument updated = old.ReplaceLine(1, "b");

            Assert.AreNotSame(old, updated);
            Assert.AreSame(old.Lines[1], updated.Lines[1]);
        }

        [TestMethod]
        public void ReplaceLine_AllowsLoneCarriageReturnButNotLineFeed()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\n");

            JsmDocument updated = old.ReplaceLine(0, "x\ry");

            Assert.AreEqual("x\ry\nb\n", updated.Text);
            Assert.ThrowsExactly<ArgumentException>(() => old.ReplaceLine(0, "x\ny"));
            Assert.ThrowsExactly<ArgumentException>(() => old.ReplaceLine(0, "x\r\ny"));
        }

        [TestMethod]
        public void ReplaceLine_RawEndingInCarriageReturn_IsResplitLikeParse()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\n");

            JsmDocument updated = old.ReplaceLine(0, "x\r");

            Assert.AreEqual("x\r\nb\n", updated.Text);
            JsmTestHelpers.AssertLines(updated, "x", "\r\n", "b", "\n");
            Assert.AreSame(old.Lines[1], updated.Lines[1]);
        }

        [TestMethod]
        public void ReplaceLine_EmptyingTheUnterminatedFinalLine_KeepsTheLine()
        {
            JsmDocument old = JsmDocument.Parse("a\nb");

            JsmDocument updated = old.ReplaceLine(1, "");

            JsmTestHelpers.AssertLines(updated, "a", "\n", "", "\n");
            Assert.AreSame(old.Lines[0], updated.Lines[0]);
        }

        [TestMethod]
        public void ReplaceLine_InvalidArguments()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\n");

            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => old.ReplaceLine(-1, "x"));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => old.ReplaceLine(2, "x"));
            Assert.ThrowsExactly<ArgumentNullException>(() => old.ReplaceLine(0, null));
        }

        [TestMethod]
        public void InsertLine_TouchesOnlyTheNewLine_AtEveryPosition()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\nc\n");

            for (int index = 0; index <= old.Lines.Count; index++)
            {
                JsmDocument updated = old.InsertLine(index, "NEW");

                Assert.AreEqual(old.Lines.Count + 1, updated.Lines.Count);
                Assert.AreEqual("NEW", updated.Lines[index].Raw);
                Assert.AreEqual("\n", updated.Lines[index].Eol);
                JsmTestHelpers.AssertSameInstances(old, 0, updated, 0, index);
                JsmTestHelpers.AssertSameInstances(old, index, updated, index + 1, old.Lines.Count - index);
            }
        }

        [TestMethod]
        public void InsertLine_UsesTheDominantLineEnding()
        {
            JsmDocument crLf = JsmDocument.Parse("a\r\nb\r\nc\n");
            JsmDocument lf = JsmDocument.Parse("a\nb\nc\r\n");

            Assert.AreEqual("\r\n", crLf.InsertLine(1, "x").Lines[1].Eol);
            Assert.AreEqual("\n", lf.InsertLine(1, "x").Lines[1].Eol);
        }

        [TestMethod]
        public void InsertLine_IntoEmptyDocument()
        {
            JsmDocument updated = JsmDocument.Parse("").InsertLine(0, "A = 1");

            JsmTestHelpers.AssertLines(updated, "A = 1", "\r\n");
        }

        [TestMethod]
        public void InsertLine_AppendAfterUnterminatedFinalLine_KeepsTheFileWithoutTrailingNewline()
        {
            JsmDocument old = JsmDocument.Parse("a\nb");

            JsmDocument updated = old.InsertLine(2, "c");

            JsmTestHelpers.AssertLines(updated, "a", "\n", "b", "\n", "c", "");
            Assert.AreEqual("a\nb\nc", updated.Text);
            Assert.AreSame(old.Lines[0], updated.Lines[0]);
            Assert.AreEqual("b", updated.Lines[1].Raw, "the old final line only gains a line ending");
        }

        [TestMethod]
        public void InsertLine_EmptyLineAppendedAfterUnterminatedFinalLine_IsStillALine()
        {
            JsmDocument old = JsmDocument.Parse("a\nb");

            JsmDocument updated = old.InsertLine(2, "");

            JsmTestHelpers.AssertLines(updated, "a", "\n", "b", "\n", "", "\n");
        }

        [TestMethod]
        public void InsertLine_AppendAfterFinalLineEndingInCarriageReturn_IsResplitLikeParse()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\r");

            JsmDocument updated = old.InsertLine(2, "c");

            Assert.AreEqual("a\nb\r\nc", updated.Text);
            JsmTestHelpers.AssertLines(updated, "a", "\n", "b", "\r\n", "c", "");
        }

        [TestMethod]
        public void InsertLine_InvalidArguments()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\n");

            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => old.InsertLine(-1, "x"));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => old.InsertLine(3, "x"));
            Assert.ThrowsExactly<ArgumentNullException>(() => old.InsertLine(0, null));
            Assert.ThrowsExactly<ArgumentException>(() => old.InsertLine(0, "x\ny"));
        }

        [TestMethod]
        public void RemoveLine_TouchesOnlyThatLine()
        {
            JsmDocument old = JsmDocument.Parse("a\r\nb\nc\r\nd");

            for (int index = 0; index < old.Lines.Count; index++)
            {
                JsmDocument updated = old.RemoveLine(index);

                Assert.AreEqual(old.Lines.Count - 1, updated.Lines.Count);
                JsmTestHelpers.AssertSameInstances(old, 0, updated, 0, index);
                JsmTestHelpers.AssertSameInstances(old, index + 1, updated, index, old.Lines.Count - index - 1);
            }
        }

        [TestMethod]
        public void RemoveLine_RemovesTheLineEndingToo()
        {
            JsmDocument old = JsmDocument.Parse("a\r\nb\nc");

            Assert.AreEqual("b\nc", old.RemoveLine(0).Text);
            Assert.AreEqual("a\r\nc", old.RemoveLine(1).Text);
            Assert.AreEqual("a\r\nb\n", old.RemoveLine(2).Text);
        }

        [TestMethod]
        public void RemoveLine_OnlyLine()
        {
            JsmDocument updated = JsmDocument.Parse("a").RemoveLine(0);

            Assert.AreEqual("", updated.Text);
            Assert.AreEqual(0, updated.Lines.Count);
        }

        [TestMethod]
        public void RemoveLine_InvalidArguments()
        {
            JsmDocument old = JsmDocument.Parse("a\nb\n");

            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => old.RemoveLine(-1));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => old.RemoveLine(2));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => JsmDocument.Parse("").RemoveLine(0));
        }

        [TestMethod]
        public void Mutators_Fuzz_KeepTheDocumentWellFormed()
        {
            Random random = new Random(JsmTestHelpers.FuzzSeed + 2);
            for (int i = 0; i < JsmTestHelpers.FuzzCases; i++)
            {
                JsmDocument document = JsmDocument.Parse(JsmTestHelpers.RandomText(random, 60));
                for (int step = 0; step < 4; step++)
                {
                    string raw = JsmTestHelpers.RandomText(random, 8).Replace("\n", "");
                    switch (random.Next(3))
                    {
                        case 0 when document.Lines.Count > 0:
                            document = document.ReplaceLine(random.Next(document.Lines.Count), raw);
                            break;
                        case 1:
                            document = document.InsertLine(random.Next(document.Lines.Count + 1), raw);
                            break;
                        case 2 when document.Lines.Count > 0:
                            document = document.RemoveLine(random.Next(document.Lines.Count));
                            break;
                    }

                    JsmTestHelpers.AssertWellFormed(document, document.Text);
                    JsmTestHelpers.AssertWellFormed(JsmDocument.Parse(document.Text), document.Text);
                }
            }
        }

        // ---- Immutability --------------------------------------------------

        [TestMethod]
        public void Mutators_NeverChangeTheOriginalDocument()
        {
            string text = "a\r\nb\nc";
            JsmDocument original = JsmDocument.Parse(text);
            JsmLine[] linesBefore = original.Lines.ToArray();
            string dominantBefore = original.DominantEol;

            JsmDocument[] results =
            {
                original.WithText("completely different\ntext\n"),
                original.WithText(null),
                original.ReplaceLine(1, "changed"),
                original.InsertLine(0, "new"),
                original.InsertLine(3, "appended"),
                original.RemoveLine(2),
            };

            Assert.AreEqual(text, original.Text);
            Assert.AreEqual(dominantBefore, original.DominantEol);
            Assert.AreEqual(linesBefore.Length, original.Lines.Count);
            for (int i = 0; i < linesBefore.Length; i++)
            {
                Assert.AreSame(linesBefore[i], original.Lines[i]);
            }

            foreach (JsmDocument result in results)
            {
                Assert.AreNotSame(original, result);
            }
        }

        [TestMethod]
        public void Lines_IsReadOnly()
        {
            JsmDocument document = JsmDocument.Parse("a\nb\n");

            ICollection<JsmLine> lines = (ICollection<JsmLine>)document.Lines;

            Assert.IsTrue(lines.IsReadOnly);
            Assert.ThrowsExactly<NotSupportedException>(() => lines.Add(document.Lines[0]));
        }

        [TestMethod]
        public void MutatingAResult_DoesNotAffectAnotherResult()
        {
            JsmDocument original = JsmDocument.Parse("a\nb\nc\n");

            JsmDocument first = original.ReplaceLine(0, "one");
            JsmDocument second = original.ReplaceLine(0, "two");
            JsmDocument firstThenRemoved = first.RemoveLine(0);

            Assert.AreEqual("one\nb\nc\n", first.Text);
            Assert.AreEqual("two\nb\nc\n", second.Text);
            Assert.AreEqual("b\nc\n", firstThenRemoved.Text);
            Assert.AreEqual("a\nb\nc\n", original.Text);
        }

        // ---- No WPF --------------------------------------------------------

        [TestMethod]
        public void PublicApi_HasNoWpfTypes()
        {
            Assembly assembly = typeof(JsmDocument).Assembly;
            foreach (Type type in assembly.GetTypes())
            {
                if (type.Namespace == null || !type.Namespace.StartsWith("DS4MapperTest.Jsm", StringComparison.Ordinal))
                {
                    continue;
                }

                const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                List<Type> used = new List<Type>();
                foreach (MemberInfo member in type.GetMembers(all))
                {
                    switch (member)
                    {
                        case FieldInfo field:
                            used.Add(field.FieldType);
                            break;
                        case PropertyInfo property:
                            used.Add(property.PropertyType);
                            break;
                        case MethodBase method:
                            if (method is MethodInfo info) used.Add(info.ReturnType);
                            foreach (ParameterInfo parameter in method.GetParameters())
                            {
                                used.Add(parameter.ParameterType);
                            }

                            break;
                    }
                }

                foreach (Type used_ in used)
                {
                    string ns = used_.Namespace ?? string.Empty;
                    Assert.IsFalse(ns.StartsWith("System.Windows", StringComparison.Ordinal),
                        $"{type.FullName} uses WPF type {used_.FullName}");
                    Assert.IsFalse(ns.StartsWith("MS.Internal", StringComparison.Ordinal),
                        $"{type.FullName} uses WPF type {used_.FullName}");
                }
            }
        }
    }
}

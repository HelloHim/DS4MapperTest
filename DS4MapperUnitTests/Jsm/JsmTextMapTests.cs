using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.ViewModels.Jsm;

namespace DS4MapperUnitTests.Jsm
{
    // JsmTextMap: the editor draws colours, squiggles and the caret by absolute offset, because
    // its lines (which also break at a lone '\r') are not the JSM lines.
    [TestClass]
    public class JsmTextMapTests
    {
        private static JsmTextMap Map(string text) => new JsmTextMap(JsmDocument.Parse(text, JsmCommandTable.Default));

        // The editor's lines: AvalonEdit breaks at "\r\n", "\r" and "\n". (start, end) without the ending.
        private static List<(int Start, int End)> EditorLines(string text)
        {
            List<(int, int)> lines = new List<(int, int)>();
            int start = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\r' || text[i] == '\n')
                {
                    lines.Add((start, i));
                    if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    start = i + 1;
                }
            }

            lines.Add((start, text.Length));
            return lines;
        }

        [TestMethod]
        public void Runs_FollowTheParsedSpans()
        {
            const string text = "GYRO_SENS = 2 # aim\r\n# note\r\n\r\nL,R = X_A\n";
            JsmTextMap map = Map(text);
            Assert.AreEqual(text.Length, map.TextLength);

            List<(JsmTextPart Part, string Text)> runs = map.RunsIn(0, text.Length)
                .Select(run => (run.Part, text.Substring(run.Start, run.Length))).ToList();
            CollectionAssert.Contains(runs, (JsmTextPart.Name, "GYRO_SENS"), string.Join(" | ", runs));
            CollectionAssert.Contains(runs, (JsmTextPart.Value, "2"), string.Join(" | ", runs));
            CollectionAssert.Contains(runs, (JsmTextPart.Comment, "# aim"), string.Join(" | ", runs));
            CollectionAssert.Contains(runs, (JsmTextPart.CommentLine, "# note"), string.Join(" | ", runs));
            CollectionAssert.Contains(runs, (JsmTextPart.Combo, "L"), string.Join(" | ", runs));
            CollectionAssert.Contains(runs, (JsmTextPart.Name, "R"), string.Join(" | ", runs));
            CollectionAssert.Contains(runs, (JsmTextPart.Value, "X_A"), string.Join(" | ", runs));

            Assert.AreEqual(text.IndexOf("L,R", StringComparison.Ordinal), map.OffsetOf(4, 1));
            Assert.AreEqual(text.IndexOf("2 #", StringComparison.Ordinal), map.OffsetOf(1, 13));
        }

        // Before JsmTextMap the colouriser took JSM line N for editor line N and painted its spans
        // past the end of a shorter editor line, which AvalonEdit rejects while rendering.
        [TestMethod]
        public void ALoneCarriageReturn_RunsStayInsideEveryEditorLine_AndLinesAreFoundByOffset()
        {
            const string text = "E = R\rGYRO_SENS = 2 # aim\nS = X_A\r";
            JsmTextMap map = Map(text);
            Assert.AreEqual(2, map.Document.Lines.Count, "a lone CR stays inside its JSM line");
            Assert.AreEqual(4, EditorLines(text).Count, "the editor breaks there");

            foreach ((int start, int end) in EditorLines(text))
            {
                foreach (JsmTextRun run in map.RunsIn(start, end))
                {
                    Assert.IsTrue(run.Start >= start && run.End <= end, "run " + run.Start + ".." + run.End + " in " + start + ".." + end);
                }
            }

            int comment = text.IndexOf('#');
            JsmTextRun commentRun = map.RunsIn(6, 25).Single(run => run.Part == JsmTextPart.Comment);
            Assert.AreEqual(comment, commentRun.Start);

            int secondJsmLine = text.IndexOf("S = X_A", StringComparison.Ordinal);
            Assert.AreEqual(secondJsmLine, map.OffsetOf(2, 1), "JSM line 2 is the editor's line 3");
            Assert.AreEqual(0, map.LineIndexAt(10));
            Assert.AreEqual(1, map.LineIndexAt(secondJsmLine));
            Assert.AreEqual(1, map.LineIndexAt(text.Length));
            Assert.AreEqual(-1, map.LineIndexAt(-1));
            Assert.AreEqual(-1, map.LineIndexAt(text.Length + 1));
        }

        [TestMethod]
        public void OffsetsAndLengths_AreClampedIntoTheLine()
        {
            const string text = "GYRO_SENS = 2\r\nE = R\r\n";
            JsmTextMap map = Map(text);
            Assert.AreEqual(13, map.OffsetOf(1, 99), "past the end of the line: its end, not the next line");
            Assert.AreEqual(0, map.OffsetOf(1, -5));
            Assert.AreEqual(0, map.OffsetOf(9, 1), "no such line");
            Assert.AreEqual(1, map.LengthAt(1, 13, 0), "an empty span is still one character");
            Assert.AreEqual(2, map.LengthAt(1, 11, 50));
            Assert.AreEqual(0, map.LengthAt(9, 0, 3));
            Assert.AreEqual(0, Map(string.Empty).RunsIn(0, 0).Count);
        }

        [TestMethod]
        public void RandomTexts_RunsAreAlwaysInsideTheRangeAndTheirLine()
        {
            string[] pieces = { "GYRO_SENS = 2", "# c", "", "L,R = X_A", "E = R E # x", "BAD LINE", "  ", "\t= 3", "UP = SCROLLUP" };
            string[] endings = { "\r\n", "\n", "\r", "" };
            Random random = new Random(9);
            for (int round = 0; round < 500; round++)
            {
                System.Text.StringBuilder builder = new System.Text.StringBuilder();
                int count = random.Next(0, 8);
                for (int i = 0; i < count; i++)
                {
                    builder.Append(pieces[random.Next(pieces.Length)]);
                    builder.Append(endings[random.Next(endings.Length)]);
                }

                string text = builder.ToString();
                JsmTextMap map = Map(text);
                Assert.AreEqual(text.Length, map.TextLength);
                foreach ((int start, int end) in EditorLines(text))
                {
                    foreach (JsmTextRun run in map.RunsIn(start, end))
                    {
                        Assert.IsTrue(run.Length > 0 && run.Start >= start && run.End <= end, text);
                        int line = map.LineIndexAt(run.Start);
                        Assert.AreSame(map.Document.Lines[line], run.Line, text);
                    }
                }
            }
        }
    }
}

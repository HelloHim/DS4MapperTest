using DS4MapperTest.Jsm.Document;
using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    internal static class JsmTestHelpers
    {
        public const int FuzzSeed = 20261004;
        public const int FuzzCases = 10000;

        // Small on purpose: the interesting inputs are the ones where the line
        // endings, comment markers, spaces and a BOM character collide.
        public static readonly char[] FuzzAlphabet =
        {
            '\r', '\n', '#', '=', ' ', '\t', 'a', 'b', 'Z', '_', ',', '﻿',
        };

        public static string RandomText(Random random, int maxLength)
        {
            int length = random.Next(0, maxLength + 1);
            StringBuilder builder = new StringBuilder(length);
            for (int i = 0; i < length; i++)
            {
                builder.Append(FuzzAlphabet[random.Next(FuzzAlphabet.Length)]);
            }

            return builder.ToString();
        }

        // The number of lines Parse must produce: one per line feed, plus one
        // for a final segment that has no line feed.
        public static int ExpectedLineCount(string text)
        {
            int count = 0;
            foreach (char c in text)
            {
                if (c == '\n') count++;
            }

            if (text.Length > 0 && text[text.Length - 1] != '\n') count++;
            return count;
        }

        public static void AssertLines(JsmDocument document, params string[] rawAndEolPairs)
        {
            Assert.AreEqual(0, rawAndEolPairs.Length % 2, "pairs of Raw and Eol expected");
            Assert.AreEqual(rawAndEolPairs.Length / 2, document.Lines.Count, "line count");
            for (int i = 0; i < document.Lines.Count; i++)
            {
                Assert.AreEqual(rawAndEolPairs[i * 2], document.Lines[i].Raw, $"Raw of line {i}");
                Assert.AreEqual(rawAndEolPairs[i * 2 + 1], document.Lines[i].Eol, $"Eol of line {i}");
            }
        }

        // The structural rules every parsed document has to satisfy.
        public static void AssertWellFormed(JsmDocument document, string originalText)
        {
            Assert.AreEqual(originalText, document.Text, "Text must equal the input");
            Assert.AreEqual(ExpectedLineCount(originalText), document.Lines.Count, "line count");

            for (int i = 0; i < document.Lines.Count; i++)
            {
                JsmLine line = document.Lines[i];
                Assert.IsFalse(line.Raw.Contains('\n'), $"line {i} Raw contains a line feed");
                Assert.IsTrue(
                    line.Eol == "\r\n" || line.Eol == "\n" || line.Eol == "",
                    $"line {i} has an invalid Eol");
                if (i < document.Lines.Count - 1)
                {
                    Assert.AreNotEqual("", line.Eol, $"only the final line may be unterminated (line {i})");
                }
            }
        }

        public static void AssertSameInstances(JsmDocument expected, int expectedStart,
            JsmDocument actual, int actualStart, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Assert.AreSame(expected.Lines[expectedStart + i], actual.Lines[actualStart + i],
                    $"line {expectedStart + i} of the old document should be reused at {actualStart + i}");
            }
        }
    }
}

using DS4MapperTest.Jsm.Parsing;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmNumberTests
    {
        [TestMethod]
        public void Lex_ReadsDecimalForms()
        {
            foreach ((string text, double value) in new[]
            {
                ("1e2", 100.0), (".5", 0.5), ("5.", 5.0), ("-0", 0.0), ("+3", 3.0), ("  42", 42.0), ("1.5E-1", 0.15),
            })
            {
                JsmNumberResult result = JsmNumber.Lex(text, 0);

                Assert.AreEqual(JsmNumberStatus.Ok, result.Status, text);
                Assert.AreEqual(value, result.Value, 1e-9, text);
            }
        }

        [TestMethod]
        public void Lex_ReportsPositions()
        {
            JsmNumberResult result = JsmNumber.Lex("  12.5abc", 0);

            Assert.AreEqual(2, result.Start);
            Assert.AreEqual(6, result.End);
            Assert.AreEqual(JsmNumberStatus.Ok, JsmNumber.Lex("x 7", 2).Status);
        }

        [TestMethod]
        public void Lex_NoNumber()
        {
            foreach (string text in new[] { "", "   ", "abc", "-", ".", "e5", "+-1" })
            {
                Assert.AreEqual(JsmNumberStatus.NoNumber, JsmNumber.Lex(text, 0).Status, "\"" + text + "\"");
            }
        }

        [TestMethod]
        public void Lex_NonFinite()
        {
            foreach (string text in new[] { "inf", "-inf", "INFINITY", "nan", "NaN", "nan(abc)" })
            {
                Assert.AreEqual(JsmNumberStatus.NonFinite, JsmNumber.Lex(text, 0).Status, text);
            }
        }

        [TestMethod]
        public void Lex_OverflowAndSubnormal()
        {
            Assert.AreEqual(JsmNumberStatus.OutOfRange, JsmNumber.Lex("1e39", 0).Status);
            Assert.AreEqual(JsmNumberStatus.OutOfRange, JsmNumber.Lex("-1e39", 0).Status);
            Assert.AreEqual(JsmNumberStatus.Ok, JsmNumber.Lex("3e38", 0).Status);
            Assert.AreEqual(JsmNumberStatus.Subnormal, JsmNumber.Lex("1e-40", 0).Status);
            Assert.AreEqual(JsmNumberStatus.Ok, JsmNumber.Lex("0.0", 0).Status);
        }

        [TestMethod]
        public void Lex_HexFloats()
        {
            JsmNumberResult result = JsmNumber.Lex("0x1p4", 0);

            Assert.AreEqual(JsmNumberStatus.Ok, result.Status);
            Assert.AreEqual(16.0, result.Value, 1e-9);
            Assert.AreEqual(JsmNumberStatus.Ok, JsmNumber.Lex("0x10", 0).Status);
        }

        [TestMethod]
        public void Lex_NeverThrows()
        {
            Random random = new Random(JsmTestHelpers.FuzzSeed + 6);
            const string alphabet = "0123456789.eE+-xXpPinfaINFA() \t";
            for (int i = 0; i < JsmTestHelpers.FuzzCases; i++)
            {
                char[] chars = new char[random.Next(0, 14)];
                for (int c = 0; c < chars.Length; c++) chars[c] = alphabet[random.Next(alphabet.Length)];
                string text = new string(chars);

                JsmNumberResult result = JsmNumber.Lex(text, random.Next(0, text.Length + 1));

                Assert.IsTrue(result.Start >= 0 && result.End >= result.Start && result.End <= text.Length, text);
            }
        }

        [TestMethod]
        public void IsNormalOrZero_Works()
        {
            Assert.IsTrue(JsmNumber.IsNormalOrZero(0));
            Assert.IsTrue(JsmNumber.IsNormalOrZero(-2.5));
            Assert.IsFalse(JsmNumber.IsNormalOrZero(double.NaN));
            Assert.IsFalse(JsmNumber.IsNormalOrZero(1e-40));
        }
    }
}

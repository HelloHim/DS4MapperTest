using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Parsing;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmValueParsersTests
    {
        private static string[] Codes<T>(JsmParseResult<T> result)
        {
            return JsmTestHelpers.Codes(result.Diagnostics);
        }

        [TestMethod]
        public void Float_ValidAndInvalid()
        {
            Assert.AreEqual(2.5, JsmValueParsers.ParseFloat("2.5").Value, 1e-9);
            Assert.IsTrue(JsmValueParsers.ParseFloat("2.5").Success);
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.ExpectedNumber }, Codes(JsmValueParsers.ParseFloat("abc")));
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.NotFinite }, Codes(JsmValueParsers.ParseFloat("nan")));
            Assert.IsFalse(JsmValueParsers.ParseFloat("inf").Success);
            Assert.IsFalse(JsmValueParsers.ParseFloat("1e40").Success);
        }

        [TestMethod]
        public void Float_RangeIsAWarning_AndTrailingTextIsAWarning()
        {
            JsmParseResult<double> high = JsmValueParsers.ParseFloat("500", 10, 0, 100);
            Assert.IsTrue(high.Success);
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.OutOfRange }, Codes(high));
            Assert.AreEqual(new JsmSpan(10, 3), high.Diagnostics[0].Span);

            JsmParseResult<double> trailing = JsmValueParsers.ParseFloat("1 x");
            Assert.IsTrue(trailing.Success);
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.TextAfterValue }, Codes(trailing));
        }

        [TestMethod]
        public void FloatXY_SecondDefaultsToFirst()
        {
            JsmParseResult<JsmFloatXY> one = JsmValueParsers.ParseFloatXY("3");
            Assert.AreEqual(3.0, one.Value.X, 1e-9);
            Assert.AreEqual(3.0, one.Value.Y, 1e-9);

            JsmParseResult<JsmFloatXY> two = JsmValueParsers.ParseFloatXY("3 4.5");
            Assert.AreEqual(4.5, two.Value.Y, 1e-9);
            Assert.AreEqual(0, two.Diagnostics.Count);

            Assert.IsFalse(JsmValueParsers.ParseFloatXY("").Success);
            Assert.IsFalse(JsmValueParsers.ParseFloatXY("1 nan").Success);
            Assert.IsFalse(JsmValueParsers.ParseFloatXY("nan 1").Success);
        }

        [TestMethod]
        public void Switch_IsCaseSensitive()
        {
            Assert.IsTrue(JsmValueParsers.ParseSwitch("ON").Value);
            Assert.IsFalse(JsmValueParsers.ParseSwitch("OFF").Value);
            Assert.IsTrue(JsmValueParsers.ParseSwitch("OFF").Success);
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.NotAllowedValue }, Codes(JsmValueParsers.ParseSwitch("on")));
            Assert.IsFalse(JsmValueParsers.ParseSwitch("").Success);
        }

        [TestMethod]
        public void Enum_ReportsSpan()
        {
            JsmParseResult<string> bad = JsmValueParsers.ParseEnum(" STANDRD", JsmValueParsers.AxisNames, 5);

            Assert.IsFalse(bad.Success);
            Assert.AreEqual(new JsmSpan(6, 7), bad.Diagnostics[0].Span);
            Assert.IsTrue(JsmValueParsers.ParseEnum("INVERTED", JsmValueParsers.AxisNames).Success);
        }

        [TestMethod]
        public void FlickSnap_AndTriggerMode()
        {
            foreach (string text in new[] { "NONE", "0", "FOUR", "4", "EIGHT", "8" })
            {
                Assert.IsTrue(JsmValueParsers.ParseFlickSnap(text).Success, text);
            }

            Assert.AreEqual(4, JsmValueParsers.ParseFlickSnap("FOUR").Value);
            Assert.AreEqual(0, JsmValueParsers.ParseFlickSnap("NONE").Value);
            Assert.IsFalse(JsmValueParsers.ParseFlickSnap("5").Success);

            Assert.IsTrue(JsmValueParsers.ParseTriggerMode("MAY_SKIP").Success);
            Assert.IsTrue(JsmValueParsers.ParseTriggerMode("X_LT").Success);
            Assert.IsTrue(JsmValueParsers.ParseTriggerMode("PS_L2").Success);
            Assert.IsFalse(JsmValueParsers.ParseTriggerMode("may_skip").Success);
        }

        [TestMethod]
        public void AxisSignPair()
        {
            JsmParseResult<JsmAxisSignPair> pair = JsmValueParsers.ParseAxisSignPair("INVERTED STANDARD");
            Assert.IsTrue(pair.Success);
            Assert.AreEqual(-1, pair.Value.First);
            Assert.AreEqual(1, pair.Value.Second);

            JsmParseResult<JsmAxisSignPair> single = JsmValueParsers.ParseAxisSignPair("-1");
            Assert.AreEqual(-1, single.Value.First);
            Assert.AreEqual(-1, single.Value.Second, "one value applies to both axes");

            Assert.IsFalse(JsmValueParsers.ParseAxisSignPair("SIDEWAYS").Success);
            Assert.IsFalse(JsmValueParsers.ParseAxisSignPair("").Success);
        }

        [TestMethod]
        public void GyroButton()
        {
            JsmGyroButtonValue none = JsmValueParsers.ParseGyroButton("NONE\\").Value;
            Assert.IsTrue(none.NoneWithBackslash);
            Assert.AreEqual("NONE", none.Button);

            Assert.IsFalse(JsmValueParsers.ParseGyroButton("NONE").Value.NoneWithBackslash);
            Assert.AreEqual("MINUS", JsmValueParsers.ParseGyroButton("MINUS").Value.Button);
            Assert.IsFalse(JsmValueParsers.ParseGyroButton("-").Success, "the enum name is MINUS, not '-'");
            Assert.AreEqual(JsmGyroButtonKind.LeftStick, JsmValueParsers.ParseGyroButton("LEFT_STICK").Value.Kind);
            Assert.AreEqual(JsmGyroButtonKind.RightStick, JsmValueParsers.ParseGyroButton("RIGHT_STICK").Value.Kind);
            Assert.IsFalse(JsmValueParsers.ParseGyroButton("").Success);
        }

        [TestMethod]
        public void Color()
        {
            JsmColor hex = JsmValueParsers.ParseColor("xFF8000").Value;
            Assert.AreEqual(255, hex.Red);
            Assert.AreEqual(128, hex.Green);
            Assert.AreEqual(0, hex.Blue);

            JsmColor triple = JsmValueParsers.ParseColor("10 20 300").Value;
            Assert.AreEqual(10, triple.Red);
            Assert.AreEqual(255, triple.Blue, "clamped");

            Assert.IsTrue(JsmValueParsers.ParseColor("RED").Success);
            Assert.IsFalse(JsmValueParsers.ParseColor("NOTACOLOUR").Success);
            Assert.IsFalse(JsmValueParsers.ParseColor("").Success);
        }

        [TestMethod]
        public void PathAndText()
        {
            Assert.IsTrue(JsmValueParsers.ParsePath("GyroConfigs/a.txt").Success);
            JsmParseResult<string> longPath = JsmValueParsers.ParsePath(new string('a', 260));
            Assert.AreEqual(259, longPath.Value.Length);
            CollectionAssert.AreEqual(new[] { JsmDiagnosticCodes.TextAfterValue }, Codes(longPath));
            Assert.IsTrue(JsmValueParsers.ParseText("anything at all").Success);
        }

        [TestMethod]
        public void Parsers_NeverThrowOnNull()
        {
            Assert.IsFalse(JsmValueParsers.ParseFloat(null).Success);
            Assert.IsFalse(JsmValueParsers.ParseFloatXY(null).Success);
            Assert.IsFalse(JsmValueParsers.ParseSwitch(null).Success);
            Assert.IsFalse(JsmValueParsers.ParseColor(null).Success);
            Assert.IsFalse(JsmValueParsers.ParseGyroButton(null).Success);
            Assert.IsFalse(JsmValueParsers.ParseAxisSignPair(null).Success);
        }
    }
}

using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System.Globalization;

namespace DS4MapperUnitTests.Jsm
{
    // Number and binding text for generated lines (JSM_PLAN.md 8.3 step 3): the shortest spelling that
    // reads back as the same value. JSM numbers are single precision; the model keeps the shortest
    // decimal naming the same float (JsmNumber.ToModelValue), so a model value round trips exactly.
    [TestClass]
    public class JsmFormatTests
    {
        [TestMethod]
        [DataRow(1e-7, "1e-7")]
        [DataRow(0.1, "0.1")]
        [DataRow(45.4545, "45.4545")]
        [DataRow(99.9, "99.9")]
        [DataRow(5.3333, "5.3333")]
        [DataRow(100.0, "100")]
        [DataRow(0.0, "0")]
        [DataRow(1.5, "1.5")]
        [DataRow(-2.25, "-2.25")]
        [DataRow(14.2857, "14.2857")]
        [DataRow(1000000.0, "1e6")]
        [DataRow(0.00015, "1.5e-4")]
        public void Number_IsTheShortestTextThatReadsBackAsTheSameValue(double value, string expected)
        {
            string text = JsmFormat.Number(value);
            Assert.AreEqual(expected, text);

            JsmNumberResult read = JsmNumber.Lex(text, 0);
            Assert.IsTrue(read.IsOk);
            Assert.AreEqual(text.Length, read.End);
            Assert.AreEqual(value, JsmNumber.ToModelValue(read.Value), "the model value round trips exactly");
            Assert.IsTrue(JsmNumber.IsExactModelValue(value));
        }

        [TestMethod]
        public void Number_RoundTripsSeededRandomFloats()
        {
            Random random = new Random(20261007);
            for (int i = 0; i < 20000; i++)
            {
                float value = random.Next(4) switch
                {
                    0 => (float)(random.NextDouble() * 200.0),
                    1 => (float)Math.Round(random.NextDouble() * 1000.0, random.Next(5)),
                    2 => BitConverter.Int32BitsToSingle(random.Next(0x00800000, 0x7F000000)),
                    _ => -(float)(random.NextDouble() * Math.Pow(10, random.Next(-8, 9))),
                };

                string text = JsmFormat.Number(value);
                Assert.IsNotNull(text, value.ToString("R", CultureInfo.InvariantCulture));
                JsmNumberResult read = JsmNumber.Lex(text, 0);
                Assert.IsTrue(read.IsOk && read.End == text.Length, text);
                Assert.AreEqual(value, (float)read.Value, text);
                double model = JsmNumber.ToModelValue(value);
                Assert.AreEqual(model, JsmNumber.ToModelValue(read.Value), text);
                Assert.IsTrue(text.Length <= value.ToString("R", CultureInfo.InvariantCulture).Length, text);
            }
        }

        [TestMethod]
        public void Number_IsNullForValuesJsmCannotHold()
        {
            Assert.IsNull(JsmFormat.Number(double.NaN));
            Assert.IsNull(JsmFormat.Number(double.PositiveInfinity));
            Assert.IsNull(JsmFormat.Number(1e39));
            Assert.IsNull(JsmFormat.Number(1e-40), "subnormal");
            Assert.IsFalse(JsmNumber.IsExactModelValue(0.123456789012), "more precision than a float");
            Assert.IsFalse(JsmNumber.IsExactModelValue((double)0.1f), "the float itself is not the decimal the model keeps");
        }

        [TestMethod]
        public void Pair_AndColour()
        {
            Assert.AreEqual("2", JsmFormat.Pair(2.0, 2.0));
            Assert.AreEqual("1.3 0.1", JsmFormat.Pair(1.3, 0.1));
            Assert.AreEqual("x00FF7F", JsmFormat.Color(0, 255, 127));
        }

        // ---- bindings -------------------------------------------------------------------------------

        private static JsmButtonSlot Slot(string json)
        {
            return JsmButtonSlot.Split(JObject.Parse(json)).Value;
        }

        [TestMethod]
        [DataRow(@"[{""Type"":""NormalPress"",""OutputActions"":[{""Type"":""Keyboard"",""Code"":""Q""}]}]", "Q")]
        [DataRow(@"[{""Type"":""Release"",""Settings"":{""MaxHoldTimeEnabled"":true,""MaxHoldTimeMs"":150,""DelayDuration"":40},""OutputActions"":[{""Type"":""Keyboard"",""Code"":""R""}]},
                    {""Type"":""HoldPress"",""Settings"":{""HoldTime"":150},""OutputActions"":[{""Type"":""Keyboard"",""Code"":""E""}]}]", "R E")]
        [DataRow(@"[{""Type"":""StartPress"",""Settings"":{""DurationMs"":40},""OutputActions"":[{""Type"":""Keyboard"",""Code"":""C""}]},
                    {""Type"":""Release"",""Settings"":{""DelayDuration"":40},""OutputActions"":[{""Type"":""Keyboard"",""Code"":""C""}]}]", "!C\\ !C/")]
        [DataRow(@"[{""Type"":""NormalPress"",""OutputActions"":[{""Type"":""Keyboard"",""Code"":""A""},{""Type"":""Keyboard"",""Code"":""B""}]}]", "A\\ B\\")]
        [DataRow(@"[{""Type"":""HoldPress"",""Settings"":{""HoldTime"":150},""OutputActions"":[{""Type"":""Keyboard"",""Code"":""E""}]}]", "E_")]
        public void Binding_IsTheShortestSpellingThatReadsBack(string funcs, string expected)
        {
            JsmButtonSlot value = Slot(@"{""ActionMode"":""ButtonAction"",""Functions"":" + funcs + "}");
            Assert.IsTrue(JsmBindingFormatter.TryFormat(value, JsmTimingSettings.JsmDefaults, out string text, out string doubleText));
            Assert.AreEqual(expected, text);
            Assert.IsNull(doubleText);
            Assert.IsTrue(JsmSlotAnalysis.ReadsBackAs(text, null, value, JsmTimingSettings.JsmDefaults, out _, out _));
        }

        // Every Exact slot of every template, and the generated payloads, format to a spelling no
        // longer than the explicit one that reads back as the same value.
        [TestMethod]
        public void Binding_EveryExactSlotFormatsAndReadsBack()
        {
            int formatted = 0;
            foreach (JsmSlotCorpus.Slot slot in JsmSlotCorpus.TemplateSlots().Concat(JsmSlotCorpus.Generated()))
            {
                JsmButtonSplit split = JsmButtonSlot.Split(slot.Json);
                if (split.Read.Kind != JsmReadKind.Exact) continue;
                // A slot with only simultaneous presses is said by their "A+B" lines.
                if (split.Value.Items.All(item => item.Role.Kind == JsmFuncKind.Simultaneous)) continue;
                Assert.IsTrue(JsmBindingFormatter.TryFormat(split.Value, JsmTimingSettings.JsmDefaults, out string text, out string doubleText), slot.Source);
                Assert.IsTrue(JsmSlotAnalysis.ReadsBackAs(text, doubleText, split.Value, JsmTimingSettings.JsmDefaults, out _, out _), slot.Source + ": " + text);
                if (split.Value.TryFormatBase(out string explicitText))
                {
                    Assert.IsTrue(text.Length <= explicitText.Length, slot.Source + ": " + text + " vs " + explicitText);
                }

                formatted++;
            }

            Assert.IsTrue(formatted > 500, "Exact slots formatted: " + formatted);
        }
    }
}

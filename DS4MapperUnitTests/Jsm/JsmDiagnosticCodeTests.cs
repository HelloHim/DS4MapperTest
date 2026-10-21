using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Parsing;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmDiagnosticCodeTests
    {
        private static void AssertCode(string raw, string code, JsmSeverity severity)
        {
            JsmLine line = JsmTestHelpers.ParseLine(raw);
            JsmDiagnostic found = line.Diagnostics.FirstOrDefault(item => item.Code == code);

            Assert.IsNotNull(found, $"\"{raw}\" should report {code}, got: {string.Join(", ", JsmTestHelpers.Codes(line.Diagnostics))}");
            Assert.AreEqual(severity, found.Severity);
        }

        [TestMethod] public void Jsm0001_UnterminatedQuote() => AssertCode("S = \"abc", JsmDiagnosticCodes.UnterminatedQuote, JsmSeverity.Error);
        [TestMethod] public void Jsm0002_ControlCharacter() => AssertCode("S = A\u0001", JsmDiagnosticCodes.ControlCharacter, JsmSeverity.Error);
        [TestMethod] public void Jsm0205_ExpectedEquals() => AssertCode("S R E", JsmDiagnosticCodes.ExpectedEquals, JsmSeverity.Error);
        [TestMethod] public void Jsm0301_UnknownKey() => AssertCode("S = FOO", JsmDiagnosticCodes.UnknownKey, JsmSeverity.Error);
        [TestMethod] public void Jsm0302_ModifierWithoutKey() => AssertCode("S = !", JsmDiagnosticCodes.ModifierWithoutKey, JsmSeverity.Error);
        [TestMethod] public void Jsm0303_ReleaseNeedsActionModifier() => AssertCode("S = A/", JsmDiagnosticCodes.ReleaseNeedsActionModifier, JsmSeverity.Error);
        [TestMethod] public void Jsm0304_TooManyItems() => AssertCode("S = A B C", JsmDiagnosticCodes.TooManyItems, JsmSeverity.Error);
        [TestMethod] public void Jsm0305_CommandMustBeInstant() => AssertCode("S = ^\"x\"", JsmDiagnosticCodes.CommandMustBeInstant, JsmSeverity.Error);
        [TestMethod] public void Jsm0306_MalformedRumble() => AssertCode("S = R80G0", JsmDiagnosticCodes.MalformedRumble, JsmSeverity.Error);
        [TestMethod] public void Jsm0307_TrailingTextIgnored() => AssertCode("S = R e", JsmDiagnosticCodes.TrailingTextIgnored, JsmSeverity.Warning);
        [TestMethod] public void Jsm0308_BindingTooLong() => AssertCode("E = A" + new string(' ', 127) + "# c", JsmDiagnosticCodes.BindingTooLong, JsmSeverity.Error);

        // The value-grammar codes (0201 to 0204, 0206) are produced by the
        // typed parsers; Step 3 attaches them to commands.
        [TestMethod]
        public void ValueCodes_AreProducedByTheParsers()
        {
            Assert.AreEqual(JsmDiagnosticCodes.ExpectedNumber, JsmValueParsers.ParseFloat("x").Diagnostics[0].Code);
            Assert.AreEqual(JsmDiagnosticCodes.NotAllowedValue, JsmValueParsers.ParseSwitch("x").Diagnostics[0].Code);
            Assert.AreEqual(JsmDiagnosticCodes.OutOfRange, JsmValueParsers.ParseFloat("9", 0, 0, 1).Diagnostics[0].Code);
            Assert.AreEqual(JsmSeverity.Warning, JsmValueParsers.ParseFloat("9", 0, 0, 1).Diagnostics[0].Severity);
            Assert.AreEqual(JsmDiagnosticCodes.NotFinite, JsmValueParsers.ParseFloat("inf").Diagnostics[0].Code);
            Assert.AreEqual(JsmDiagnosticCodes.TextAfterValue, JsmValueParsers.ParseFloat("1 z").Diagnostics[0].Code);
        }

        [TestMethod]
        public void ReservedCodes_AreConstantsButCannotBeCreated()
        {
            foreach (string code in new[]
            {
                JsmDiagnosticCodes.TriggerThresholdRaised,
                JsmDiagnosticCodes.FileLoadSnapshot,
            })
            {
                Assert.IsFalse(JsmDiagnosticCodes.IsImplemented(code), code);
                Assert.ThrowsExactly<ArgumentException>(() => JsmDiagnosticCodes.Create(code, new JsmSpan(0, 0)));
            }
        }

        [TestMethod]
        public void ImplementedCodes_HaveSeverityAndMessage()
        {
            foreach (string code in new[]
            {
                JsmDiagnosticCodes.UnterminatedQuote, JsmDiagnosticCodes.ControlCharacter, JsmDiagnosticCodes.ExpectedNumber,
                JsmDiagnosticCodes.NotAllowedValue, JsmDiagnosticCodes.OutOfRange, JsmDiagnosticCodes.NotFinite,
                JsmDiagnosticCodes.ExpectedEquals, JsmDiagnosticCodes.TextAfterValue, JsmDiagnosticCodes.UnknownKey,
                JsmDiagnosticCodes.ModifierWithoutKey, JsmDiagnosticCodes.ReleaseNeedsActionModifier,
                JsmDiagnosticCodes.TooManyItems, JsmDiagnosticCodes.CommandMustBeInstant, JsmDiagnosticCodes.MalformedRumble,
                JsmDiagnosticCodes.TrailingTextIgnored, JsmDiagnosticCodes.BindingTooLong, JsmDiagnosticCodes.Overridden, JsmDiagnosticCodes.Inert,
                JsmDiagnosticCodes.ChordedCalibration, JsmDiagnosticCodes.ChordRemovalOfNothing, JsmDiagnosticCodes.NeedsVirtualController,
                JsmDiagnosticCodes.NotAGyroTrigger,
                JsmDiagnosticCodes.SyncConflict, JsmDiagnosticCodes.HeldButtonRebinds,
                JsmDiagnosticCodes.IncludeNotFound, JsmDiagnosticCodes.IncludeCycle, JsmDiagnosticCodes.InternalError, JsmDiagnosticCodes.UnknownCommand, JsmDiagnosticCodes.NameNotUpperCase,
                JsmDiagnosticCodes.CommandCannotBeChorded, JsmDiagnosticCodes.ChordNotAButton, JsmDiagnosticCodes.OperatorOnSetting,
                JsmDiagnosticCodes.NoPartnerSupport, JsmDiagnosticCodes.LegacyName, JsmDiagnosticCodes.Pending,
                JsmDiagnosticCodes.Preserved, JsmDiagnosticCodes.Ignored,
            })
            {
                Assert.IsTrue(JsmDiagnosticCodes.IsImplemented(code), code);
                JsmDiagnostic diagnostic = JsmDiagnosticCodes.Create(code, new JsmSpan(1, 2), null, null, "a", "b", "c");
                Assert.AreEqual(code, diagnostic.Code);
                Assert.IsFalse(string.IsNullOrEmpty(diagnostic.Message));
                Assert.AreEqual(JsmDiagnosticCodes.SeverityOf(code), diagnostic.Severity);
            }
        }
    }
}

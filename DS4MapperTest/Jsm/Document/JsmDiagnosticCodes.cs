using System;
using System.Collections.Generic;
using System.Globalization;

namespace DS4MapperTest.Jsm.Document
{
    // The JSM0xxx codes (JSM_PLAN.md 4.5). Tests assert on these constants, not
    // on message text.
    //
    // Step 2 implements the structural codes: 0001, 0002, 0201 to 0206 and
    // 0301 to 0307. Everything else is reserved here so the numbering is in one
    // place; Create() refuses to build a reserved code.
    public static class JsmDiagnosticCodes
    {
        // Structure
        public const string UnterminatedQuote = "JSM0001";
        public const string ControlCharacter = "JSM0002";

        // Command level (Step 3)
        public const string UnknownCommand = "JSM0101";
        public const string NameNotUpperCase = "JSM0102";
        public const string CommandCannotBeChorded = "JSM0103";
        public const string ChordNotAButton = "JSM0104";
        public const string OperatorOnSetting = "JSM0105";
        public const string NoPartnerSupport = "JSM0106";

        // Values
        public const string ExpectedNumber = "JSM0201";
        public const string NotAllowedValue = "JSM0202";
        public const string OutOfRange = "JSM0203";
        public const string NotFinite = "JSM0204";
        public const string ExpectedEquals = "JSM0205";

        // Added in Step 2, not in JSM_PLAN.md 4.5: JSM ignores text after a
        // value ("2 abc" is 2), and the plan asks for that to be flagged.
        public const string TextAfterValue = "JSM0206";

        // Binding values
        public const string UnknownKey = "JSM0301";
        public const string ModifierWithoutKey = "JSM0302";
        public const string ReleaseNeedsActionModifier = "JSM0303";
        public const string TooManyItems = "JSM0304";
        public const string CommandMustBeInstant = "JSM0305";
        public const string MalformedRumble = "JSM0306";
        public const string TrailingTextIgnored = "JSM0307";

        // Semantic (Step 4 and later)
        public const string Overridden = "JSM0401";
        public const string Inert = "JSM0402";
        public const string NotAGyroTrigger = "JSM0403";
        public const string TriggerThresholdRaised = "JSM0404";
        public const string ChordedCalibration = "JSM0405";
        public const string ChordRemovalOfNothing = "JSM0406";
        public const string LegacyName = "JSM0407";
        public const string NeedsVirtualController = "JSM0408";
        public const string HeldButtonRebinds = "JSM0409";
        public const string FileLoadSnapshot = "JSM0410";
        public const string SyncConflict = "JSM0420";

        // Support status (Step 3)
        public const string Pending = "JSM0501";
        public const string Preserved = "JSM0502";
        public const string Ignored = "JSM0503";

        // Files and internal
        public const string IncludeNotFound = "JSM0601";
        public const string IncludeCycle = "JSM0602";
        public const string InternalError = "JSM0700";

        private sealed class Info
        {
            public readonly JsmSeverity Severity;
            public readonly string Format;

            public Info(JsmSeverity severity, string format)
            {
                Severity = severity;
                Format = format;
            }
        }

        private static readonly Dictionary<string, Info> implemented = new Dictionary<string, Info>(StringComparer.Ordinal)
        {
            [UnterminatedQuote] = new Info(JsmSeverity.Error, "Unterminated quote in a binding value."),
            [ControlCharacter] = new Info(JsmSeverity.Error, "Control character 0x{0} in the line."),
            [ExpectedNumber] = new Info(JsmSeverity.Error, "Expected a number."),
            [NotAllowedValue] = new Info(JsmSeverity.Error, "'{0}' is not one of the allowed values."),
            [OutOfRange] = new Info(JsmSeverity.Warning, "{0} is outside the usual range {1} to {2}."),
            [NotFinite] = new Info(JsmSeverity.Error, "The number is not usable: {0}."),
            [ExpectedEquals] = new Info(JsmSeverity.Error, "Expected '=' after the command name."),
            [TextAfterValue] = new Info(JsmSeverity.Warning, "Text after the value is ignored."),
            [UnknownKey] = new Info(JsmSeverity.Error, "Unknown key or button name '{0}'."),
            [ModifierWithoutKey] = new Info(JsmSeverity.Error, "The modifier '{0}' has no key to apply to."),
            [ReleaseNeedsActionModifier] = new Info(JsmSeverity.Error, "A release press (/) needs an action modifier (!, ^ or -)."),
            [TooManyItems] = new Info(JsmSeverity.Error, "More than two items need an explicit event modifier on every item after the second."),
            [CommandMustBeInstant] = new Info(JsmSeverity.Error, "A command in quotes must be instant (!)."),
            [TrailingTextIgnored] = new Info(JsmSeverity.Warning, "Trailing text '{0}' is ignored by JoyShockMapper."),
            [MalformedRumble] = new Info(JsmSeverity.Error, "Malformed rumble code '{0}': expected R followed by four hexadecimal digits."),
        };

        public static bool IsImplemented(string code)
        {
            return code != null && implemented.ContainsKey(code);
        }

        public static JsmSeverity SeverityOf(string code)
        {
            return implemented[code].Severity;
        }

        // Builds a diagnostic with the default severity and message for the code.
        public static JsmDiagnostic Create(string code, JsmSpan span, string detail = null,
            IReadOnlyList<string> suggestions = null, params object[] args)
        {
            if (!implemented.TryGetValue(code ?? string.Empty, out Info info))
            {
                throw new ArgumentException("Code is not implemented: " + code, nameof(code));
            }

            string message = args == null || args.Length == 0
                ? info.Format
                : string.Format(CultureInfo.InvariantCulture, info.Format, args);
            return new JsmDiagnostic(code, info.Severity, 0, span, message, detail, suggestions);
        }
    }
}

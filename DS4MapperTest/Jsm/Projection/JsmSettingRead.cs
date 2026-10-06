using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // One line a setting projection would write: "GYRO_SENS = 2 3".
    public sealed class JsmSettingLine
    {
        public string Command { get; }
        public string Value { get; }

        public JsmSettingLine(string command, string value)
        {
            Command = command ?? throw new ArgumentNullException(nameof(command));
            Value = value ?? throw new ArgumentNullException(nameof(value));
        }

        public override string ToString() => Command + " = " + Value;
    }

    // What the model holds for one setting projection (JSM_PLAN.md 2.12): Default (nothing to
    // write), Exact with the lines that say it (GYRO_SENS can need four: MIN_GYRO_SENS,
    // MAX_GYRO_SENS and both thresholds), or UiOnly with why. Immutable.
    public sealed class JsmSettingRead
    {
        public static readonly JsmSettingRead Default =
            new JsmSettingRead(JsmReadKind.Default, Array.Empty<JsmSettingLine>(), Array.Empty<JsmUiOnlyReason>());

        public JsmReadKind Kind { get; }
        public IReadOnlyList<JsmSettingLine> Lines { get; }
        public IReadOnlyList<JsmUiOnlyReason> Reasons { get; }

        public string Reason => string.Join("; ", Reasons.Select(reason => reason.ToString()));
        public bool AffectsFeel => Reasons.Any(reason => reason.AffectsFeel);

        private JsmSettingRead(JsmReadKind kind, IReadOnlyList<JsmSettingLine> lines, IReadOnlyList<JsmUiOnlyReason> reasons)
        {
            Kind = kind;
            Lines = lines;
            Reasons = reasons;
        }

        // Exact with no line is the JSM default.
        public static JsmSettingRead Exact(IEnumerable<JsmSettingLine> lines)
        {
            JsmSettingLine[] list = (lines ?? Enumerable.Empty<JsmSettingLine>()).ToArray();
            return list.Length == 0 ? Default : new JsmSettingRead(JsmReadKind.Exact, list, Array.Empty<JsmUiOnlyReason>());
        }

        public static JsmSettingRead Exact(params JsmSettingLine[] lines)
        {
            return Exact((IEnumerable<JsmSettingLine>)lines);
        }

        public static JsmSettingRead UiOnly(string reason, bool affectsFeel)
        {
            return new JsmSettingRead(JsmReadKind.UiOnly, Array.Empty<JsmSettingLine>(),
                new[] { new JsmUiOnlyReason(string.Empty, reason, affectsFeel) });
        }

        public override string ToString()
        {
            switch (Kind)
            {
                case JsmReadKind.Exact: return "Exact(" + string.Join(" | ", Lines.Select(line => line.ToString())) + ")";
                case JsmReadKind.UiOnly: return "UiOnly(" + Reason + ")";
                default: return "Default";
            }
        }
    }
}

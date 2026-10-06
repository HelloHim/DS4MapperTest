using DS4MapperTest.Jsm.Commands;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // What Read says about the model for the properties a projection owns
    // (JSM_PLAN.md 2.12 and 6.1).
    public enum JsmReadKind
    {
        // The JSM default, nothing to write.
        Default,

        // A value JSM can say exactly; the text for it is Value.Text.
        Exact,

        // Something JSM cannot say exactly; never written.
        UiOnly,
    }

    // One reason a model value is UI only: what it is about ("NormalPress",
    // "binding", an output), why, and whether running the text in real
    // JoyShockMapper would feel different because of it.
    public sealed class JsmUiOnlyReason
    {
        public string Subject { get; }
        public string Reason { get; }
        public bool AffectsFeel { get; }

        public JsmUiOnlyReason(string subject, string reason, bool affectsFeel)
        {
            Subject = subject ?? string.Empty;
            Reason = reason ?? string.Empty;
            AffectsFeel = affectsFeel;
        }

        public override string ToString()
        {
            return Subject.Length == 0 ? Reason : Subject + ": " + Reason;
        }
    }

    public sealed class JsmReadResult
    {
        public static readonly JsmReadResult Default =
            new JsmReadResult(JsmReadKind.Default, null, Array.Empty<JsmUiOnlyReason>());

        public JsmReadKind Kind { get; }
        public JsmValue Value { get; }

        // For UiOnly: every reason, in the order they were found. Empty otherwise.
        public IReadOnlyList<JsmUiOnlyReason> Reasons { get; }

        // For UiOnly: the reasons joined into one line.
        public string Reason { get; }

        // For UiOnly: whether any UI only part changes how the profile feels.
        public bool AffectsFeel { get; }

        private JsmReadResult(JsmReadKind kind, JsmValue value, IReadOnlyList<JsmUiOnlyReason> reasons)
        {
            Kind = kind;
            Value = value;
            Reasons = reasons;
            Reason = kind == JsmReadKind.UiOnly ? string.Join("; ", reasons.Select(reason => reason.ToString())) : null;
            AffectsFeel = reasons.Any(reason => reason.AffectsFeel);
        }

        public static JsmReadResult Exact(JsmValue value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            return new JsmReadResult(JsmReadKind.Exact, value, Array.Empty<JsmUiOnlyReason>());
        }

        public static JsmReadResult UiOnly(string reason, bool affectsFeel)
        {
            return new JsmReadResult(JsmReadKind.UiOnly, null, new[] { new JsmUiOnlyReason(string.Empty, reason, affectsFeel) });
        }

        public static JsmReadResult UiOnly(IEnumerable<JsmUiOnlyReason> reasons)
        {
            JsmUiOnlyReason[] list = (reasons ?? Enumerable.Empty<JsmUiOnlyReason>()).ToArray();
            if (list.Length == 0) throw new ArgumentException("A UiOnly result needs at least one reason.", nameof(reasons));
            return new JsmReadResult(JsmReadKind.UiOnly, null, list);
        }

        public override string ToString()
        {
            switch (Kind)
            {
                case JsmReadKind.Exact: return "Exact(" + Value.Text + ")";
                case JsmReadKind.UiOnly: return "UiOnly(" + Reason + ")";
                default: return "Default";
            }
        }
    }
}

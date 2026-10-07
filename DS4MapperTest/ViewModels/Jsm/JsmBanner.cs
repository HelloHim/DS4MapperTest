namespace DS4MapperTest.ViewModels.Jsm
{
    // The banners of the JSM editor, highest priority first (JSM_PLAN.md 9.3). Only one shows.
    public enum JsmBannerKind
    {
        None,

        // The draft has Error lines; the mapper keeps running the last valid config (red).
        Errors,

        // The last Apply or Undo apply failed and changed nothing (red, dismissible).
        ApplyFailed,

        // The draft differs from the text last applied (blue).
        Unapplied,

        // The last Apply succeeded: what changed, what was reset, Undo apply (green, dismissible).
        Applied,

        // The saved text was never applied (its hash differs from the applied hash) (blue).
        UnappliedAfterLoad,
    }

    public enum JsmBannerTone
    {
        None,
        Danger,
        Info,
        Success,
    }

    public sealed class JsmBanner
    {
        public static readonly JsmBanner None = new JsmBanner(JsmBannerKind.None, string.Empty);

        public JsmBannerKind Kind { get; }
        public string Text { get; }

        public JsmBannerTone Tone => Kind == JsmBannerKind.Errors || Kind == JsmBannerKind.ApplyFailed ? JsmBannerTone.Danger
            : Kind == JsmBannerKind.Unapplied || Kind == JsmBannerKind.UnappliedAfterLoad ? JsmBannerTone.Info
            : Kind == JsmBannerKind.Applied ? JsmBannerTone.Success
            : JsmBannerTone.None;

        public bool IsVisible => Kind != JsmBannerKind.None;
        public bool CanDismiss => Kind == JsmBannerKind.Applied || Kind == JsmBannerKind.ApplyFailed;
        public bool ShowsUndoApply => Kind == JsmBannerKind.Applied;
        public bool IsDanger => Tone == JsmBannerTone.Danger;
        public bool IsInfo => Tone == JsmBannerTone.Info;
        public bool IsSuccess => Tone == JsmBannerTone.Success;

        public JsmBanner(JsmBannerKind kind, string text)
        {
            Kind = kind;
            Text = text ?? string.Empty;
        }

        public override string ToString() => Kind + ": " + Text;
    }
}

namespace DS4MapperTest.ViewModels.Jsm
{
    // The one message the JSM Editor shows under its toolbar (JSM_PLAN.md 9.3). Typing changes
    // nothing here: the status bar says when there are unapplied changes.
    public enum JsmBannerKind
    {
        None,

        // The draft has errors; the running setup is the one last applied (red).
        Errors,

        // The last Apply or Undo Apply did not work and changed nothing (red, dismissible).
        ApplyFailed,

        // An Apply worked: what changed, with Undo (green, fades after 8 seconds).
        Applied,

        // A short note after an action, such as "Apply undone." (blue, fades after 4 seconds).
        Notice,

        // The saved text has changes that were never applied (blue, dismissible).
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

        // Undo is offered next to the message (an Apply that changed the model).
        public bool ShowsUndoApply { get; }

        public JsmBannerTone Tone => Kind == JsmBannerKind.Errors || Kind == JsmBannerKind.ApplyFailed ? JsmBannerTone.Danger
            : Kind == JsmBannerKind.Applied ? JsmBannerTone.Success
            : Kind == JsmBannerKind.Notice || Kind == JsmBannerKind.UnappliedAfterLoad ? JsmBannerTone.Info
            : JsmBannerTone.None;

        public bool IsVisible => Kind != JsmBannerKind.None;
        public bool CanDismiss => Kind != JsmBannerKind.None && Kind != JsmBannerKind.Errors;
        public bool IsDanger => Tone == JsmBannerTone.Danger;
        public bool IsInfo => Tone == JsmBannerTone.Info;
        public bool IsSuccess => Tone == JsmBannerTone.Success;

        public JsmBanner(JsmBannerKind kind, string text, bool showsUndoApply = false)
        {
            Kind = kind;
            Text = text ?? string.Empty;
            ShowsUndoApply = showsUndoApply;
        }

        public override string ToString() => Kind + ": " + Text;
    }
}

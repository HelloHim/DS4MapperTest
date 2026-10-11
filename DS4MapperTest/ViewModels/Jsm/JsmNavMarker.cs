namespace DS4MapperTest.ViewModels.Jsm
{
    // The JSM Editor entry of the left nav (JSM_PLAN.md 9.1): its name, and a small accent dot only
    // while some of the text is not running (a draft that differs from the text last applied, or
    // saved text that was never applied).
    public static class JsmNavMarker
    {
        public const string Title = JsmEditorText.EditorName;

        public static bool ShowsDot(bool hasUnappliedChanges) => hasUnappliedChanges;

        public static string ToolTip(bool hasUnappliedChanges)
        {
            return hasUnappliedChanges ? "The JSM Editor has changes that are not applied yet." : null;
        }

        // What a screen reader says for the entry.
        public static string AutomationName(bool hasUnappliedChanges)
        {
            return hasUnappliedChanges ? Title + ", unapplied changes" : Title;
        }
    }
}

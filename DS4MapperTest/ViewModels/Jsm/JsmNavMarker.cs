namespace DS4MapperTest.ViewModels.Jsm
{
    // The JSM entry of the left nav (JSM_PLAN.md 9.1): a dot when the open profile has JSM text
    // stored, and a star when some of the text is not running (a draft that differs from the text
    // last applied, or saved text that was never applied).
    public static class JsmNavMarker
    {
        public const string Title = "JSM Text";

        public static string Label(bool hasText, bool hasPendingChanges)
        {
            return Title + (hasText ? " \u2022" : string.Empty) + (hasPendingChanges ? " *" : string.Empty);
        }

        public static string ToolTip(bool hasText, bool hasPendingChanges)
        {
            string text = hasText ? "This profile has JSM text." : "This profile has no JSM text yet; opening the view generates it.";
            return hasPendingChanges ? text + " Some of the text is not applied." : text;
        }
    }
}

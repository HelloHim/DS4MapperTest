namespace DS4MapperTest.Jsm.Translation
{
    // What one merge is for. Most of the merge does the same thing whoever asks; the virtual controller
    // selection does not, because the UI can choose a controller type JoyShockMapper cannot name.
    public sealed class JsmMergeOptions
    {
        // An explicit Apply (and every merge that is not one of the cases below): a VIRTUAL_CONTROLLER line
        // selects its controller, taking the selection back from the UI.
        public static readonly JsmMergeOptions Apply = new JsmMergeOptions(claimsVirtualController: true);

        // The editor's analysis, an automatic apply whose VIRTUAL_CONTROLLER line did not change, a sync:
        // while the UI has chosen a controller type the text cannot name, the line is overridden (warning
        // JSM0413) and the profile keeps the UI's choice.
        public static readonly JsmMergeOptions KeepUiController = new JsmMergeOptions(claimsVirtualController: false);

        public bool ClaimsVirtualController { get; }

        private JsmMergeOptions(bool claimsVirtualController)
        {
            ClaimsVirtualController = claimsVirtualController;
        }
    }
}

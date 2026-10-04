namespace DS4MapperTest.Jsm.Document
{
    // What a line is. Step 1 only ever produces Blank, Comment and Command;
    // Include and Invalid are reserved for the line parser (JSM_PLAN.md 5.1).
    public enum JsmLineKind
    {
        Blank,
        Comment,
        Command,
        Include,
        Invalid,
    }

    // What a line does to the model (JSM_PLAN.md 5.3). Nothing computes this
    // yet, every line reports Ok until the command table exists.
    public enum JsmLineStatus
    {
        Ok,
        Error,
        Pending,
        Ignored,
        Preserved,
    }

    public enum JsmSeverity
    {
        Info,
        Warning,
        Error,
    }
}

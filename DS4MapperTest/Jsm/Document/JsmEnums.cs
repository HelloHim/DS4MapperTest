namespace DS4MapperTest.Jsm.Document
{
    // What a line is. a later step only ever produces Blank, Comment and Command;
    // Include and Invalid are reserved for the line parser.
    public enum JsmLineKind
    {
        Blank,
        Comment,
        Command,
        Include,
        Invalid,
    }

    // What a line does to the model. Nothing computes this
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

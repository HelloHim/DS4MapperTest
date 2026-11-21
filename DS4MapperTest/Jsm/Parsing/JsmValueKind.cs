namespace DS4MapperTest.Jsm.Parsing
{
    // The shape of the text after '=' for a command. a later step
    // defines the kinds and their pure parsers (JsmValueParsers, JsmBindingValueParser);
    // A later step attaches a kind to every command.
    public enum JsmValueKind
    {
        None,
        Float,
        FloatXY,
        Enum,
        Switch,
        AxisSignPair,
        FlickSnap,
        TriggerMode,
        GyroButton,
        Color,
        Path,
        Binding,
        Text,
    }
}

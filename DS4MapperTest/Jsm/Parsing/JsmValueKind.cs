namespace DS4MapperTest.Jsm.Parsing
{
    // The shape of the text after '=' for a command (JSM_PLAN.md 6.1). Step 2
    // defines the kinds and their pure parsers (JsmValueParsers, JsmBindingValueParser);
    // Step 3 attaches a kind to every command.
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

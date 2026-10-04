namespace DS4MapperTest.Jsm.Commands
{
    // What a command name is: a setting ("GYRO_SENS = 2"), a button binding
    // ("E = R"), or a macro ("RESET_MAPPINGS").
    public enum JsmCommandKind
    {
        Setting,
        Button,
        Macro,
    }

    // How far this app goes with a command (JSM_PLAN.md 5.3). Step 3 registers
    // everything as Pending, Preserved or Ignored; later steps promote
    // commands to Implemented one projection at a time.
    public enum JsmSupport
    {
        Implemented,
        Pending,
        Preserved,
        Ignored,
    }

    public enum JsmChordKind
    {
        None,
        Chord,
        Simultaneous,
        Diagonal,
    }
}

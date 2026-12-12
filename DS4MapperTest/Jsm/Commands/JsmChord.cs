namespace DS4MapperTest.Jsm.Commands
{
    // The "A," in "A,GYRO_SENS", or the partner in "A+B" and "A*B".
    public readonly struct JsmChord
    {
        public static readonly JsmChord None = default(JsmChord);

        public JsmChordKind Kind { get; }

        // JsmButton.NONE when Kind == None; the button itself for a double press ("N,N").
        public JsmButton Button { get; }

        public JsmChord(JsmChordKind kind, JsmButton button)
        {
            Kind = kind;
            Button = button;
        }

        public override string ToString()
        {
            return Kind == JsmChordKind.None ? "(none)" : Kind + " " + JsmButtons.NameOf(Button);
        }
    }
}

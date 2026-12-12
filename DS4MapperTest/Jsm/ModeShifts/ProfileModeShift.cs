using System.Collections.Generic;

namespace DS4MapperTest
{
    // One JoyShockMapper setting a mode shift changes while its button is held: the command ("STICK_SENS") and the value as the
    // text writes it ("500 400").
    public sealed class ProfileModeShiftLine
    {
        public string Command { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;

        public ProfileModeShiftLine Clone() => new ProfileModeShiftLine { Command = Command, Value = Value };
    }

    // JoyShockMapper's mode shift: while the button is held, these settings have these values ("R,RIGHT_STICK_MODE = MOUSE_AREA"). When
    // several are held, the one pressed last wins a setting both give. Not a layer: nothing else about the profile changes.
    public sealed class ProfileModeShift
    {
        // The JoyShockMapper name of the button ("R", "ZLF", "L3").
        public string Button { get; set; } = string.Empty;
        public List<ProfileModeShiftLine> Lines { get; set; } = new List<ProfileModeShiftLine>();

        public ProfileModeShift Clone()
        {
            ProfileModeShift copy = new ProfileModeShift { Button = Button };
            foreach (ProfileModeShiftLine line in Lines) copy.Lines.Add(line.Clone());
            return copy;
        }
    }
}

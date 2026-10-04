using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Parsing;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Interpretation
{
    // What the script bound to one button (JSM_PLAN.md 7.2).
    //
    // A chord "A,B = v" is stored under B keyed by A; a double press "N,N" is stored under N keyed
    // by N. A simultaneous press "A+B" and a diagonal press "A*B" are stored under both buttons,
    // each keyed by the other, as JoyShockMapper does (updateSimPressPartner, updateDiagPressPartner).
    public sealed class JsmButtonBindings
    {
        // null = unbound (JoyShockMapper's NO_MAPPING default).
        public JsmBindingValue Base { get; internal set; }

        public SortedDictionary<JsmButton, JsmBindingValue> Chords { get; } = new SortedDictionary<JsmButton, JsmBindingValue>();
        public SortedDictionary<JsmButton, JsmBindingValue> Simultaneous { get; } = new SortedDictionary<JsmButton, JsmBindingValue>();
        public SortedDictionary<JsmButton, JsmBindingValue> Diagonals { get; } = new SortedDictionary<JsmButton, JsmBindingValue>();

        public bool IsEmpty => Base == null && Chords.Count == 0 && Simultaneous.Count == 0 && Diagonals.Count == 0;

        internal SortedDictionary<JsmButton, JsmBindingValue> TableOf(JsmChordKind kind)
        {
            switch (kind)
            {
                case JsmChordKind.Chord: return Chords;
                case JsmChordKind.Simultaneous: return Simultaneous;
                case JsmChordKind.Diagonal: return Diagonals;
                default: return null;
            }
        }
    }
}

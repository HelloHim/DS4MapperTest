using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Interpretation
{
    // The line that wrote a value: a one based line number in the document being
    // interpreted (File is null) or in an included file (File is its name).
    public readonly struct JsmOrigin : IEquatable<JsmOrigin>
    {
        public string File { get; }
        public int Line { get; }

        // The command name (and chord part) of the line, for diagnostics.
        public JsmSpan Span { get; }

        public JsmOrigin(string file, int line, JsmSpan span)
        {
            File = file;
            Line = line;
            Span = span;
        }

        public bool Equals(JsmOrigin other)
        {
            return Line == other.Line && string.Equals(File, other.File, StringComparison.Ordinal);
        }

        public override bool Equals(object obj)
        {
            return obj is JsmOrigin other && Equals(other);
        }

        public override int GetHashCode()
        {
            return (File == null ? 0 : File.GetHashCode()) * 397 + Line;
        }

        // "line 12" for the document, "line 12 of _3Dmouse" for an included file.
        public override string ToString()
        {
            return File == null ? "line " + Line : "line " + Line + " of " + File;
        }
    }

    // Which line wrote the value that is in force, for every stored value (JSM_PLAN.md 7.2).
    // Rebuilt by every run and never stored. A value that was overridden, removed or
    // reset has no entry.
    public sealed class JsmLineMap
    {
        private readonly Dictionary<string, JsmOrigin> entries = new Dictionary<string, JsmOrigin>(StringComparer.Ordinal);

        // Every entry by slot key, in no particular order. Slot keys are for the dump and tests.
        internal IReadOnlyDictionary<string, JsmOrigin> Entries => entries;

        public int Count => entries.Count;

        // chord is JsmButton.NONE for the base value.
        public bool TryGetSetting(string key, JsmButton chord, out JsmOrigin origin)
        {
            return entries.TryGetValue(SettingSlot(key, chord), out origin);
        }

        // kind None is the base binding (chord is ignored), Chord is "chord,button" and a double
        // press has chord == button, Simultaneous and Diagonal are looked up under 'button'.
        public bool TryGetButton(JsmButton button, JsmChordKind kind, JsmButton chord, out JsmOrigin origin)
        {
            return entries.TryGetValue(ButtonSlot(button, kind, chord), out origin);
        }

        public bool TryGetMacro(string name, out JsmOrigin origin)
        {
            return entries.TryGetValue(MacroSlot(name), out origin);
        }

        internal static string SettingSlot(string key, JsmButton chord)
        {
            return "S|" + key + "|" + (chord == JsmButton.NONE ? string.Empty : chord.ToString());
        }

        internal static string ButtonSlot(JsmButton button, JsmChordKind kind, JsmButton chord)
        {
            return "B|" + button + "|" + (kind == JsmChordKind.None ? "-" : kind.ToString() + "|" + chord);
        }

        internal static string MacroSlot(string name)
        {
            return "M|" + name;
        }

        internal void Set(string slot, JsmOrigin origin)
        {
            entries[slot] = origin;
        }

        internal bool TryGet(string slot, out JsmOrigin origin)
        {
            return entries.TryGetValue(slot, out origin);
        }

        internal bool Remove(string slot, out JsmOrigin origin)
        {
            if (entries.TryGetValue(slot, out origin))
            {
                entries.Remove(slot);
                return true;
            }

            return false;
        }

        internal List<string> SlotsStartingWith(string prefix)
        {
            List<string> found = new List<string>();
            foreach (string slot in entries.Keys)
            {
                if (slot.StartsWith(prefix, StringComparison.Ordinal))
                {
                    found.Add(slot);
                }
            }

            return found;
        }

        internal void Clear()
        {
            entries.Clear();
        }
    }
}

using DS4MapperTest.Jsm.Commands;
using System;
using System.Collections.Generic;
using System.Text;

namespace DS4MapperTest.Jsm.Interpretation
{
    // A stable, human readable text form of a script state, for golden tests and for reading what a script does.
    //
    // Only values the script set explicitly are printed. A setting at its JoyShockMapper default is not shown
    // (a run always starts from the defaults, so absence means "default"), but a value written that happens to
    // equal the default is shown, because it is also what hides an earlier value. Each value is followed by the
    // line that wrote it ("line 12", or "line 3 of _3dmouse" in an included file).
    //
    // Order: settings alphabetically by variable name with the base value first and then the chords in JsmButton
    // order; buttons in JsmButton order with the base binding, chords, simultaneous and diagonal presses; macros
    // alphabetically. Lines end with "\n".
    public static class JsmStateDump
    {
        public static string Dump(JsmInterpretResult result)
        {
            return Dump(result.State);
        }

        public static string Dump(JsmScriptState state)
        {
            StringBuilder text = new StringBuilder();
            text.Append("[settings]\n");
            foreach (string key in state.Settings.Keys)
            {
                AppendSetting(text, state, key, JsmButton.NONE);
                foreach (JsmButton chord in state.Settings.ChordsOf(key))
                {
                    AppendSetting(text, state, key, chord);
                }
            }

            text.Append("[buttons]\n");
            foreach (JsmButton button in (JsmButton[])Enum.GetValues(typeof(JsmButton)))
            {
                JsmButtonBindings bindings = state.ButtonOrNull(button);
                if (bindings == null)
                {
                    continue;
                }

                string name = JsmButtons.NameOf(button);
                if (bindings.Base != null)
                {
                    AppendButton(text, state, name, bindings.Base, button, JsmChordKind.None, JsmButton.NONE);
                }

                foreach (KeyValuePair<JsmButton, Parsing.JsmBindingValue> pair in bindings.Chords)
                {
                    AppendButton(text, state, JsmButtons.NameOf(pair.Key) + "," + name, pair.Value, button, JsmChordKind.Chord, pair.Key);
                }

                foreach (KeyValuePair<JsmButton, Parsing.JsmBindingValue> pair in bindings.Simultaneous)
                {
                    AppendButton(text, state, name + "+" + JsmButtons.NameOf(pair.Key), pair.Value, button, JsmChordKind.Simultaneous, pair.Key);
                }

                foreach (KeyValuePair<JsmButton, Parsing.JsmBindingValue> pair in bindings.Diagonals)
                {
                    AppendButton(text, state, name + "*" + JsmButtons.NameOf(pair.Key), pair.Value, button, JsmChordKind.Diagonal, pair.Key);
                }
            }

            text.Append("[macros]\n");
            List<string> macros = new List<string>(state.Macros.Keys);
            macros.Sort(StringComparer.Ordinal);
            foreach (string macro in macros)
            {
                string arguments = state.Macros[macro];
                string left = arguments.Length == 0 ? macro : macro + " " + arguments;
                text.Append(Pad(left)).Append(Origin(state.Origins.TryGetMacro(macro, out JsmOrigin origin), origin)).Append('\n');
            }

            return text.ToString();
        }

        private static void AppendSetting(StringBuilder text, JsmScriptState state, string key, JsmButton chord)
        {
            if (!state.Settings.TryGetExplicit(key, chord, out JsmValue value))
            {
                return;
            }

            string name = key == JsmSettingKeys.GyroButton && value.Name != null ? value.Name : key;
            string left = (chord == JsmButton.NONE ? string.Empty : JsmButtons.NameOf(chord) + ",") + name + " = " + value.Format();
            bool known = state.Origins.TryGetSetting(key, chord, out JsmOrigin origin);
            text.Append(Pad(left)).Append(Origin(known, origin)).Append('\n');
        }

        private static void AppendButton(StringBuilder text, JsmScriptState state, string name, Parsing.JsmBindingValue binding,
            JsmButton button, JsmChordKind kind, JsmButton partner)
        {
            string left = name + " = " + binding.Text.Trim();
            bool known = state.Origins.TryGetButton(button, kind, partner, out JsmOrigin origin);
            text.Append(Pad(left)).Append(Origin(known, origin)).Append('\n');
        }

        private static string Pad(string left)
        {
            return left.PadRight(44) + " ";
        }

        private static string Origin(bool known, JsmOrigin origin)
        {
            return known ? "# " + origin : "# (no line)";
        }
    }
}

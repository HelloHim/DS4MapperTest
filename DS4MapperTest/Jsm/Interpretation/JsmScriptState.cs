using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Interpretation
{
    // The semantic model of a script: what JoyShockMapper would hold after running its lines (JSM_PLAN.md
    // 7.2). Nothing here knows about the app's profile model. Written only by the interpreter.
    public sealed class JsmScriptState
    {
        // Settings that RESET_MAPPINGS leaves alone (SettingsManager::resetAllSettings in main.cpp).
        private static readonly HashSet<string> keptByReset = new HashSet<string>(StringComparer.Ordinal)
        {
            "AUTOLOAD", "JSM_DIRECTORY", "HIDE_MINIMIZED", "VIRTUAL_CONTROLLER", "ADAPTIVE_TRIGGER", "RUMBLE",
        };

        private readonly Dictionary<string, string> macros = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<JsmOrigin, int> liveSlots = new Dictionary<JsmOrigin, int>();

        // Settings the script set explicitly: key -> chord context -> value.
        public JsmSettingStore Settings { get; }

        // Per button: the base binding and the chord, simultaneous and diagonal tables.
        public Dictionary<JsmButton, JsmButtonBindings> Buttons { get; } = new Dictionary<JsmButton, JsmButtonBindings>();

        // Where every stored value came from.
        public JsmLineMap Origins { get; } = new JsmLineMap();

        // Macros that left a mark: COUNTER_OS_MOUSE_SPEED or IGNORE_OS_MOUSE_SPEED (the later wins),
        // ONE_EURO_FILTER, CALIBRATE_TRIGGERS. Name -> arguments.
        public IReadOnlyDictionary<string, string> Macros => macros;

        // The command table the script was read with.
        public JsmCommandTable Table { get; }

        public JsmDefaults Defaults { get; }

        // VIRTUAL_CONTROLLER now.
        public JsmVirtualController VirtualController
        {
            get
            {
                JsmValue value = Settings.Get("VIRTUAL_CONTROLLER");
                return value == null ? JsmVirtualController.NONE
                    : value.Name == "XBOX" ? JsmVirtualController.XBOX
                    : value.Name == "DS4" ? JsmVirtualController.DS4
                    : JsmVirtualController.NONE;
            }
        }

        // A script state at the JSM defaults.
        public JsmScriptState()
            : this(JsmCommandTable.Default)
        {
        }

        public JsmScriptState(JsmCommandTable table)
        {
            Table = table ?? JsmCommandTable.Default;
            Defaults = JsmDefaults.For(Table);
            Settings = new JsmSettingStore(Defaults);
        }

        public JsmButtonBindings ButtonOrNull(JsmButton button)
        {
            return Buttons.TryGetValue(button, out JsmButtonBindings bindings) ? bindings : null;
        }

        // ---- Used by the interpreter and the commands ----------------------------

        // The line being run. Slots written now are attributed to it.
        internal JsmOrigin Current { get; set; }

        // Semantic diagnostics, placed (Line and File filled in).
        internal List<JsmDiagnostic> Sink { get; set; } = new List<JsmDiagnostic>();

        internal JsmButtonBindings Bindings(JsmButton button)
        {
            if (!Buttons.TryGetValue(button, out JsmButtonBindings bindings))
            {
                bindings = new JsmButtonBindings();
                Buttons.Add(button, bindings);
            }

            return bindings;
        }

        internal void DropEmpty(JsmButton button)
        {
            if (Buttons.TryGetValue(button, out JsmButtonBindings bindings) && bindings.IsEmpty)
            {
                Buttons.Remove(button);
            }
        }

        internal void RecordMacro(string name, string arguments)
        {
            macros[name] = arguments ?? string.Empty;
            Occupy(JsmLineMap.MacroSlot(name));
        }

        internal void ForgetMacro(string name)
        {
            if (macros.Remove(name))
            {
                Vacate(JsmLineMap.MacroSlot(name));
            }
        }

        // The current line now owns 'slot'. The line that owned it before is overridden if it owns nothing else.
        internal void Occupy(string slot)
        {
            if (Origins.TryGet(slot, out JsmOrigin old))
            {
                Release(old);
            }

            Origins.Set(slot, Current);
            liveSlots.TryGetValue(Current, out int count);
            liveSlots[Current] = count + 1;
        }

        // 'slot' is removed or reset by the current line.
        internal void Vacate(string slot)
        {
            if (Origins.Remove(slot, out JsmOrigin old))
            {
                Release(old);
            }
        }

        private void Release(JsmOrigin old)
        {
            liveSlots.TryGetValue(old, out int count);
            if (count > 1)
            {
                liveSlots[old] = count - 1;
                return;
            }

            liveSlots.Remove(old);
            if (!old.Equals(Current))
            {
                Report(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.Overridden, old.Span, null, null, Current.ToString()), old);
            }
        }

        // Adds a diagnostic for the current line, or for 'origin' when given.
        internal void Report(JsmDiagnostic diagnostic, JsmOrigin? origin = null)
        {
            JsmOrigin where = origin ?? Current;
            Sink.Add(diagnostic.WithLine(where.Line).WithFile(where.File));
        }

        // RESET_MAPPINGS: every binding and every setting goes back to its default, except the settings
        // JoyShockMapper keeps. The lines that wrote the cleared values are reported as overridden.
        internal void ResetAll()
        {
            List<string> slots = new List<string>(Origins.Entries.Keys);
            slots.Sort(StringComparer.Ordinal);
            foreach (string slot in slots)
            {
                if (slot.StartsWith("S|", StringComparison.Ordinal) && keptByReset.Contains(SettingKeyOf(slot)))
                {
                    continue;
                }

                Vacate(slot);
            }

            List<string> keys = new List<string>(Settings.Keys);
            foreach (string key in keys)
            {
                if (keptByReset.Contains(key))
                {
                    continue;
                }

                foreach (JsmButton chord in new List<JsmButton>(Settings.ChordsOf(key)))
                {
                    Settings.Remove(key, chord);
                }

                Settings.Remove(key, JsmButton.NONE);
            }

            Buttons.Clear();
            macros.Clear();
        }

        private static string SettingKeyOf(string slot)
        {
            int second = slot.IndexOf('|', 2);
            return slot.Substring(2, second - 2);
        }
    }
}

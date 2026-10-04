using DS4MapperTest.Jsm.Document;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Parsing
{
    // Action modifiers (written before the key): what the key down and key up do.
    public enum JsmActionModifier
    {
        None,
        Instant, // !  key up a moment after key down
        Toggle,  // ^  alternate between pressing and releasing
        Release, // -  only send the key up
    }

    // Event modifiers (written after the key): which button event the key is bound to.
    public enum JsmEventModifier
    {
        StartPress,   // \  key down on press, up on release
        TapPress,     // '  on release, if released before HOLD_PRESS_TIME
        HoldPress,    // _  once held for HOLD_PRESS_TIME
        ReleasePress, // /  on release (needs an action modifier)
        TurboPress,   // +  repeatedly while held, after HOLD_PRESS_TIME
        Unresolved,   // third or later item without a modifier (JSM0304)
    }

    // One "[action-mod] key [event-mod]" of a binding value. Immutable.
    public sealed class JsmBindingItem
    {
        public JsmActionModifier Action { get; }

        // True when Action was not written but implied: Instant for a console
        // command, Toggle for CALIBRATE on a tap or release.
        public bool ActionImplied { get; }

        public JsmEventModifier Event { get; }

        // True when the event modifier character was written. When false Event
        // is the default for the item's position (JSM_PLAN.md 4.4).
        public bool EventExplicit { get; }

        // The key text exactly as written; quotes included for a console command.
        public string Key { get; }
        public JsmKeyKind KeyKind { get; }

        // False for text JSM's regular expression cannot match as an item at
        // all (a lowercase word, for example). JSM stops reading there and
        // silently drops the rest; the parser reports it and goes on.
        public bool IsMatchedByJsm { get; }

        // Column ranges in the text that was parsed (the line's Raw for a line).
        public JsmSpan Span { get; }
        public JsmSpan ActionSpan { get; }
        public JsmSpan KeySpan { get; }
        public JsmSpan EventSpan { get; }

        internal JsmBindingItem(JsmActionModifier action, bool actionImplied, JsmEventModifier eventModifier,
            bool eventExplicit, string key, JsmKeyKind keyKind, bool isMatchedByJsm,
            JsmSpan span, JsmSpan actionSpan, JsmSpan keySpan, JsmSpan eventSpan)
        {
            Action = action;
            ActionImplied = actionImplied;
            Event = eventModifier;
            EventExplicit = eventExplicit;
            Key = key;
            KeyKind = keyKind;
            IsMatchedByJsm = isMatchedByJsm;
            Span = span;
            ActionSpan = actionSpan;
            KeySpan = keySpan;
            EventSpan = eventSpan;
        }
    }

    // The parsed right hand side of a button assignment. Structure only: key
    // names are checked against JsmKeyNames, translation to outputs is Step 5.
    public sealed class JsmBindingValue
    {
        public string Text { get; }
        public IReadOnlyList<JsmBindingItem> Items { get; }

        // True for an empty value ("E =" sets an empty mapping in JSM).
        public bool IsEmpty => Items.Count == 0;

        internal JsmBindingValue(string text, IReadOnlyList<JsmBindingItem> items)
        {
            Text = text;
            Items = items;
        }
    }

    public sealed class JsmBindingParseResult
    {
        public JsmBindingValue Value { get; }

        // Diagnostics have Line == 0 (see JsmDiagnostic) and spans in the text
        // that was parsed.
        public IReadOnlyList<JsmDiagnostic> Diagnostics { get; }

        public bool HasErrors
        {
            get
            {
                foreach (JsmDiagnostic diagnostic in Diagnostics)
                {
                    if (diagnostic.Severity == JsmSeverity.Error) return true;
                }

                return false;
            }
        }

        internal JsmBindingParseResult(JsmBindingValue value, IReadOnlyList<JsmDiagnostic> diagnostics)
        {
            Value = value;
            Diagnostics = diagnostics;
        }
    }
}

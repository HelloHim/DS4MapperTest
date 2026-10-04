using DS4MapperTest.Jsm.Parsing;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Commands
{
    // The static description of one JSM command (JSM_PLAN.md 6.1). Immutable.
    public sealed class JsmCommandInfo
    {
        // "GYRO_SENS", "-", "T7".
        public string Name { get; }

        // Related names for information only (they are not used to look a
        // command up): for LSL and RSL the shorthand "SL", for SL the buttons
        // LSL and RSL it sets.
        public IReadOnlyList<string> Aliases { get; }

        public JsmCommandKind Kind { get; }
        public JsmValueKind ValueKind { get; }
        public JsmSupport Support { get; }

        // The step of JSM_PLAN.md section 13 that implements it; 0 unless Pending.
        public int PendingStep { get; }

        // Why it does nothing, for Preserved and Ignored. Shown in hover and the error list.
        public string SupportReason { get; }

        // "Gyro", "Sticks", "Triggers", "Timing", "Calibration", "Buttons", "Touchpad", "Output", "Macros", "App", "JSM-CC".
        public string Category { get; }

        // The JoyShockMapper help text (MIT licence), shortened where it is very long.
        public string Help { get; }

        // "x [y]", "ON | OFF", "keys".
        public string Syntax { get; }
        public string Example { get; }

        // JoyShockMapper's default, as written in a config: "0", "150", "OUTER".
        public string DefaultText { get; }
        public string Unit { get; }

        // For completion and JSM0202. Empty unless the value is a fixed set of names.
        public IReadOnlyList<string> EnumValues { get; }

        public bool Chordable { get; }

        // Phase 2 hook (JSM_PLAN.md section 16). No v1 entry sets it.
        public bool IsExtension { get; }

        // Exists in JoyShockMapper (pinned commit, see JsmCorpus/jsm-3.6.2-commands.txt) or in JSM-CC.
        public bool IsUpstream { get; }

        // True for a JoyShockMapper name that is only kept for old configs; using it reports JSM0407.
        public bool IsLegacy { get; }

        // True for a name that only exists in JSM-CC, not in upstream JoyShockMapper.
        public bool IsJsmcc { get; }

        internal JsmCommandInfo(string name, IReadOnlyList<string> aliases, JsmCommandKind kind, JsmValueKind valueKind,
            JsmSupport support, int pendingStep, string supportReason, string category, string help, string syntax,
            string example, string defaultText, string unit, IReadOnlyList<string> enumValues, bool chordable,
            bool isLegacy, bool isJsmcc)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Aliases = aliases ?? Array.Empty<string>();
            Kind = kind;
            ValueKind = valueKind;
            Support = support;
            PendingStep = pendingStep;
            SupportReason = supportReason ?? string.Empty;
            Category = category ?? string.Empty;
            Help = help ?? string.Empty;
            Syntax = syntax ?? string.Empty;
            Example = example ?? string.Empty;
            DefaultText = defaultText ?? string.Empty;
            Unit = unit ?? string.Empty;
            EnumValues = enumValues ?? Array.Empty<string>();
            Chordable = chordable;
            IsExtension = false;
            IsUpstream = true;
            IsLegacy = isLegacy;
            IsJsmcc = isJsmcc;
        }

        // The text shown as the line status reason.
        public string SupportSummary
        {
            get
            {
                switch (Support)
                {
                    case JsmSupport.Pending: return "Planned in step " + PendingStep + ".";
                    case JsmSupport.Implemented: return string.Empty;
                    default: return SupportReason;
                }
            }
        }

        public override string ToString()
        {
            return Name + " (" + Kind + ", " + Support + ")";
        }
    }
}

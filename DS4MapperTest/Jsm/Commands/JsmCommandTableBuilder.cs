using DS4MapperTest.Jsm.Parsing;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Commands
{
    // Collects command registrations. Registering a name twice throws
    // (covered by a test), so the table is complete and unambiguous at startup.
    public sealed class JsmCommandTableBuilder
    {
        private readonly List<JsmCommand> commands = new List<JsmCommand>();
        private readonly HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);

        // Builds the table of every JSM and JSM-CC command from the files in Definitions.
        public static JsmCommandTable BuildDefault()
        {
            return BuildDefaultWith(null);
        }

        // The default table plus whatever a test registers (a command still waiting for its step, say).
        internal static JsmCommandTable BuildDefaultWith(Action<JsmCommandTableBuilder> extra)
        {
            JsmCommandTableBuilder builder = new JsmCommandTableBuilder();
            JsmGyroDefinitions.Register(builder);
            JsmCalibrationDefinitions.Register(builder);
            JsmStickDefinitions.Register(builder);
            JsmTriggerDefinitions.Register(builder);
            JsmTimingDefinitions.Register(builder);
            JsmButtonDefinitions.Register(builder);
            JsmTouchpadDefinitions.Register(builder);
            JsmOutputDefinitions.Register(builder);
            JsmMacroDefinitions.Register(builder);
            JsmIgnoredDefinitions.Register(builder);
            JsmJsmccDefinitions.Register(builder);
            extra?.Invoke(builder);
            return builder.Build();
        }

        public JsmCommandTable Build()
        {
            return new JsmCommandTable(commands);
        }

        // A command with its own implementation (later steps).
        public JsmCommandTableBuilder Add(JsmCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (!names.Add(command.Info.Name))
            {
                throw new InvalidOperationException("JSM command registered twice: " + command.Info.Name);
            }

            commands.Add(command);
            return this;
        }

        // Valid JSM with a working projection into the profile model.
        public JsmCommandTableBuilder Implemented(string name, JsmCommandKind kind = JsmCommandKind.Setting,
            JsmValueKind valueKind = JsmValueKind.None, string category = null, string help = null, string syntax = null,
            string example = null, string defaultText = null, string unit = null, string[] enumValues = null,
            bool chordable = true, string[] aliases = null, bool legacy = false, bool jsmcc = false)
        {
            return Register(name, JsmSupport.Implemented, 0, null, kind, valueKind, category, help, syntax, example,
                defaultText, unit, enumValues, chordable, aliases, legacy, jsmcc);
        }

        // Valid JSM that a later step will apply.
        public JsmCommandTableBuilder Pending(string name, int step, JsmCommandKind kind = JsmCommandKind.Setting,
            JsmValueKind valueKind = JsmValueKind.None, string category = null, string help = null, string syntax = null,
            string example = null, string defaultText = null, string unit = null, string[] enumValues = null,
            bool chordable = true, string[] aliases = null, bool legacy = false, bool jsmcc = false)
        {
            if (step <= 0) throw new ArgumentOutOfRangeException(nameof(step));
            return Register(name, JsmSupport.Pending, step, null, kind, valueKind, category, help, syntax, example,
                defaultText, unit, enumValues, chordable, aliases, legacy, jsmcc);
        }

        // Valid JSM that the profile model cannot express; the line is kept untouched.
        public JsmCommandTableBuilder Preserved(string name, string reason, JsmCommandKind kind = JsmCommandKind.Setting,
            JsmValueKind valueKind = JsmValueKind.None, string category = null, string help = null, string syntax = null,
            string example = null, string defaultText = null, string unit = null, string[] enumValues = null,
            bool chordable = true, string[] aliases = null, bool legacy = false, bool jsmcc = false)
        {
            if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
            return Register(name, JsmSupport.Preserved, 0, reason, kind, valueKind, category, help, syntax, example,
                defaultText, unit, enumValues, chordable, aliases, legacy, jsmcc);
        }

        // Valid JSM that belongs to the host app.
        public JsmCommandTableBuilder Ignored(string name, string reason, JsmCommandKind kind = JsmCommandKind.Setting,
            JsmValueKind valueKind = JsmValueKind.None, string category = null, string help = null, string syntax = null,
            string example = null, string defaultText = null, string unit = null, string[] enumValues = null,
            bool chordable = true, string[] aliases = null, bool legacy = false, bool jsmcc = false)
        {
            if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
            return Register(name, JsmSupport.Ignored, 0, reason, kind, valueKind, category, help, syntax, example,
                defaultText, unit, enumValues, chordable, aliases, legacy, jsmcc);
        }

        private JsmCommandTableBuilder Register(string name, JsmSupport support, int step, string reason,
            JsmCommandKind kind, JsmValueKind valueKind, string category, string help, string syntax, string example,
            string defaultText, string unit, string[] enumValues, bool chordable, string[] aliases, bool legacy, bool jsmcc)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("A command needs a name.", nameof(name));

            JsmCommandInfo info = new JsmCommandInfo(name, aliases, kind, valueKind, support, step, reason, category,
                help, syntax, example, defaultText, unit, enumValues, chordable, legacy, jsmcc);
            return Add(new JsmTableCommand(info));
        }
    }
}

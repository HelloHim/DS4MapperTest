using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // Where a projection's lines go in generated text: settings by category,
    // then bindings. VIRTUAL_CONTROLLER comes first, so X_* bindings never precede it.
    internal enum JsmProjectionSection
    {
        Output,
        Calibration,
        Gyro,
        Sticks,
        Triggers,
        Timing,
        Bindings,
    }

    // The identity of a line a projection writes: the command and
    // its chord context. "GYRO_SENS" is GYRO_SENS with no chord; "N,N" is N in the chord context of N
    // (a double press); a later step's "ZLF,GYRO_SENS" is GYRO_SENS in the chord context of ZLF.
    // CommandKey is what JsmLine.CommandKey gives for that line.
    public readonly struct JsmEntryKey : IEquatable<JsmEntryKey>
    {
        public string Command { get; }
        public JsmChord Chord { get; }

        public JsmEntryKey(string command, JsmChord chord = default(JsmChord))
        {
            Command = command ?? throw new ArgumentNullException(nameof(command));
            Chord = chord;
        }

        public string CommandKey
        {
            get
            {
                switch (Chord.Kind)
                {
                    case JsmChordKind.Chord: return JsmButtons.NameOf(Chord.Button) + "," + Command;
                    case JsmChordKind.Simultaneous: return JsmButtons.NameOf(Chord.Button) + "+" + Command;
                    case JsmChordKind.Diagonal: return JsmButtons.NameOf(Chord.Button) + "*" + Command;
                    default: return Command;
                }
            }
        }

        public bool Equals(JsmEntryKey other)
        {
            return string.Equals(Command, other.Command, StringComparison.Ordinal) && Chord.Kind == other.Chord.Kind &&
                Chord.Button == other.Chord.Button;
        }

        public override bool Equals(object obj) => obj is JsmEntryKey other && Equals(other);

        public override int GetHashCode() => CommandKey.GetHashCode();

        public override string ToString() => CommandKey;
    }

    // What one projection says about a model: Default (nothing to write), Exact with the lines that
    // say it, or UiOnly with why. Immutable.
    internal sealed class JsmProjectionRead
    {
        public JsmReadKind Kind { get; }

        // For Exact: the lines, by command key ("GYRO_SENS", "N,N") and value text.
        public IReadOnlyList<JsmSettingLine> Lines { get; }
        public IReadOnlyList<JsmUiOnlyReason> Reasons { get; }

        // UI only content kept next to an Exact binding (Split's residue notes).
        public IReadOnlyList<JsmUiOnlyReason> ResidueNotes { get; }

        // A binding whose input holds an action of another kind: the step that will read it.
        public int BlockedStep { get; }

        // A binding's value, for the timing lines.
        public JsmButtonSlot Value { get; }

        public JsmProjectionRead(JsmReadKind kind, IReadOnlyList<JsmSettingLine> lines, IReadOnlyList<JsmUiOnlyReason> reasons,
            IReadOnlyList<JsmUiOnlyReason> residueNotes = null, int blockedStep = 0, JsmButtonSlot value = null)
        {
            Kind = kind;
            Lines = lines ?? Array.Empty<JsmSettingLine>();
            Reasons = reasons ?? Array.Empty<JsmUiOnlyReason>();
            ResidueNotes = residueNotes ?? Array.Empty<JsmUiOnlyReason>();
            BlockedStep = blockedStep;
            Value = value;
        }

        public static JsmProjectionRead From(JsmSettingRead read)
        {
            return new JsmProjectionRead(read.Kind, read.Lines, read.Reasons);
        }

        public static JsmProjectionRead UiOnly(string reason, bool affectsFeel)
        {
            return new JsmProjectionRead(JsmReadKind.UiOnly, null, new[] { new JsmUiOnlyReason(string.Empty, reason, affectsFeel) });
        }

        public string Reason => string.Join("; ", Reasons.Select(reason => reason.ToString()));

        // Two reads say the same thing to the text: the same kind and the same lines in the same order
        // (UiOnly reasons do not matter, they write nothing).
        public bool SameText(JsmProjectionRead other)
        {
            if (other == null || Kind != other.Kind || Lines.Count != other.Lines.Count) return false;
            for (int i = 0; i < Lines.Count; i++)
            {
                if (!string.Equals(Lines[i].Command, other.Lines[i].Command, StringComparison.Ordinal) ||
                    !string.Equals(Lines[i].Value, other.Lines[i].Value, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
        }

        public override string ToString()
        {
            switch (Kind)
            {
                case JsmReadKind.Exact: return "Exact(" + string.Join(" | ", Lines.Select(line => line.ToString())) + ")";
                case JsmReadKind.UiOnly: return "UiOnly(" + Reason + ")";
                default: return "Default";
            }
        }
    }

    // What every read of one model shares: the timing consensus the bindings are read against, and the
    // button reads (the timing projections are made of them). Made once per model and read many times.
    internal sealed class JsmProjectionContext
    {
        private readonly Dictionary<JsmButton, JsmProjectionRead> buttons = new Dictionary<JsmButton, JsmProjectionRead>();
        private JsmTimingSettings consensus;

        public UniversalProfile Model { get; }

        public JsmProjectionContext(UniversalProfile model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
        }

        public JsmTimingSettings Consensus => consensus ?? (consensus = JsmMergeCompiler.Consensus(Model));

        public JsmProjectionRead Button(JsmButtonTarget target)
        {
            if (!buttons.TryGetValue(target.Button, out JsmProjectionRead read))
            {
                read = JsmProjectionRegistry.ReadButton(Model, target, Consensus);
                buttons[target.Button] = read;
            }

            return read;
        }
    }

    // One projection: a command (or a group of commands that are read and written together, such as
    // GYRO_SENS with MIN/MAX_GYRO_SENS and both thresholds) in one chord context, the part of the
    // model it owns and how to read it. The generator writes its Exact lines; the sync patches the lines
    // whose read changed.
    internal sealed class JsmProjectionEntry
    {
        private readonly Func<UniversalProfile, JsmProjectionContext, JsmProjectionRead> read;

        public string Name { get; }
        public string Feature { get; }
        public string Location { get; }
        public JsmProjectionSection Section { get; }

        // Every line this projection can write, in the order it writes them.
        public IReadOnlyList<JsmEntryKey> Keys { get; }

        // The part of the model it owns (null for one that owns none, such as the timing commands): the
        // self checks blame a projection whose part changed when the text was merged back.
        public Func<UniversalProfile, JToken> Region { get; }

        // Chord and modeshift lines: when the model no longer has what such a line says, the sync
        // deletes the line, or writes NONE when the line has a comment to keep. Every other line goes
        // back to its default and is never deleted.
        public bool RemovesLines { get; }

        // Whether one of its lines is deleted (or set to NONE to keep a comment) when the model no
        // longer has what it says: every line of a chord projection, and a simultaneous press line
        // ("A+B = NONE" removes the pair, as a chord's NONE removes the chord).
        public bool RemovesLine(JsmEntryKey key) => RemovesLines || key.Chord.Kind == JsmChordKind.Simultaneous;

        public JsmProjectionEntry(string name, string feature, string location, JsmProjectionSection section,
            IEnumerable<JsmEntryKey> keys, Func<UniversalProfile, JsmProjectionContext, JsmProjectionRead> read,
            Func<UniversalProfile, JToken> region, bool removesLines = false)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Feature = feature ?? name;
            Location = location ?? string.Empty;
            Section = section;
            Keys = (keys ?? Enumerable.Empty<JsmEntryKey>()).ToArray();
            this.read = read ?? throw new ArgumentNullException(nameof(read));
            Region = region;
            RemovesLines = removesLines;
        }

        public JsmProjectionRead Read(UniversalProfile model, JsmProjectionContext context)
        {
            return read(model, context ?? new JsmProjectionContext(model));
        }

        // The command table category of a key's command ("Gyro", "Buttons"): where the sync inserts a
        // line that does not exist yet.
        public static string CategoryOf(JsmEntryKey key)
        {
            return JsmCommandTable.Default.TryGet(key.Command, out JsmCommand command) ? command.Info.Category : string.Empty;
        }

        // The value that puts a line back to JoyShockMapper's default: NONE for a binding (also a chord
        // removal), the command table's default for a setting.
        public static string NeutralText(JsmEntryKey key)
        {
            if (!JsmCommandTable.Default.TryGet(key.Command, out JsmCommand command))
            {
                return null;
            }

            // A chord or modeshift "= NONE" removes it (markModeshiftForRemoval).
            if (command.Info.Kind == JsmCommandKind.Button || key.Chord.Kind == JsmChordKind.Chord)
            {
                return "NONE";
            }

            // A macro (COUNTER_OS_MOUSE_SPEED) has no value; its off is the line gone, or IGNORE_OS_MOUSE_SPEED.
            if (command.Info.Kind == JsmCommandKind.Macro)
            {
                return string.Empty;
            }

            return command.Info.DefaultText.Length == 0 ? null : command.Info.DefaultText;
        }

        // The same projection with another read: the test seam for the self checks' mutation controls.
        public JsmProjectionEntry WithRead(Func<UniversalProfile, JsmProjectionRead> other)
        {
            return new JsmProjectionEntry(Name, Feature, Location, Section, Keys, (model, context) => other(model), Region, RemovesLines);
        }

        public bool Owns(string commandKey)
        {
            return Keys.Any(key => string.Equals(key.CommandKey, commandKey, StringComparison.Ordinal));
        }

        public override string ToString() => Name;
    }

    // Every projection, once: the one list the generator (JsmExporter) and the
    // sync (JsmLinePatcher) both walk, in the order the generator writes them. A later step that
    // projects more of the model (chords, sticks, triggers) only registers its entries here; generation
    // and UI to text sync then cover it with no other change.
    internal sealed class JsmProjectionRegistry
    {
        private static readonly Lazy<JsmProjectionRegistry> defaultRegistry =
            new Lazy<JsmProjectionRegistry>(() => new JsmProjectionRegistry(BuiltIn()));

        public static JsmProjectionRegistry Default => defaultRegistry.Value;

        public IReadOnlyList<JsmProjectionEntry> Entries { get; }

        public JsmProjectionRegistry(IEnumerable<JsmProjectionEntry> entries)
        {
            Entries = (entries ?? Enumerable.Empty<JsmProjectionEntry>()).ToArray();
        }

        // This registry with one more projection (tests, and the way later steps add theirs).
        public JsmProjectionRegistry With(JsmProjectionEntry entry)
        {
            return new JsmProjectionRegistry(Entries.Concat(new[] { entry }));
        }

        // This registry with some projections replaced (the self checks' test seam).
        public JsmProjectionRegistry Select(Func<JsmProjectionEntry, JsmProjectionEntry> replace)
        {
            return replace == null ? this : new JsmProjectionRegistry(Entries.Select(entry => replace(entry) ?? entry));
        }

        // A read that never throws: a model the read cannot handle is UiOnly.
        public static JsmProjectionRead SafeRead(JsmProjectionEntry entry, UniversalProfile model, JsmProjectionContext context)
        {
            try
            {
                return entry.Read(model, context) ?? JsmProjectionRead.UiOnly("no read", false);
            }
            catch (Exception exception)
            {
                return JsmProjectionRead.UiOnly("the model cannot be read here (" + exception.GetType().Name + ": " + exception.Message + ")", false);
            }
        }

        public static JToken SafeRegion(JsmProjectionEntry entry, UniversalProfile model)
        {
            try
            {
                return entry.Region?.Invoke(model) ?? JValue.CreateNull();
            }
            catch (Exception exception)
            {
                return new JValue("unreadable: " + exception.GetType().Name);
            }
        }

        // The timing lines that go with some bindings: the consensus value of each
        // timing command, when it is not JoyShockMapper's default and one of the bindings uses it.
        public static Dictionary<string, JsmSettingLine> TimingLines(JsmTimingSettings consensus, IEnumerable<JsmButtonSlot> written)
        {
            List<JsmSlotItem> items = written.Where(value => value != null).SelectMany(value => value.Items).ToList();
            Dictionary<string, JsmSettingLine> lines = new Dictionary<string, JsmSettingLine>(StringComparer.Ordinal);
            foreach (string command in JsmTimingSettings.Commands)
            {
                int value = consensus.ValueOf(command);
                if (value != JsmTimingSettings.JsmDefaults.ValueOf(command) && items.Any(item => JsmTimingSettings.Uses(command, item)))
                {
                    lines[command] = new JsmSettingLine(command, JsmFormat.Integer(value));
                }
            }

            // A hold time is accepted only above the SIM_PRESS_WINDOW the script has at that point (filterHoldPressDelay), and the consensus
            // chose it knowing its own window. When no written binding uses that window the line would not be written, and the hold time
            // would be refused against the default: the window goes with it.
            string window = "SIM_PRESS_WINDOW";
            if (lines.ContainsKey("HOLD_PRESS_TIME") && !lines.ContainsKey(window) &&
                consensus.SimPressWindowMs != JsmTimingSettings.JsmDefaults.SimPressWindowMs &&
                consensus.HoldPressTimeMs <= JsmTimingSettings.JsmDefaults.SimPressWindowMs)
            {
                lines[window] = new JsmSettingLine(window, JsmFormat.Integer(consensus.SimPressWindowMs));
            }

            return lines;
        }

        internal static JsmProjectionRead ReadButton(UniversalProfile model, JsmButtonTarget target, JsmTimingSettings consensus)
        {
            JsmButtonRead read = JsmMergeCompiler.Read(model, target.Button, consensus);
            if (read.Kind != JsmReadKind.Exact)
            {
                return new JsmProjectionRead(read.Kind, null, read.Reasons, null, read.BlockedStep);
            }

            // A simultaneous press is said by its "A+B" line (written by the lower button of the
            // pair, JsmButtonRead.Simultaneous); the rest by "N" and "N,N".
            string baseText = null;
            string doubleText = null;
            bool spoken = read.Value.Items.Any(item => item.Role.Kind != JsmFuncKind.Simultaneous);
            if (spoken && !JsmBindingFormatter.TryFormat(read.Value, read.Timing, out baseText, out doubleText))
            {
                return JsmProjectionRead.UiOnly("the binding has no JoyShockMapper spelling that reads back as itself", true);
            }

            List<JsmSettingLine> lines = new List<JsmSettingLine>();
            if (baseText != null) lines.Add(new JsmSettingLine(target.Name, baseText));
            if (doubleText != null) lines.Add(new JsmSettingLine(target.Name + "," + target.Name, doubleText));
            foreach ((JsmButton partner, string text) in read.Simultaneous)
            {
                lines.Add(new JsmSettingLine(target.Name + "+" + JsmButtons.NameOf(partner), text));
            }

            // A button whose only binding is its half of a pair the partner's line says still
            // reads Exact (with no line of its own), so it is reset when that line is gone.
            bool exact = lines.Count > 0 || read.Value.Items.Any(item => item.Role.Kind == JsmFuncKind.Simultaneous);
            return new JsmProjectionRead(exact ? JsmReadKind.Exact : JsmReadKind.Default, lines, null, read.ResidueNotes, 0, read.Value);

        }

        // ---- the built in projections -------------------------------------------------------------

        private static IEnumerable<JsmProjectionEntry> BuiltIn()
        {
            foreach (string name in JsmProfileSettingsProjection.Projections)
            {
                string projection = name;
                yield return new JsmProjectionEntry(projection, projection, SettingsLocation(projection),
                    projection == JsmProfileSettingsProjection.CalibrationProjection || projection == JsmProfileSettingsProjection.OsMouseSpeedProjection
                        ? JsmProjectionSection.Calibration
                        : projection == JsmProfileSettingsProjection.StickAxisProjection || projection == JsmProfileSettingsProjection.OrientationProjection
                            ? JsmProjectionSection.Sticks : JsmProjectionSection.Output,
                    SettingsKeys(projection),
                    (model, context) => JsmProjectionRead.From(JsmProfileSettingsProjection.Read(model).Single(read => read.Projection == projection).Read),
                    model => JsmProfileSettingsProjection.Region(model, projection),
                    removesLines: projection == JsmProfileSettingsProjection.OsMouseSpeedProjection);
            }

            foreach (JsmDeviceSetting entry in JsmDeviceSettingsProjection.All)
            {
                JsmDeviceSetting setting = entry;
                yield return new JsmProjectionEntry(setting.Command, setting.Command,
                    "ProfileSettings." + string.Join(", ", setting.StoredKeys), setting.Section,
                    new[] { new JsmEntryKey(setting.Command) },
                    (model, context) => JsmProjectionRead.From(JsmDeviceSettingsProjection.Read(model, setting)),
                    model => JsmDeviceSettingsProjection.Region(model, setting));
            }

            foreach (string name in JsmGyroProjection.Groups)
            {
                string group = name;
                yield return new JsmProjectionEntry(group, group, "Gyroscope GyroMouseAction (set 0, layer 0): " +
                    string.Join(", ", JsmGyroProjection.OwnedKeys[group]), JsmProjectionSection.Gyro,
                    JsmGyroProjection.GroupCommands(group).Select(command => new JsmEntryKey(command)),
                    (model, context) => JsmProjectionRead.From(JsmGyroProjection.Read(model).Reads.Single(read => read.Group == group).Read),
                    model => JsmGyroProjection.Region(model, group),
                    removesLines: group == JsmGyroProjection.EuroGroup);
            }

            // "A,GYRO_SENS = ..." and the other sensitivity modeshifts: the gyro's Button Sensitivity
            // Override, written after the base gyro lines.
            yield return new JsmProjectionEntry(JsmGyroProjection.ModeshiftProjection, "Button sensitivity override",
                "Gyroscope GyroMouseAction (set 0, layer 0): ButtonSensitivityOverride*", JsmProjectionSection.Gyro,
                JsmChordProjection.ChordButtons.SelectMany(chord => JsmGyroProjection.ModeshiftCommands
                    .Select(command => new JsmEntryKey(command, new JsmChord(JsmChordKind.Chord, chord.Button)))),
                (model, context) => JsmProjectionRead.From(JsmGyroProjection.ReadModeshifts(model)),
                JsmGyroProjection.ModeshiftRegion,
                removesLines: true);

            // "BUTTON,SETTING = value" for the settings the app can change while a button is held (Jsm.ModeShifts).
            yield return new JsmProjectionEntry(ModeShifts.JsmModeShiftProjection.ProjectionName, "Mode shifts", "ProfileSettings ModeShifts", JsmProjectionSection.Sticks,
                ModeShifts.JsmModeShiftProjection.Keys(),
                (model, context) => JsmProjectionRead.From(ModeShifts.JsmModeShiftProjection.Read(model)),
                ModeShifts.JsmModeShiftProjection.Region,
                removesLines: true);

            // The sticks' modes and settings.
            foreach (JsmProjectionEntry entry in JsmStickProjection.Entries())
            {
                yield return entry;
            }

            // JoyShockMapper's virtual stick settings (VIRTUAL_STICK_CALIBRATION, UNDEADZONE, UNPOWER, VIRTUAL_SCALE).
            foreach (JsmProjectionEntry entry in JsmVirtualStickProjection.Entries())
            {
                yield return entry;
            }

            // TOUCHPAD_MODE = PS_TOUCHPAD: the touchpad passthrough.
            foreach (JsmProjectionEntry entry in JsmTouchpadProjection.Entries())
            {
                yield return entry;
            }

            foreach (JsmProjectionEntry entry in JsmTriggerProjection.Entries())
            {
                yield return entry;
            }

            // A timing command is written when a binding that is written uses a time other than
            // JoyShockMapper's default (the consensus, 8.6(a)). It owns no part of the model: its value
            // is in the bindings' funcs, which their own projections own.
            // SIM_PRESS_WINDOW comes first: JoyShockMapper rejects a HOLD_PRESS_TIME that is not above the window it has at that moment,
            // so a hold time of 25 ms next to a window of 1 ms must be read after the window.
            foreach (string name in JsmTimingSettings.Commands.OrderBy(name => name == "SIM_PRESS_WINDOW" ? 0 : 1))
            {
                string command = name;
                yield return new JsmProjectionEntry(command, command, "the time of every exact binding func",
                    JsmProjectionSection.Timing, new[] { new JsmEntryKey(command) },
                    (model, context) => ReadTiming(command, ReferenceEquals(context.Model, model) ? context : new JsmProjectionContext(model)), null);
            }

            foreach (JsmButtonTarget target in JsmButtonMap.Targets.OrderBy(target => (int)target.Button))
            {
                JsmButtonTarget button = target;
                yield return new JsmProjectionEntry(button.Name, "Button " + button.Name, ButtonLocation(button),
                    JsmProjectionSection.Bindings,
                    new[] { new JsmEntryKey(button.Name), new JsmEntryKey(button.Name, new JsmChord(JsmChordKind.Chord, button.Button)) }
                        .Concat(SimultaneousKeys(button)),
                    (model, context) => ReferenceEquals(context.Model, model) ? context.Button(button) : ReadButton(model, button, JsmMergeCompiler.Consensus(model)),
                    model => JsmMergeCompiler.SlotSnapshot(model, button.Button));

                // "A,B = keys": the text's Chorded press on B, written after B's own lines.
                yield return new JsmProjectionEntry(ChordName(button), "Chorded press on " + button.Name, ButtonLocation(button) + " (Chorded press)",
                    JsmProjectionSection.Bindings,
                    JsmChordProjection.ChordButtons.Where(chord => chord.Button != button.Button)
                        .Select(chord => new JsmEntryKey(button.Name, new JsmChord(JsmChordKind.Chord, chord.Button))),
                    (model, context) => ReadChord(model, button),
                    model => JsmMergeCompiler.ChordSnapshot(model, button.Button),
                    removesLines: true);
            }
        }

        // The "A+B" lines a button writes: one per possible partner after it (the line is written
        // once, by the lower button of the pair; JoyShockMapper stores it under both).
        private static IEnumerable<JsmEntryKey> SimultaneousKeys(JsmButtonTarget button)
        {
            if (button.ActivationCode == null) return Enumerable.Empty<JsmEntryKey>();
            return JsmButtonMap.Targets.Where(partner => partner.Button > button.Button && partner.ActivationCode != null)
                .OrderBy(partner => (int)partner.Button)
                .Select(partner => new JsmEntryKey(partner.Name, new JsmChord(JsmChordKind.Simultaneous, button.Button)));
        }

        // The name of the chord projection of a button ("E chord").
        internal static string ChordName(JsmButtonTarget target) => target.Name + " chord";

        internal static JsmProjectionRead ReadChord(UniversalProfile model, JsmButtonTarget target)
        {
            JsmChordRead read = JsmMergeCompiler.ReadChord(model, target.Button);
            switch (read.Kind)
            {
                case JsmReadKind.Exact:
                    return new JsmProjectionRead(JsmReadKind.Exact,
                        new[] { new JsmSettingLine(read.Chord.Chord.Name + "," + target.Name, read.Chord.Text) }, null);
                case JsmReadKind.UiOnly:
                    return new JsmProjectionRead(JsmReadKind.UiOnly, null, new[] { new JsmUiOnlyReason(string.Empty, read.Reason, true) },
                        null, read.BlockedStep);
                default:
                    return new JsmProjectionRead(JsmReadKind.Default, null, null);
            }
        }

        private static JsmProjectionRead ReadTiming(string command, JsmProjectionContext context)
        {
            List<JsmButtonSlot> written = new List<JsmButtonSlot>();
            foreach (JsmButtonTarget target in JsmButtonMap.Targets)
            {
                JsmProjectionRead read;
                try
                {
                    read = context.Button(target);
                }
                catch (Exception)
                {
                    continue;
                }

                if (read.Kind == JsmReadKind.Exact && read.Value != null)
                {
                    written.Add(read.Value);
                }
            }

            return TimingLines(context.Consensus, written).TryGetValue(command, out JsmSettingLine line)
                ? new JsmProjectionRead(JsmReadKind.Exact, new[] { line }, null)
                : new JsmProjectionRead(JsmReadKind.Default, null, null);
        }

        private static IEnumerable<JsmEntryKey> SettingsKeys(string projection)
        {
            if (projection == JsmProfileSettingsProjection.OsMouseSpeedProjection)
            {
                return new[] { new JsmEntryKey("COUNTER_OS_MOUSE_SPEED"), new JsmEntryKey("IGNORE_OS_MOUSE_SPEED") };
            }

            if (projection == JsmProfileSettingsProjection.StickAxisProjection)
            {
                return new[] { new JsmEntryKey("LEFT_STICK_AXIS"), new JsmEntryKey("RIGHT_STICK_AXIS"), new JsmEntryKey("STICK_AXIS_X"), new JsmEntryKey("STICK_AXIS_Y") };
            }

            return projection == JsmProfileSettingsProjection.CalibrationProjection
                ? new[] { new JsmEntryKey("REAL_WORLD_CALIBRATION"), new JsmEntryKey("IN_GAME_SENS") }
                : new[] { new JsmEntryKey(projection) };
        }

        private static string SettingsLocation(string projection)
        {
            switch (projection)
            {
                case JsmProfileSettingsProjection.VirtualControllerProjection: return "ProfileSettings.OutputGamepadSettings";
                case JsmProfileSettingsProjection.LightBarProjection: return "ProfileSettings.LightbarSettings";
                case JsmProfileSettingsProjection.RumbleProjection: return "ProfileSettings.OutputGamepadSettings.ForceFeedbackEnabled";
                case JsmProfileSettingsProjection.OsMouseSpeedProjection: return "ProfileSettings.CounterOsMouseSpeed";
                case JsmProfileSettingsProjection.StickAxisProjection: return "ProfileSettings.LeftStickInvertX, LeftStickInvertY, RightStickInvertX, RightStickInvertY";
                case JsmProfileSettingsProjection.OrientationProjection: return "ProfileSettings.ControllerOrientation";
                default: return "ProfileSettings.CalibRwc, CalibInGameSens, CalibCounts, CalibMode, CalibPreset";
            }
        }

        private static string ButtonLocation(JsmButtonTarget target)
        {
            switch (target.Kind)
            {
                case JsmSlotKind.DPadDirection: return "set 0, layer 0: DPadAction Bindings." + target.Direction;
                case JsmSlotKind.StickDirection: return "set 0, layer 0: " + target.Inputs[0] + " StickPadAction Bindings." + target.Direction;
                case JsmSlotKind.TriggerSoftPull: return "set 0, layer 0: " + target.Inputs[0] + " soft pull";
                case JsmSlotKind.TriggerFullPull: return "set 0, layer 0: " + target.Inputs[0] + " full pull (or " + target.Inputs[1] + ")";
                default: return "set 0, layer 0: " + string.Join(" and ", target.Inputs);
            }
        }
    }
}

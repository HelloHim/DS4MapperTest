using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Parsing;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Interpretation
{
    // Verified JSM semantics
    // ======================
    // Read from JoyShockMapper at commit bb69784488937e0a5e21988b966eccd9f04d504e: CmdRegistry.cpp,
    // JSMAssignment.hpp, JSMVariable.hpp, Mapping.cpp, main.cpp (do_RESET_MAPPINGS, the setFilter calls,
    // GyroButtonAssignment, updateSimPressPartner), SettingsManager.cpp, operators.cpp. Where the design
    // or 7.5 says something else, this file follows the source.
    //
    // Lines
    //  - processLine trims the line, skips empty lines and lines that start with '#', and first tries the
    //    whole line as a file name (loadConfigFile). Only when no such file exists is it read as a command.
    //    A file's lines are run one by one with the same processLine, so an include behaves exactly as if its
    //    lines were pasted at that place. (A comment after the path is cut off with the character before it.)
    //  - The head is "[+-]?\w*", then optionally ",", "+" or "*" and a second name, then the arguments up to
    //    "#". The registry is a multimap: a name may have several commands and each one runs (SL, SR,
    //    GYRO_SENS and STICK_DEADZONE_* are two commands each).
    //  - An assignment is "= value". Everything after '=' and its spaces is the value, spaces before "#"
    //    included. "= DEFAULT..." (a prefix test) resets the variable. A value the command cannot read, or
    //    a filter rejects, leaves the variable as it was.
    //
    // Variables
    //  - A setting is a JSMSetting: a base value plus one chord variable per button (atChord). A chord variable
    //    is created BEFORE the value is parsed, starts at the JSM default (not at the base value), and has the
    //    same filter but no listeners. A chorded line whose value is then rejected therefore leaves the chord
    //    in place holding the default.
    //  - "X = DEFAULT" on the base value resets the base value AND drops every chord of that variable
    //    (ChordedVariable::reset). On a chord it only sets the chord variable to the default; the chord stays.
    //
    //  - A setting chord assigned exactly "NONE" removes the modeshift (markModeshiftForRemoval), even if it
    //    did not exist. The comparison is on the text the command receives, so "NONE   # c" (spaces before
    //    the comment) is not "NONE". GYRO_ON and GYRO_OFF assign "no button" with "NONE\" instead.
    //  - GYRO_ON and GYRO_OFF are one variable (JSMSetting<GyroSettings>, SettingID::GYRO_ON); the value holds
    //    which of the two wrote it. NO_GYRO_BUTTON resets that variable (chords too).
    //  - GYRO_SENS is not a variable: it is two commands that write MIN_GYRO_SENS and MAX_GYRO_SENS.
    //    STICK_DEADZONE_INNER and _OUTER write the LEFT_ and RIGHT_ variables the same way.
    //  - Listeners run only when the BASE value changes: LEFT_, RIGHT_, MOTION_ and TOUCH_STICK_MODE set their
    //    ring mode when the new mode is INNER_RING or OUTER_RING (the stick mode itself keeps that value;
    //    the design stores NO_MOUSE), and the legacy STICK_AXIS_X / _Y write the first or second axis of
    //    the four axis pairs.
    //  - Filters (main.cpp, mirrored by JsmFilters and JsmSettingFilters) run on every set. A rejection keeps
    //    the current value of that variable. filterMapping, filterTriggerMode, filterStickMode,
    //    filterMotionStickMode and filterGyroOutput look at VIRTUAL_CONTROLLER at that moment, so order matters.
    //
    // Buttons
    //  - A button is a JSMButton: a base mapping, chords (stored in its chord variables; a double press "N,N"
    //    is the chord keyed by the button itself), and two tables for A+B and A*B. A line "A+B = v" runs on the
    //    command B and creates B's variable for A; its change listener (updateSimPressPartner) sets the same
    //    value in A's variable for B. Both buttons end up with the value.
    //  - A chord, sim or diagonal variable whose value is exactly the mapping "NONE" is erased after the line
    //    (processChordRemoval, processSimPressRemoval, processDiagPressRemoval). Only the variable that the
    //    line was run on is erased: for "A+B = NONE" the partner variable keeps the mapping NONE.
    //  - "A = DEFAULT" (JSMButton::reset) clears the base mapping, the chords, and this button's own sim and
    //    diagonal tables; the partners' entries for it stay. "A,B = DEFAULT" and "A+B = DEFAULT" reset the
    //    variable to its default, so a chord goes away.
    //  - A binding that is not valid (empty text) keeps the current one. A binding with a quoted command that
    //    is neither a file nor a known command is rejected (Mapping::AddMapping); this is not modelled until
    //    A later step can see files.
    //  - Mapping reads its value with getline into 128 bytes. A longer value sets the failbit and the whole
    //    assignment is rejected, it is not cut short (JSM0308, raised by the line parser).
    //  - SL and SR are shorthand names for two side buttons each (LSL and RSL, LSR and RSR), written as buttons in
    //    the README ("SL + SR = GYRO_OFF GYRO_INVERT") and in the shipped xbox_joycons.txt. A line that names
    //    one applies to both; SL+SR pairs LSL with LSR and RSL with RSR. See JsmSideButtons for the meaning, the
    //    history in JoyShockMapper 2.x and 3.x, and the UniversalInputId each name maps to.
    //
    // RESET_MAPPINGS
    //  - Resets every button (chords, sim and diagonal tables included) and every setting registered with
    //    SettingsManager EXCEPT AUTOLOAD, JSM_DIRECTORY, HIDE_MINIMIZED, VIRTUAL_CONTROLLER, ADAPTIVE_TRIGGER
    //    and RUMBLE, then runs OnReset.txt. It also forgets
    //    COUNTER_OS_MOUSE_SPEED and ONE_EURO_FILTER.
    //  - At startup JSM runs RESET_MAPPINGS, so OnReset.txt runs before the first line of any config.
    //
    // Not modelled: the connected controllers (filterMapping also rejects a binding while a connected
    // controller has no virtual device), the JSM_DIRECTORY side effect, and what a quoted command does.
    //
    // The interpreter never changes a JsmDocument or a JsmLine. Semantic diagnostics are returned.
    public sealed class JsmInterpreter
    {
        // An include may nest 16 deep; the 17th level is an error.
        public const int MaxIncludeDepth = 16;

        // The name OnReset text is known by in origins.
        public const string OnResetName = "OnReset";

        private readonly JsmCommandTable table;

        public JsmInterpreter(JsmCommandTable table = null)
        {
            this.table = table ?? JsmCommandTable.Default;
        }

        // Runs 'document' from the JSM defaults. 'resolver' finds included files (null: no file is found) and
        // 'onResetText' is the OnReset text run before line 1 and after every RESET_MAPPINGS (null: none).
        public static JsmInterpretResult Run(JsmDocument document, IJsmIncludeResolver resolver = null, string onResetText = null)
        {
            return new JsmInterpreter(document == null ? null : document.Table).Execute(document, resolver, onResetText);
        }

        public JsmInterpretResult Execute(JsmDocument document, IJsmIncludeResolver resolver = null, string onResetText = null)
        {
            JsmScriptState state = new JsmScriptState(table);
            Execution execution = new Execution(this, state, resolver, onResetText);
            try
            {
                JsmDocument parsed = document == null ? JsmDocument.Parse(string.Empty, table)
                    : document.Table == table ? document : JsmDocument.Parse(document.Text, table);
                execution.Start(parsed);
            }
            catch (Exception exception)
            {
                execution.ReportInternal(exception);
            }

            List<JsmDiagnostic> diagnostics = state.Sink;
            diagnostics.Sort(CompareDiagnostics);
            return new JsmInterpretResult(state, diagnostics.AsReadOnly(), execution.ParsedLines);
        }

        private static int CompareDiagnostics(JsmDiagnostic a, JsmDiagnostic b)
        {
            int result = a.File == null ? (b.File == null ? 0 : -1) : (b.File == null ? 1 : string.CompareOrdinal(a.File, b.File));
            return result != 0 ? result : JsmDiagnostic.Compare(a, b);
        }

        // One run of one script.
        private sealed class Execution
        {
            private readonly JsmInterpreter owner;
            private readonly JsmScriptState state;
            private readonly IJsmIncludeResolver resolver;
            private readonly string onResetText;
            private readonly List<string> stack = new List<string>();

            // Every line the run went through, with its status from the parse pass.
            public List<JsmEffectiveLineStatus> ParsedLines { get; } = new List<JsmEffectiveLineStatus>();

            public Execution(JsmInterpreter owner, JsmScriptState state, IJsmIncludeResolver resolver, string onResetText)
            {
                this.owner = owner;
                this.state = state;
                this.resolver = resolver;
                this.onResetText = onResetText;
            }

            public void Start(JsmDocument document)
            {
                RunOnReset(0);
                RunDocument(document, null, 0);
                CheckInertBindings();
            }

            public void ReportInternal(Exception exception)
            {
                state.Report(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.InternalError, new JsmSpan(0, 0), null, null,
                    exception.GetType().Name + ": " + exception.Message));
            }

            // ---- Documents and includes ----------------------------------------------------------

            private void RunOnReset(int depth)
            {
                if (string.IsNullOrEmpty(onResetText))
                {
                    return;
                }

                JsmOrigin where = state.Current;
                if (!Enter(OnResetName, depth + 1))
                {
                    return;
                }

                JsmDocument document = JsmDocument.Parse(onResetText, owner.table);
                RunDocument(document, OnResetName, depth + 1);
                stack.RemoveAt(stack.Count - 1);
                state.Current = where;
            }

            private bool Enter(string displayName, int depth)
            {
                string name = displayName.ToLowerInvariant();
                if (depth > MaxIncludeDepth)
                {
                    state.Report(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.IncludeCycle, state.Current.Span, null, null,
                        displayName, "nests deeper than " + MaxIncludeDepth + " levels"));
                    return false;
                }

                if (stack.Contains(name))
                {
                    state.Report(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.IncludeCycle, state.Current.Span, null, null,
                        displayName, "includes itself, directly or through other files"));
                    return false;
                }

                stack.Add(name);
                return true;
            }

            private void RunDocument(JsmDocument document, string file, int depth)
            {
                for (int i = 0; i < document.Lines.Count; i++)
                {
                    JsmLine line = document.Lines[i];
                    state.Current = new JsmOrigin(file, i + 1, OriginSpan(line));
                    ParsedLines.Add(new JsmEffectiveLineStatus(file, i + 1, line.Status));
                    try
                    {
                        RunLine(line, document, depth);
                    }
                    catch (Exception exception)
                    {
                        state.Current = new JsmOrigin(file, i + 1, OriginSpan(line));
                        ReportInternal(exception);
                    }
                }
            }

            private static JsmSpan OriginSpan(JsmLine line)
            {
                if (line.Combo.Length > 0 && line.Name.End >= line.Combo.Start)
                {
                    return new JsmSpan(line.Combo.Start, line.Name.End - line.Combo.Start);
                }

                if (line.Name.Length > 0)
                {
                    return line.Name;
                }

                int start = 0;
                while (start < line.Raw.Length && JsmLine.IsSpace(line.Raw[start])) start++;
                int end = line.Raw.Length;
                while (end > start && JsmLine.IsSpace(line.Raw[end - 1])) end--;
                return new JsmSpan(start, end - start);
            }

            private void RunLine(JsmLine line, JsmDocument document, int depth)
            {
                if (line.Kind == JsmLineKind.Include)
                {
                    RunInclude(line, depth);
                    return;
                }

                // A line with an error changes nothing; neither does one JSM would not know.
                if (line.Kind != JsmLineKind.Command || line.Status == JsmLineStatus.Error || line.CommandHandler == null)
                {
                    return;
                }

                JsmCommand command = line.CommandHandler;
                switch (line.Form)
                {
                    case JsmLineForm.MacroCall:
                        RunMacro(command, line, depth);
                        break;
                    case JsmLineForm.Query:
                        if (command.Info.Kind == JsmCommandKind.Macro)
                        {
                            RunMacro(command, line, depth); // a bare macro name is a call
                        }

                        break;
                    case JsmLineForm.Assignment when command.Info.Kind != JsmCommandKind.Macro:
                        RunAssignment(command, line);
                        break;
                }
            }

            private void RunInclude(JsmLine line, int depth)
            {
                string name = JsmIncludeNames.Normalise(line.IncludePath);
                if (!Enter(name, depth + 1))
                {
                    return;
                }

                JsmOrigin where = state.Current;
                if (resolver == null || !resolver.TryResolve(name, out JsmIncludeFile file) || file == null)
                {
                    stack.RemoveAt(stack.Count - 1);
                    state.Report(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.IncludeNotFound, where.Span, null, null, line.IncludePath));
                    return;
                }

                JsmDocument included = JsmDocument.Parse(file.Text, owner.table);
                RunDocument(included, file.Name, depth + 1);
                stack.RemoveAt(stack.Count - 1);
                state.Current = where;
            }

            // ---- Macros --------------------------------------------------------------------------

            private void RunMacro(JsmCommand command, JsmLine line, int depth)
            {
                command.Apply(state, JsmChord.None, null, line);
                if (command.Info.Name == "RESET_MAPPINGS")
                {
                    RunOnReset(depth);
                }
            }

            // ---- Assignments ---------------------------------------------------------------------

            private void RunAssignment(JsmCommand command, JsmLine line)
            {
                List<JsmChord> chords = ChordsOf(command, line);
                if (chords == null)
                {
                    return;
                }

                // A setting chord assigned exactly "NONE" is a removal (markModeshiftForRemoval), not a value
                // to parse: JoyShockMapper does not reject it.
                bool modeshiftRemoval = line.ComboOp == ',' && command.Info.Kind == JsmCommandKind.Setting &&
                    string.Equals(JsmCommandApplier.JsmValueText(line), "NONE", StringComparison.Ordinal);

                JsmValue value = null;
                if (!line.IsReset && !modeshiftRemoval)
                {
                    value = ParseValue(command, line);
                }

                foreach (JsmChord chord in chords)
                {
                    command.Apply(state, chord, value, line);
                }
            }

            // The typed value of the line, or null when it cannot be read (the diagnostics are reported).
            private JsmValue ParseValue(JsmCommand command, JsmLine line)
            {
                if (command.Info.Kind == JsmCommandKind.Button && line.Binding != null)
                {
                    // The line parser has parsed (and reported) the binding already.
                    return JsmValue.FromBinding(line.Raw.Substring(line.Value.Start, line.Value.Length), line.Binding);
                }

                string text = line.Value.Length == 0 ? string.Empty : line.Raw.Substring(line.Value.Start, line.Value.Length);
                JsmParseContext context = new JsmParseContext(line.Value.Start);
                bool ok = command.TryParse(text, context, out JsmValue value);
                foreach (JsmDiagnostic diagnostic in context.Diagnostics)
                {
                    state.Report(diagnostic);
                }

                return ok ? value : null;
            }

            // The chord contexts a line applies to: one for a plain line, and one per button when the chord
            // part is SL or SR. Null when the chord part cannot be read (the document has reported it).
            private List<JsmChord> ChordsOf(JsmCommand command, JsmLine line)
            {
                List<JsmChord> chords = new List<JsmChord>();
                if (line.ComboOp == '\0')
                {
                    chords.Add(JsmChord.None);
                    return chords;
                }

                string comboText = line.Raw.Substring(line.Combo.Start, line.Combo.Length);
                if (!owner.table.TryGet(comboText, out JsmCommand comboCommand) &&
                    !owner.table.TryGetIgnoringCase(comboText, out comboCommand))
                {
                    return null;
                }

                JsmChordKind kind = line.ComboOp == '+' ? JsmChordKind.Simultaneous
                    : line.ComboOp == '*' ? JsmChordKind.Diagonal
                    : JsmChordKind.Chord;
                if (command.Info.Kind == JsmCommandKind.Macro)
                {
                    return null;
                }

                string comboName = comboCommand.Info.Name;
                if (JsmSideButtons.IsAlias(comboName))
                {
                    foreach (JsmButton side in JsmSideButtons.Expand(comboName))
                    {
                        chords.Add(new JsmChord(kind, side));
                    }
                }
                else if (comboCommand.Info.Kind == JsmCommandKind.Button && JsmButtons.TryParse(comboName, out JsmButton button))
                {
                    chords.Add(new JsmChord(kind, button));
                }
                else
                {
                    return null;
                }

                return chords;
            }

            // ---- JSM0402 -------------------------------------------------------------------------

            // A stick direction binding does nothing while its stick is in a mode that sends the stick
            // somewhere else. Only the base mode at the end of the script is looked at; a chord that changes
            // the mode is not followed. JoyShockMapper reads the directions only in NO_MOUSE, INNER_RING and
            // OUTER_RING (JoyShock.cpp). LRING and RRING are not flagged: the ring bindings work in every mode.
            private void CheckInertBindings()
            {
                CheckStick("LEFT_STICK_MODE", JsmButton.LUP, JsmButton.LDOWN, JsmButton.LLEFT, JsmButton.LRIGHT);
                CheckStick("RIGHT_STICK_MODE", JsmButton.RUP, JsmButton.RDOWN, JsmButton.RLEFT, JsmButton.RRIGHT);
                CheckTrigger("ZL_MODE", JsmButton.ZL, JsmButton.ZLF);
                CheckTrigger("ZR_MODE", JsmButton.ZR, JsmButton.ZRF);
            }

            private void CheckTrigger(string modeKey, JsmButton soft, JsmButton full)
            {
                string mode = state.Settings.Get(modeKey)?.Name ?? "NO_FULL";
                if (mode == "NO_FULL") CheckInert(modeKey, mode, new[] { full });
                else if (mode == "X_LT" || mode == "X_RT") CheckInert(modeKey, mode, new[] { soft, full });
            }

            private void CheckStick(string modeKey, params JsmButton[] directions)
            {
                JsmValue mode = state.Settings.Get(modeKey);
                string name = mode == null ? "NO_MOUSE" : mode.Name;
                if (name == "NO_MOUSE" || name == "INNER_RING" || name == "OUTER_RING")
                {
                    return;
                }

                // A mode shift that puts the stick in one of those modes gives the directions their moment.
                foreach (JsmButton chord in state.Settings.ChordsOf(modeKey))
                {
                    if (chord != JsmButton.NONE && state.Settings.TryGetExplicit(modeKey, chord, out JsmValue shifted) &&
                        (shifted.Name == "NO_MOUSE" || shifted.Name == "INNER_RING" || shifted.Name == "OUTER_RING"))
                    {
                        return;
                    }
                }

                // SCROLL_WHEEL pulses the left and right bindings (ScrollAxis); up and down do nothing.
                if (name == "SCROLL_WHEEL")
                {
                    CheckInert(modeKey, name, new[] { directions[0], directions[1] });
                    return;
                }

                CheckInert(modeKey, name, directions);
            }

            private void CheckInert(string modeKey, string name, IEnumerable<JsmButton> directions)
            {
                HashSet<JsmOrigin> reported = new HashSet<JsmOrigin>();
                foreach (JsmButton direction in directions)
                {
                    List<string> slots = state.Origins.SlotsStartingWith("B|" + direction + "|");
                    slots.Sort(StringComparer.Ordinal);
                    foreach (string slot in slots)
                    {
                        if (state.Origins.TryGet(slot, out JsmOrigin origin) && reported.Add(origin))
                        {
                            state.Report(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.Inert, origin.Span, null, null,
                                direction.ToString(), modeKey + " is " + name), origin);
                        }
                    }
                }
            }
        }
    }
}

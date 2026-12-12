using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Parsing;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Interpretation
{
    // The default Apply of every command: what one line does to the script state, following the
    // JoyShockMapper variable classes (JSMVariable.hpp, JSMAssignment.hpp) and main.cpp. See the
    // "Verified JSM semantics" comment in JsmInterpreter.cs for what was checked against the source.
    internal static class JsmCommandApplier
    {
        public static void Apply(JsmCommand command, JsmScriptState state, JsmChord chord, JsmValue value, JsmLine line)
        {
            if (command == null || state == null || line == null)
            {
                return;
            }

            switch (command.Info.Kind)
            {
                case JsmCommandKind.Setting:
                    ApplySetting(command.Info, state, chord, value, line);
                    break;
                case JsmCommandKind.Button:
                    ApplyButton(command.Info, state, chord, value, line);
                    break;
                default:
                    ApplyMacro(command.Info, state, line);
                    break;
            }
        }

        // The text JoyShockMapper sees after "=": from the first non space to the "#" (spaces before the
        // "#" included) or to the end of the line, which it has trimmed. "NONE   # c" is not "NONE" there.
        internal static string JsmValueText(JsmLine line)
        {
            if (line.Form != JsmLineForm.Assignment || line.Value.Length == 0)
            {
                return string.Empty;
            }

            int end = line.Comment.Length > 0 ? line.Comment.Start : line.Value.End;
            return line.Raw.Substring(line.Value.Start, end - line.Value.Start);
        }

        private static bool IsRawNone(JsmLine line)
        {
            return string.Equals(JsmValueText(line), "NONE", StringComparison.Ordinal);
        }

        private static JsmSpan ReportSpan(JsmLine line)
        {
            return line.Value.Length > 0 ? line.Value : line.Name;
        }

        // ---- Settings ---------------------------------------------------------------------------

        private static void ApplySetting(JsmCommandInfo info, JsmScriptState state, JsmChord chord, JsmValue value, JsmLine line)
        {
            if (chord.Kind == JsmChordKind.Simultaneous || chord.Kind == JsmChordKind.Diagonal)
            {
                return; // JSM0105: only buttons take A+B and A*B
            }

            JsmButton context = chord.Kind == JsmChordKind.Chord ? chord.Button : JsmButton.NONE;
            foreach (string key in JsmSettingKeys.KeysWrittenBy(info.Name))
            {
                ApplySettingKey(info, state, key, context, value, line);
            }
        }

        private static void ApplySettingKey(JsmCommandInfo info, JsmScriptState state, string key, JsmButton context,
            JsmValue value, JsmLine line)
        {
            bool isChord = context != JsmButton.NONE;
            JsmSettingStore store = state.Settings;
            state.Defaults.TryGet(key, out JsmValue defaultValue);

            if (line.IsReset)
            {
                if (!isChord)
                {
                    ResetSetting(state, key, defaultValue);
                    if (key == "TRIGGER_THRESHOLD")
                        state.Report(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.TriggerThresholdRaised, ReportSpan(line)));
                }
                else
                {
                    // A chord variable is reset to the default value; the chord itself stays.
                    SetSlot(state, key, context, defaultValue);
                }

                return;
            }

            if (isChord && IsRawNone(line))
            {
                // markModeshiftForRemoval: "NONE" removes the modeshift instead of being a value.
                // (GYRO_ON and GYRO_OFF assign "no button" with "NONE\" instead.)
                RemoveChord(state, key, context, line);
                return;
            }

            if (isChord && (key == "REAL_WORLD_CALIBRATION" || key == "IN_GAME_SENS"))
            {
                state.Report(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.ChordedCalibration, line.Name, null, null, key));
            }

            if (value == null)
            {
                KeepNewChord(state, key, context, defaultValue);
                return;
            }

            JsmValue next = JsmSettingNormaliser.Normalise(key, value);
            JsmValue current = isChord
                ? (store.TryGetExplicit(key, context, out JsmValue existing) ? existing : defaultValue)
                : store.Get(key);

            JsmFilterResult<JsmValue> filtered = JsmSettingFilters.Apply(key, current, next, state);
            if (filtered.Code != null)
            {
                ReportFilter(state, line, filtered.Code, filtered.Message);
            }

            if (!filtered.Accepted)
            {
                KeepNewChord(state, key, context, defaultValue);
                return;
            }

            // Keep the interpreter's official value and the typed text. The model
            // applies the safety minimum; a setting modeshift is not applied at all.
            if (!isChord && key == "TRIGGER_THRESHOLD" && filtered.Value.X >= 0 && filtered.Value.X < (double)0.02f)
            {
                state.Report(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.TriggerThresholdRaised, ReportSpan(line)));
            }

            JsmValue previous = isChord ? null : store.Get(key);
            SetSlot(state, key, context, filtered.Value);
            if (!isChord)
            {
                AfterBaseChange(state, key, previous, filtered.Value);
            }
        }

        private static void ReportFilter(JsmScriptState state, JsmLine line, string code, string message)
        {
            JsmDiagnostic diagnostic = code == JsmDiagnosticCodes.NeedsVirtualController
                ? JsmDiagnosticCodes.Create(code, ReportSpan(line), null, null, message)
                : JsmDiagnosticCodes.CreateWithMessage(code, ReportSpan(line), message);
            state.Report(diagnostic);
        }

        private static void SetSlot(JsmScriptState state, string key, JsmButton context, JsmValue value)
        {
            if (value == null)
            {
                return;
            }

            state.Settings.Set(key, context, value);
            state.Occupy(JsmLineMap.SettingSlot(key, context));
        }

        // JoyShockMapper creates the chord variable (atChord) before it parses the value, and keeps it
        // when the value is then rejected: the chord holds the default value.
        private static void KeepNewChord(JsmScriptState state, string key, JsmButton context, JsmValue defaultValue)
        {
            if (context != JsmButton.NONE && !state.Settings.HasChord(key, context))
            {
                SetSlot(state, key, context, defaultValue);
            }
        }

        private static void RemoveChord(JsmScriptState state, string key, JsmButton context, JsmLine line)
        {
            if (state.Settings.Remove(key, context))
            {
                state.Vacate(JsmLineMap.SettingSlot(key, context));
            }
            else
            {
                state.Report(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.ChordRemovalOfNothing, line.Name, null, null,
                    "modeshift " + context + "," + key));
            }
        }

        // "X = DEFAULT" on the base value, and NO_GYRO_BUTTON: ChordedVariable::reset sets the default and
        // drops every chord of the variable.
        internal static void ResetSetting(JsmScriptState state, string key, JsmValue defaultValue)
        {
            JsmValue previous = state.Settings.Get(key);
            foreach (JsmButton chord in new List<JsmButton>(state.Settings.ChordsOf(key)))
            {
                state.Settings.Remove(key, chord);
                state.Vacate(JsmLineMap.SettingSlot(key, chord));
            }

            if (state.Settings.Remove(key, JsmButton.NONE))
            {
                state.Vacate(JsmLineMap.SettingSlot(key, JsmButton.NONE));
            }

            AfterBaseChange(state, key, previous, defaultValue);
        }

        // The listeners JoyShockMapper attaches to a variable run only when its base value changes.
        private static void AfterBaseChange(JsmScriptState state, string key, JsmValue previous, JsmValue now)
        {
            if (now == null || (previous != null && previous.SameAs(now)))
            {
                return;
            }

            string ringKey = RingKeyOf(key);
            if (ringKey != null)
            {
                // updateRingModeFromStickMode
                if (now.Name == "INNER_RING")
                {
                    SetSlot(state, ringKey, JsmButton.NONE, JsmValue.FromName(JsmValueKind.Enum, "INNER", "INNER"));
                }
                else if (now.Name == "OUTER_RING")
                {
                    SetSlot(state, ringKey, JsmButton.NONE, JsmValue.FromName(JsmValueKind.Enum, "OUTER", "OUTER"));
                }

                return;
            }

            if (key == "STICK_AXIS_X" || key == "STICK_AXIS_Y")
            {
                // onNewStickAxis: the legacy single axis commands write into the four axis pairs.
                bool vertical = key == "STICK_AXIS_Y";
                int sign = now.Name == "INVERTED" ? -1 : 1;
                foreach (string pairKey in new[] { "LEFT_STICK_AXIS", "RIGHT_STICK_AXIS", "MOTION_STICK_AXIS", "TOUCH_STICK_AXIS" })
                {
                    JsmValue pair = state.Settings.Get(pairKey);
                    int first = pair == null ? 1 : pair.Axis.First;
                    int second = pair == null ? 1 : pair.Axis.Second;
                    JsmAxisSignPair updated = vertical ? new JsmAxisSignPair(first, sign) : new JsmAxisSignPair(sign, second);
                    SetSlot(state, pairKey, JsmButton.NONE, JsmValue.FromAxis(string.Empty, updated));
                }
            }
        }

        private static string RingKeyOf(string key)
        {
            switch (key)
            {
                case "LEFT_STICK_MODE": return "LEFT_RING_MODE";
                case "RIGHT_STICK_MODE": return "RIGHT_RING_MODE";
                case "MOTION_STICK_MODE": return "MOTION_RING_MODE";
                case "TOUCH_STICK_MODE": return "TOUCH_RING_MODE";
                default: return null;
            }
        }

        // ---- Buttons ----------------------------------------------------------------------------

        private static void ApplyButton(JsmCommandInfo info, JsmScriptState state, JsmChord chord, JsmValue value, JsmLine line)
        {
            bool chordIsAlias = false;
            if (line.ComboOp != '\0' && line.Combo.Length > 0)
            {
                chordIsAlias = JsmSideButtons.IsAlias(line.Raw.Substring(line.Combo.Start, line.Combo.Length).ToUpperInvariant());
            }

            foreach (JsmButton target in ButtonTargets(info.Name, chord, chordIsAlias))
            {
                ApplyButtonTarget(state, target, chord, value, line);
            }
        }

        // SL stands for LSL and RSL, SR for LSR and RSR (see JsmSideButtons). When both the chord part and the
        // name are SL or SR ("SL+SR"), each side is paired with the same side only: LSL with LSR, RSL with RSR.
        private static List<JsmButton> ButtonTargets(string name, JsmChord chord, bool chordIsAlias)
        {
            List<JsmButton> targets = new List<JsmButton>();
            if (JsmSideButtons.IsAlias(name))
            {
                targets.AddRange(JsmSideButtons.Expand(name));
                if (chordIsAlias && chord.Kind != JsmChordKind.None)
                {
                    targets.RemoveAll(target => !JsmSideButtons.SameSide(target, chord.Button));
                }
            }
            else if (JsmButtons.TryParse(name, out JsmButton button))
            {
                targets.Add(button);
            }

            return targets;
        }

        private static void ApplyButtonTarget(JsmScriptState state, JsmButton target, JsmChord chord, JsmValue value, JsmLine line)
        {
            JsmChordKind kind = chord.Kind;
            JsmButton partner = chord.Button;

            if (line.IsReset)
            {
                if (kind == JsmChordKind.None)
                {
                    ResetButton(state, target);
                }
                else
                {
                    RemoveEntry(state, target, kind, partner, alsoPartner: kind != JsmChordKind.Chord);
                }

                return;
            }

            if (kind != JsmChordKind.None && IsRawNone(line))
            {
                // processChordRemoval, processSimPressRemoval, processDiagPressRemoval: the variable that
                // was assigned goes away. A sim or diagonal partner already received "NONE" from the
                // listener and keeps it.
                if (!RemoveEntry(state, target, kind, partner, alsoPartner: false))
                {
                    state.Report(JsmDiagnosticCodes.Create(JsmDiagnosticCodes.ChordRemovalOfNothing, line.Name, null, null,
                        kind == JsmChordKind.Chord ? "chord " + partner + "," + target : "combination " + partner + (kind == JsmChordKind.Simultaneous ? "+" : "*") + target));
                }

                if (kind != JsmChordKind.Chord)
                {
                    SetEntry(state, partner, kind, target, JsmBindingValueParser.Parse("NONE").Value);
                }

                return;
            }

            JsmBindingValue binding = value == null ? null : value.Binding;
            if (binding == null || binding.IsEmpty)
            {
                return; // an empty mapping is not valid: the current one stays
            }

            // filterMapping: X_* and PS_* need a virtual controller.
            bool usesGamepad = false;
            foreach (JsmBindingItem item in binding.Items)
            {
                usesGamepad |= item.KeyKind == JsmKeyKind.Gamepad;
            }

            JsmFilterResult<bool> filtered = JsmFilters.FilterMapping(false, true, usesGamepad, true, state.VirtualController);
            if (!filtered.Accepted)
            {
                ReportFilter(state, line, filtered.Code, filtered.Message);
                return;
            }

            SetEntry(state, target, kind, partner, binding);
            if (kind == JsmChordKind.Simultaneous || kind == JsmChordKind.Diagonal)
            {
                // updateSimPressPartner, updateDiagPressPartner: the same value is stored under the partner.
                SetEntry(state, partner, kind, target, binding);
            }
        }

        private static void SetEntry(JsmScriptState state, JsmButton button, JsmChordKind kind, JsmButton partner, JsmBindingValue binding)
        {
            JsmButtonBindings bindings = state.Bindings(button);
            if (kind == JsmChordKind.None)
            {
                bindings.Base = binding;
            }
            else
            {
                bindings.TableOf(kind)[partner] = binding;
            }

            state.Occupy(JsmLineMap.ButtonSlot(button, kind, partner));
        }

        private static bool RemoveEntry(JsmScriptState state, JsmButton button, JsmChordKind kind, JsmButton partner, bool alsoPartner)
        {
            bool removed = RemoveOne(state, button, kind, partner);
            if (alsoPartner)
            {
                removed |= RemoveOne(state, partner, kind, button);
            }

            return removed;
        }

        private static bool RemoveOne(JsmScriptState state, JsmButton button, JsmChordKind kind, JsmButton partner)
        {
            JsmButtonBindings bindings = state.ButtonOrNull(button);
            if (bindings == null)
            {
                return false;
            }

            bool removed = bindings.TableOf(kind).Remove(partner);
            if (removed)
            {
                state.Vacate(JsmLineMap.ButtonSlot(button, kind, partner));
                state.DropEmpty(button);
            }

            return removed;
        }

        // JSMButton::reset: the base mapping, every chord, and the sim and diagonal tables of this button.
        // The partners' own entries for it are not touched.
        private static void ResetButton(JsmScriptState state, JsmButton button)
        {
            foreach (string slot in state.Origins.SlotsStartingWith("B|" + button + "|"))
            {
                state.Vacate(slot);
            }

            state.Buttons.Remove(button);
        }

        // ---- Macros -----------------------------------------------------------------------------

        private static void ApplyMacro(JsmCommandInfo info, JsmScriptState state, JsmLine line)
        {
            string arguments = line.Form == JsmLineForm.MacroCall && line.Value.Length > 0
                ? line.Raw.Substring(line.Value.Start, line.Value.Length)
                : string.Empty;

            switch (info.Name)
            {
                case "RESET_MAPPINGS":
                    state.ResetAll();
                    break;
                case "NO_GYRO_BUTTON":
                    // do_NO_GYRO_BUTTON resets the GYRO_ON variable, chords included.
                    state.Defaults.TryGet(JsmSettingKeys.GyroButton, out JsmValue none);
                    ResetSetting(state, JsmSettingKeys.GyroButton, none);
                    // Remembers the line, so the merge can report what it changed.
                    state.Occupy(JsmLineMap.MacroSlot(info.Name));
                    break;
                case "COUNTER_OS_MOUSE_SPEED":
                    state.RecordMacro(info.Name, arguments);
                    break;
                case "IGNORE_OS_MOUSE_SPEED":
                    // The default again: the OS mouse speed is ignored.
                    state.ForgetMacro("COUNTER_OS_MOUSE_SPEED");
                    break;
                default:
                    if (info.Support != JsmSupport.Ignored)
                    {
                        state.RecordMacro(info.Name, arguments);
                    }

                    break;
            }
        }
    }
}

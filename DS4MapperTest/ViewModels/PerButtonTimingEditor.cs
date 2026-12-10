using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.ViewModels
{
    // Keeps the lines "S,HOLD_PRESS_TIME = N" and "S,TURBO_PERIOD = N" of the JSM text in step with the Hold Press and Turbo
    // settings of a button in the Keybinds pages (JsmPerButtonTiming). They are the button's entries in the profile's mode
    // shifts, which the JSM text already writes and reads back:
    //
    //   - a button with a Hold Press has a HOLD_PRESS_TIME line holding that hold time, whatever it is;
    //   - a button with a Turbo (regular, instant or hold press) has a TURBO_PERIOD line holding the repeat time;
    //   - when the Hold Press or the Turbo is gone, so is its line.
    //
    // Only a button that can hold a mode shift can carry the line. The others (D-pad, stick directions, TOUCH, T1 to T25)
    // keep their times in the app, and Describe says so for the Keybinds page to show.
    internal static class PerButtonTimingEditor
    {
        // Why a button's times cannot be written in the JSM text, or null when they can.
        public static string NoTextForm(JoypadActionCodes ownCode)
        {
            return FindTarget(ownCode) == null
                ? "This button's hold and turbo times cannot be written in the text script: they are kept in the app only."
                : null;
        }

        private static JsmButtonTarget FindTarget(JoypadActionCodes ownCode)
        {
            if (ownCode == JoypadActionCodes.Empty) return null;
            return JsmButtonMap.Targets.FirstOrDefault(target => target.ActivationCode is JoypadActionCodes code && code == ownCode);
        }

        // Writes the button's lines from its funcs. 'action' is the button's action after the edit.
        public static void Sync(ProfileEditorTestViewModel editor, JoypadActionCodes ownCode, ButtonAction action)
        {
            if (Apply(editor?.CurrentProfile, ownCode, action))
            {
                editor.MarkProfileDirty();
            }
        }

        // The same, on a profile: true when its mode shifts changed.
        public static bool Apply(Profile profile, JoypadActionCodes ownCode, ButtonAction action)
        {
            JsmButtonTarget target = FindTarget(ownCode);
            if (target == null || profile == null || action == null) return false;

            HoldPressFunc hold = action.ActionFuncs.OfType<HoldPressFunc>().FirstOrDefault();
            int? turbo = TurboOf(action);
            string name = JsmButtons.NameOf(target.Button);
            ProfileModeShift shift = profile.ModeShifts.FirstOrDefault(item => item.Button == name);
            bool created = false;
            if (shift == null)
            {
                if (hold == null && turbo == null) return false;
                shift = new ProfileModeShift { Button = name };
                created = true;
            }

            bool changed = SetLine(shift, JsmPerButtonTiming.HoldCommand, hold?.DurationMs);
            changed |= SetLine(shift, JsmPerButtonTiming.TurboCommand, turbo);
            if (created && shift.Lines.Count > 0)
            {
                profile.ModeShifts.Add(shift);
            }
            else if (shift.Lines.Count == 0)
            {
                profile.ModeShifts.Remove(shift);
            }

            return changed || created;
        }

        private static int? TurboOf(ButtonAction action)
        {
            foreach (ActionFunc func in action.ActionFuncs)
            {
                switch (func)
                {
                    case NormalPressFunc normal when normal.TurboEnabled: return normal.TurboDurationMs;
                    case HoldPressFunc holdPress when holdPress.TurboEnabled: return holdPress.TurboDurationMs;
                    case StartPressFunc start when start.TurboEnabled: return start.TurboDurationMs;
                }
            }

            return null;
        }

        private static bool SetLine(ProfileModeShift shift, string command, int? value)
        {
            ProfileModeShiftLine line = shift.Lines.FirstOrDefault(item => item.Command == command);
            if (value == null)
            {
                return line != null && shift.Lines.Remove(line);
            }

            string text = value.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (line == null)
            {
                shift.Lines.Add(new ProfileModeShiftLine { Command = command, Value = text });
                return true;
            }

            if (line.Value == text) return false;
            line.Value = text;
            return true;
        }
    }
}

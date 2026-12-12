using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // A time for one button's own binding: "S,HOLD_PRESS_TIME = 300" and "S,TURBO_PERIOD = 40".
    //
    // JoyShockMapper has one HOLD_PRESS_TIME and one TURBO_PERIOD; a chord line of them changes the global value while
    // that button is held. The app's funcs keep a time each, so the line of a button also stands for that button's own
    // funcs: its hold, tap and double press first press limit read the hold time, its turbo funcs the turbo period. This is
    // an intended difference from JoyShockMapper (docs/jsm-compatibility.md): the value always applies to the button's own
    // press, whether or not the button is held when the press starts.
    //
    // The lines are the profile's mode shift lines (ProfileSettings["ModeShifts"]): they are written, kept and removed with
    // the rest of the mode shifts. This class reads them for the button a binding belongs to, in the model and in the text.
    public static class JsmPerButtonTiming
    {
        public const string HoldCommand = "HOLD_PRESS_TIME";
        public const string TurboCommand = "TURBO_PERIOD";

        public static bool IsTimingCommand(string command)
        {
            return string.Equals(command, HoldCommand, StringComparison.Ordinal) || string.Equals(command, TurboCommand, StringComparison.Ordinal);
        }

        // Buttons that can hold a mode shift (so that can carry the line): the others keep their time in the app only.
        public static bool CanCarryLine(JsmButtonTarget target)
        {
            return target != null && target.ActivationCode != null;
        }

        // The model's value of a button's line, or null.
        public static int? ModelValue(UniversalProfile model, JsmButtonTarget target, string command)
        {
            if (!CanCarryLine(target) || !(model?.ProfileSettings?["ModeShifts"] is JArray shifts)) return null;
            foreach (JToken shift in shifts)
            {
                string name = (string)shift?["Button"];
                if (name == null || !JsmButtonMap.ForName(name).Any(item => item.Button == target.Button)) continue;
                foreach (JToken line in shift["Lines"] as JArray ?? new JArray())
                {
                    if ((string)line?["Command"] == command && int.TryParse(((string)line["Value"])?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                    {
                        return value;
                    }
                }
            }

            return null;
        }

        // The timing a button's binding is read against in the model: the layer's, with the button's own lines.
        public static JsmTimingSettings FromModel(UniversalProfile model, JsmButtonTarget target, JsmTimingSettings layer)
        {
            int? hold = ModelValue(model, target, HoldCommand);
            int? turbo = ModelValue(model, target, TurboCommand);
            return Apply(layer, hold, turbo);
        }

        // The timing a button's binding is written with from the text: the script's, with the button's own lines.
        public static JsmTimingSettings FromText(JsmScriptState state, JsmButtonTarget target, JsmTimingSettings script)
        {
            if (!CanCarryLine(target) || state == null) return script;
            return Apply(script, TextValue(state, target.Button, HoldCommand), TextValue(state, target.Button, TurboCommand));
        }

        private static int? TextValue(JsmScriptState state, JsmButton button, string command)
        {
            return state.Settings.TryGetExplicit(command, button, out JsmValue value) && value != null
                ? (int)Math.Round(value.X, MidpointRounding.AwayFromZero)
                : (int?)null;
        }

        private static JsmTimingSettings Apply(JsmTimingSettings timing, int? hold, int? turbo)
        {
            if (hold.HasValue && hold.Value > timing.SimPressWindowMs) timing = timing.WithHoldPressTime(hold.Value);
            if (turbo.HasValue && turbo.Value > 0) timing = timing.WithTurboPeriod(turbo.Value);
            return timing;
        }
    }
}

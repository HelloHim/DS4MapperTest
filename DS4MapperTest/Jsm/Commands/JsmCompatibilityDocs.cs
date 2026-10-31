using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DS4MapperTest.Jsm.Commands
{
    // Generates docs/jsm-compatibility.md from the command table, so the page
    // cannot drift from the code (a test compares the checked in copy with this
    // text). Lines end with "\n".
    public static class JsmCompatibilityDocs
    {
        private static readonly string[] CategoryOrder =
        {
            "Gyro", "Calibration", "Sticks", "Triggers", "Timing", "Buttons", "Touchpad", "Output", "Macros", "App", "JSM-CC",
        };

        public static string Generate(JsmCommandTable table)
        {
            List<JsmCommandInfo> infos = table.All.Select(command => command.Info).ToList();
            StringBuilder text = new StringBuilder();

            text.Append("# JoyShockMapper compatibility\n");
            text.Append("\n");
            text.Append("Generated from the command table (`DS4MapperTest/Jsm/Commands`). Do not edit by hand: a test fails when this\n");
            text.Append("file differs from the table. To regenerate it, set the environment variable `JSM_UPDATE_DOCS=1` and run\n");
            text.Append("`dotnet test DS4MapperUnitTests/DS4MapperUnitTests.csproj -c \"Debug Tests\" -p:Platform=x64 --filter \"FullyQualifiedName~Docs_CompatibilityMatrix_IsUpToDate\"`.\n");
            text.Append("\n");
            text.Append("Every name JoyShockMapper (pinned in `DS4MapperUnitTests/JsmCorpus/jsm-3.6.2-commands.txt`) and JSM-CC\n");
            text.Append("(`jsm-cc-commands.txt`) accepts is listed. Status:\n");
            text.Append("\n");
            text.Append("- **Implemented**: applied to the profile.\n");
            text.Append("- **Pending**: valid JoyShockMapper that a later step of `JSM_PLAN.md` will apply. The step is shown.\n");
            text.Append("- **Preserved**: valid JoyShockMapper that the profile model cannot express yet. The line is kept untouched.\n");
            text.Append("- **Ignored**: valid JoyShockMapper that belongs to the app itself. The reason says what owns it.\n");
            text.Append("\n");

            text.Append("## Summary\n");
            text.Append("\n");
            text.Append("| Status | Commands |\n");
            text.Append("|---|---|\n");
            foreach (JsmSupport support in new[] { JsmSupport.Implemented, JsmSupport.Pending, JsmSupport.Preserved, JsmSupport.Ignored })
            {
                text.Append("| ").Append(support).Append(" | ").Append(infos.Count(info => info.Support == support)).Append(" |\n");
            }

            text.Append("| **Total** | ").Append(infos.Count).Append(" |\n");
            text.Append("\n");

            text.Append("## Known differences\n");
            text.Append("\n- Triggers: NO_SKIP_EXCLUSIVE follows JoyShockMapper's README: soft pull stays held until full pull replaces it, then returns below full. The upstream code instead releases soft after one poll. This is a deliberate difference.\n");
            text.Append("- Triggers: any negative threshold enables hair trigger. The app does not turn hair trigger off on DualSense when adaptive triggers are on, because adaptive trigger commands are not supported.\n");
            text.Append("- Triggers: text thresholds from 0 up to (but not including) 0.02 apply as 0.02, with Info JSM0404; the typed text stays unchanged. Lower non-negative UI values stay UI-only.\n");
            text.Append("- Triggers: threshold and skip delay are global in the text. Apply writes every text-readable trigger that uses the setting. Unequal UI values keep their left-first consensus for reporting, but generation omits the shared line so applying the generated text cannot change either trigger.\n");
            text.Append("- Trigger setting mode shifts are not applied yet. Adaptive trigger commands and TOUCHPAD_DUAL_STAGE_MODE are preserved without a text mapping.\n");
            text.Append("\n");
            foreach (string note in KnownDifferences)
            {
                text.Append("- ").Append(note).Append('\n');
            }

            text.Append("\n");

            IEnumerable<string> categories = CategoryOrder.Where(name => infos.Any(info => info.Category == name))
                .Concat(infos.Select(info => info.Category).Where(name => !CategoryOrder.Contains(name)).Distinct().OrderBy(name => name, StringComparer.Ordinal));
            foreach (string category in categories)
            {
                List<JsmCommandInfo> group = infos.Where(info => info.Category == category).ToList();
                text.Append("## ").Append(category).Append(" (").Append(group.Count).Append(")\n");
                text.Append("\n");
                text.Append("| Command | Kind | Status | Step or reason | Default | Unit |\n");
                text.Append("|---|---|---|---|---|---|\n");
                foreach (JsmCommandInfo info in group)
                {
                    text.Append("| `").Append(info.Name).Append("` | ")
                        .Append(info.Kind).Append(" | ")
                        .Append(info.Support).Append(" | ")
                        .Append(Cell(StepOrReason(info))).Append(" | ")
                        .Append(Cell(info.DefaultText)).Append(" | ")
                        .Append(Cell(info.Unit)).Append(" |\n");
                }

                text.Append("\n");
            }

            return text.ToString().TrimEnd('\n') + "\n";
        }

        // What an Implemented command does slightly differently in the app, measured and accepted
        // (JSM_PLAN.md, Step 12a results).
        private static readonly string[] KnownDifferences =
        {
            "Sticks: the stick commands still Pending with Step 12 are the second half of that step (12b): STICK_POWER, " +
                "the stick acceleration, the stick axis inversion, ring mode INNER, the MOUSE_RING, MOUSE_AREA, SCROLL_WHEEL, " +
                "HYBRID_AIM and virtual stick modes, and stick settings used as mode shifts.",
            "Sticks: the app's stick dead zone applies to the stick's distance from the centre, as JoyShockMapper's does. The app's " +
                "\"Split Axes\" option, which JoyShockMapper does not have, gives the horizontal and vertical directions their own " +
                "sizes and makes the dead zone an oval. The text never changes Split Axes or the two sizes; while they are in use " +
                "STICK_DEADZONE_INNER is kept but not active, and the editor says so on its line.",
            "Sticks: the app's diagonal range is set in the app only. AIM matches JoyShockMapper at 90 degrees and NO_MOUSE at " +
                "37; other values are listed in the generation report as changing the feel.",
            "FLICK, FLICK_ONLY (G20): a new flick turns from the poll in which the stick reaches the flick threshold; JoyShockMapper " +
                "turns from the next poll. The flick is the same, one poll earlier (8 ms at 125 Hz, 1 ms at 1000 Hz).",
            "FLICK, ROTATE_ONLY (G21): the smoothing of small rotations averages 64 ms of polls in the app; JoyShockMapper averages " +
                "ceil(64 / TICK_TIME) samples (22 with TICK_TIME 3) whatever the poll rate. A slow continuous sweep turns the same in " +
                "the end but can differ within a poll (one turn a second: -1, +126 and -313 counts of about 28,600 in 2 s at 125, 250 " +
                "and 1000 Hz).",
            "NO_MOUSE: the app holds two directions over a whole number of degrees (37), JoyShockMapper over 36.87; the two " +
                "directions start 0.065 degrees earlier at each of the eight edges.",
            "Buttons: toggles (^), turbo (K+), simultaneous presses (A+B) and double presses (N,N) follow JoyShockMapper's " +
                "digital button state machine. Within one input poll: a hold, and a turbo's first lift, happen when a poll sees " +
                "HOLD_PRESS_TIME rather than more than it; a tap or instant pulse lasts 40 ms rather than 41; a simultaneous pair " +
                "is decided in the poll of the second press, where JoyShockMapper (which polls L before R) can take one more poll.",
            "Buttons: JoyShockMapper lets go of a toggled key whenever any binding lets go of that key. The app does this within " +
                "one button (\"ZL = ^RMOUSE\\ RMOUSE_\" holds to aim as in JoyShockMapper); a toggle of a key another button also " +
                "uses can stay on in the app.",
            "Buttons: applied with a difference note (JSM0411) and kept in the app only: an instant press (!K\\) next to a double " +
                "or simultaneous press, an instant release press (!K/) next to a double press, a toggled press next to a " +
                "simultaneous press, and a double and a simultaneous press on the same button.",
            "Buttons: app settings with no text form stay in the app: Interruptable on (the default for bindings made in the " +
                "app) makes the regular press wait for a hold, double or simultaneous press, and text writes it off; a double " +
                "press with First Press Limit 0 (bindings made in the app); a regular press with turbo.",
            "Buttons: a simultaneous press is written as one A+B line, named by the button JoyShockMapper lists first. A pair " +
                "typed the other way round applies the same; a later change made in the app is written to a new line.",
            "Buttons: \"A+B = NONE\" removes the pair from both buttons. JoyShockMapper removes it from A but leaves B a pair " +
                "that does nothing, which still holds B's own binding back for SIM_PRESS_WINDOW.",
        };

        private static string StepOrReason(JsmCommandInfo info)
        {
            switch (info.Support)
            {
                case JsmSupport.Pending: return "Step " + info.PendingStep;
                case JsmSupport.Implemented: return string.Empty;
                default: return info.SupportReason;
            }
        }

        private static string Cell(string value)
        {
            return string.IsNullOrEmpty(value) ? string.Empty : value.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        }
    }
}

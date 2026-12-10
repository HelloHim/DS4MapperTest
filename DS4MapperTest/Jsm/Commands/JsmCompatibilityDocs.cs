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
            text.Append("- **Pending**: valid JoyShockMapper that a later version will apply.\n");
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
            text.Append("- CALIBRATE_TRIGGERS is preserved without a text mapping.\n");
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
        //.
        private static readonly string[] KnownDifferences =
        {
            "Gyro smoothing (GYRO_SMOOTH_TIME, GYRO_SMOOTH_THRESHOLD): the window is counted in the app's own polls, so the number of samples is " +
                "the smoothing time over the time since the last gyro report; JoyShockMapper divides by TICK_TIME (3 ms unless set). " +
                "The window is cleared while the gyro is off (a gyro button not held), where JoyShockMapper keeps filling it.",
            "JSM-CC gyro curves (ACCEL_CURVE NATURAL, POWER, QUADRATIC, SIGMOID, JUMP) use JSM-CC's own maths in single precision on the gyro speed past MIN_GYRO_THRESHOLD. The app's thresholds are speeds, so for QUADRATIC and JUMP, which JSM-CC measures against MAX_GYRO_THRESHOLD past the minimum, the app's Maximum Threshold is the text's MAX_GYRO_THRESHOLD plus MIN_GYRO_THRESHOLD (the curve is the same). The held-button sensitivity override cannot say a curve and uses the base sigmoid and jump numbers. ACCEL_* lines inside a mode shift are not applied.",
            "GYRO_SMOOTHING_DECAY, ONE_EURO_FILTER and DECEL_BRAKE_STRENGTH use JSM-CC's maths with the time since the last gyro report as its delta time. JSM-CC stamps the brake's speed history with the wall clock; the app sums the poll times in whole microseconds, so the same stream always gives the same brake, and the history is cleared while the gyro is off. The One Euro filter leaves the gyro as it is for a poll with no time passed, where JSM-CC would divide by zero. ONE_EURO_FILTER is kept on the gyro action; JSM-CC keeps it for all gyros until RESET_MAPPINGS. The app's own One Euro smoothing of the mouse output is a different filter and stays UI only.",
            "YAW_PLUS_ROLL is the app's horizontal Yaw plus Roll source (all of the yaw, ROLL_CONTRIBUTION percent of the roll) with pitch on the vertical axis; GYRO_AXIS_X INVERTED turns both shares round. MOUSE_X_FROM_GYRO_AXIS and MOUSE_Y_FROM_GYRO_AXIS are ignored with it, as in JSM-CC. A Yaw plus Roll source with another yaw share stays UI only.",
            "GYRO_TRACKBALL, GYRO_TRACK_X and GYRO_TRACK_Y with TRACKBALL_DECAY run on the gyro mouse after the smoothing and the cutoff, with JSM-CC's maths in single precision " +
                "and the time since the last gyro report as the delta time. The samples are cleared while the gyro is off (a gyro button not held), where JoyShockMapper keeps filling them, " +
                "so a trackball held right after the gyro comes on starts from rest. GYRO_ON, GYRO_OFF, GYRO_INV_X, GYRO_INV_Y and GYRO_INVERT as bindings override the gyro button and flip the gyro of the gyro mouse while held; the one pressed last of GYRO_ON and GYRO_OFF wins.",
            "TOUCHPAD_DUAL_STAGE_MODE runs the trigger dual stage machine on the touchpad: a touch is the soft stage (TOUCH) and a click the full stage (CAPTURE). NO_SKIP, the default, leaves both bindings as the touchpad reports them. " +
                "The skip delay is TRIGGER_SKIP_DELAY as a trigger that uses a skip mode keeps it (150 ms when none does), counted in poll time. Chords and gyro buttons that read TOUCH or CAPTURE see the physical touch and click, not the staged ones.",
            "LEFT_/RIGHT_ANGLE_TO_X, _ANGLE_TO_Y and _WIND_X use JSM-CC's maths in single precision (StickActions.JsmStickShapes), written straight to one axis of the virtual stick through that stick's UNDEADZONE and UNPOWER settings. " +
                "They are a Joystick with JoyShockMapper's virtual stick output on and a shape. The stick's dead zones are applied in double precision before the maths, so a poll where the value sits exactly at 1 can fall either side of JSM-CC's \"below 1\" remap by a float rounding. " +
                "The winding angle is kept per stick action and starts again at zero when the action is released; JSM-CC keeps it per stick.",
            "MOTION_STICK_MODE and TOUCH_STICK_MODE run the virtual stick modes: LEFT_STICK and RIGHT_STICK, the angle-to and wind modes and, for the motion stick, LEFT_STEER_X and RIGHT_STEER_X (leaning steers). " +
                "STICK_POWER is 1 for them (the two sticks have no action to keep it). The directions (MUP and the like) belong to NO_MOUSE, INNER_RING and OUTER_RING only, as in JSM-CC; a stick in another mode keeps its direction lines aside, so that a mode shift into NO_MOUSE finds them. " +
                "A touch stick whose finger is not down adds nothing to LEFT_STICK or RIGHT_STICK; JSM-CC's idle second touch stick would centre the virtual stick every poll, so one finger could never drive it. " +
                "",
            "COUNTER_OS_MOUSE_SPEED divides the gyro, AIM stick, flick stick and hybrid aim mouse motion by Windows' pointer speed " +
                "(read when the profile starts); the touchpad and the other mouse outputs are not divided, as in JoyShockMapper.",
            "STICK_ACCELERATION_RATE and STICK_ACCELERATION_CAP are the Joystick Mouse's (AIM) acceleration: while the stick is fully tilted " +
                "(past the outer dead zone) its speed multiplier grows by the rate every second up to the cap, and it goes back to 1 on the first " +
                "poll that is not fully tilted, as in JoyShockMapper. They are one setting for both sticks. The multiplier is summed in double " +
                "precision where JoyShockMapper uses single, so after 2000 polls the two differ by up to 2e-5 of the multiplier.",
            "LEFT_STICK_AXIS, RIGHT_STICK_AXIS (and the legacy STICK_AXIS_X and STICK_AXIS_Y, which set both sticks) turn the raw stick round " +
                "for every stick mode, the directions and rings included, and CONTROLLER_ORIENTATION turns it a quarter turn either way or half a " +
                "turn, before any stick mode reads it, as in JoyShockMapper. They are profile settings, not part of one stick action. " +
                "JOYCON_SIDEWAYS is FORWARD (JoyShockMapper makes it LEFT or RIGHT for one half of a Joy-Con pair, which the app does not read " +
                "separately). MOTION_STICK_AXIS and TOUCH_STICK_AXIS turn the motion stick and the touch stick.",
            "Stick rings: LRING and RRING are virtual buttons (the Left Stick Ring and Right Stick Ring inputs) the mapper presses in every " +
                "stick mode, from the stick after STICK_AXIS and CONTROLLER_ORIENTATION and after JoyShockMapper's dead zones; past 0.7 for " +
                "OUTER, inside it for INNER (LEFT_RING_MODE, RIGHT_RING_MODE; INNER_RING and OUTER_RING are NO_MOUSE that set the ring mode). " +
                "The dead zones are the stick action's own; a stick with nothing bound, and a Directional Pad's outer zone, use JoyShockMapper's " +
                "defaults (0.15 and 0.1) whatever the text says. A ring cannot be a simultaneous press partner or a gyro button.",
            "Touchpad: GRID_AND_STICK and MOUSE run for a touchpad with no action of the app's own (nothing bound, or Touchpad No Action), " +
                "with the first two touch contacts as JoyShockMapper's two touch points and SDLWrapper's 1920 x 920 touchpad. The grid buttons " +
                "(T1 to T25, GRID_SIZE) and the touch stick directions and ring (TUP, TDOWN, TLEFT, TRIGHT, TRING) are virtual buttons; the two " +
                "touch sticks share one set of them (JoyShockMapper gives each touch point its own). TOUCH_STICK_MODE runs NO_MOUSE, INNER_RING " +
                "and OUTER_RING, the virtual stick modes and the mouse modes (AIM, FLICK, FLICK_ONLY, ROTATE_ONLY, MOUSE_RING, MOUSE_AREA, HYBRID_AIM and SCROLL_WHEEL, with the " +
                "settings the sticks share; the dead zones are TOUCH_DEADZONE_INNER's; each touch point has its own stick; SCROLL_WHEEL pulses TLEFT and TRIGHT). MOUSE moves the mouse by the touchpad units times " +
                "TOUCHPAD_SENS. The touch buttons are not taken out of a chord when every finger lifts, as JoyShockMapper does.",
            "Motion stick and lean: MUP, MDOWN, MLEFT, MRIGHT, MRING, LEAN_LEFT and LEAN_RIGHT are virtual buttons from the gravity " +
                "direction (GamepadMotion's, worked out every poll while one of them is bound). MOTION_STICK_MODE runs NO_MOUSE, INNER_RING and " +
                "OUTER_RING, the virtual stick modes (see below) and the mouse modes (AIM, FLICK, FLICK_ONLY, ROTATE_ONLY, MOUSE_RING, MOUSE_AREA and HYBRID_AIM, " +
                "with the settings the sticks share; the dead zones are MOTION_DEADZONE_INNER and OUTER; SCROLL_WHEEL pulses MLEFT and MRIGHT). SET_MOTION_STICK_NEUTRAL is a console command, so the " +
                "app has it as a binding instead (Gyro Control, Set motion stick neutral), which the text cannot say; the neutral is the controller lying flat until it is used.",
            "JSM-CC buttons: LTOUCH and RTOUCH are the stick touch sensors, MISC1 to MISC6 SDL's Misc 1 to Misc 6. JSM-CC renames SDL's misc " +
                "buttons per controller (the Hori's QAM is its MISC1, SDL's Misc 2); the app keeps SDL's numbers. LMINI and RMINI (the mini " +
                "shoulder buttons) are virtual buttons the mapper presses from the inputs the controller has them on, as JSM-CC does: Misc 2 and 3 on the G7 Pro 8K (USB) and Flydigi Apex 5, " +
                "Misc 4 and 5 on the Flydigi Vader 5 Pro, Left and Right Paddle 1 on the 8BitDo Pro 3 and Ultimate 2. The same inputs stay bound under their own names, labelled with the mini name.",
            "Mode shifts: BUTTON,SETTING = value changes the setting while the button is held, and the one pressed last wins a setting two held buttons give. Every setting the Mode Shifts page lists can be shifted, a stick, trigger, motion stick, touch stick and gyro mode included; when a stick mode shift ends the stick is ignored until it is back at the centre, as in JoyShockMapper. The gyro sensitivity lines (GYRO_SENS, MIN_GYRO_SENS and the rest) are the gyro Button Sensitivity Override. Not shifted: GRID_SIZE, VIRTUAL_CONTROLLER, AUTOLOAD, JSM_DIRECTORY, SIM_PRESS_WINDOW, TICK_TIME and HIDE_MINIMIZED (JoyShockMapper does not either). The timing settings (HOLD_PRESS_TIME, DBL_PRESS_WINDOW, TURBO_PERIOD) can be shifted too: a button changes to the shifted timing when its current press is over, so a press under way is never cut off. A stick shifted into NO_MOUSE has the direction bindings the profile already gave that stick, and none otherwise.",
            "Adaptive triggers: ADAPTIVE_TRIGGER, LEFT_ and RIGHT_TRIGGER_EFFECT and the offsets and ranges send DualSense trigger effects " +
                "through SDL as JoyShockMapper's SDLWrapper does (only the two trigger effects in the packet, so rumble and lights are left " +
                "alone), when they change rather than every poll. ON follows the trigger mode from the app's dual stage stages, NO_FULL's " +
                "soft press and X_LT and X_RT, its force growing by TICK_TIME's default of 3 ms each poll. A profile of the app's own has " +
                "adaptive triggers off and its text says ADAPTIVE_TRIGGER = OFF; JoyShockMapper text without that line turns them on. " +
                "CALIBRATE_TRIGGERS (a console walkthrough) is kept in the text only; the Calibrate triggers button on the Triggers tab of the Keybinds page runs the same steps (DualSense) and sets the trigger offsets and ranges.",
            "SCROLL_WHEEL is the app's Circular stick mode with Output set to Pulses: the stick's angle after the inner dead zone is added up, " +
                "and every SCROLL_SENS degrees one pulse presses the counter-clockwise (LLEFT, RLEFT) or clockwise (LRIGHT, RRIGHT) binding for " +
                "40 ms, at most one pulse per release, as JoyShockMapper's ScrollAxis does; the second SCROLL_SENS value is not used by sticks, as " +
                "in JoyShockMapper. A Circular in the app's ticks stays UI only, and a SCROLL_WHEEL line replaces it, asking first. LUP and LDOWN " +
                "do nothing in this mode. Chords and simultaneous presses on the scroll directions are not supported yet. The pulse is timed on " +
                "the mapper's poll clock where JoyShockMapper reads the wall clock.",
            "HYBRID_AIM is the app's Hybrid Aim with Speed Units set to Mouse counts: STICK_SENS and MOUSELIKE_FACTOR are JoyShockMapper's raw " +
                "mouse counts, with no calibration, as in JoyShockMapper. A Hybrid Aim in calibrated degrees (the app's own units) stays UI only, and " +
                "a HYBRID_AIM line replaces it, asking first. The algorithm is JoyShockMapper's step for step, including its quirks: radial() is 0 " +
                "when the stick is exactly on an axis, and the return dead zone factor is not clamped (it is negative, reversing the output, below " +
                "RETURN_DEADZONE_ANGLE). The edge push and smoothing history, which JoyShockMapper keeps for the life of the stick, is cleared " +
                "when the action is released (a layer, mode or profile change). STICK_POWER applies to AIM (Joystick Mouse) and HYBRID_AIM; " +
                "values above 10 apply as 10.",
            "MOUSE_AREA is the app's Mouse Area stick mode (not its Absolute Mouse, which places the cursor in a box). JoyShockMapper keeps one " +
                "fraction-of-a-pixel remainder for all of its mouse movement; the app keeps one per Mouse Area stick, so a pixel can land one poll " +
                "earlier or later when another source moves the mouse at the same time.",
            "MOUSE_RING (not yet approved by the owner): JoyShockMapper bb69784 works the ring's vertical centre out from SCREEN_RESOLUTION_X " +
                "(JoyShock.cpp line 1129), which puts the ring below the middle of a wide screen; the app uses SCREEN_RESOLUTION_Y, the centre of " +
                "the screen its README describes. The position is sent as a fraction of the primary monitor, as JoyShockMapper's setMouseNorm does; " +
                "the app truncates to the absolute mouse grid where JoyShockMapper rounds (at most one grid step, under a pixel). While a ring places " +
                "the cursor, the gyro mouse, Joystick Mouse (AIM) and flick stick are ignored for that poll, as JoyShockMapper's lockMouse does.",
            "Virtual controller: VIRTUAL_CONTROLLER = XBOX or DS4 selects (and turns on) the Xbox 360 or DualShock 4 virtual controller; NONE turns " +
                "the output off and keeps the type; DEFAULT is NONE. The app also makes a DualSense Edge and a Switch Pro Controller 2, which the " +
                "text cannot name: chosen in the app they take effect at once, the text's VIRTUAL_CONTROLLER line stays as written with a warning " +
                "(JSM0413) naming the controller the profile outputs as, and only an explicit Apply (or an automatic one whose VIRTUAL_CONTROLLER " +
                "line changed) selects the text's controller again. Text with no VIRTUAL_CONTROLLER line never changes such a choice, and " +
                "generated text never names those controllers. While the document has its (overridden) VIRTUAL_CONTROLLER line, X_ and PS_ " +
                "bindings, D-pad and trigger outputs included, are written back from the UI and owned by the text as for Xbox; without that " +
                "line they stay the app's, since JoyShockMapper rejects them without one.",
            "Virtual controller: X_ and PS_ outputs are logical controls (X_B is the east face button: B, Circle, or A on a Switch Pro " +
                "Controller 2), so they reach the controller the profile outputs as. A control the controller lacks reaches nothing and is " +
                "reported (JSM0414): the touchpad (TOUCHPAD_MODE = PS_TOUCHPAD, PS_PAD_CLICK) on Xbox 360 and Switch Pro Controller 2, the motion " +
                "sensors (GYRO_OUTPUT = PS_MOTION) on Xbox 360. Apply says so when the virtual controller could not be started.",
            "Virtual sticks: LEFT_STICK and RIGHT_STICK (either physical stick to either virtual stick), GYRO_OUTPUT = LEFT_STICK or " +
                "RIGHT_STICK and FLICK_STICK_OUTPUT use JoyShockMapper's virtual stick output (processGyroStick): the stick, after " +
                "STICK_DEADZONE_INNER/OUTER, as JoyShockMapper passes it (the previous poll's vector over this poll's length), and the gyro and " +
                "flick speeds add as turn speeds through VIRTUAL_STICK_CALIBRATION, then LEFT_/RIGHT_STICK_UNDEADZONE_INNER, _OUTER, _UNPOWER and " +
                "_VIRTUAL_SCALE shape the result. With no live range left the virtual stick keeps its last value, as in JoyShockMapper, until " +
                "its source stops. With both physical sticks on one virtual stick the right stick's result is what it shows, as in " +
                "JoyShockMapper. Differences: the app works in double precision; a flick stick and a physical stick on the same virtual " +
                "stick add up, where JoyShockMapper's later write wins; a flick's sweep is divided by the poll's real time where JoyShockMapper " +
                "assumes TICK_TIME.",
            "Virtual sticks: the app's Joystick with \"JoyShockMapper Output\" on and none of its own shaping (anti dead zone, curves, " +
                "square stick, max output, vertical scale, rotation, inversion) is LEFT_STICK or RIGHT_STICK. The app's gyro Joystick shapes " +
                "each axis on its own and has no exact JoyShockMapper form; text that states gyro settings replaces it with JoyShockMapper's " +
                "gyro after asking. The gyro mouse's \"Gyro Output\" is GYRO_OUTPUT and the flick stick's \"Flick Output\" FLICK_STICK_OUTPUT.",
            "Motion passthrough: GYRO_OUTPUT = PS_MOTION passes the controller's motion sensors to the virtual controller whatever the gyro " +
                "buttons say, and moves no mouse, as in JoyShockMapper; it reaches a DualShock 4, DualSense Edge or Switch Pro Controller 2, in " +
                "VIIPER's units for the DualShock 4 and DualSense Edge (the Switch Pro Controller 2 takes raw values whose scale VIIPER does not " +
                "define: not verified). The app's Gyro Passthrough action with no gyro buttons reads as PS_MOTION. Other gyro output sends no " +
                "sensor data; the gyro mouse's app-only \"Also Pass Motion\" option sends it as well (not written to the text).",
            "Touchpad passthrough: TOUCHPAD_MODE = PS_TOUCHPAD sends the touchpad's first two contacts to the virtual controller's touchpad. " +
                "Each finger keeps its slot while it stays down (JoyShockMapper sends contact 0 and 1 as they are), a lifted finger is sent once " +
                "as lifted, and a profile, layer or mode change without the passthrough lifts every contact. The touchpad click stays a binding " +
                "(PS_PAD_CLICK). GRID_AND_STICK and MOUSE are JoyShockMapper's touchpad (see Touchpad).",
            "RUMBLE: the app's vibration option. The game's rumble on the virtual controller (Xbox 360, DualShock 4, DualSense Edge, Switch " +
                "Pro Controller 2) is relayed to the physical controller through SDL; a controller SDL reports without rumble motors, and the " +
                "Steam Controller's own backend (trackpad haptics, no motors), cannot rumble, and the Other page says why.",
            "Text layout: an Apply, a save and a generated text lay the script out as JSM_custom_curve's editor does (JsmccLayout, a port of " +
                "JSM_GUI's configSerializer.ts): RESET_MAPPINGS, TELEMETRY_ENABLED = ON and TELEMETRY_PORT = 8974 first in every text, then each " +
                "line under its fixed heading, whatever order it was typed in. The two TELEMETRY lines do nothing in the app. A comment on a line " +
                "of its own is not kept (as there); a comment after a value is. The one difference is VIRTUAL_CONTROLLER, which JSM_custom_curve " +
                "files under Custom after the bindings, where JoyShockMapper refuses the gamepad outputs that need it; it has its own heading " +
                "first. A text that would say something else once its lines moved, or that does not run, keeps its order and gets only the " +
                "required lines it lacks.",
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
            "Buttons: toggles (^), simultaneous presses (A+B) and double presses (N,N) follow JoyShockMapper's " +
                "digital button state machine. Within one input poll: a hold happens when a poll sees " +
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
            "INTENDED DIFFERENCE, turbo (K+, ^K+, !K+): JoyShockMapper waits HOLD_PRESS_TIME after the press and then lifts the key for 40 ms every " +
                "TURBO_PERIOD. The app starts at the press and TURBO_PERIOD is the length of each phase: the key is down for TURBO_PERIOD ms, up for " +
                "TURBO_PERIOD ms, and so on, and it goes up the moment the button is released, in either phase. K+ is the app's regular press with " +
                "turbo, !K+ its Start/Instant Press with turbo (each period begins with a 40 ms tap, then the key stays up), and a chord can carry K+ " +
                "(\"-,S = SPACE+\"). ^K+ does not latch, as in JoyShockMapper (it flips the key on every turbo tick while the button is held): the " +
                "toggle is only kept in the spelling and nothing is left held after the release. A Hold Press with turbo (the app's own, which starts " +
                "after the hold) has no text form any more; it stays in the app.",
            "Buttons: !K_ is the Hold Press with Instant Tap: after HOLD_PRESS_TIME the key gets one 40 ms tap instead of being held. A toggled " +
                "!K_ has no JoyShockMapper spelling and stays in the app. The Instant Tap switch is on the Hold Press settings of the Shared " +
                "Keybinds page and of the D-pad, stick and trigger Keybinds pages.",
            "Defaults: a Hold Press made in the editor starts at HOLD_PRESS_TIME 150 ms and a turbo at TURBO_PERIOD 80 ms (the loader's default of a saved " +
                "profile that left the hold time out stays 450 ms, so existing profiles keep their hold time). A Start/Instant Press lasts 40 ms.",
            "INTENDED DIFFERENCE, per-button times: JoyShockMapper has one HOLD_PRESS_TIME and one TURBO_PERIOD and a chord line of them changes the " +
                "global value while that button is held. The app keeps a time on each button's own funcs, so \"S,HOLD_PRESS_TIME = 300\" and " +
                "\"S,TURBO_PERIOD = 40\" also set the hold time and the turbo time of S's own binding, and they apply to S's own press whether or not " +
                "S was held when the press began. The lines go directly below the binding, and on a bind that is itself chorded (\"R,S = SPACE+\") the " +
                "chord button's line (\"R,TURBO_PERIOD = 40\") is the time. Holding S does not change any other button's timing: a line of a button " +
                "whose own binding uses that time is its own time only, and the mode shift engine skips it (a line of a button whose binding does " +
                "not use the time is still JoyShockMapper's mode shift). The Keybinds page writes a button's line whenever its Hold Press or Turbo is " +
                "on (150 and 80 by default) and removes it when it is off; deleting the line in the text puts the button back on the global time. " +
                "Buttons that cannot hold a mode shift (the D-pad, the stick directions and rings, TOUCH, MIC and T1 to T25) have no line: their " +
                "times stay in the app and the page says so. Only the Shared Keybinds page (face buttons, bumpers, stick clicks, Back, Start, Home) " +
                "writes the line from the UI today; on the D-pad, stick and trigger pages a time typed in the text is applied but a time set in the " +
                "UI is not written to the text. A hold time must be above SIM_PRESS_WINDOW.",
            "Buttons: -K (Release only) sends only a key up for each of its keys when its button is pressed and clears every toggle of those keys, " +
                "on any button, as JoyShockMapper's release action does. It never presses, and a key another button still holds goes up and stays " +
                "up until something presses it again. It is its own binding on the Keybinds pages (\"Release only\") and is not the release press " +
                "(\"/\"), which fires when the button is released. A \"-\" is the release modifier only in front of a key name: \"-,S\" is the Back " +
                "button as a chord. It cannot be combined with an event other than the start press.",
            "Not supported yet (valid JoyShockMapper that is reported and not applied): a diagonal press (A*B), the tap, hold, " +
                "instant and turbo items of a chord, a double press and a simultaneous press, more than one chord on a button, chords started by the " +
                "D-pad, a stick direction, TOUCH, MIC, T1 to T25 or a ring, includes and OnReset.txt, and a different set of held-button gyro " +
                "sensitivity values for each of two buttons.",
        };

        private static string StepOrReason(JsmCommandInfo info)
        {
            switch (info.Support)
            {
                case JsmSupport.Pending: return "Planned";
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

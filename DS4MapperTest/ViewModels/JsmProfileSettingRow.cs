using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;

namespace DS4MapperTest.ViewModels
{
    // One profile wide JoyShockMapper setting of the Profile (a property of it) as a row of the settings card: a number, a switch or
    // one of a few named values. The row reads and writes the property by name, so a setting is one line in JsmProfileSettingRow.All.
    public sealed class JsmProfileSettingRow : INotifyPropertyChanged
    {
        public enum RowKind
        {
            Number,
            Toggle,
            Choice,
        }

        private readonly Func<Profile> profile;
        private readonly PropertyInfo property;
        private readonly Action changed;

        public string Command { get; }

        // The Profile property the row reads and writes.
        public string PropertyName => property.Name;
        public string Title { get; }
        public string Help { get; }
        public RowKind Kind { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double Increment { get; }
        public IReadOnlyList<string> Choices { get; }

        public bool IsNumber => Kind == RowKind.Number;
        public bool IsToggle => Kind == RowKind.Toggle;
        public bool IsChoice => Kind == RowKind.Choice;

        public event PropertyChangedEventHandler PropertyChanged;

        private JsmProfileSettingRow(Func<Profile> profile, Action changed, string propertyName, string command, string title, string help,
            RowKind kind, double min, double max, double increment)
        {
            this.profile = profile;
            this.changed = changed;
            property = typeof(Profile).GetProperty(propertyName) ?? throw new ArgumentException("No Profile property " + propertyName);
            Command = command;
            Title = title;
            Help = help;
            Kind = kind;
            Minimum = min;
            Maximum = max;
            Increment = increment;
            if (kind == RowKind.Choice) Choices = Enum.GetNames(property.PropertyType);
        }

        public double NumberValue
        {
            get => Convert.ToDouble(property.GetValue(profile()), System.Globalization.CultureInfo.InvariantCulture);
            set
            {
                if (!double.IsFinite(value)) return;
                double clamped = Math.Clamp(value, Minimum, Maximum);
                if (clamped == NumberValue) return;
                property.SetValue(profile(), Convert.ChangeType(clamped, property.PropertyType, System.Globalization.CultureInfo.InvariantCulture));
                Changed(nameof(NumberValue));
            }
        }

        public bool BoolValue
        {
            get => (bool)property.GetValue(profile());
            set
            {
                if (value == BoolValue) return;
                property.SetValue(profile(), value);
                Changed(nameof(BoolValue));
            }
        }

        public string ChoiceValue
        {
            get => property.GetValue(profile()).ToString();
            set
            {
                if (value == null || value == ChoiceValue || !Enum.TryParse(property.PropertyType, value, out object parsed)) return;
                property.SetValue(profile(), parsed);
                Changed(nameof(ChoiceValue));
            }
        }

        // The profile was replaced (another profile loaded): every value may have changed.
        public void Refresh()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        }

        private void Changed(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            changed();
        }

        private static JsmProfileSettingRow Number(Func<Profile> p, Action c, string property, string command, string title, string help, double min, double max, double step)
            => new JsmProfileSettingRow(p, c, property, command, title, help, RowKind.Number, min, max, step);

        private static JsmProfileSettingRow Toggle(Func<Profile> p, Action c, string property, string command, string title, string help)
            => new JsmProfileSettingRow(p, c, property, command, title, help, RowKind.Toggle, 0, 0, 0);

        private static JsmProfileSettingRow Choice(Func<Profile> p, Action c, string property, string command, string title, string help)
            => new JsmProfileSettingRow(p, c, property, command, title, help, RowKind.Choice, 0, 0, 0);

        // Every profile wide JoyShockMapper setting the app runs that has no other page, in the order of the card.
        public static List<JsmProfileSettingRow> All(Func<Profile> p, Action c)
        {
            return new List<JsmProfileSettingRow>
            {
                Toggle(p, c, nameof(Profile.CounterOsMouseSpeed), "COUNTER_OS_MOUSE_SPEED", "Counter the OS mouse speed", "Divides the gyro and stick mouse motion by Windows' pointer speed, so the pointer speed setting does not change how far the gyro turns."),
                Choice(p, c, nameof(Profile.ControllerOrientation), "CONTROLLER_ORIENTATION", "Controller orientation", "How the controller is held: the sticks, the motion stick and the touch stick are turned to match."),

                Toggle(p, c, nameof(Profile.LeftStickInvertX), "LEFT_STICK_AXIS", "Left stick: invert X", "Turns the left stick's horizontal axis round, in every stick mode."),
                Toggle(p, c, nameof(Profile.LeftStickInvertY), "LEFT_STICK_AXIS", "Left stick: invert Y", "Turns the left stick's vertical axis round, in every stick mode."),
                Toggle(p, c, nameof(Profile.RightStickInvertX), "RIGHT_STICK_AXIS", "Right stick: invert X", "Turns the right stick's horizontal axis round, in every stick mode."),
                Toggle(p, c, nameof(Profile.RightStickInvertY), "RIGHT_STICK_AXIS", "Right stick: invert Y", "Turns the right stick's vertical axis round, in every stick mode."),
                Choice(p, c, nameof(Profile.LeftStickRingMode), "LEFT_RING_MODE", "Left stick ring", "Where the left stick ring button (LRING) is pressed: the inner or the outer ring."),
                Choice(p, c, nameof(Profile.RightStickRingMode), "RIGHT_RING_MODE", "Right stick ring", "Where the right stick ring button (RRING) is pressed: the inner or the outer ring."),

                Number(p, c, nameof(Profile.AngleToAxisDeadZoneInner), "ANGLE_TO_AXIS_DEADZONE_INNER", "Angle to axis: inner angle", "Degrees around the neutral direction that the angle-to-axis stick modes ignore.", 0, 90, 1),
                Number(p, c, nameof(Profile.AngleToAxisDeadZoneOuter), "ANGLE_TO_AXIS_DEADZONE_OUTER", "Angle to axis: outer angle", "Degrees from the end of the range that count as the end, so pointing roughly sideways gives the full axis.", 0, 90, 1),
                Number(p, c, nameof(Profile.WindStickRange), "WIND_STICK_RANGE", "Wind stick: range", "Degrees the stick has to be wound to cover the output from minimum to maximum.", 1, 100000, 10),
                Number(p, c, nameof(Profile.WindStickPower), "WIND_STICK_POWER", "Wind stick: power", "Power curve of the wind stick modes: more or less sensitivity near the neutral position.", 0, 20, 0.1),
                Number(p, c, nameof(Profile.UnwindRate), "UNWIND_RATE", "Wind stick: unwind rate", "Degrees a second that a wind stick unwinds by itself while the stick is not engaged.", 0, 100000, 10),

                Choice(p, c, nameof(Profile.TouchpadMode), "TOUCHPAD_MODE", "Touchpad mode", "What the touchpad does when it has no action of its own: a grid with touch sticks, or a mouse."),
                Choice(p, c, nameof(Profile.TouchpadDualStageMode), "TOUCHPAD_DUAL_STAGE_MODE", "Touchpad touch and click", "How the touch (soft) and click (full) bindings of the touchpad work together, like a two stage trigger."),
                Number(p, c, nameof(Profile.TouchGridSizeX), "GRID_SIZE", "Touch grid: columns", "Columns of the touch grid (T1 to T25); columns times rows is 1 to 25.", 1, 25, 1),
                Number(p, c, nameof(Profile.TouchGridSizeY), "GRID_SIZE", "Touch grid: rows", "Rows of the touch grid (T1 to T25); columns times rows is 1 to 25.", 1, 25, 1),
                Number(p, c, nameof(Profile.TouchpadSensX), "TOUCHPAD_SENS", "Touchpad mouse: horizontal speed", "Speed of the touchpad as a mouse, horizontally.", 0, 100, 0.1),
                Number(p, c, nameof(Profile.TouchpadSensY), "TOUCHPAD_SENS", "Touchpad mouse: vertical speed", "Speed of the touchpad as a mouse, vertically.", 0, 100, 0.1),
                Choice(p, c, nameof(Profile.TouchStickMode), "TOUCH_STICK_MODE", "Touch stick mode", "What a finger dragged on the touchpad does as a stick: its directions, a virtual stick or a mouse mode (Aim, Flick and so on, with the speed settings the sticks share)."),
                Choice(p, c, nameof(Profile.TouchRingMode), "TOUCH_RING_MODE", "Touch stick ring", "Where the touch stick ring button (TRING) is pressed."),
                Toggle(p, c, nameof(Profile.TouchStickInvertX), "TOUCH_STICK_AXIS", "Touch stick: invert X", "Turns the touch stick's horizontal axis round."),
                Toggle(p, c, nameof(Profile.TouchStickInvertY), "TOUCH_STICK_AXIS", "Touch stick: invert Y", "Turns the touch stick's vertical axis round."),
                Number(p, c, nameof(Profile.TouchStickRadius), "TOUCH_STICK_RADIUS", "Touch stick radius", "Touchpad pixels from where the finger landed to the stick's edge. A very large value makes it a swipe gesture.", 1, 100000, 10),
                Number(p, c, nameof(Profile.TouchDeadZoneInner), "TOUCH_DEADZONE_INNER", "Touch stick dead zone", "Radius of the circle in which the touch stick sends nothing.", 0, 1, 0.05),

                Choice(p, c, nameof(Profile.MotionStickMode), "MOTION_STICK_MODE", "Motion stick mode", "What tilting the controller does as a stick: its directions, a virtual stick, steering by leaning or a mouse mode (Aim, Flick and so on, with the speed settings the sticks share)."),
                Choice(p, c, nameof(Profile.MotionRingMode), "MOTION_RING_MODE", "Motion stick ring", "Where the motion stick ring button (MRING) is pressed."),
                Toggle(p, c, nameof(Profile.MotionStickInvertX), "MOTION_STICK_AXIS", "Motion stick: invert X", "Turns the motion stick's horizontal axis round."),
                Toggle(p, c, nameof(Profile.MotionStickInvertY), "MOTION_STICK_AXIS", "Motion stick: invert Y", "Turns the motion stick's vertical axis round."),
                Number(p, c, nameof(Profile.MotionDeadZoneInner), "MOTION_DEADZONE_INNER", "Motion stick inner dead zone", "Degrees of tilt from flat that the motion stick ignores.", 0, 180, 1),
                Number(p, c, nameof(Profile.MotionDeadZoneOuter), "MOTION_DEADZONE_OUTER", "Motion stick outer dead zone", "Degrees from fully tilted that count as fully tilted.", 0, 180, 1),
                Number(p, c, nameof(Profile.LeanThreshold), "LEAN_THRESHOLD", "Lean threshold", "Degrees of sideways lean before the lean buttons are pressed.", 0, 90, 1),

                Toggle(p, c, nameof(Profile.AdaptiveTrigger), "ADAPTIVE_TRIGGER", "DualSense adaptive triggers", "Lets the triggers resist like the trigger mode says (a profile written as JoyShockMapper text turns this on)."),
                Number(p, c, nameof(Profile.LeftTriggerOffset), "LEFT_TRIGGER_OFFSET", "Left trigger offset", "Where the left trigger's resistance starts, in trigger units (0 to 255).", 0, 255, 1),
                Number(p, c, nameof(Profile.LeftTriggerRange), "LEFT_TRIGGER_RANGE", "Left trigger range", "How far the left trigger's resistance travels, in trigger units (0 to 255).", 0, 255, 1),
                Number(p, c, nameof(Profile.RightTriggerOffset), "RIGHT_TRIGGER_OFFSET", "Right trigger offset", "Where the right trigger's resistance starts, in trigger units (0 to 255).", 0, 255, 1),
                Number(p, c, nameof(Profile.RightTriggerRange), "RIGHT_TRIGGER_RANGE", "Right trigger range", "How far the right trigger's resistance travels, in trigger units (0 to 255).", 0, 255, 1),
            };
        }
    }
}

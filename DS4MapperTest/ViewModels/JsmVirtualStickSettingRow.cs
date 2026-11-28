using DS4MapperTest.StickActions;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;

namespace DS4MapperTest.ViewModels
{
    // One number of the stick action behind a mouse mode of the motion stick or the touch stick (its speed, its flick time and so on), as a row
    // next to the profile wide settings. JoyShockMapper keeps one value of each of these for every stick (STICK_SENS and the rest), so a value
    // that differs from the left and right sticks' is kept in the profile but cannot be written as JoyShockMapper text.
    public sealed class JsmVirtualStickSettingRow : INotifyPropertyChanged
    {
        private readonly StickMapAction action;
        private readonly PropertyInfo property;
        private readonly Action changed;

        public string Command { get; }
        public string Title { get; }
        public string Help { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double Increment { get; }

        public event PropertyChangedEventHandler PropertyChanged;

        private JsmVirtualStickSettingRow(StickMapAction action, Action changed, string propertyName, string stick, string command, string title, string help,
            double min, double max, double increment)
        {
            this.action = action;
            this.changed = changed;
            property = action.GetType().GetProperty(propertyName) ?? throw new ArgumentException("No property " + propertyName);
            Command = command;
            Title = stick + ": " + title;
            Help = help;
            Minimum = min;
            Maximum = max;
            Increment = increment;
        }

        public double NumberValue
        {
            get => Convert.ToDouble(property.GetValue(action), CultureInfo.InvariantCulture);
            set
            {
                if (!double.IsFinite(value)) return;
                double clamped = Math.Clamp(value, Minimum, Maximum);
                if (clamped == NumberValue) return;
                property.SetValue(action, clamped);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NumberValue)));
                changed();
            }
        }

        // The rows of the action a mouse mode runs; none for any other action.
        public static List<JsmVirtualStickSettingRow> For(StickMapAction action, string stick, Action changed)
        {
            List<JsmVirtualStickSettingRow> rows = new List<JsmVirtualStickSettingRow>();
            if (action == null) return rows;
            void Add(string property, string command, string title, string help, double min, double max, double step) =>
                rows.Add(new JsmVirtualStickSettingRow(action, changed, property, stick, command, title, help, min, max, step));
            const string Shared = " JoyShockMapper keeps one value for every stick: a different one here is kept in the profile but cannot be written as JoyShockMapper text.";
            switch (action)
            {
                case StickMouse _:
                    Add("DegreesPerSecond", "STICK_SENS", "Speed", "Degrees a second the stick turns the view when pushed fully." + Shared, 0, 7200, 10);
                    Add("VerticalScale", "STICK_SENS", "Vertical scale", "Vertical speed as a share of the horizontal speed (the second STICK_SENS value)." + Shared, 0, 10, 0.1);
                    Add("StickPower", "STICK_POWER", "Power", "Shape of the response: 1 is linear, 2 quadratic, 0.5 square root." + Shared, 0, 20, 0.1);
                    break;
                case StickHybridAim _:
                    Add("DegreesPerSecond", "STICK_SENS", "Speed", "Speed of the stick aiming part, in the mouse counts the text uses." + Shared, 0, 7200, 10);
                    Add("VerticalScale", "STICK_SENS", "Vertical scale", "Vertical speed as a share of the horizontal speed." + Shared, 0, 10, 0.1);
                    Add("MouselikeFactor", "MOUSELIKE_FACTOR", "Mouse like factor", "How strongly the outer ring of the stick behaves like a mouse." + Shared, 0, 1000, 1);
                    Add("StickPower", "STICK_POWER", "Power", "Shape of the response: 1 is linear, 2 quadratic, 0.5 square root." + Shared, 0, 20, 0.1);
                    break;
                case StickFlickStick _:
                    Add("FlickTime", "FLICK_TIME", "Flick time", "Seconds a flick takes to turn the view to where the stick points." + Shared, 0, 5, 0.01);
                    Add("FlickTimeExponent", "FLICK_TIME_EXPONENT", "Flick time exponent", "Makes small flicks quicker (above 1) or slower (below 1) than large ones." + Shared, 0, 10, 0.1);
                    break;
                case StickCircular _:
                    Add("DegreesPerPulse", "SCROLL_SENS", "Degrees per pulse", "Degrees to turn the stick for one scroll pulse. A larger value is less sensitive." + Shared, 1, 3600, 1);
                    break;
                case StickMouseRing _:
                case StickMouseArea _:
                    Add("RadiusPixels", "MOUSE_RING_RADIUS", "Radius", "Radius in pixels of the circle the mouse is placed on." + Shared, 1, 10000, 10);
                    break;
            }

            return rows;
        }
    }
}

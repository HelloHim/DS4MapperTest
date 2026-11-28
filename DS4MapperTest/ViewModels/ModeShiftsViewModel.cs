using DS4MapperTest.Common;
using DS4MapperTest.Jsm.ModeShifts;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Jsm.Projection;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

namespace DS4MapperTest.ViewModels
{
    // One setting a mode shift changes, as a row: the setting's name and an editor for its value. The value is kept as the text writes it
    // ("500 400"), which is what the profile stores and what the JoyShockMapper text editor reads and writes.
    public sealed class ModeShiftLineViewModel : INotifyPropertyChanged
    {
        private readonly ProfileModeShiftLine line;
        private readonly JsmModeShiftSetting setting;
        private readonly Action changed;

        public event PropertyChangedEventHandler PropertyChanged;

        public string Command => setting.Command;
        public string Title => setting.Title;
        public string Group => setting.Group;
        public double Minimum => setting.Minimum;
        public double Maximum => setting.Maximum;
        public double Increment => setting.Step;
        public IReadOnlyList<string> Choices => setting.Choices;
        public IReadOnlyList<string> AxisChoices { get; } = new[] { "STANDARD", "INVERTED" };

        public bool IsNumber => setting.Kind == JsmModeShiftKind.Number;
        public bool IsPair => setting.Kind == JsmModeShiftKind.NumberPair;
        public bool IsChoice => setting.Kind == JsmModeShiftKind.Choice;
        public bool IsAxisPair => setting.Kind == JsmModeShiftKind.AxisPair;
        public bool IsText => setting.Kind == JsmModeShiftKind.Text;
        public string Help => setting.Help;

        public ICommand RemoveCommand { get; }

        public ModeShiftLineViewModel(ProfileModeShiftLine line, JsmModeShiftSetting setting, Action changed, Action<ModeShiftLineViewModel> remove)
        {
            this.line = line;
            this.setting = setting;
            this.changed = changed;
            RemoveCommand = new BasicActionCommand(_ => remove(this));
        }

        private string[] Parts => (line.Value ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        private double PartAsNumber(int index, double fallback)
        {
            string[] parts = Parts;
            if (parts.Length == 0) return fallback;
            string part = index < parts.Length ? parts[index] : parts[0];
            return double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : fallback;
        }

        private double DefaultNumber(int index)
        {
            string[] parts = (setting.DefaultText ?? "0").Split(' ');
            return double.TryParse(index < parts.Length ? parts[index] : parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : 0.0;
        }

        // One number, or the first of a pair.
        public double NumberValue
        {
            get => PartAsNumber(0, DefaultNumber(0));
            set
            {
                if (!double.IsFinite(value)) return;
                double clamped = Math.Clamp(value, Minimum, Maximum);
                // While the two numbers are the same (one number in the text), the second follows the first.
                if (IsPair) SetValue(Pair(clamped, PairSecond == NumberValue ? clamped : PairSecond));
                else SetValue(JsmModeShiftSettings.Format(clamped));
                Raise(nameof(NumberValue));
            }
        }

        // The second number of a pair (the vertical one); the same as the first when the text gives one.
        public double PairSecond
        {
            get => PartAsNumber(1, NumberValue);
            set
            {
                if (!double.IsFinite(value)) return;
                SetValue(Pair(NumberValue, Math.Clamp(value, Minimum, Maximum)));
                Raise(nameof(PairSecond));
            }
        }

        private static string Pair(double x, double y) =>
            x == y ? JsmModeShiftSettings.Format(x) : JsmModeShiftSettings.Format(x) + " " + JsmModeShiftSettings.Format(y);

        public string ChoiceValue
        {
            get => string.IsNullOrWhiteSpace(line.Value) ? setting.DefaultText : line.Value;
            set
            {
                if (string.IsNullOrEmpty(value) || value == line.Value) return;
                SetValue(value);
                Raise(nameof(ChoiceValue));
            }
        }

        // A value written as text (a gyro button, a trigger effect): kept only when the JoyShockMapper text editor would accept it.
        public string TextValue
        {
            get => line.Value;
            set
            {
                if (value == null || value.Trim() == line.Value || JsmModeShiftSettings.Parse(setting.Command, value.Trim()) == null)
                {
                    Raise(nameof(TextValue));
                    return;
                }

                SetValue(value.Trim());
                Raise(nameof(TextValue));
            }
        }

        public string AxisX
        {
            get => Parts.Length > 0 ? Parts[0] : "STANDARD";
            set { SetValue(value + " " + AxisY); Raise(nameof(AxisX)); }
        }

        public string AxisY
        {
            get => Parts.Length > 1 ? Parts[1] : "STANDARD";
            set { SetValue(AxisX + " " + value); Raise(nameof(AxisY)); }
        }

        private void SetValue(string text)
        {
            if (JsmModeShiftSettings.Parse(setting.Command, text) == null) return;
            line.Value = text;
            changed();
        }

        private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    // One mode shift: the button and the settings it changes while it is held.
    public sealed class ModeShiftViewModel : INotifyPropertyChanged
    {
        private readonly ProfileModeShift shift;
        private readonly Action changed;
        private readonly Action<ModeShiftViewModel> remove;
        private readonly Func<string, bool> isTaken;

        public event PropertyChangedEventHandler PropertyChanged;

        public ObservableCollection<ModeShiftLineViewModel> Lines { get; } = new ObservableCollection<ModeShiftLineViewModel>();
        public IReadOnlyList<string> ButtonChoices => ModeShiftsViewModel.ButtonNames;
        public ICommand RemoveCommand { get; }
        public ICommand AddSettingCommand { get; }

        // The settings this shift does not change yet, for the "Add setting" list.
        public System.ComponentModel.ICollectionView AvailableSettings
        {
            get
            {
                System.Windows.Data.ListCollectionView view = new System.Windows.Data.ListCollectionView(
                    JsmModeShiftSettings.All.Where(setting => shift.Lines.All(line => line.Command != setting.Command)).ToList());
                view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(JsmModeShiftSetting.Group)));
                return view;
            }
        }

        public bool HasAvailableSettings => JsmModeShiftSettings.All.Any(setting => shift.Lines.All(line => line.Command != setting.Command));
        public bool HasNoLines => Lines.Count == 0;

        public ModeShiftViewModel(ProfileModeShift shift, Action changed, Action<ModeShiftViewModel> remove, Func<string, bool> isTaken)
        {
            this.isTaken = isTaken;
            this.shift = shift;
            this.changed = changed;
            this.remove = remove;
            RemoveCommand = new BasicActionCommand(_ => remove(this));
            AddSettingCommand = new BasicActionCommand(parameter => AddSetting(parameter as JsmModeShiftSetting));
            foreach (ProfileModeShiftLine line in shift.Lines)
            {
                JsmModeShiftSetting setting = JsmModeShiftSettings.Find(line.Command);
                if (setting != null) Lines.Add(NewLine(line, setting));
            }
        }

        public string Button
        {
            get => shift.Button;
            set
            {
                if (string.IsNullOrEmpty(value) || value == shift.Button || isTaken(value)) return;
                shift.Button = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Button)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Heading)));
                changed();
            }
        }

        public string Heading => "While " + shift.Button + " is held";

        private ModeShiftLineViewModel NewLine(ProfileModeShiftLine line, JsmModeShiftSetting setting) =>
            new ModeShiftLineViewModel(line, setting, changed, RemoveLine);

        private void AddSetting(JsmModeShiftSetting setting)
        {
            if (setting == null || shift.Lines.Any(line => line.Command == setting.Command)) return;
            ProfileModeShiftLine line = new ProfileModeShiftLine { Command = setting.Command, Value = setting.DefaultText };
            shift.Lines.Add(line);
            Lines.Add(NewLine(line, setting));
            RaiseLists();
            changed();
        }

        private void RemoveLine(ModeShiftLineViewModel row)
        {
            ProfileModeShiftLine line = shift.Lines.FirstOrDefault(item => item.Command == row.Command);
            if (line != null) shift.Lines.Remove(line);
            Lines.Remove(row);
            RaiseLists();
            changed();
        }

        private void RaiseLists()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AvailableSettings)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasAvailableSettings)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoLines)));
        }
    }

    // The Mode Shifts page: the profile's mode shifts, one card each, to add to, change and remove.
    public sealed class ModeShiftsViewModel : INotifyPropertyChanged
    {
        private readonly Func<Profile> profile;
        private readonly Action changed;

        // The buttons that can hold a mode shift, by JoyShockMapper's name.
        public static IReadOnlyList<string> ButtonNames { get; } = JsmChordProjection.ChordButtons.Select(target => target.Name).ToArray();

        public event PropertyChangedEventHandler PropertyChanged;

        public ObservableCollection<ModeShiftViewModel> Shifts { get; } = new ObservableCollection<ModeShiftViewModel>();
        public ICommand AddShiftCommand { get; }
        public bool HasNoShifts => Shifts.Count == 0;

        public ModeShiftsViewModel(Func<Profile> profile, Action changed)
        {
            this.profile = profile;
            this.changed = changed;
            AddShiftCommand = new BasicActionCommand(parameter => AddShift(parameter as string));
            foreach (ProfileModeShift shift in profile().ModeShifts) Shifts.Add(new ModeShiftViewModel(shift, changed, RemoveShift, IsButtonTaken));
        }

        private bool IsButtonTaken(string button) => profile().ModeShifts.Any(shift => shift.Button == button);

        // A button for the next shift: the first one no shift has.
        public string NextButton => ButtonNames.FirstOrDefault(name => profile().ModeShifts.All(shift => shift.Button != name)) ?? ButtonNames[0];

        private void AddShift(string button)
        {
            ProfileModeShift shift = new ProfileModeShift { Button = string.IsNullOrEmpty(button) ? NextButton : button };
            profile().ModeShifts.Add(shift);
            Shifts.Add(new ModeShiftViewModel(shift, changed, RemoveShift, IsButtonTaken));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoShifts)));
            changed();
        }

        private void RemoveShift(ModeShiftViewModel row)
        {
            int index = Shifts.IndexOf(row);
            if (index < 0) return;
            profile().ModeShifts.RemoveAt(index);
            Shifts.RemoveAt(index);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoShifts)));
            changed();
        }
    }
}

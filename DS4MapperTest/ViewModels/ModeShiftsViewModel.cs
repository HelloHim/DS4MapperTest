using DS4MapperTest.Common;
using DS4MapperTest.Jsm.ModeShifts;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.ViewModels.GyroActionPropViewModels;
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


    // One button of the picker of a mode shift: a chip that is on while the shift's settings apply to the button being held.
    public sealed class ModeShiftButtonChip : INotifyPropertyChanged
    {
        private readonly ModeShiftViewModel card;
        private bool selected;
        private bool available = true;

        public event PropertyChangedEventHandler PropertyChanged;

        // The name the profile keeps for the button.
        public string Name { get; }
        public string DisplayString { get; }

        public ModeShiftButtonChip(ModeShiftViewModel card, string name, string displayString)
        {
            this.card = card;
            Name = name;
            DisplayString = displayString;
        }

        public bool Enabled
        {
            get => selected;
            set
            {
                if (selected == value || (value && !available)) return;
                selected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled)));
                card.ChipChanged(this);
            }
        }

        // False while another mode shift has the button: a button holds one mode shift.
        public bool IsAvailable
        {
            get => available || selected;
            internal set
            {
                if (available == value) return;
                available = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsAvailable)));
            }
        }

        internal void Set(bool value)
        {
            if (selected == value) return;
            selected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled)));
        }
    }

    // One mode shift as a card: the buttons that hold it and the settings that change while one of them is held. The profile keeps one
    // entry per button (a line of the text is written for one button), all with the same settings; the card edits them together. The gyro
    // sensitivity is the gyro's own held button override, so it has a panel here and is not a line.
    public sealed class ModeShiftViewModel : INotifyPropertyChanged
    {
        // The entry of the "Add a setting" list that adds the gyro sensitivity; it is not a line of the card.
        internal static readonly JsmModeShiftSetting GyroSensitivityEntry = new JsmModeShiftSetting("GYRO_SENS", "Gyro sensitivity", "Gyro sensitivity",
            "The gyro sensitivity while the button is held.", JsmModeShiftKind.Number, null, 0, 100, 0.1, "1");

        private readonly ModeShiftsViewModel page;
        private readonly Action changed;
        private readonly List<ProfileModeShift> members = new List<ProfileModeShift>();
        private readonly List<ProfileModeShiftLine> template = new List<ProfileModeShiftLine>();
        private bool persistsEmpty;
        private bool gyroSensitivity;

        public event PropertyChangedEventHandler PropertyChanged;

        public ObservableCollection<ModeShiftLineViewModel> Lines { get; } = new ObservableCollection<ModeShiftLineViewModel>();
        public ObservableCollection<ModeShiftButtonChip> Chips { get; } = new ObservableCollection<ModeShiftButtonChip>();
        public ICommand RemoveCommand { get; }
        public ICommand AddSettingCommand { get; }
        public ICommand RemoveGyroSensitivityCommand { get; }

        internal IReadOnlyList<ProfileModeShift> Members => members;

        public ModeShiftViewModel(ModeShiftsViewModel page, IEnumerable<ProfileModeShift> shifts, bool gyroSensitivity, bool persistsEmpty, Action changed)
        {
            this.page = page;
            this.changed = changed;
            this.gyroSensitivity = gyroSensitivity;
            this.persistsEmpty = persistsEmpty;
            RemoveCommand = new BasicActionCommand(_ => page.RemoveCard(this));
            AddSettingCommand = new BasicActionCommand(parameter => AddSetting(parameter as JsmModeShiftSetting));
            RemoveGyroSensitivityCommand = new BasicActionCommand(_ => SetGyroSensitivity(false));
            members.AddRange(shifts);
            if (members.Count > 0)
            {
                foreach (ProfileModeShiftLine line in members[0].Lines) template.Add(line.Clone());
            }

            foreach (ProfileModeShiftLine line in template)
            {
                JsmModeShiftSetting setting = JsmModeShiftSettings.Find(line.Command);
                if (setting != null) Lines.Add(NewLine(line, setting));
            }

            foreach ((string name, string display) in page.ChipButtons)
            {
                ModeShiftButtonChip chip = new ModeShiftButtonChip(this, name, display);
                chip.Set(members.Any(member => member.Button == name));
                Chips.Add(chip);
            }

            // A profile can hold a button the picker does not list (another controller's): it stays a chip of its own.
            foreach (ProfileModeShift member in members.Where(member => Chips.All(chip => chip.Name != member.Button)).ToList())
            {
                ModeShiftButtonChip chip = new ModeShiftButtonChip(this, member.Button, member.Button);
                chip.Set(true);
                Chips.Add(chip);
            }
        }

        public bool HasNoLines => Lines.Count == 0 && !gyroSensitivity;
        public bool HasGyroSensitivity => gyroSensitivity;
        public bool HasButtons => members.Count > 0;
        public bool HasNoButtons => members.Count == 0;
        public GyroMouseActionPropViewModel GyroPanel => gyroSensitivity ? page.GyroPanel : null;
        public bool GyroPanelMissing => gyroSensitivity && page.GyroPanel == null;

        // The settings this shift does not change yet, for the "Add a setting" list: the gyro sensitivity first.
        public System.ComponentModel.ICollectionView AvailableSettings
        {
            get
            {
                List<JsmModeShiftSetting> list = new List<JsmModeShiftSetting>();
                if (page.GyroAvailable && !gyroSensitivity) list.Add(GyroSensitivityEntry);
                list.AddRange(JsmModeShiftSettings.All.Where(setting => template.All(line => line.Command != setting.Command)));
                System.Windows.Data.ListCollectionView view = new System.Windows.Data.ListCollectionView(list);
                view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(JsmModeShiftSetting.Group)));
                return view;
            }
        }

        public bool HasAvailableSettings => (page.GyroAvailable && !gyroSensitivity) || JsmModeShiftSettings.All.Any(setting => template.All(line => line.Command != setting.Command));

        private ModeShiftLineViewModel NewLine(ProfileModeShiftLine line, JsmModeShiftSetting setting) =>
            new ModeShiftLineViewModel(line, setting, LinesChanged, RemoveLine);

        internal bool Holds(string button) => members.Any(member => member.Button == button);

        // A chip was switched: the button gets (or loses) its entry with the card's settings.
        internal void ChipChanged(ModeShiftButtonChip chip)
        {
            if (chip.Enabled)
            {
                ProfileModeShift member = new ProfileModeShift { Button = chip.Name };
                foreach (ProfileModeShiftLine line in template) member.Lines.Add(line.Clone());
                members.Add(member);
                persistsEmpty = true;
                if (gyroSensitivity) page.SetGyroButton(chip.Name, true);
            }
            else
            {
                ProfileModeShift member = members.FirstOrDefault(item => item.Button == chip.Name);
                if (member != null)
                {
                    members.Remove(member);
                    page.Detach(member);
                }

                if (gyroSensitivity) page.SetGyroButton(chip.Name, false);
            }

            Apply();
            page.ButtonsChanged();
            Raise(nameof(HasButtons));
            Raise(nameof(HasNoButtons));
            changed();
        }

        // The buttons other cards have are not on offer here.
        internal void RefreshAvailability()
        {
            foreach (ModeShiftButtonChip chip in Chips) chip.IsAvailable = !page.IsHeldByAnother(this, chip.Name);
        }

        // The members hold copies of the card's settings; an entry is in the profile while it says something (or the user made it).
        private void Apply()
        {
            foreach (ProfileModeShift member in members)
            {
                member.Lines.Clear();
                foreach (ProfileModeShiftLine line in template) member.Lines.Add(line.Clone());
                if (template.Count > 0 || persistsEmpty) page.Attach(member);
                else page.Detach(member);
            }
        }

        private void LinesChanged()
        {
            Apply();
            changed();
        }

        private void AddSetting(JsmModeShiftSetting setting)
        {
            if (setting == null) return;
            if (ReferenceEquals(setting, GyroSensitivityEntry))
            {
                SetGyroSensitivity(true);
                return;
            }

            if (template.Any(line => line.Command == setting.Command)) return;
            ProfileModeShiftLine line = new ProfileModeShiftLine { Command = setting.Command, Value = setting.DefaultText };
            template.Add(line);
            Lines.Add(NewLine(line, setting));
            RaiseLists();
            LinesChanged();
        }

        private void SetGyroSensitivity(bool on)
        {
            if (gyroSensitivity == on) return;
            gyroSensitivity = on;
            foreach (ProfileModeShift member in members) page.SetGyroButton(member.Button, on);
            RaiseLists();
            Raise(nameof(HasGyroSensitivity));
            Raise(nameof(GyroPanel));
            Raise(nameof(GyroPanelMissing));
            changed();
        }

        private void RemoveLine(ModeShiftLineViewModel row)
        {
            ProfileModeShiftLine line = template.FirstOrDefault(item => item.Command == row.Command);
            if (line != null) template.Remove(line);
            Lines.Remove(row);
            RaiseLists();
            LinesChanged();
        }

        // The gyro can change underneath the card (another gyro mode): the panel follows.
        internal void RefreshGyro()
        {
            Raise(nameof(GyroPanel));
            Raise(nameof(GyroPanelMissing));
            RaiseLists();
        }

        // The card is gone: its buttons stop holding a shift.
        internal void Dispose()
        {
            foreach (ProfileModeShift member in members) page.Detach(member);
            if (gyroSensitivity) foreach (ProfileModeShift member in members) page.SetGyroButton(member.Button, false);
            members.Clear();
        }

        private void RaiseLists()
        {
            Raise(nameof(AvailableSettings));
            Raise(nameof(HasAvailableSettings));
            Raise(nameof(HasNoLines));
        }

        private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    // The Mode Shifts page: the profile's mode shifts, one card each, to add to, change and remove.
    public sealed class ModeShiftsViewModel : INotifyPropertyChanged
    {
        private readonly Func<Profile> profile;
        private readonly Action changed;
        private readonly Func<GyroMouseActionPropViewModel> gyro;
        private readonly Func<JoypadActionCodes, string> displayName;

        // The buttons that can hold a mode shift, by the name the profile keeps.
        public static IReadOnlyList<string> ButtonNames { get; } = JsmChordProjection.ChordButtons.Select(target => target.Name).ToArray();

        public event PropertyChangedEventHandler PropertyChanged;

        public ObservableCollection<ModeShiftViewModel> Shifts { get; } = new ObservableCollection<ModeShiftViewModel>();
        public ICommand AddShiftCommand { get; }
        public bool HasNoShifts => Shifts.Count == 0;

        // The buttons of the picker, as (the profile's name, the name to show), the controller's own names when it has them.
        public IReadOnlyList<(string Name, string Display)> ChipButtons { get; }

        // 'gyro' gives the gyro mouse's settings view model (null without a gyro mouse); 'displayName' the controller's name of a button
        // (null for a button it does not have).
        public ModeShiftsViewModel(Func<Profile> profile, Action changed, Func<GyroMouseActionPropViewModel> gyro = null,
            Func<JoypadActionCodes, string> displayName = null)
        {
            this.profile = profile;
            this.changed = changed;
            this.gyro = gyro ?? (() => null);
            this.displayName = displayName ?? (_ => null);
            AddShiftCommand = new BasicActionCommand(parameter => AddShift());

            List<(string, string)> chips = new List<(string, string)>();
            HashSet<uint> codes = new HashSet<uint>();
            foreach (JsmButtonTarget target in JsmChordProjection.ChordButtons)
            {
                string shown = this.displayName(target.ActivationCode.Value);
                if (displayName != null && shown == null) continue;
                if (!codes.Add((uint)target.ActivationCode.Value)) continue;
                chips.Add((target.Name, shown ?? target.Name));
            }

            ChipButtons = chips;
            Build();
        }

        private void Build()
        {
            Shifts.Clear();
            HashSet<string> gyroButtons = new HashSet<string>(GyroButtons(), StringComparer.Ordinal);
            List<(ProfileModeShift Shift, bool Gyro, bool InProfile)> all = profile().ModeShifts
                .Select(shift => (shift, gyroButtons.Contains(shift.Button), true)).ToList();
            foreach (string button in gyroButtons.Where(button => profile().ModeShifts.All(shift => shift.Button != button)))
            {
                all.Add((new ProfileModeShift { Button = button }, true, false));
            }

            // Buttons with the same settings (and the same gyro sensitivity) are one card.
            foreach (IGrouping<string, (ProfileModeShift Shift, bool Gyro, bool InProfile)> group in
                all.GroupBy(item => item.Gyro + "|" + string.Join(";", item.Shift.Lines.Select(line => line.Command + "=" + line.Value))))
            {
                Shifts.Add(new ModeShiftViewModel(this, group.Select(item => item.Shift), group.First().Gyro, group.Any(item => item.InProfile), changed));
            }

            foreach (ModeShiftViewModel card in Shifts) card.RefreshAvailability();
        }

        // ---- the gyro sensitivity ---------------------------------------------------------------------

        public GyroMouseActionPropViewModel GyroPanel => gyro();
        public bool GyroAvailable => gyro() != null;

        private IEnumerable<string> GyroButtons()
        {
            GyroButtonSensitivityOverrideViewModel sensitivity = gyro()?.ButtonSensitivityOverride;
            if (sensitivity == null || !sensitivity.Enabled) yield break;
            foreach (GyroTriggerButtonItem item in sensitivity.ButtonItems.Where(item => item.Enabled))
            {
                JsmButtonTarget target = JsmChordProjection.ChordButtons.FirstOrDefault(button => button.ActivationCode == item.Code);
                if (target != null) yield return target.Name;
            }
        }

        // The gyro's own override holds the buttons: a button with the gyro sensitivity in its card is one of them.
        internal void SetGyroButton(string button, bool on)
        {
            GyroButtonSensitivityOverrideViewModel sensitivity = gyro()?.ButtonSensitivityOverride;
            JsmButtonTarget target = JsmChordProjection.ChordButtons.FirstOrDefault(item => item.Name == button);
            if (sensitivity == null || target == null) return;
            GyroTriggerButtonItem item = sensitivity.ButtonItems.FirstOrDefault(candidate => candidate.Code == target.ActivationCode);
            if (item == null) return;
            if (on) sensitivity.Enabled = true;
            item.Enabled = on;
            if (!sensitivity.ButtonItems.Any(candidate => candidate.Enabled)) sensitivity.Enabled = false;
        }

        // The gyro action or the profile changed underneath the page: the cards are made again.
        public void Refresh()
        {
            Build();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoShifts)));
        }

        // ---- the cards --------------------------------------------------------------------------------

        internal void Attach(ProfileModeShift member)
        {
            if (!profile().ModeShifts.Contains(member)) profile().ModeShifts.Add(member);
        }

        internal void Detach(ProfileModeShift member) => profile().ModeShifts.Remove(member);

        internal bool IsHeldByAnother(ModeShiftViewModel card, string button) => Shifts.Any(other => !ReferenceEquals(other, card) && other.Holds(button));

        internal void ButtonsChanged()
        {
            foreach (ModeShiftViewModel card in Shifts) card.RefreshAvailability();
        }

        private void AddShift()
        {
            // A card with the first button no card has.
            string button = ChipButtons.Select(item => item.Name).FirstOrDefault(name => Shifts.All(card => !card.Holds(name)));
            ProfileModeShift shift = new ProfileModeShift { Button = button ?? ChipButtons[0].Name };
            profile().ModeShifts.Add(shift);
            Shifts.Add(new ModeShiftViewModel(this, new[] { shift }, false, true, changed));
            ButtonsChanged();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoShifts)));
            changed();
        }

        internal void RemoveCard(ModeShiftViewModel card)
        {
            if (!Shifts.Remove(card)) return;
            card.Dispose();
            ButtonsChanged();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoShifts)));
            changed();
        }
    }
}

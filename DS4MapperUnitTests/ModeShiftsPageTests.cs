using DS4MapperTest;
using DS4MapperTest.Jsm.ModeShifts;
using DS4MapperTest.GyroActions;
using DS4MapperTest.ViewModels;
using DS4MapperTest.ViewModels.GyroActionPropViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;

namespace DS4MapperUnitTests
{
    // The Mode Shifts page: its view models edit the profile's mode shifts, and its card shows the right editor for every kind of setting.
    [TestClass]
    public class ModeShiftsPageTests
    {
        [TestMethod]
        public void AddingAShiftAndASetting_PutsThemInTheProfile()
        {
            Profile profile = new Profile();
            int changes = 0;
            ModeShiftsViewModel page = new ModeShiftsViewModel(() => profile, () => changes++);
            Assert.IsTrue(page.HasNoShifts);
            page.AddShiftCommand.Execute(null);
            Assert.AreEqual(1, profile.ModeShifts.Count);
            Assert.IsFalse(page.HasNoShifts);

            ModeShiftViewModel shift = page.Shifts[0];
            shift.AddSettingCommand.Execute(JsmModeShiftSettings.Find("STICK_SENS"));
            Assert.AreEqual("STICK_SENS", profile.ModeShifts[0].Lines[0].Command);
            Assert.AreEqual("360", profile.ModeShifts[0].Lines[0].Value, "starts at JoyShockMapper's default");
            Assert.IsFalse(shift.AvailableSettings.Cast<JsmModeShiftSetting>().Any(setting => setting.Command == "STICK_SENS"), "a setting is added once");

            ModeShiftLineViewModel line = shift.Lines[0];
            line.NumberValue = 720;
            Assert.AreEqual("720", profile.ModeShifts[0].Lines[0].Value);
            line.PairSecond = 360;
            Assert.AreEqual("720 360", profile.ModeShifts[0].Lines[0].Value);
            line.PairSecond = 720;
            Assert.AreEqual("720", profile.ModeShifts[0].Lines[0].Value, "two equal numbers are written as one");
            Assert.IsTrue(changes >= 4);

            line.RemoveCommand.Execute(null);
            Assert.AreEqual(0, profile.ModeShifts[0].Lines.Count);
            shift.RemoveCommand.Execute(null);
            Assert.AreEqual(0, profile.ModeShifts.Count);
        }

        [TestMethod]
        public void TheButtons_ArePickedAsChips_AndNoButtonHoldsTwoShifts()
        {
            Profile profile = new Profile();
            ModeShiftsViewModel page = new ModeShiftsViewModel(() => profile, () => { });
            page.AddShiftCommand.Execute(null);
            page.AddShiftCommand.Execute(null);
            string first = profile.ModeShifts[0].Button;
            Assert.AreNotEqual(first, profile.ModeShifts[1].Button);

            ModeShiftButtonChip taken = page.Shifts[1].Chips.First(chip => chip.Name == first);
            Assert.IsFalse(taken.IsAvailable, "another shift has the button");
            taken.Enabled = true;
            Assert.IsFalse(page.Shifts[1].Holds(first));

            // A second button is one more entry with the same settings, and the card edits them together.
            page.Shifts[1].AddSettingCommand.Execute(JsmModeShiftSettings.Find("STICK_SENS"));
            ModeShiftButtonChip l3 = page.Shifts[1].Chips.First(chip => chip.Name == "L3");
            l3.Enabled = true;
            Assert.AreEqual(3, profile.ModeShifts.Count);
            Assert.AreEqual("L3", profile.ModeShifts[2].Button);
            Assert.AreEqual("STICK_SENS", profile.ModeShifts[2].Lines.Single().Command);
            page.Shifts[1].Lines[0].NumberValue = 720;
            Assert.IsTrue(profile.ModeShifts.Skip(1).All(shift => shift.Lines.Single().Value == "720"));
            Assert.IsFalse(page.Shifts[0].Chips.First(chip => chip.Name == "L3").IsAvailable);

            l3.Enabled = false;
            Assert.AreEqual(2, profile.ModeShifts.Count);
            Assert.IsTrue(page.Shifts[0].Chips.First(chip => chip.Name == "L3").IsAvailable);
        }

        [TestMethod]
        public void ShiftsWithTheSameSettings_AreOneCard_WhenThePageOpens()
        {
            Profile profile = new Profile();
            foreach (string button in new[] { "L3", "R3", "ZR" })
            {
                ProfileModeShift shift = new ProfileModeShift { Button = button };
                shift.Lines.Add(new ProfileModeShiftLine { Command = button == "ZR" ? "STICK_POWER" : "STICK_SENS", Value = "2" });
                profile.ModeShifts.Add(shift);
            }

            ModeShiftsViewModel page = new ModeShiftsViewModel(() => profile, () => { });
            Assert.AreEqual(2, page.Shifts.Count);
            Assert.IsTrue(page.Shifts[0].Holds("L3") && page.Shifts[0].Holds("R3"));
            Assert.IsTrue(page.Shifts[1].Holds("ZR"));
        }

        // The gyro sensitivity is the first thing the list adds; the gyro's own held button override keeps the buttons of the card.
        [TestMethod]
        public void TheGyroSensitivity_IsFirstInTheList_AndTheGyroKeepsTheCardsButtons()
        {
            WpfStaRunner.Run(TheGyroSensitivityCheck);
        }

        private static void TheGyroSensitivityCheck()
        {
            Profile profile = new Profile();
            TestMapper mapper = new TestMapper(profile);
            GyroMouseActionPropViewModel gyro = new GyroMouseActionPropViewModel(mapper, new GyroMouse());
            Func<DS4MapperTest.MapperUtil.JoypadActionCodes, string> names = code => mapper.ActionTriggerItems.FirstOrDefault(item => item.Code == code)?.DisplayName;
            ModeShiftsViewModel page = new ModeShiftsViewModel(() => profile, () => { }, () => gyro, names);
            page.AddShiftCommand.Execute(null);
            ModeShiftViewModel card = page.Shifts[0];

            JsmModeShiftSetting first = card.AvailableSettings.Cast<JsmModeShiftSetting>().First();
            Assert.AreEqual("Gyro sensitivity", first.Title);
            card.AddSettingCommand.Execute(first);
            Assert.IsTrue(card.HasGyroSensitivity);
            Assert.IsFalse(card.AvailableSettings.Cast<JsmModeShiftSetting>().Any(setting => setting.Title == "Gyro sensitivity"));
            Assert.IsTrue(gyro.ButtonSensitivityOverride.Enabled);
            Assert.AreEqual(1, gyro.ButtonSensitivityOverride.ButtonItems.Count(item => item.Enabled));
            Assert.AreSame(gyro, card.GyroPanel);

            ModeShiftsViewModel reopened = new ModeShiftsViewModel(() => profile, () => { }, () => gyro, names);
            Assert.AreEqual(1, reopened.Shifts.Count);
            Assert.IsTrue(reopened.Shifts[0].HasGyroSensitivity, "the page opens with the gyro sensitivity of the override");

            card.Chips.First(chip => !chip.Enabled && chip.IsAvailable).Enabled = true;
            Assert.AreEqual(2, gyro.ButtonSensitivityOverride.ButtonItems.Count(item => item.Enabled));
            Assert.IsTrue(gyro.ButtonSensitivityOverride.HasSeveralButtons);

            card.RemoveGyroSensitivityCommand.Execute(null);
            Assert.IsFalse(gyro.ButtonSensitivityOverride.Enabled);
            Assert.AreEqual(0, gyro.ButtonSensitivityOverride.ButtonItems.Count(item => item.Enabled));
        }

        [TestMethod]
        public void EverySettingKind_WritesAValueTheTextAccepts()
        {
            Profile profile = new Profile();
            ModeShiftsViewModel page = new ModeShiftsViewModel(() => profile, () => { });
            page.AddShiftCommand.Execute(null);
            ModeShiftViewModel shift = page.Shifts[0];
            foreach (JsmModeShiftSetting setting in JsmModeShiftSettings.All) shift.AddSettingCommand.Execute(setting);
            Assert.AreEqual(JsmModeShiftSettings.All.Count, shift.Lines.Count);
            foreach (ModeShiftLineViewModel line in shift.Lines)
            {
                ProfileModeShiftLine Stored() => profile.ModeShifts[0].Lines.Single(item => item.Command == line.Command);
                ProfileModeShiftLine stored = Stored();
                Assert.IsNotNull(JsmModeShiftSettings.Parse(line.Command, stored.Value), line.Command + " = " + stored.Value);
                if (line.IsChoice)
                {
                    line.ChoiceValue = line.Choices.Last();
                    Assert.IsNotNull(JsmModeShiftSettings.Parse(line.Command, Stored().Value), line.Command + " = " + Stored().Value);
                }
                else if (line.IsAxisPair)
                {
                    line.AxisX = "INVERTED";
                    Assert.AreEqual("INVERTED STANDARD", Stored().Value);
                }
            }
        }

        [TestMethod]
        public void ThePageCard_ShowsTheRightEditorForEveryKind()
        {
            WpfStaRunner.Run(() =>
            {
                MainWindow window = new MainWindow();
                UIElement content = (UIElement)window.Content;
                window.Content = null;
                using (HwndSource host = new HwndSource(new HwndSourceParameters("modeShiftTest") { Width = 1100, Height = 720, WindowStyle = 0x00800000 }) { RootVisual = content })
                {
                    ItemsControl shifts = Find(content, "ModeShifts.Shifts");
                    Assert.IsNotNull(shifts, "the page lists the mode shifts");
                    Profile profile = new Profile();
                    ModeShiftsViewModel page = new ModeShiftsViewModel(() => profile, () => { });
                    page.AddShiftCommand.Execute(null);
                    foreach (JsmModeShiftSetting setting in JsmModeShiftSettings.All) page.Shifts[0].AddSettingCommand.Execute(setting);

                    ContentPresenter presenter = new ContentPresenter { Content = page.Shifts[0], ContentTemplate = shifts.ItemTemplate };
                    StackPanel panel = new StackPanel();
                    panel.Children.Add(presenter);
                    using (HwndSource rowHost = new HwndSource(new HwndSourceParameters("modeShiftRows") { Width = 1100, Height = 20000, WindowStyle = 0x00800000 }) { RootVisual = panel })
                    {
                        panel.Measure(new Size(1100, 20000));
                        panel.Arrange(new Rect(0, 0, 1100, 20000));
                        panel.UpdateLayout();

                        List<ItemsControl> lists = new List<ItemsControl>();
                        CollectItems(presenter, lists);
                        ItemsControl lines = lists.First(items => BindingOperations.GetBinding(items, ItemsControl.ItemsSourceProperty)?.Path?.Path == "Lines");
                        Assert.AreEqual(page.Shifts[0].Lines.Count, lines.Items.Count);
                        for (int i = 0; i < lines.Items.Count; i++)
                        {
                            ModeShiftLineViewModel line = (ModeShiftLineViewModel)lines.Items[i];
                            ContentPresenter container = (ContentPresenter)lines.ItemContainerGenerator.ContainerFromIndex(i);
                            Assert.IsNotNull(container, line.Command);
                            List<Control> controls = new List<Control>();
                            Collect(container, controls);
                            int numbers = controls.Count(c => c.GetType().Name == "NumericUpDown" && IsShown(c));
                            int combos = controls.Count(c => c is ComboBox && IsShown(c));
                            if (line.IsNumber) Assert.AreEqual(1, numbers, line.Command);
                            if (line.IsPair) Assert.AreEqual(2, numbers, line.Command);
                            if (line.IsChoice) Assert.AreEqual(1, combos, line.Command);
                            if (line.IsAxisPair) Assert.AreEqual(2, combos, line.Command);
                            if (line.IsChoice || line.IsAxisPair) Assert.AreEqual(0, numbers, line.Command);
                            if (line.IsNumber || line.IsPair) Assert.AreEqual(0, combos, line.Command);
                            int boxes = controls.Count(c => c is TextBox && IsShown(c) && !InsideNumeric(c));
                            if (line.IsText) Assert.AreEqual((1, 0, 0), (boxes, numbers, combos), line.Command);
                            else Assert.AreEqual(0, boxes, line.Command);
                        }
                    }
                }
            });
        }

        private static bool InsideNumeric(DependencyObject control)
        {
            for (DependencyObject current = VisualTreeHelper.GetParent(control); current != null; current = VisualTreeHelper.GetParent(current))
            {
                if (current.GetType().Name == "NumericUpDown") return true;
            }

            return false;
        }

        // A control is shown when it and every parent up to the host are visible.
        private static bool IsShown(DependencyObject control)
        {
            for (DependencyObject current = control; current != null; current = VisualTreeHelper.GetParent(current))
            {
                if (current is UIElement element && element.Visibility != Visibility.Visible) return false;
            }

            return true;
        }

        private static ItemsControl Find(DependencyObject root, string path)
        {
            if (root is ItemsControl items && BindingOperations.GetBinding(items, ItemsControl.ItemsSourceProperty)?.Path?.Path == path) return items;
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is DependencyObject dependency && Find(dependency, path) is ItemsControl found) return found;
            }

            return null;
        }

        private static void Collect(DependencyObject root, List<Control> controls)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is Control control) controls.Add(control);
                Collect(child, controls);
            }
        }

        private static void CollectItems(DependencyObject root, List<ItemsControl> lists)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is ItemsControl items) lists.Add(items);
                CollectItems(child, lists);
            }
        }
    }
}

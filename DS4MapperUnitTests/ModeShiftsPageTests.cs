using DS4MapperTest;
using DS4MapperTest.Jsm.ModeShifts;
using DS4MapperTest.ViewModels;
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
        public void TheButton_CannotBeOneAnotherShiftHas()
        {
            Profile profile = new Profile();
            ModeShiftsViewModel page = new ModeShiftsViewModel(() => profile, () => { });
            page.AddShiftCommand.Execute(null);
            page.AddShiftCommand.Execute(null);
            Assert.AreNotEqual(profile.ModeShifts[0].Button, profile.ModeShifts[1].Button);
            string first = profile.ModeShifts[0].Button;
            page.Shifts[1].Button = first;
            Assert.AreNotEqual(first, profile.ModeShifts[1].Button);
            page.Shifts[1].Button = "L3";
            Assert.AreEqual("L3", profile.ModeShifts[1].Button);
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
                ProfileModeShiftLine stored = profile.ModeShifts[0].Lines.Single(item => item.Command == line.Command);
                Assert.IsNotNull(JsmModeShiftSettings.Parse(line.Command, stored.Value), line.Command + " = " + stored.Value);
                if (line.IsChoice)
                {
                    line.ChoiceValue = line.Choices.Last();
                    Assert.IsNotNull(JsmModeShiftSettings.Parse(line.Command, stored.Value), line.Command + " = " + stored.Value);
                }
                else if (line.IsAxisPair)
                {
                    line.AxisX = "INVERTED";
                    Assert.AreEqual("INVERTED STANDARD", stored.Value);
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

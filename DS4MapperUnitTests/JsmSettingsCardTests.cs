using DS4MapperTest;
using DS4MapperTest.StickActions;
using DS4MapperTest.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace DS4MapperUnitTests
{
    // The JoyShockMapper settings sit on the page each belongs to, drawn by one control (JsmSettingRowsControl) whose row template has to work
    // for a number, a switch and a choice; and the Sticks page takes the stick settings (JSM_custom_curve's pages are the model).
    [TestClass]
    public class JsmSettingsCardTests
    {
        [TestMethod]
        public void TheRows_BuildAControlForEverySetting_WithTheRightControl()
        {
            int rowCount = 0, numbers = 0, toggles = 0, choices = 0;
            WpfStaRunner.Run(() => (rowCount, numbers, toggles, choices) = Probe());
            Assert.IsTrue(rowCount > 30);
            Assert.IsTrue(numbers > 10 && toggles > 5 && choices > 5, numbers + " numbers, " + toggles + " switches, " + choices + " choices");
        }

        // The pages and editors that got controls load as XAML (a typo in a binding or a resource name fails here, not in the app).
        [TestMethod]
        public void TheEditedControls_LoadTheirXaml()
        {
            WpfStaRunner.Run(() =>
            {
                Assert.IsNotNull(new DS4MapperTest.Views.OutputBindingEditorControl());
                Assert.IsNotNull(new DS4MapperTest.Views.GyroNoiseSteadyingControl());
                Assert.IsNotNull(new DS4MapperTest.Views.GyroSensitivityOverrideControl());
                Assert.IsNotNull(new DS4MapperTest.Views.GyroModeShiftOverrides());
                Assert.IsNotNull(new DS4MapperTest.Views.StickSideModeSettingsControl());
                Assert.IsNotNull(new DS4MapperTest.Views.StickActionPropControls.StickTranslatePropControl());
                Assert.IsNotNull(new DS4MapperTest.Views.JsmSettingRowsControl());
                Assert.IsNotNull(new DS4MapperTest.Views.SticksShapesSettingsControl());
                Assert.IsNotNull(new DS4MapperTest.Views.SticksMotionSettingsControl());
                Assert.IsNotNull(new DS4MapperTest.Views.TouchpadJsmSettingsControl());
                Assert.IsNotNull(new DS4MapperTest.Views.TriggersJsmSettingsControl());
                Assert.IsNotNull(new DS4MapperTest.Views.GyroJsmSettingsControl());
            });
        }

        [TestMethod]
        public void TheSticksPage_TakesTheStickSettings_AndTheOtherPageNoLongerListsThem()
        {
            Profile profile = new Profile { Name = "sticks" };
            profile.ActionSets[0].ActionLayers[0].Name = "Layer 1";
            ProfileEditorTestViewModel viewModel = new ProfileEditorTestViewModel(new TestMapper(profile),
                new ProfileEntity(string.Empty, "sticks", InputDeviceType.None), profile);

            string[] left = viewModel.LeftStickJsmSettings.Select(row => row.PropertyName).ToArray();
            CollectionAssert.AreEqual(new[] { "LeftStickInvertX", "LeftStickInvertY", "LeftStickRingMode" }, left);
            CollectionAssert.AreEqual(new[] { "RightStickInvertX", "RightStickInvertY", "RightStickRingMode" },
                viewModel.RightStickJsmSettings.Select(row => row.PropertyName).ToArray());
            Assert.AreEqual(5, viewModel.StickShapeJsmSettings.Count);
            Assert.AreEqual(7, viewModel.MotionStickJsmSettings.Count);

            HashSet<string> unplaced = viewModel.UnplacedJsmSettings.Select(row => row.PropertyName).ToHashSet();
            List<JsmProfileSettingRow> placed = viewModel.LeftStickJsmSettings.Concat(viewModel.RightStickJsmSettings)
                .Concat(viewModel.StickShapeJsmSettings).Concat(viewModel.MotionStickJsmSettings)
                .Concat(viewModel.TouchpadJsmSettings).Concat(viewModel.TouchGridJsmSettings).Concat(viewModel.TouchStickJsmSettings)
                .Concat(viewModel.GyroBehaviourJsmSettings).Concat(viewModel.TriggerJsmSettings).ToList();
            foreach (JsmProfileSettingRow row in placed)
            {
                Assert.IsFalse(unplaced.Contains(row.PropertyName), row.PropertyName + " is on its page, not listed twice");
            }

            Assert.AreEqual(placed.Count, placed.Select(row => row.PropertyName).Distinct().Count(), "no setting is on two pages");
            Assert.AreEqual(viewModel.JsmProfileSettings.Count, unplaced.Count + placed.Count, "every setting is on exactly one page");
            Assert.AreEqual(0, unplaced.Count, "nothing is left for a dump card: " + string.Join(", ", unplaced));
            Assert.AreEqual(4, viewModel.TouchpadJsmSettings.Count);
            Assert.AreEqual(2, viewModel.TouchGridJsmSettings.Count);
            Assert.AreEqual(6, viewModel.TouchStickJsmSettings.Count);
        }

        [TestMethod]
        public void TheJoysticksOwnInvert_BecomesTheSticksAxesSetting_WithTheSameNetEffect()
        {
            Profile profile = new Profile();
            List<JsmProfileSettingRow> rows = JsmProfileSettingRow.All(() => profile, () => { })
                .Where(row => row.PropertyName.StartsWith("LeftStickInvert", StringComparison.Ordinal)).ToList();
            StickTranslate joystick = new StickTranslate { InvertX = true, InvertY = false };

            StickSideViewModel.MoveJoystickInvert(joystick, rows);
            Assert.IsTrue(profile.LeftStickInvertX, "the stick setting took the X invert");
            Assert.IsFalse(profile.LeftStickInvertY);
            Assert.IsFalse(joystick.InvertX || joystick.InvertY, "the action no longer inverts, so the axis is turned once, not twice");

            // A stick already inverted on X, with a Joystick that inverts X as well: the two cancelled before, and still do.
            joystick.InvertX = true;
            StickSideViewModel.MoveJoystickInvert(joystick, rows);
            Assert.IsFalse(profile.LeftStickInvertX);
        }

        private static (int, int, int, int) Probe()
        {
            Profile profile = new Profile();
            List<JsmProfileSettingRow> rows = JsmProfileSettingRow.All(() => profile, () => { });
            DS4MapperTest.Views.JsmSettingRowsControl control = new DS4MapperTest.Views.JsmSettingRowsControl { Rows = rows };
            using (HwndSource host = new HwndSource(new HwndSourceParameters("settingsRows") { Width = 1100, Height = 8000, WindowStyle = 0x00800000 }) { RootVisual = control })
            {
                control.Measure(new Size(1100, 8000));
                control.Arrange(new Rect(0, 0, 1100, 8000));
                control.UpdateLayout();

                List<ContentPresenter> presenters = new List<ContentPresenter>();
                CollectPresenters(control, presenters);
                int numbers = 0, toggles = 0, choices = 0;
                foreach (JsmProfileSettingRow row in rows)
                {
                    ContentPresenter presenter = presenters.FirstOrDefault(item => ReferenceEquals(item.Content, row));
                    Assert.IsNotNull(presenter, row.Title + " has a control");
                    List<Control> controls = new List<Control>();
                    Collect(presenter, controls);
                    bool NumberShown(Control c) => c.GetType().Name == "NumericUpDown" && c.Visibility == Visibility.Visible;
                    bool ComboShown(Control c) => c is ComboBox && c.Visibility == Visibility.Visible;
                    bool CheckShown(Control c) => c is CheckBox && c.Visibility == Visibility.Visible;
                    switch (row.Kind)
                    {
                        case JsmProfileSettingRow.RowKind.Number:
                            Assert.IsTrue(controls.Any(NumberShown), row.Title);
                            Assert.IsFalse(controls.Any(ComboShown) || controls.Any(CheckShown), row.Title);
                            numbers++;
                            break;
                        case JsmProfileSettingRow.RowKind.Toggle:
                            Assert.IsTrue(controls.Any(CheckShown), row.Title);
                            Assert.IsFalse(controls.Any(NumberShown) || controls.Any(ComboShown), row.Title);
                            toggles++;
                            break;
                        default:
                            Assert.IsTrue(controls.Any(ComboShown), row.Title);
                            Assert.IsFalse(controls.Any(NumberShown) || controls.Any(CheckShown), row.Title);
                            choices++;
                            break;
                    }
                }

                return (rows.Count, numbers, toggles, choices);
            }
        }

        private static void CollectPresenters(DependencyObject root, List<ContentPresenter> presenters)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is ContentPresenter presenter && presenter.Content is JsmProfileSettingRow) presenters.Add(presenter);
                CollectPresenters(child, presenters);
            }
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
    }
}

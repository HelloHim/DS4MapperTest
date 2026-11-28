using DS4MapperTest;
using DS4MapperTest.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;

namespace DS4MapperUnitTests
{
    // The JoyShockMapper settings card of the Other page, built from real rows in the real window: its row template has to work for
    // a number, a switch and a choice.
    [TestClass]
    public class JsmSettingsCardTests
    {
        [TestMethod]
        public void TheCard_BuildsARowForEverySetting_WithTheRightControl()
        {
            int rowCount = 0, numbers = 0, toggles = 0, choices = 0;
            Exception failure = null;
            Thread thread = new Thread(() =>
            {
                try
                {
                    (rowCount, numbers, toggles, choices) = Probe();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(90)), "the probe did not finish");
            Assert.IsNull(failure, failure?.ToString());
            Assert.IsTrue(rowCount > 30);
            Assert.IsTrue(numbers > 10 && toggles > 5 && choices > 5, numbers + " numbers, " + toggles + " switches, " + choices + " choices");
        }

        // The pages and editors that got controls load as XAML (a typo in a binding or a resource name fails here, not in the app).
        [TestMethod]
        public void TheEditedControls_LoadTheirXaml()
        {
            Exception failure = null;
            Thread thread = new Thread(() =>
            {
                try
                {
                    Application app = Application.Current ?? new Application();
                    foreach (string source in new[]
                    {
                        "pack://application:,,,/HandyControl;component/Themes/SkinDark.xaml",
                        "pack://application:,,,/HandyControl;component/Themes/Theme.xaml",
                        "pack://application:,,,/DS4MapperTest;component/Views/Styles/JsmccThemeDark.xaml",
                        "pack://application:,,,/DS4MapperTest;component/Views/Styles/JsmccThemeBase.xaml",
                    })
                    {
                        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(source, UriKind.Absolute) });
                    }

                    Assert.IsNotNull(new DS4MapperTest.Views.OutputBindingEditorControl());
                    Assert.IsNotNull(new DS4MapperTest.Views.GyroNoiseSteadyingControl());
                    Assert.IsNotNull(new DS4MapperTest.Views.StickSideModeSettingsControl());
                    Assert.IsNotNull(new DS4MapperTest.Views.StickActionPropControls.StickTranslatePropControl());
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(90)), "did not finish");
            Assert.IsNull(failure, failure?.ToString());
        }

        private static (int, int, int, int) Probe()
        {
            Application app = Application.Current ?? new Application();
            foreach (string source in new[]
            {
                "pack://application:,,,/HandyControl;component/Themes/SkinDark.xaml",
                "pack://application:,,,/HandyControl;component/Themes/Theme.xaml",
                "pack://application:,,,/DS4MapperTest;component/Views/Styles/JsmccThemeDark.xaml",
                "pack://application:,,,/DS4MapperTest;component/Views/Styles/JsmccThemeBase.xaml",
            })
            {
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(source, UriKind.Absolute) });
            }

            MainWindow window = new MainWindow();
            UIElement content = (UIElement)window.Content;
            window.Content = null;
            using (HwndSource host = new HwndSource(new HwndSourceParameters("settingsCardTest") { Width = 1100, Height = 720, WindowStyle = 0x00800000 }) { RootVisual = content })
            {
                ItemsControl card = FindCard(content);
                Assert.IsNotNull(card, "the settings card is in the window");

                Profile profile = new Profile();
                List<JsmProfileSettingRow> rows = JsmProfileSettingRow.All(() => profile, () => { });
                // The card sits in a page that is not shown, so its rows are not generated; build each from the card's own template.
                DataTemplate template = card.ItemTemplate;
                Assert.IsNotNull(template, "the card has a row template");
                StackPanel panel = new StackPanel();
                using (HwndSource rowHost = new HwndSource(new HwndSourceParameters("settingsCardRows") { Width = 1100, Height = 5000, WindowStyle = 0x00800000 }) { RootVisual = panel })
                {
                    List<ContentPresenter> presenters = new List<ContentPresenter>();
                    foreach (JsmProfileSettingRow row in rows)
                    {
                        ContentPresenter presenter = new ContentPresenter { Content = row, ContentTemplate = template };
                        presenters.Add(presenter);
                        panel.Children.Add(presenter);
                    }

                    panel.Measure(new Size(1100, 5000));
                    panel.Arrange(new Rect(0, 0, 1100, 5000));
                    panel.UpdateLayout();

                    int numbers = 0, toggles = 0, choices = 0;
                    for (int i = 0; i < rows.Count; i++)
                    {
                        DependencyObject container = presenters[i];
                        List<Control> controls = new List<Control>();
                        Collect(container, controls);
                        bool NumberShown(Control c) => c.GetType().Name == "NumericUpDown" && c.Visibility == Visibility.Visible;
                        bool ComboShown(Control c) => c is ComboBox && c.Visibility == Visibility.Visible;
                        bool CheckShown(Control c) => c is CheckBox && c.Visibility == Visibility.Visible;
                        switch (rows[i].Kind)
                        {
                            case JsmProfileSettingRow.RowKind.Number:
                                Assert.IsTrue(controls.Any(NumberShown), rows[i].Title);
                                Assert.IsFalse(controls.Any(ComboShown) || controls.Any(CheckShown), rows[i].Title);
                                numbers++;
                                break;
                            case JsmProfileSettingRow.RowKind.Toggle:
                                Assert.IsTrue(controls.Any(CheckShown), rows[i].Title);
                                Assert.IsFalse(controls.Any(NumberShown) || controls.Any(ComboShown), rows[i].Title);
                                toggles++;
                                break;
                            default:
                                Assert.IsTrue(controls.Any(ComboShown), rows[i].Title);
                                Assert.IsFalse(controls.Any(NumberShown) || controls.Any(CheckShown), rows[i].Title);
                                choices++;
                                break;
                        }
                    }

                    return (rows.Count, numbers, toggles, choices);
                }
            }
        }

        private static ItemsControl FindCard(DependencyObject root)
        {
            if (root is ItemsControl items && BindingOperations.GetBinding(items, ItemsControl.ItemsSourceProperty)?.Path?.Path == "JsmProfileSettings")
            {
                return items;
            }

            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is DependencyObject dependency && FindCard(dependency) is ItemsControl found) return found;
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
    }
}

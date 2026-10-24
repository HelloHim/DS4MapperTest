using System;
using System.Windows;
using System.Windows.Controls;
using DS4MapperTest.StickModifiers;
using DS4MapperTest.TriggerActions;

namespace DS4MapperTest.Views.TriggerActionPropControls
{
    // The older binding window shares the flat picker with the main trigger page.
    public sealed class TriggerMousePropControl : UserControl
    {
        public event EventHandler<int> ActionTypeIndexChanged;

        public TriggerMousePropControl(Mapper mapper, TriggerMouse action)
        {
            StackPanel panel = new StackPanel { Margin = new Thickness(8) };
            TriggerActionSelectControl selector = new TriggerActionSelectControl();
            selector.PostInit(mapper, action);
            selector.TrigActionSelVM.SelectedIndexChanged += (sender, args) =>
                ActionTypeIndexChanged?.Invoke(this, selector.TrigActionSelVM.SelectedIndex);
            panel.Children.Add(selector);
            StackPanel settings = new StackPanel();
            panel.Children.Add(new Expander { Header = "App only", IsExpanded = false, Content = settings });
            AddNumber("Dead Zone", "DeadZone", action.DeadMod.DeadZone, 0, 1, value => action.DeadMod.DeadZone = value);
            AddNumber("Mouse Speed", "MouseSpeed", action.MouseSpeed, 0, TriggerMouse.MaxMouseSpeed, value => action.MouseSpeed = (int)value);
            AddNumber("Direction (degrees)", "DirectionDegrees", action.DirectionDegrees, -180, 180, value => action.DirectionDegrees = value);
            ComboBox curve = new ComboBox { ItemsSource = Enum.GetValues<StickOutCurve.Curve>(), SelectedItem = action.OutputCurve };
            curve.SetResourceReference(StyleProperty, "ComboBoxBaseStyle");
            curve.SelectionChanged += (sender, args) => Change("OutputCurve", () => action.OutputCurve = (StickOutCurve.Curve)curve.SelectedItem);
            settings.Children.Add(new Label { Content = "Output Curve" });
            settings.Children.Add(curve);
            CheckBox delta = new CheckBox { Content = "Delta Acceleration", IsChecked = action.MouseDeltaSettings.Enabled };
            delta.SetResourceReference(StyleProperty, "CheckBoxBaseStyle");
            delta.Checked += (sender, args) => Change("DeltaSettings", () => action.MouseDeltaSettings.Enabled = true);
            delta.Unchecked += (sender, args) => Change("DeltaSettings", () => action.MouseDeltaSettings.Enabled = false);
            settings.Children.Add(delta);
            AddNumber("Multiplier", "DeltaSettings", action.MouseDeltaSettings.Multiplier, 0, 20, value => action.MouseDeltaSettings.Multiplier = value);
            AddNumber("Min Travel", "DeltaSettings", action.MouseDeltaSettings.MinTravel, 0, 1, value => action.MouseDeltaSettings.MinTravel = value);
            AddNumber("Max Travel", "DeltaSettings", action.MouseDeltaSettings.MaxTravel, 0, 1, value => action.MouseDeltaSettings.MaxTravel = value);
            AddNumber("Easing Duration", "DeltaSettings", action.MouseDeltaSettings.EasingDuration, 0, 5000, value => action.MouseDeltaSettings.EasingDuration = value);
            AddNumber("Min Factor", "DeltaSettings", action.MouseDeltaSettings.MinFactor, 0, 10, value => action.MouseDeltaSettings.MinFactor = value);
            Content = panel;

            void Change(string key, Action change)
            {
                mapper.ProcessMappingChangeAction(() =>
                {
                    action.Release(mapper, ignoreReleaseActions: true);
                    change();
                    action.ChangedProperties.Add(key);
                    action.RaiseNotifyPropertyChange(mapper, key);
                });
            }

            void AddNumber(string label, string key, double current, double min, double max, Action<double> write)
            {
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
                row.Children.Add(new Label { Content = label });
                TextBox input = new TextBox { Text = current.ToString(), Width = 100 };
                input.SetResourceReference(StyleProperty, "TextBoxBaseStyle");
                input.LostFocus += (sender, args) =>
                {
                    if (double.TryParse(input.Text, out double value) && double.IsFinite(value))
                    {
                        value = Math.Clamp(value, min, max);
                        Change(key, () => write(value));
                        input.Text = value.ToString();
                    }
                };
                row.Children.Add(input);
                settings.Children.Add(row);
            }
        }
    }
}
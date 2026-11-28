using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using DS4MapperTest.ViewModels;
using DS4MapperTest.ViewModels.GyroActionPropViewModels;

namespace DS4MapperTest.Views
{
    // The gyro's button sensitivity override for each gyro binding, on the Mode Shifts page: the same override the Sensitivity tab used to
    // show, with the same settings.
    public partial class GyroModeShiftOverrides : UserControl
    {
        public GyroModeShiftOverrides()
        {
            InitializeComponent();
        }

        private void OverrideHost_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is not ContentControl host || host.DataContext is not GyroBindingItemsTest item) return;
            if (DataContext is ProfileEditorTestViewModel owner) owner.PopulateMapperEditActionRefs(item.Mapper);
            Render(host, item);
            item.PropertyChanged -= Item_PropertyChanged;
            item.PropertyChanged += Item_PropertyChanged;
        }

        private void Item_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(GyroBindingItemsTest.MappedAction) || sender is not GyroBindingItemsTest item) return;
            Refresh(this, item);
        }

        private void Refresh(DependencyObject root, GyroBindingItemsTest item)
        {
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                if (child is ContentControl host && host.DataContext == item) Render(host, item);
                Refresh(child, item);
            }
        }

        private void Render(ContentControl host, GyroBindingItemsTest item)
        {
            if (item.IsUnbound || !item.IsGyroMouseAction)
            {
                host.Content = Message(item.IsUnbound
                    ? "The gyro mode is Unbound, so there is no sensitivity to change while a button is held."
                    : "The gyro mode is " + item.ActionDisplayName + ", which has no sensitivity to change while a button is held.");
                return;
            }

            host.Content = new GyroSensitivityOverrideControl { DataContext = new GyroMouseActionPropViewModel(item.Mapper, item.MappedAction) };
        }

        private TextBlock Message(string text)
        {
            TextBlock block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
            if (TryFindResource("JsmccBodyText") is Style style) block.Style = style;
            return block;
        }
    }
}

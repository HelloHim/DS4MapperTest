using System.Collections;
using System.Windows;
using System.Windows.Controls;

namespace DS4MapperTest.Views
{
    // The rows of some JoyShockMapper settings (JsmProfileSettingRow, JsmVirtualStickSettingRow), drawn the way each page draws a setting.
    public partial class JsmSettingRowsControl : UserControl
    {
        public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
            nameof(Rows), typeof(IEnumerable), typeof(JsmSettingRowsControl),
            new PropertyMetadata(null, (d, e) => ((JsmSettingRowsControl)d).rows.ItemsSource = (IEnumerable)e.NewValue));

        public IEnumerable Rows
        {
            get => (IEnumerable)GetValue(RowsProperty);
            set => SetValue(RowsProperty, value);
        }

        public JsmSettingRowsControl()
        {
            InitializeComponent();
        }
    }
}

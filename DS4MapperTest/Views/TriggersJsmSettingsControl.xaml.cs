using DS4MapperTest.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace DS4MapperTest.Views
{
    // The adaptive trigger settings (JoyShockMapper's ADAPTIVE_TRIGGER and the trigger offsets and ranges) at the end of the Triggers tab, with the
    // button that sets the offsets and ranges by feel.
    public partial class TriggersJsmSettingsControl : UserControl
    {
        public TriggersJsmSettingsControl()
        {
            InitializeComponent();
        }

        private void CalibrateButton_Click(object sender, RoutedEventArgs e) => (DataContext as ProfileEditorTestViewModel)?.StartTriggerCalibration();

        private void StopButton_Click(object sender, RoutedEventArgs e) => (DataContext as ProfileEditorTestViewModel)?.StopTriggerCalibration();
    }
}

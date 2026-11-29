using System.Windows.Controls;

namespace DS4MapperTest.Views
{
    // The gyro's button sensitivity override as a panel of a mode shift: while its buttons are held, a sensitivity of its own replaces the gyro's. It
    // is one of the mode shifts, so it sits on the Mode Shifts page.
    public partial class GyroSensitivityOverrideControl : UserControl
    {
        public GyroSensitivityOverrideControl()
        {
            InitializeComponent();
        }
    }
}

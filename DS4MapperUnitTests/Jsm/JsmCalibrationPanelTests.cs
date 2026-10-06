using System.Threading;
using System.Windows;
using System.Windows.Threading;
using DS4MapperTest;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.GyroActions;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels;

namespace DS4MapperUnitTests.Jsm
{
    // Angle Calibration is one setting per profile (JSM_PLAN.md Step 6 acceptance). The
    // calibration merged from JSM text is what the running gyro action uses and what both
    // panels that show CalibrationModeControl report: the Gyro panel (GyroCalibrationViewModel)
    // and the camera turn half of the button editor (ButtonActionEditViewModel). Both view
    // models need a WPF dispatcher, so they are built on an STA thread with an Application.
    [TestClass]
    public class JsmCalibrationPanelTests
    {
        private const string Text = "REAL_WORLD_CALIBRATION = 5.3333\nIN_GAME_SENS = 2\nGYRO_SENS = 1";

        // JSM numbers are single precision, as in JoyShockMapper; the model stores the shortest decimal
        // that names the same float (JsmNumber.ToModelValue), so 5.3333 is stored as 5.3333.
        private const double Rwc = 5.3333;
        private const double Counts = Rwc * 360.0 / 2.0;

        [TestMethod]
        public void JsmCalibrationReachesAllPanels()
        {
            Exception failure = null;
            Thread sta = new Thread(() =>
            {
                try
                {
                    CheckPanels();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            sta.SetApartmentState(ApartmentState.STA);
            sta.IsBackground = true;
            sta.Start();
            Assert.IsTrue(sta.Join(TimeSpan.FromSeconds(60)), "the STA probe did not finish");

            Assert.IsNull(failure, "calibration panels: " + failure);
        }

        private static void CheckPanels()
        {
            // The button editor reads the keyboard mapping when it is built.
            ProfileSerializer.EventInputMapper = new SendInputMapping();
            UniversalProfile profile = JsmMergeTestKit.Merge(JsmBaseline.CreateProfile("calibration panels"), Text).Model;
            Application application = Application.Current ?? new Application();
            UniversalMapper mapper = MapperFor(profile);
            try
            {
                // The profile the panels read.
                Assert.AreEqual(Rwc, mapper.ActionProfile.CalibRwc, 1e-9);
                Assert.AreEqual(2.0, mapper.ActionProfile.CalibInGameSens, 1e-9);
                Assert.AreEqual(Counts, mapper.ActionProfile.CalibCounts, 1e-6);

                // The running gyro action.
                GyroMouse gyro = (GyroMouse)mapper.ActionProfile.CurrentActionSet.CurrentActionLayer.gyroActionDict["Gyroscope"];
                Assert.AreEqual(Rwc, gyro.mouseParams.realWorldCalibration, 1e-9);
                Assert.AreEqual(2.0, gyro.mouseParams.inGameSens, 1e-9);

                // The Gyro panel.
                GyroCalibrationViewModel gyroPanel = new GyroCalibrationViewModel(mapper);
                Assert.AreEqual(Rwc, gyroPanel.RealWorldCalibration, 1e-9);
                Assert.AreEqual(2.0, gyroPanel.InGameSens, 1e-9);
                Assert.AreEqual(Counts, gyroPanel.FullTurnCounts, 1e-6);

                // The camera turn half of the button editor.
                ButtonAction button = new ButtonAction();
                NormalPressFunc func = new NormalPressFunc();
                func.OutputActions.Add(new OutputActionData(OutputActionData.ActionType.CameraTurn, 0));
                ButtonActionEditViewModel cameraTurnPanel = new ButtonActionEditViewModel(mapper, button, func);
                Assert.AreEqual(Rwc, cameraTurnPanel.CameraTurnRWC, 1e-9);
                Assert.AreEqual(2.0, cameraTurnPanel.CameraTurnInGameSens, 1e-9);
                Assert.AreEqual(Counts, cameraTurnPanel.CameraTurnCounts360, 1e-6);
            }
            finally
            {
                mapper.Stop(finalSync: false);
            }
        }

        private static UniversalMapper MapperFor(UniversalProfile profile)
        {
            ControllerCapabilities capabilities = new ControllerCapabilities(
                ControllerDisplayInfo.Unknown(),
                UniversalInputCatalog.All.Select(metadata =>
                    new ControllerInputDescriptor(metadata.Id, metadata.ValueKind, isSupported: true)));
            UniversalDeviceIdentity deviceIdentity =
                new UniversalDeviceIdentity("offline-jsm-calibration-test", Guid.NewGuid().ToString("N"));
            UniversalControllerIdentity identity = new UniversalControllerIdentity(
                Guid.NewGuid(), "offline-jsm-calibration-test", deviceIdentity.BackendSessionId,
                deviceIdentity, DateTimeOffset.UtcNow);
            UniversalController controller = new UniversalController(
                identity, capabilities, UniversalControllerStateSnapshot.Disconnected());
            return new UniversalMapper(controller, profile.Clone());
        }
    }
}

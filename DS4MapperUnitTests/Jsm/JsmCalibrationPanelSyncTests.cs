using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using DS4MapperTest;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.GyroActions;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels;
using DS4MapperTest.ViewModels.GyroActionPropViewModels;

namespace DS4MapperUnitTests.Jsm
{
    // The real panels against the real JSM session: the Angle Calibration panel
    // (GyroCalibrationViewModel) and the gyro sensitivity panel (GyroMouseActionPropViewModel) edit a
    // live UniversalMapper, the session reads it through the projection the app uses
    // (UniversalClassicProfileProjector.BuildUpdatedProfile, as JsmLiveModelSource does), and an
    // Apply rebuilds the mapper from the applied model, as the host does when it rebinds the editor.
    //
    // The view models need a WPF dispatcher, so this runs on an STA thread.
    [TestClass]
    public class JsmCalibrationPanelSyncTests
    {
        private const string Text =
            "# mine\r\n" +
            "REAL_WORLD_CALIBRATION = 40\r\n" +
            "IN_GAME_SENS = 1\r\n" +
            "GYRO_SENS = 1 # aim\r\n";

        [TestMethod]
        public void PanelsAndTextStayInStep()
        {
            Exception failure = null;
            Thread sta = new Thread(() =>
            {
                try
                {
                    Run();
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
            Assert.IsNull(failure, "panel sync: " + failure);
        }

        // The app as the session sees it: a controller whose mapper the panels edit.
        private sealed class Host : IJsmLiveModelSource, IJsmRuntimeSwitch
        {
            public UniversalProfile Stored;
            public UniversalMapper Mapper;

            public Host(UniversalProfile stored)
            {
                Stored = stored;
                Mapper = MapperFor(stored);
            }

            public Guid? LogicalControllerId { get; } = Guid.NewGuid();

            public UniversalProfile GetLiveModel()
            {
                return UniversalClassicProfileProjector.BuildUpdatedProfile(Mapper, Mapper.ActionProfile, Stored);
            }

            public void SwitchProfile(Guid logicalControllerId, UniversalProfile model)
            {
                Mapper.Stop(finalSync: false);
                Stored = model.Clone();
                Mapper = MapperFor(Stored);
            }

            public GyroMouse Gyro => (GyroMouse)Mapper.ActionProfile.CurrentActionSet.CurrentActionLayer.gyroActionDict["Gyroscope"];
        }

        private static void Run()
        {
            ProfileSerializer.EventInputMapper = new SendInputMapping();
            Application application = Application.Current ?? new Application();

            UniversalProfile stored = JsmMergeTestKit.Merge(JsmBaseline.CreateProfile("panel sync"), Text).Model;
            JsmProfileTextStore.Write(stored, Text, JsmProfileTextStore.Hash(Text));
            Host host = new Host(stored);
            try
            {
                // The editor is open before the panels are edited.
                JsmProfileSession session = JsmProfileSession.Open(stored, host, host);
                Assert.AreEqual(JsmTextTidy.Tidy(JsmTextTidy.Complete(Text, stored), stored), session.DraftText, "the text a profile opens with lists every setting");

                // ---- the supplied example, typed into the panels -----------------------------------
                GyroCalibrationViewModel calibration = Panel(host);
                calibration.IsCountsMode = true;
                calibration.InGameSens = 0.27;
                calibration.FullTurnCounts = 30000.0;
                Assert.AreEqual(22.5, calibration.RealWorldCalibration, 1e-12, "30000 x 0.27 / 360");
                Assert.AreEqual(22.5, calibration.DerivedValue, 1e-12);

                // Every calibrated consumer runs the shared value at once.
                Assert.AreEqual(22.5, host.Gyro.mouseParams.realWorldCalibration, 1e-12);
                Assert.AreEqual(0.27, host.Gyro.mouseParams.inGameSens);

                GyroMouseActionPropViewModel gyro = GyroPanel(host);
                gyro.Sensitivity = 6.25;
                gyro.VerticalSensitivity = 3.0;
                Assert.AreEqual(0.48, gyro.VerticalScaleMultiplier, "3 / 6.25");

                session.SyncWithApp();
                Assert.AreEqual(
                    JsmTextTidy.Tidy(JsmTextTidy.Complete("# mine\r\n" +
                    "REAL_WORLD_CALIBRATION = 22.5\r\n" +
                    "IN_GAME_SENS = 0.27\r\n" +
                    "GYRO_SENS = 6.25 3 # aim\r\n", stored), stored), session.DraftText);

                // ---- the vertical multiplier --------------------------------------------------------
                gyro.VerticalScaleIsMultiplierMode = true;
                gyro.VerticalScaleMultiplier = 0.5;
                Assert.AreEqual(3.125, gyro.VerticalSensitivity, "0.5 x 6.25");
                session.SyncWithApp();
                StringAssert.Contains(session.DraftText, "GYRO_SENS = 6.25 3.125 # aim\r\n");

                gyro.Sensitivity = 8.0;
                Assert.AreEqual(4.0, gyro.VerticalSensitivity, "the multiplier is kept: 0.5 x 8");
                session.SyncWithApp();
                StringAssert.Contains(session.DraftText, "GYRO_SENS = 8 4 # aim\r\n");

                gyro.VerticalScaleIsAbsoluteMode = true;
                gyro.VerticalSensitivity = 3.0;
                session.SyncWithApp();
                StringAssert.Contains(session.DraftText, "GYRO_SENS = 8 3 # aim\r\n");

                // Horizontal 0 has no ratio: a multiplier-mode horizontal edit keeps the vertical value.
                gyro.Sensitivity = 0.0;
                gyro.VerticalScaleIsMultiplierMode = true;
                gyro.Sensitivity = 2.0;
                Assert.AreEqual(3.0, gyro.VerticalSensitivity);
                session.SyncWithApp();
                StringAssert.Contains(session.DraftText, "GYRO_SENS = 2 3 # aim\r\n");

                gyro.VerticalScaleIsAbsoluteMode = true;
                gyro.Sensitivity = 6.25;
                session.SyncWithApp();

                // ---- text to the panels -------------------------------------------------------------
                session.SetDraft(session.DraftText.Replace("= 22.5", "= 25").Replace("= 0.27", "= 0.3"));
                JsmApplyOutcome applied = session.Apply();
                Assert.AreEqual(JsmApplyStatus.Applied, applied.Status, applied.Message);

                calibration = Panel(host);
                Assert.IsTrue(calibration.IsCountsMode, "Apply keeps the panel in Counts mode");
                Assert.AreEqual(25.0, calibration.RealWorldCalibration);
                Assert.AreEqual(0.3, calibration.InGameSens);
                Assert.AreEqual(30000.0, calibration.FullTurnCounts, 1e-6, "25 x 360 / 0.3");
                Assert.AreEqual(25.0, host.Gyro.mouseParams.realWorldCalibration);
                Assert.AreEqual(0.3, host.Gyro.mouseParams.inGameSens);
                gyro = GyroPanel(host);
                Assert.AreEqual(6.25, gyro.Sensitivity);
                Assert.AreEqual(3.0, gyro.VerticalSensitivity);

                // The camera turn panel shows the same calibration.
                ButtonAction button = new ButtonAction();
                NormalPressFunc func = new NormalPressFunc();
                func.OutputActions.Add(new OutputActionData(OutputActionData.ActionType.CameraTurn, 0));
                ButtonActionEditViewModel cameraTurn = new ButtonActionEditViewModel(host.Mapper, button, func);
                Assert.AreEqual(25.0, cameraTurn.CameraTurnRWC);
                Assert.AreEqual(0.3, cameraTurn.CameraTurnInGameSens);
                Assert.AreEqual(30000.0, cameraTurn.CameraTurnCounts360, 1e-6);

                // Nothing left to sync after the Apply.
                string text = session.DraftText;
                Assert.AreNotEqual(JsmSyncStatus.Synced, session.SyncWithApp().Status);
                Assert.AreEqual(text, session.DraftText);

                // ---- the editor opened after the edits ---------------------------------------------
                calibration.FullTurnCounts = 36000.0; // 36000 x 0.3 / 360 = 30
                UniversalProfile live = host.GetLiveModel();
                live.ExtensionData?.Remove(JsmProfileTextStore.ExtensionKey);
                JsmProfileSession opened = JsmProfileSession.FromProfile(live, host, host);
                StringAssert.Contains(opened.DraftText, "\r\nREAL_WORLD_CALIBRATION = 30\r\nIN_GAME_SENS = 0.3\r\n");
                StringAssert.Contains(opened.DraftText, "\r\nGYRO_SENS = 6.25 3\r\n");
            }
            finally
            {
                host.Mapper.Stop(finalSync: false);
            }
        }

        private static GyroCalibrationViewModel Panel(Host host)
        {
            GyroCalibrationViewModel panel = new GyroCalibrationViewModel(host.Mapper);
            panel.AttachProfileCalibEvents();
            Settle(panel);
            return panel;
        }

        private static GyroMouseActionPropViewModel GyroPanel(Host host)
        {
            GyroMouseActionPropViewModel panel = new GyroMouseActionPropViewModel(host.Mapper, host.Gyro);
            Settle(panel);
            return panel;
        }

        // A panel ignores writes until the control showing it has settled (BeginPanelInit): run the
        // dispatcher's queued work, then open the gate in case this process's Application belongs to
        // another test's (finished) dispatcher and the posts never run.
        private static void Settle(object panel)
        {
            if (Application.Current?.Dispatcher == Dispatcher.CurrentDispatcher)
            {
                for (int pass = 0; pass < 3; pass++)
                {
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.SystemIdle);
                }
            }

            FieldInfo ready = panel.GetType().GetField("_modelReady", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(ready, panel.GetType().Name + " has no _modelReady gate");
            ready.SetValue(panel, true);
        }

        private static UniversalMapper MapperFor(UniversalProfile profile)
        {
            ControllerCapabilities capabilities = new ControllerCapabilities(
                ControllerDisplayInfo.Unknown(),
                UniversalInputCatalog.All.Select(metadata =>
                    new ControllerInputDescriptor(metadata.Id, metadata.ValueKind, isSupported: true)));
            UniversalDeviceIdentity deviceIdentity =
                new UniversalDeviceIdentity("offline-jsm-calibration-sync-test", Guid.NewGuid().ToString("N"));
            UniversalControllerIdentity identity = new UniversalControllerIdentity(
                Guid.NewGuid(), "offline-jsm-calibration-sync-test", deviceIdentity.BackendSessionId,
                deviceIdentity, DateTimeOffset.UtcNow);
            UniversalController controller = new UniversalController(
                identity, capabilities, UniversalControllerStateSnapshot.Disconnected());
            return new UniversalMapper(controller, profile.Clone());
        }
    }
}

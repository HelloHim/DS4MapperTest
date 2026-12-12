using DS4MapperTest.SdlDiagnostics;
using DS4MapperTest.SteamControllerLibrary;
using DS4MapperTest.Universal;

namespace DS4MapperUnitTests
{
    [TestClass]
    public class UniversalControllerAdapterTests
    {
        [TestMethod]
        public void UniversalValuesPreserveTheirShapes()
        {
            UniversalInputValue button = UniversalInputValue.DigitalButton(true);
            UniversalInputValue trigger = UniversalInputValue.AnalogAxis(0.42);
            UniversalInputValue stick = UniversalInputValue.Stick(-0.25, 0.75);
            UniversalInputValue touch = UniversalInputValue.TouchSurface(new[]
            {
                new UniversalTouchContact(2, true, 0.1, 0.2, 0.3),
                new UniversalTouchContact(3, false, 0.4, 0.5, null),
            }, clickPressed: true);
            UniversalInputValue gyro = UniversalInputValue.Gyroscope(1, 2, 3);
            UniversalInputValue accel = UniversalInputValue.Accelerometer(4, 5, 6);

            Assert.AreEqual(UniversalInputValueKind.DigitalButton, button.Kind);
            Assert.IsTrue(button.Pressed);
            Assert.AreEqual(0.42, trigger.AxisValue, 0.0001);
            Assert.AreEqual(-0.25, stick.Vector2.X, 0.0001);
            Assert.AreEqual(0.75, stick.Vector2.Y, 0.0001);
            Assert.AreEqual(2, touch.Contacts.Count);
            Assert.IsTrue(touch.TouchClickPressed);
            Assert.AreEqual(UniversalInputValueKind.Gyroscope, gyro.Kind);
            Assert.AreEqual(UniversalInputValueKind.Accelerometer, accel.Kind);
        }

        [TestMethod]
        public void SupportedInactiveInputIsDistinguishableFromUnsupported()
        {
            ControllerCapabilities capabilities = new ControllerCapabilities(
                new ControllerDisplayInfo("Pad"),
                new[]
                {
                    Descriptor(UniversalInputId.LeftTrigger),
                });
            UniversalControllerStateSnapshot state = new UniversalControllerStateSnapshot(
                DateTimeOffset.UtcNow,
                1,
                true,
                new Dictionary<UniversalInputId, UniversalInputValue>
                {
                    [UniversalInputId.LeftTrigger] = UniversalInputValue.AnalogAxis(0),
                });

            Assert.IsTrue(capabilities.Supports(UniversalInputId.LeftTrigger));
            Assert.IsFalse(capabilities.Supports(UniversalInputId.RightTrigger));
            Assert.IsTrue(state.TryGetValue(UniversalInputId.LeftTrigger, out UniversalInputValue value));
            Assert.IsFalse(value.IsActive);
            Assert.IsFalse(state.TryGetValue(UniversalInputId.RightTrigger, out _));
        }

        [TestMethod]
        public void PublishedSnapshotsCannotBeMutatedThroughSourceDictionary()
        {
            Dictionary<UniversalInputId, UniversalInputValue> source =
                new Dictionary<UniversalInputId, UniversalInputValue>
                {
                    [UniversalInputId.FaceButtonSouth] = UniversalInputValue.DigitalButton(true),
                };
            UniversalControllerStateSnapshot snapshot = new UniversalControllerStateSnapshot(
                DateTimeOffset.UtcNow,
                1,
                true,
                source);

            source[UniversalInputId.FaceButtonSouth] = UniversalInputValue.DigitalButton(false);

            Assert.IsTrue(snapshot.Values[UniversalInputId.FaceButtonSouth].Pressed);
        }

        [TestMethod]
        public void RemovalInvalidatesLiveState()
        {
            UniversalController controller = new UniversalController(
                new UniversalControllerIdentity(
                    Guid.NewGuid(),
                    "test",
                    "1",
                    new UniversalDeviceIdentity("test", "1"),
                    DateTimeOffset.UtcNow),
                new ControllerCapabilities(new ControllerDisplayInfo("Pad"), new[] { Descriptor(UniversalInputId.FaceButtonSouth) }),
                new UniversalControllerStateSnapshot(
                    DateTimeOffset.UtcNow,
                    1,
                    true,
                    new Dictionary<UniversalInputId, UniversalInputValue>
                    {
                        [UniversalInputId.FaceButtonSouth] = UniversalInputValue.DigitalButton(true),
                    }));

            controller.MarkDisconnected();

            Assert.AreEqual(UniversalControllerConnectionState.Disconnected, controller.ConnectionState);
            Assert.IsFalse(controller.State.IsConnected);
            Assert.AreEqual(0, controller.State.Values.Count);
        }

        [TestMethod]
        public void SuppressionInvalidatesLiveStateWithoutLookingDisconnected()
        {
            UniversalController controller = new UniversalController(
                new UniversalControllerIdentity(
                    Guid.NewGuid(),
                    "test",
                    "1",
                    new UniversalDeviceIdentity("test", "1"),
                    DateTimeOffset.UtcNow),
                new ControllerCapabilities(new ControllerDisplayInfo("Pad"), new[] { Descriptor(UniversalInputId.FaceButtonSouth) }),
                new UniversalControllerStateSnapshot(
                    DateTimeOffset.UtcNow,
                    1,
                    true,
                    new Dictionary<UniversalInputId, UniversalInputValue>
                    {
                        [UniversalInputId.FaceButtonSouth] = UniversalInputValue.DigitalButton(true),
                    }));

            controller.MarkSuppressed();

            Assert.AreEqual(UniversalControllerConnectionState.Suppressed, controller.ConnectionState);
            Assert.IsFalse(controller.State.IsConnected);
            Assert.AreEqual(0, controller.State.Values.Count);
        }

        [TestMethod]
        public void SdlMapsStandardButtonsByPositionAndLeavesMiscNeutral()
        {
            SdlRawGamepadInfo info = CreateSdlDevice();
            info.Buttons.Add(new SdlRawButtonState { Name = "South", Supported = true, Pressed = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "East", Supported = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "West", Supported = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "North", Supported = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "DpadUp", Supported = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "LeftShoulder", Supported = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "RightStick", Supported = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "Start", Supported = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "Back", Supported = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "Guide", Supported = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "Misc1", Supported = true, Pressed = true });

            SdlUniversalStateTranslator translator = new SdlUniversalStateTranslator();
            ControllerCapabilities capabilities = translator.CreateCapabilities(info);
            UniversalControllerStateSnapshot state = translator.CreateState(info, capabilities, true, 1, DateTimeOffset.UtcNow);

            Assert.IsTrue(capabilities.Supports(UniversalInputId.FaceButtonSouth));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.FaceButtonEast));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.FaceButtonWest));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.FaceButtonNorth));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.DPadUp));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.LeftShoulder));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.RightStickClick));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.Menu));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.View));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.System));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.MiscButton1));
            Assert.IsTrue(state.Values[UniversalInputId.FaceButtonSouth].Pressed);
            Assert.IsTrue(state.Values[UniversalInputId.MiscButton1].Pressed);
            Assert.IsFalse(capabilities.Supports(UniversalInputId.Mute));
            Assert.IsFalse(capabilities.Supports(UniversalInputId.Capture));
            Assert.IsFalse(capabilities.Supports(UniversalInputId.QuickAccessMenu));
        }

        [TestMethod]
        public void SdlMapsCapsenseButtonsToStickTouchCapabilities()
        {
            SdlRawGamepadInfo info = CreateSdlDevice();
            info.Buttons.Add(new SdlRawButtonState { Name = "LeftStickTouch", Supported = true, Pressed = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "RightStickCapsense", Supported = true, Pressed = false });

            SdlUniversalStateTranslator translator = new SdlUniversalStateTranslator();
            ControllerCapabilities capabilities = translator.CreateCapabilities(info);
            UniversalControllerStateSnapshot state = translator.CreateState(info, capabilities, true, 1, DateTimeOffset.UtcNow);

            Assert.IsTrue(capabilities.Supports(UniversalInputId.LeftStickTouch));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.RightStickTouch));
            Assert.IsTrue(state.Values[UniversalInputId.LeftStickTouch].Pressed);
            Assert.IsFalse(state.Values[UniversalInputId.RightStickTouch].Pressed);
        }

        [TestMethod]
        public void SdlNormalisesAxesAndPairsSticksWithoutDeadzones()
        {
            SdlRawGamepadInfo info = CreateSdlDevice();
            info.Axes.Add(new SdlRawAxisState { Name = "LeftX", Supported = true, RawValue = -32768 });
            info.Axes.Add(new SdlRawAxisState { Name = "LeftY", Supported = true, RawValue = -32768 });
            info.Axes.Add(new SdlRawAxisState { Name = "RightX", Supported = true, RawValue = 32767 });
            info.Axes.Add(new SdlRawAxisState { Name = "RightY", Supported = true, RawValue = 32767 });
            info.Axes.Add(new SdlRawAxisState { Name = "LeftTrigger", Supported = true, RawValue = 16384 });
            info.Axes.Add(new SdlRawAxisState { Name = "RightTrigger", Supported = true, RawValue = 32767 });

            SdlUniversalStateTranslator translator = new SdlUniversalStateTranslator();
            ControllerCapabilities capabilities = translator.CreateCapabilities(info);
            UniversalControllerStateSnapshot state = translator.CreateState(info, capabilities, true, 1, DateTimeOffset.UtcNow);

            Assert.AreEqual(-1.0, state.Values[UniversalInputId.LeftStick].Vector2.X, 0.0001);
            Assert.AreEqual(1.0, state.Values[UniversalInputId.LeftStick].Vector2.Y, 0.0001);
            Assert.AreEqual(1.0, state.Values[UniversalInputId.RightStick].Vector2.X, 0.0001);
            Assert.AreEqual(-1.0, state.Values[UniversalInputId.RightStick].Vector2.Y, 0.0001);
            Assert.AreEqual(16384 / 32767.0, state.Values[UniversalInputId.LeftTrigger].AxisValue, 0.0001);
            Assert.AreEqual(1.0, state.Values[UniversalInputId.RightTrigger].AxisValue, 0.0001);
        }

        [TestMethod]
        public void SdlUnavailableAxesAreAbsent()
        {
            SdlRawGamepadInfo info = CreateSdlDevice();
            info.Axes.Add(new SdlRawAxisState { Name = "LeftX", Supported = true, RawValue = 100 });

            ControllerCapabilities capabilities = new SdlUniversalStateTranslator().CreateCapabilities(info);

            Assert.IsFalse(capabilities.Supports(UniversalInputId.LeftStick));
            Assert.IsFalse(capabilities.Supports(UniversalInputId.LeftTrigger));
        }

        [TestMethod]
        public void SdlOneTouchpadMapsToPrimaryAndDerivedHalves()
        {
            SdlRawGamepadInfo info = CreateSdlDevice();
            info.Buttons.Add(new SdlRawButtonState { Name = "Touchpad", Supported = true, Pressed = true });
            info.Touchpads.Add(new SdlRawTouchpadState
            {
                TouchpadIndex = 0,
                FingerCapacity = 2,
                Fingers = new List<SdlRawTouchFingerState>
                {
                    new SdlRawTouchFingerState { FingerIndex = 7, Active = true, X = 0.25f, Y = 0.75f, Pressure = 0.5f },
                    new SdlRawTouchFingerState { FingerIndex = 8, Active = true, X = 0.50f, Y = 0.25f, Pressure = 1.0f },
                },
            });

            SdlUniversalStateTranslator translator = new SdlUniversalStateTranslator();
            ControllerCapabilities capabilities = translator.CreateCapabilities(info);
            UniversalControllerStateSnapshot state = translator.CreateState(info, capabilities, true, 1, DateTimeOffset.UtcNow);

            Assert.IsTrue(capabilities.Supports(UniversalInputId.PrimaryTouchSurface));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.LeftTouchSurface));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.RightTouchSurface));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.LeftTouchSurfaceClick));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.RightTouchSurfaceClick));
            Assert.IsTrue(state.Values[UniversalInputId.PrimaryTouchSurfaceClick].Pressed);
            Assert.IsTrue(state.Values[UniversalInputId.PrimaryTouchSurface].TouchClickPressed);
            Assert.AreEqual(2, state.Values[UniversalInputId.PrimaryTouchSurface].Contacts.Count);
            Assert.AreEqual(7, state.Values[UniversalInputId.PrimaryTouchSurface].Contacts[0].ContactId);
            Assert.AreEqual(1, state.Values[UniversalInputId.LeftTouchSurface].Contacts.Count);
            Assert.AreEqual(7, state.Values[UniversalInputId.LeftTouchSurface].Contacts[0].ContactId);
            Assert.AreEqual(1, state.Values[UniversalInputId.RightTouchSurface].Contacts.Count);
            Assert.AreEqual(8, state.Values[UniversalInputId.RightTouchSurface].Contacts[0].ContactId);
            Assert.IsTrue(state.Values[UniversalInputId.LeftTouchSurfaceClick].Pressed);
            Assert.IsTrue(state.Values[UniversalInputId.RightTouchSurfaceClick].Pressed);
        }

        [TestMethod]
        public void SdlSingleTouchpadHalfClickRequiresTouchOnThatHalf()
        {
            SdlRawGamepadInfo info = CreateSdlDevice();
            info.Buttons.Add(new SdlRawButtonState { Name = "Touchpad", Supported = true, Pressed = true });
            info.Touchpads.Add(new SdlRawTouchpadState { TouchpadIndex = 0, FingerCapacity = 1 });

            SdlUniversalStateTranslator translator = new SdlUniversalStateTranslator();
            ControllerCapabilities capabilities = translator.CreateCapabilities(info);
            UniversalControllerStateSnapshot state = translator.CreateState(info, capabilities, true, 1, DateTimeOffset.UtcNow);

            Assert.IsTrue(state.Values[UniversalInputId.PrimaryTouchSurfaceClick].Pressed);
            Assert.IsFalse(state.Values[UniversalInputId.LeftTouchSurfaceClick].Pressed);
            Assert.IsFalse(state.Values[UniversalInputId.RightTouchSurfaceClick].Pressed);
        }

        [TestMethod]
        public void NintendoFaceSwapChangesLiveRoutingOnly()
        {
            SdlRawGamepadInfo info = CreateSdlDevice();
            info.Name = "Nintendo Switch Pro Controller";
            info.Buttons.Add(new SdlRawButtonState { Name = "South", Supported = true, Pressed = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "East", Supported = true, Pressed = false });
            info.Buttons.Add(new SdlRawButtonState { Name = "North", Supported = true, Pressed = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "West", Supported = true, Pressed = false });

            SdlUniversalStateTranslator translator = new SdlUniversalStateTranslator();
            ControllerCapabilities capabilities = translator.CreateCapabilities(info);

            UniversalLiveInputRoutingOptions.NintendoFaceButtonSwapEnabled = false;
            UniversalControllerStateSnapshot unswapped = translator.CreateState(info, capabilities, true, 1, DateTimeOffset.UtcNow);
            Assert.IsTrue(unswapped.Values[UniversalInputId.FaceButtonSouth].Pressed);
            Assert.IsFalse(unswapped.Values[UniversalInputId.FaceButtonEast].Pressed);
            Assert.IsFalse(unswapped.Values[UniversalInputId.FaceButtonWest].Pressed);
            Assert.IsTrue(unswapped.Values[UniversalInputId.FaceButtonNorth].Pressed);

            UniversalLiveInputRoutingOptions.NintendoFaceButtonSwapEnabled = true;
            try
            {
                UniversalControllerStateSnapshot swapped = translator.CreateState(info, capabilities, true, 2, DateTimeOffset.UtcNow);
                Assert.IsFalse(swapped.Values[UniversalInputId.FaceButtonSouth].Pressed);
                Assert.IsTrue(swapped.Values[UniversalInputId.FaceButtonEast].Pressed);
                Assert.IsTrue(swapped.Values[UniversalInputId.FaceButtonWest].Pressed);
                Assert.IsFalse(swapped.Values[UniversalInputId.FaceButtonNorth].Pressed);
            }
            finally
            {
                UniversalLiveInputRoutingOptions.NintendoFaceButtonSwapEnabled = false;
            }
        }

        [TestMethod]
        public void SdlBackendSuppressesKnownVirtualOutputControllers()
        {
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi();
            api.AddDevice(CreateSdlDevice(91));
            SdlRawGamepadInfo virtualOutput = CreateSdlDevice(92);
            virtualOutput.Name = "Xbox 360 Controller for Windows";
            virtualOutput.DevicePath = @"root\vigem\0000";
            api.AddDevice(virtualOutput);
            using SdlUniversalControllerBackend backend = new SdlUniversalControllerBackend(api);

            Assert.IsTrue(backend.Start(out string error), error);

            Assert.AreEqual(1, backend.Controllers.Count);
            Assert.AreEqual("91", backend.Controllers[0].Identity.BackendSessionId);
            CollectionAssert.Contains(api.ClosedInstances, 92u);
        }

        // A game's rumble relayed by the mapper (UniversalController.SetRumble) is sent to the SDL gamepad on the
        // backend's own refresh: once per change, renewed while held, and 0 stops it at once. A gamepad SDL reports
        // without rumble motors gets nothing and says why.
        [TestMethod]
        public void SdlBackendSendsRelayedRumble()
        {
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi { HasRumble = true };
            api.AddDevice(CreateSdlDevice(95));
            using SdlUniversalControllerBackend backend = new SdlUniversalControllerBackend(api);
            Assert.IsTrue(backend.Start(out string error), error);
            UniversalController controller = (UniversalController)backend.Controllers[0];
            Assert.IsTrue(controller.SupportsRumble);

            controller.SetRumble(1.0, 0.25);
            backend.Refresh();
            backend.Refresh();
            Assert.AreEqual(1, api.Rumbles.Count, "sent once per change");
            Assert.AreEqual(((ushort)0xFFFF, (ushort)16384, SdlUniversalControllerBackend.RumbleDurationMs), api.Rumbles[0]);

            controller.SetRumble(0.0, 0.0);
            backend.Refresh();
            Assert.AreEqual(((ushort)0, (ushort)0, 0u), api.Rumbles[1], "0 stops at once");

            FakeSdlDiagnosticApi noMotors = new FakeSdlDiagnosticApi();
            noMotors.AddDevice(CreateSdlDevice(96));
            using SdlUniversalControllerBackend plain = new SdlUniversalControllerBackend(noMotors);
            Assert.IsTrue(plain.Start(out error), error);
            UniversalController silent = (UniversalController)plain.Controllers[0];
            Assert.IsFalse(silent.SupportsRumble);
            StringAssert.Contains(silent.RumbleLimitation, "no rumble motors");
            silent.SetRumble(1.0, 1.0);
            plain.Refresh();
            Assert.AreEqual(0, noMotors.Rumbles.Count);
        }

        [TestMethod]
        public void SdlBackendPublishesBatteryPercent()
        {
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi();
            SdlRawGamepadInfo device = CreateSdlDevice(93);
            device.BatteryPercent = 67;
            api.AddDevice(device);
            using SdlUniversalControllerBackend backend = new SdlUniversalControllerBackend(api);

            Assert.IsTrue(backend.Start(out string error), error);

            Assert.AreEqual(67, backend.Controllers[0].BatteryPercent);
        }

        [TestMethod]
        public void SdlTwoTouchpadsMapDirectlyToLeftAndRight()
        {
            SdlRawGamepadInfo info = CreateSdlDevice();
            info.Buttons.Add(new SdlRawButtonState { Name = "Touchpad", Supported = true, Pressed = true });
            info.Buttons.Add(new SdlRawButtonState { Name = "Misc2", Supported = true, Pressed = true });
            info.Touchpads.Add(new SdlRawTouchpadState
            {
                TouchpadIndex = 0,
                Fingers = new List<SdlRawTouchFingerState>
                {
                    new SdlRawTouchFingerState { FingerIndex = 0, Active = true, X = 0.1f, Y = 0.2f },
                },
            });
            info.Touchpads.Add(new SdlRawTouchpadState
            {
                TouchpadIndex = 1,
                Fingers = new List<SdlRawTouchFingerState>
                {
                    new SdlRawTouchFingerState { FingerIndex = 1, Active = true, X = 0.8f, Y = 0.9f },
                },
            });

            SdlUniversalStateTranslator translator = new SdlUniversalStateTranslator();
            ControllerCapabilities capabilities = translator.CreateCapabilities(info);
            UniversalControllerStateSnapshot state = translator.CreateState(
                info,
                capabilities,
                true,
                1,
                DateTimeOffset.UtcNow);

            Assert.IsTrue(capabilities.Supports(UniversalInputId.LeftTouchSurface));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.RightTouchSurface));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.LeftTouchSurfaceClick));
            Assert.IsTrue(capabilities.Supports(UniversalInputId.RightTouchSurfaceClick));
            Assert.IsFalse(capabilities.Supports(UniversalInputId.PrimaryTouchSurface));
            Assert.AreEqual(0.1, state.Values[UniversalInputId.LeftTouchSurface].Contacts[0].X, 0.0001);
            Assert.AreEqual(0.8, state.Values[UniversalInputId.RightTouchSurface].Contacts[0].X, 0.0001);
            Assert.IsTrue(state.Values[UniversalInputId.LeftTouchSurfaceClick].Pressed);
            Assert.IsTrue(state.Values[UniversalInputId.RightTouchSurfaceClick].Pressed);
        }

        [TestMethod]
        public void SdlSensorsPublishOnlyWhenEnablementSucceeded()
        {
            SdlRawGamepadInfo info = CreateSdlDevice();
            info.Sensors.Add(new SdlRawSensorState { Name = "Gyro", Supported = true, Enabled = true, EnableAttempted = true, EnableSucceeded = true, Values = new[] { 1f, 2f, 3f }, Units = "radians/s" });
            info.Sensors.Add(new SdlRawSensorState { Name = "Accel", Supported = true, Enabled = false, EnableAttempted = true, EnableSucceeded = false, LastError = "denied", Units = "m/s^2" });

            SdlUniversalStateTranslator translator = new SdlUniversalStateTranslator();
            ControllerCapabilities capabilities = translator.CreateCapabilities(info);
            UniversalControllerStateSnapshot state = translator.CreateState(info, capabilities, true, 1, DateTimeOffset.UtcNow);

            Assert.IsTrue(capabilities.Supports(UniversalInputId.Gyroscope));
            Assert.IsFalse(capabilities.Supports(UniversalInputId.Accelerometer));
            Assert.AreEqual(-1.0, state.Values[UniversalInputId.Gyroscope].Vector3.X, 0.0001);
            Assert.IsFalse(state.Values.ContainsKey(UniversalInputId.Accelerometer));
        }

        [TestMethod]
        public void SdlGyroIsPublishedInTheMapperSense()
        {
            // SDL reports a positive gyro X while the pad is pitched up, a
            // positive Y while it is turned left and a positive Z while it is
            // rolled anti-clockwise. Gyro mouse needs the opposite sense on all
            // three: it feeds yaw to mouse X and pitch to mouse Y, and mouse Y
            // grows downwards, so aiming right has to give a positive yaw and
            // aiming up a negative pitch.
            SdlRawGamepadInfo info = CreateSdlDevice();
            info.Sensors.Add(new SdlRawSensorState { Name = "Gyro", Supported = true, Enabled = true, EnableAttempted = true, EnableSucceeded = true, Values = new[] { 1f, 2f, 3f }, Units = "radians/s" });
            info.Sensors.Add(new SdlRawSensorState { Name = "Accel", Supported = true, Enabled = true, EnableAttempted = true, EnableSucceeded = true, Values = new[] { 4f, 5f, 6f }, Units = "m/s^2" });

            SdlUniversalStateTranslator translator = new SdlUniversalStateTranslator();
            ControllerCapabilities capabilities = translator.CreateCapabilities(info);
            UniversalControllerStateSnapshot state = translator.CreateState(info, capabilities, true, 1, DateTimeOffset.UtcNow);

            UniversalVector3 gyro = state.Values[UniversalInputId.Gyroscope].Vector3;
            Assert.AreEqual(-1.0, gyro.X, 0.0001);
            Assert.AreEqual(-2.0, gyro.Y, 0.0001);
            Assert.AreEqual(-3.0, gyro.Z, 0.0001);

            // The accelerometer differs by frame rather than by sense: the
            // mapper's X and Y point left and down against SDL's right and up,
            // while Z agrees.
            UniversalVector3 accel = state.Values[UniversalInputId.Accelerometer].Vector3;
            Assert.AreEqual(-4.0, accel.X, 0.0001);
            Assert.AreEqual(-5.0, accel.Y, 0.0001);
            Assert.AreEqual(6.0, accel.Z, 0.0001);
        }

        [TestMethod]
        public void SdlOriginalSteamControllerIsSuppressedFromProductionBackend()
        {
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi();
            api.AddDevice(CreateSdlDevice(
                88,
                OriginalSteamControllerIdentity.ValveVendorId,
                OriginalSteamControllerIdentity.WiredProductId));
            using SdlUniversalControllerBackend backend = new SdlUniversalControllerBackend(api);

            Assert.IsTrue(backend.Start(out string error), error);

            Assert.AreEqual(0, backend.Controllers.Count);
            Assert.AreEqual(1, api.ClosedInstances.Count);
        }

        [TestMethod]
        public void SdlSteamControllerTritonIsNotSuppressed()
        {
            const ushort steamControllerTritonProductId = 0x1304;
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi();
            api.AddDevice(CreateSdlDevice(
                88,
                OriginalSteamControllerIdentity.ValveVendorId,
                steamControllerTritonProductId));
            using SdlUniversalControllerBackend backend = new SdlUniversalControllerBackend(api);

            Assert.IsTrue(backend.Start(out string error), error);

            Assert.AreEqual(1, backend.Controllers.Count);
            Assert.AreEqual(0, api.ClosedInstances.Count);
        }

        [TestMethod]
        public void SdlBackendHandlesDuplicateAddRemovalAndServiceDisposal()
        {
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi();
            api.AddDevice(CreateSdlDevice(90));
            using SdlUniversalControllerBackend backend = new SdlUniversalControllerBackend(api);
            Assert.IsTrue(backend.Start(out _));

            api.QueueEvent(new SdlDiagnosticEvent { Kind = SdlDiagnosticInputEventKind.DeviceAdded, InstanceId = 90 });
            backend.Refresh();
            Assert.AreEqual(1, backend.Controllers.Count);
            Assert.AreEqual(1, api.OpenCount[90]);

            api.QueueEvent(new SdlDiagnosticEvent { Kind = SdlDiagnosticInputEventKind.DeviceRemoved, InstanceId = 90 });
            backend.Refresh();
            Assert.AreEqual(0, backend.Controllers.Count);
            Assert.AreEqual(1, api.ClosedInstances.Count);
        }

        // UniversalControllerManager answers ControllersChanged by taking its
        // own lock and reading Controllers back off every backend. If this
        // backend raises the event with its lock still held, that pairing runs
        // backend-then-manager while the manager refreshing its list on any
        // other thread runs manager-then-backend, and the two orders wedge the
        // process: the mapping loop stops polling and the controller goes dead.
        [TestMethod]
        public void SdlBackendRaisesControllersChangedWithoutHoldingItsLock()
        {
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi();
            using SdlUniversalControllerBackend backend = new SdlUniversalControllerBackend(api);
            Assert.IsTrue(backend.Start(out string error), error);

            int raised = 0;
            bool readBlocked = false;
            backend.ControllersChanged += (sender, e) =>
            {
                raised++;
                if (!Task.Run(() => backend.Controllers.Count)
                    .Wait(TimeSpan.FromSeconds(5)))
                {
                    readBlocked = true;
                }
            };

            api.AddDevice(CreateSdlDevice(91));
            api.QueueEvent(new SdlDiagnosticEvent
            {
                Kind = SdlDiagnosticInputEventKind.DeviceAdded,
                InstanceId = 91,
            });
            backend.Refresh();

            Assert.AreNotEqual(0, raised, "Adding a device raised no ControllersChanged.");
            Assert.IsFalse(readBlocked,
                "Controllers could not be read from another thread during " +
                "ControllersChanged, so the event was raised under the backend lock.");
        }

        // Our own Xbox 360 output pad reaches SDL through XInput, which reports no
        // device path to walk and the vendor and product of a real Microsoft pad,
        // so the app used to adopt the pad it had just plugged in as an input and
        // map a controller against its own output.
        [TestMethod]
        public void SdlBackendSuppressesTheVirtualOutputPadItPluggedIn()
        {
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi();
            using SdlUniversalControllerBackend backend = new SdlUniversalControllerBackend(api);
            Assert.IsTrue(backend.Start(out string error), error);

            VirtualOutputPadRegistry.AddXbox360Pad();
            try
            {
                api.AddDevice(CreateVirtualXbox360Pad(70));
                api.QueueEvent(new SdlDiagnosticEvent
                {
                    Kind = SdlDiagnosticInputEventKind.DeviceAdded,
                    InstanceId = 70,
                });
                backend.Refresh();

                Assert.AreEqual(0, backend.Controllers.Count,
                    "The backend adopted this process's own output pad as an input.");
                CollectionAssert.Contains(api.ClosedInstances, 70u);
            }
            finally
            {
                VirtualOutputPadRegistry.RemoveXbox360Pad();
            }
        }

        // A real Xbox 360 controller is indistinguishable from the pad we plug in,
        // so ownership is settled by count: claim no more instances than pads this
        // process actually created and the surplus stays available to map.
        [TestMethod]
        public void SdlBackendKeepsARealXbox360PadAlongsideItsOwn()
        {
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi();
            using SdlUniversalControllerBackend backend = new SdlUniversalControllerBackend(api);
            Assert.IsTrue(backend.Start(out string error), error);

            VirtualOutputPadRegistry.AddXbox360Pad();
            try
            {
                foreach (uint instanceId in new uint[] { 71, 72 })
                {
                    api.AddDevice(CreateVirtualXbox360Pad(instanceId));
                    api.QueueEvent(new SdlDiagnosticEvent
                    {
                        Kind = SdlDiagnosticInputEventKind.DeviceAdded,
                        InstanceId = instanceId,
                    });
                }

                backend.Refresh();

                Assert.AreEqual(1, backend.Controllers.Count,
                    "Owning one output pad should account for exactly one device.");
            }
            finally
            {
                VirtualOutputPadRegistry.RemoveXbox360Pad();
            }
        }

        [TestMethod]
        public void SdlBackendKeepsXbox360PadsWhenItHasPluggedInNone()
        {
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi();
            using SdlUniversalControllerBackend backend = new SdlUniversalControllerBackend(api);
            Assert.IsTrue(backend.Start(out string error), error);

            api.AddDevice(CreateVirtualXbox360Pad(73));
            api.QueueEvent(new SdlDiagnosticEvent
            {
                Kind = SdlDiagnosticInputEventKind.DeviceAdded,
                InstanceId = 73,
            });
            backend.Refresh();

            Assert.AreEqual(1, backend.Controllers.Count,
                "With no output pad of our own, an Xbox 360 pad is the user's hardware.");
        }

        [TestMethod]
        public void SdlBackendReconcilesDelayedEnumeration()
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi();
            using SdlUniversalControllerBackend backend =
                new SdlUniversalControllerBackend(api, utcNow: () => now);
            Assert.IsTrue(backend.Start(out string error), error);
            Assert.AreEqual(0, backend.Controllers.Count);

            api.AddDevice(CreateSdlDevice(94));
            now = now.AddMilliseconds(100);
            backend.Refresh();

            Assert.AreEqual(1, backend.Controllers.Count);
            Assert.AreEqual("94", backend.Controllers[0].Identity.BackendSessionId);
        }

        [TestMethod]
        public void SdlBackendClosesDevicesThatStopBeingEnumerated()
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi();
            api.AddDevice(CreateSdlDevice(96));
            using SdlUniversalControllerBackend backend =
                new SdlUniversalControllerBackend(api, utcNow: () => now);
            Assert.IsTrue(backend.Start(out string error), error);
            Assert.AreEqual(1, backend.Controllers.Count);

            // The removal event never arrives: another consumer of SDL's
            // process-wide queue took it.
            api.RemoveDevice(96);

            for (int reconcile = 0; reconcile < 3; reconcile++)
            {
                now = now.AddMilliseconds(100);
                backend.Refresh();
            }

            Assert.AreEqual(0, backend.Controllers.Count);
            CollectionAssert.AreEqual(new uint[] { 96 }, api.ClosedInstances.ToArray());
        }

        [TestMethod]
        public void SdlBackendKeepsDevicesMissingFromASingleEnumeration()
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi();
            api.AddDevice(CreateSdlDevice(97));
            using SdlUniversalControllerBackend backend =
                new SdlUniversalControllerBackend(api, utcNow: () => now);
            Assert.IsTrue(backend.Start(out string error), error);

            api.RemoveDevice(97);
            now = now.AddMilliseconds(100);
            backend.Refresh();

            Assert.AreEqual(1, backend.Controllers.Count);

            api.AddDevice(CreateSdlDevice(97));
            now = now.AddMilliseconds(100);
            backend.Refresh();
            now = now.AddMilliseconds(100);
            backend.Refresh();
            now = now.AddMilliseconds(100);
            backend.Refresh();

            Assert.AreEqual(1, backend.Controllers.Count);
            Assert.AreEqual(0, api.ClosedInstances.Count);
        }

        [TestMethod]
        public void SdlBackendKeepsDevicesWhenEnumerationFails()
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            FakeSdlDiagnosticApi api = new FakeSdlDiagnosticApi();
            api.AddDevice(CreateSdlDevice(98));
            using SdlUniversalControllerBackend backend =
                new SdlUniversalControllerBackend(api, utcNow: () => now);
            Assert.IsTrue(backend.Start(out string error), error);

            api.EnumerationError = "enumeration unavailable";
            for (int reconcile = 0; reconcile < 5; reconcile++)
            {
                now = now.AddMilliseconds(100);
                backend.Refresh();
            }

            Assert.AreEqual(1, backend.Controllers.Count);
            Assert.AreEqual(0, api.ClosedInstances.Count);
        }

        [TestMethod]
        public void NativeSteamControllerMapsEstablishedInputs()
        {
            SteamControllerState state = new SteamControllerState
            {
                A = true,
                B = true,
                LB = true,
                Back = true,
                Start = true,
                Guide = true,
                LT = 128,
                RT = 255,
                LTClick = true,
                RGrip = true,
                LX = 32767,
                LY = -32768,
                LSClick = true,
                DPadUp = true,
                LeftPad = new SteamControllerState.TouchPadInfo { Touch = true, Click = true, X = -32768, Y = 32767 },
                RightPad = new SteamControllerState.TouchPadInfo { Touch = true, X = 32767, Y = -32768 },
                Motion = new SteamControllerState.SteamControllerMotion
                {
                    AngGyroPitch = 180,
                    AngGyroYaw = 90,
                    AngGyroRoll = -90,
                    AccelXG = 1,
                    AccelYG = 2,
                    AccelZG = -1,
                },
            };
            FakeSteamStateSource source = new FakeSteamStateSource { Connected = true, State = state };
            using SteamControllerUniversalController controller = new SteamControllerUniversalController(source);

            Assert.IsTrue(controller.Capabilities.Supports(UniversalInputId.LeftTouchSurface));
            Assert.IsTrue(controller.Capabilities.Supports(UniversalInputId.RightTouchSurface));
            Assert.IsTrue(controller.State.Values[UniversalInputId.FaceButtonSouth].Pressed);
            Assert.AreEqual(128 / 255.0, controller.State.Values[UniversalInputId.LeftTrigger].AxisValue, 0.0001);
            Assert.AreEqual(1.0, controller.State.Values[UniversalInputId.RightTrigger].AxisValue, 0.0001);
            Assert.IsTrue(controller.State.Values[UniversalInputId.LeftTriggerFullPull].Pressed);
            Assert.IsTrue(controller.State.Values[UniversalInputId.RightRearPrimary].Pressed);
            Assert.AreEqual(1.0, controller.State.Values[UniversalInputId.LeftStick].Vector2.X, 0.0001);
            Assert.AreEqual(-1.0, controller.State.Values[UniversalInputId.LeftStick].Vector2.Y, 0.0001);
            Assert.IsTrue(controller.State.Values[UniversalInputId.LeftTouchSurfaceClick].Pressed);
            Assert.AreEqual(Math.PI, controller.State.Values[UniversalInputId.Gyroscope].Vector3.X, 0.0001);
            Assert.AreEqual(9.80665, controller.State.Values[UniversalInputId.Accelerometer].Vector3.X, 0.0001);
        }

        [TestMethod]
        public void NativeSteamControllerDisconnectionStopsLiveStatePublication()
        {
            FakeSteamStateSource source = new FakeSteamStateSource
            {
                Connected = true,
                State = new SteamControllerState { A = true },
            };
            using SteamControllerUniversalController controller = new SteamControllerUniversalController(source);
            Assert.IsTrue(controller.State.Values[UniversalInputId.FaceButtonSouth].Pressed);

            source.Connected = false;
            controller.Refresh();

            Assert.AreEqual(UniversalControllerConnectionState.Disconnected, controller.ConnectionState);
            Assert.IsFalse(controller.State.IsConnected);
            Assert.AreEqual(0, controller.State.Values.Count);
        }

        [TestMethod]
        public void NativeSteamAdapterDisposalDoesNotDisposeBorrowedReader()
        {
            FakeSteamStateSource source = new FakeSteamStateSource { Connected = true, Owns = false };
            new SteamControllerUniversalController(source).Dispose();

            Assert.IsFalse(source.Disposed);
        }

        [TestMethod]
        public void NativeSteamAdapterDisposesOwnedSource()
        {
            FakeSteamStateSource source = new FakeSteamStateSource { Connected = true, Owns = true };
            new SteamControllerUniversalController(source).Dispose();

            Assert.IsTrue(source.Disposed);
        }

        [TestMethod]
        public void ArbitrationKeepsOriginalSteamControllerOnNativeBackend()
        {
            IUniversalController native = CreateController(
                UniversalControllerBackendIds.SteamControllerNative,
                "native-1",
                true);
            IUniversalController sdl = CreateController(
                UniversalControllerBackendIds.Sdl3,
                "sdl-1",
                true);
            IUniversalController xbox = CreateController(
                UniversalControllerBackendIds.Sdl3,
                "sdl-2",
                false);

            IReadOnlyList<IUniversalController> selected =
                UniversalBackendArbitrator.SelectAuthoritativeControllers(new[] { sdl, native, xbox });

            Assert.AreEqual(2, selected.Count);
            Assert.IsTrue(selected.Contains(native));
            Assert.IsTrue(selected.Contains(xbox));
            Assert.IsFalse(selected.Contains(sdl));
        }

        [TestMethod]
        public void ArbitrationDoesNotCollapseIdenticalModelsWithDifferentSessions()
        {
            IUniversalController first = CreateController(UniversalControllerBackendIds.Sdl3, "1", false, 0x045E, 0x02EA);
            IUniversalController second = CreateController(UniversalControllerBackendIds.Sdl3, "2", false, 0x045E, 0x02EA);

            IReadOnlyList<IUniversalController> selected =
                UniversalBackendArbitrator.SelectAuthoritativeControllers(new[] { first, second });

            Assert.AreEqual(2, selected.Count);
        }

        [TestMethod]
        public void ManagerSuppressesDuplicateBackendSessionIds()
        {
            FakeUniversalBackend backend = new FakeUniversalBackend(
                CreateController(UniversalControllerBackendIds.Sdl3, "same", false),
                CreateController(UniversalControllerBackendIds.Sdl3, "same", false));
            using UniversalControllerManager manager = new UniversalControllerManager(new[] { backend });
            manager.Start(out _);

            Assert.AreEqual(1, manager.Controllers.Count);
        }

        [TestMethod]
        public void ManagerOmitsDisconnectedAndSuppressedControllers()
        {
            UniversalController connected = (UniversalController)CreateController(
                UniversalControllerBackendIds.Sdl3, "connected", false);
            UniversalController disconnected = (UniversalController)CreateController(
                UniversalControllerBackendIds.Sdl3, "disconnected", false);
            UniversalController suppressed = (UniversalController)CreateController(
                UniversalControllerBackendIds.Sdl3, "suppressed", false);
            disconnected.MarkDisconnected();
            suppressed.MarkSuppressed();

            FakeUniversalBackend backend = new FakeUniversalBackend(connected, disconnected, suppressed);
            using UniversalControllerManager manager = new UniversalControllerManager(new[] { backend });
            manager.Start(out _);

            Assert.AreEqual(1, manager.Controllers.Count);
            Assert.AreSame(connected, manager.Controllers[0]);
        }

        [TestMethod]
        public void ManagerAnnouncesAChangeOnlyWhenTheControllerSetMoves()
        {
            UniversalController first = (UniversalController)CreateController(
                UniversalControllerBackendIds.Sdl3, "first", false);
            UniversalController second = (UniversalController)CreateController(
                UniversalControllerBackendIds.Sdl3, "second", false);
            FakeUniversalBackend backend = new FakeUniversalBackend(first, second);
            using UniversalControllerManager manager = new UniversalControllerManager(new[] { backend });
            manager.Start(out _);

            int announcements = 0;
            manager.ControllersChanged += (_, _) => announcements++;

            // Refresh runs on every mapping tick; a settled controller set must
            // not make every listener redo its reconciliation work.
            manager.Refresh();
            manager.Refresh();
            manager.Refresh();
            Assert.AreEqual(0, announcements);

            second.MarkDisconnected();
            manager.Refresh();
            Assert.AreEqual(1, announcements);
            Assert.AreEqual(1, manager.Controllers.Count);

            manager.Refresh();
            Assert.AreEqual(1, announcements);
        }

        [TestMethod]
        public void KnownVirtualOutputDevicesAreSuppressedBeforeSelection()
        {
            SdlRawGamepadInfo info = CreateSdlDevice(vendorId: 0, productId: 0);
            info.Name = "Xbox 360 Controller for Windows";
            info.MappingName = "xinput";
            info.DevicePath = @"usbip\viiper\virtual-xbox";

            Assert.IsTrue(SdlUniversalStateTranslator.IsKnownVirtualOutputController(info));
            Assert.IsTrue(new SdlUniversalStateTranslator().ShouldSuppressForNativeSteamController(info));
        }

        [TestMethod]
        public void UsbIpPathAloneDoesNotSuppressRealController()
        {
            SdlRawGamepadInfo info = CreateSdlDevice();
            info.Name = "DualSense Wireless Controller";
            info.MappingName = "ps5";
            info.DevicePath = @"usbip\remote\physical-dualsense";

            Assert.IsFalse(SdlUniversalStateTranslator.IsKnownVirtualOutputController(info));
            Assert.IsFalse(new SdlUniversalStateTranslator().ShouldSuppressForNativeSteamController(info));
        }

        [TestMethod]
        public void PhysicalXboxWithVirtualPathIsNotSuppressed()
        {
            SdlRawGamepadInfo info = CreateSdlDevice(vendorId: 0x045E, productId: 0x0B13);
            info.Name = "Xbox Wireless Controller";
            info.MappingName = "Xbox One";
            info.DevicePath = @"hid\vid_045e&pid_0b13\virtual-interface";

            Assert.IsFalse(SdlUniversalStateTranslator.IsKnownVirtualOutputController(info));
            Assert.IsFalse(new SdlUniversalStateTranslator().ShouldSuppressForNativeSteamController(info));
        }

        [TestMethod]
        public void ExplicitVirtualOutputMarkerStillSuppressesHardwareIds()
        {
            SdlRawGamepadInfo info = CreateSdlDevice(vendorId: 0x045E, productId: 0x028E);
            info.Name = "Xbox 360 Controller for Windows";
            info.MappingName = "xinput";
            info.DevicePath = @"hid\fakerinput\slot-1";

            Assert.IsTrue(SdlUniversalStateTranslator.IsKnownVirtualOutputController(info));
            Assert.IsTrue(new SdlUniversalStateTranslator().ShouldSuppressForNativeSteamController(info));
        }

        [TestMethod]
        public void SdlEnumerationIncludesJoystickGamepads()
        {
            IReadOnlyList<uint> ids = Sdl3NativeDiagnosticApi.MergeGamepadInstanceIds(
                new uint[] { 5 },
                1,
                new uint[] { 7, 9, 5 },
                3,
                id => id != 9);

            CollectionAssert.AreEqual(new uint[] { 5, 7 }, ids.ToArray());
        }

        [TestMethod]
        public void UsbIpOutputIdentityStillSuppressesVirtualController()
        {
            SdlRawGamepadInfo info = CreateSdlDevice(vendorId: 0, productId: 0);
            info.Name = "PS4 Controller";
            info.MappingName = "ps4";
            info.DevicePath = @"usbip\shared\slot-1";

            Assert.IsTrue(SdlUniversalStateTranslator.IsKnownVirtualOutputController(info));
        }

        [TestMethod]
        public void SteamNativeBackendAddsHotpluggedSources()
        {
            FakeSteamStateSource first = new FakeSteamStateSource
            {
                SessionId = "steam-one",
                Connected = true,
                State = new SteamControllerState(),
            };
            using SteamControllerUniversalBackend backend =
                new SteamControllerUniversalBackend(new[] { first });
            Assert.IsTrue(backend.Start(out string error), error);
            Assert.AreEqual(1, backend.Controllers.Count);

            FakeSteamStateSource second = new FakeSteamStateSource
            {
                SessionId = "steam-two",
                DevicePath = @"hid\vid_28de&pid_1102&mi_02",
                Connected = true,
                State = new SteamControllerState(),
            };

            backend.RefreshSources(new[] { second });

            Assert.AreEqual(2, backend.Controllers.Count);
            Assert.IsTrue(backend.Controllers.Any(item =>
                item.Identity.BackendSessionId == "steam-two" &&
                item.ConnectionState == UniversalControllerConnectionState.Connected));
        }

        [TestMethod]
        public void UnknownIdentityFieldsRemainUnknown()
        {
            UniversalDeviceIdentity identity = new UniversalDeviceIdentity("sdl3", "42");

            Assert.IsNull(identity.VendorId);
            Assert.IsNull(identity.ProductId);
            Assert.AreEqual(string.Empty, identity.SerialNumber);
            Assert.AreEqual(string.Empty, identity.StrongPhysicalKey);
        }

        private static ControllerInputDescriptor Descriptor(UniversalInputId id)
        {
            return new ControllerInputDescriptor(id, UniversalInputCatalog.GetMetadata(id).ValueKind);
        }

        private static SdlRawGamepadInfo CreateSdlDevice(
            uint instanceId = 1,
            ushort vendorId = 0x1234,
            ushort productId = 0x5678)
        {
            return new SdlRawGamepadInfo
            {
                InstanceId = instanceId,
                Name = "Synthetic SDL Pad",
                Guid = $"guid-{instanceId}",
                VendorId = vendorId,
                ProductId = productId,
                SerialNumber = string.Empty,
                BestEffortPersistentKey = $"guid-{instanceId}|vid-{vendorId:X4}|pid-{productId:X4}|serial-unknown",
                IsMappedGamepad = true,
                IdentityNotes = "test identity",
            };
        }

        // Modelled on what SDL actually reports for the pad this app plugs in for
        // Xbox 360 output, captured from a running session: an XInput slot in
        // place of a device path, and Microsoft's own vendor and product.
        private static SdlRawGamepadInfo CreateVirtualXbox360Pad(uint instanceId)
        {
            SdlRawGamepadInfo info = CreateSdlDevice(instanceId, 0x045E, 0x028E);
            info.Name = "Xbox 360 Controller";
            info.DevicePath = "XInput#0";
            return info;
        }

        private static IUniversalController CreateController(
            string backend,
            string session,
            bool originalSteam,
            ushort? vendorId = null,
            ushort? productId = null)
        {
            UniversalDeviceIdentity deviceIdentity = new UniversalDeviceIdentity(
                backend,
                session,
                vendorId.HasValue && productId.HasValue
                    ? $"vid-{vendorId.Value:X4}|pid-{productId.Value:X4}"
                    : string.Empty,
                vendorId,
                productId,
                string.Empty,
                string.Empty,
                string.Empty,
                originalSteam);

            return new UniversalController(
                new UniversalControllerIdentity(Guid.NewGuid(), backend, session, deviceIdentity, DateTimeOffset.UtcNow),
                new ControllerCapabilities(new ControllerDisplayInfo("Pad"), new[] { Descriptor(UniversalInputId.FaceButtonSouth) }),
                new UniversalControllerStateSnapshot(
                    DateTimeOffset.UtcNow,
                    1,
                    true,
                    new Dictionary<UniversalInputId, UniversalInputValue>
                    {
                        [UniversalInputId.FaceButtonSouth] = UniversalInputValue.DigitalButton(false),
                    }));
        }

        private sealed class FakeSteamStateSource : ISteamControllerNativeStateSource
        {
            public string SessionId { get; set; } = "steam-session";
            public string DisplayName { get; set; } = "Steam Controller";
            public string DevicePath { get; set; } = @"hid\vid_28de&pid_1102";
            public string SerialNumber { get; set; } = string.Empty;
            public ushort? VendorId { get; set; } = OriginalSteamControllerIdentity.ValveVendorId;
            public ushort? ProductId { get; set; } = OriginalSteamControllerIdentity.WiredProductId;
            public bool Connected { get; set; }
            public bool IsConnected => Connected;
            public bool Owns { get; set; }
            public bool OwnsReader => Owns;
            public int? BatteryPercent { get; set; }
            public bool Disposed { get; private set; }
            public SteamControllerState State { get; set; }

            public SteamControllerState ReadState() => State;
            public void Dispose() => Disposed = true;
        }

        private sealed class FakeSdlDiagnosticApi : ISdlDiagnosticApi
        {
            private readonly Dictionary<uint, SdlRawGamepadInfo> devices = new Dictionary<uint, SdlRawGamepadInfo>();
            private readonly Queue<SdlDiagnosticEvent> events = new Queue<SdlDiagnosticEvent>();
            private readonly Dictionary<IntPtr, uint> handles = new Dictionary<IntPtr, uint>();

            public SdlDiagnosticVersionInfo VersionInfo { get; } = new SdlDiagnosticVersionInfo();
            public Dictionary<uint, int> OpenCount { get; } = new Dictionary<uint, int>();
            public List<uint> ClosedInstances { get; } = new List<uint>();

            public string EnumerationError { get; set; } = string.Empty;

            public void AddDevice(SdlRawGamepadInfo info) => devices[info.InstanceId] = info;
            public void RemoveDevice(uint instanceId) => devices.Remove(instanceId);
            public void QueueEvent(SdlDiagnosticEvent diagnosticEvent) => events.Enqueue(diagnosticEvent);
            public bool Initialise(out string error) { error = string.Empty; return true; }
            public void Shutdown() { }

            public IReadOnlyList<uint> EnumerateGamepads(out string error)
            {
                error = EnumerationError;
                return string.IsNullOrEmpty(EnumerationError)
                    ? devices.Keys.ToList()
                    : new List<uint>();
            }

            public SdlRawGamepadInfo QueryGamepadInfo(uint instanceId, SdlGamepadHandle handle) => devices[instanceId].Clone();

            public SdlGamepadHandle OpenGamepad(uint instanceId, out string error)
            {
                OpenCount.TryGetValue(instanceId, out int count);
                OpenCount[instanceId] = count + 1;
                IntPtr handle = new IntPtr(instanceId + 1000);
                handles[handle] = instanceId;
                error = string.Empty;
                return new SdlGamepadHandle(handle);
            }

            public void CloseGamepad(SdlGamepadHandle handle)
            {
                if (handles.TryGetValue(handle.NativeHandle, out uint instanceId))
                {
                    ClosedInstances.Add(instanceId);
                }
            }

            public bool PollEvent(out SdlDiagnosticEvent diagnosticEvent)
            {
                if (events.Count == 0)
                {
                    diagnosticEvent = null;
                    return false;
                }

                diagnosticEvent = events.Dequeue();
                return true;
            }

            public void RefreshGamepads() { }
            public void RefreshSensors() { }
            public void RefreshLiveState(SdlGamepadHandle handle, SdlRawGamepadInfo info) { }

            public bool HasRumble { get; set; }
            public List<(ushort Low, ushort High, uint DurationMs)> Rumbles { get; } = new List<(ushort, ushort, uint)>();
            public bool GamepadHasRumble(SdlGamepadHandle handle) => HasRumble;

            public bool RumbleGamepad(SdlGamepadHandle handle, ushort lowFrequency, ushort highFrequency, uint durationMs)
            {
                Rumbles.Add((lowFrequency, highFrequency, durationMs));
                return HasRumble;
            }
        }

        private sealed class FakeUniversalBackend : IUniversalControllerBackend
        {
            public string BackendName => "fake";
            public IReadOnlyList<IUniversalController> Controllers { get; }
            public event EventHandler ControllersChanged;

            public FakeUniversalBackend(params IUniversalController[] controllers)
            {
                Controllers = controllers;
            }

            public bool Start(out string error)
            {
                error = string.Empty;
                ControllersChanged?.Invoke(this, EventArgs.Empty);
                return true;
            }

            public void Refresh() { }
            public void Stop() { }
            public void Dispose() { }
        }
    }
}

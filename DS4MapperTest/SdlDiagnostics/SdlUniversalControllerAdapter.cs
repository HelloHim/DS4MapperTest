using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using NLog;
using DS4MapperTest.Universal;

namespace DS4MapperTest.SdlDiagnostics
{
    internal enum SdlUniversalTouchSurfaceTarget
    {
        Primary,
        Left,
        Right,
    }

    internal interface ISdlTouchpadMappingPolicy
    {
        IReadOnlyDictionary<int, SdlUniversalTouchSurfaceTarget> MapTouchpads(SdlRawGamepadInfo info);
    }

    internal sealed class DefaultSdlTouchpadMappingPolicy : ISdlTouchpadMappingPolicy
    {
        public IReadOnlyDictionary<int, SdlUniversalTouchSurfaceTarget> MapTouchpads(SdlRawGamepadInfo info)
        {
            if (info?.Touchpads == null || info.Touchpads.Count == 0)
            {
                return new ReadOnlyDictionary<int, SdlUniversalTouchSurfaceTarget>(
                    new Dictionary<int, SdlUniversalTouchSurfaceTarget>());
            }

            if (info.Touchpads.Count == 1)
            {
                return new ReadOnlyDictionary<int, SdlUniversalTouchSurfaceTarget>(
                    new Dictionary<int, SdlUniversalTouchSurfaceTarget>
                    {
                        [info.Touchpads[0].TouchpadIndex] = SdlUniversalTouchSurfaceTarget.Primary,
                    });
            }

            if (info.Touchpads.Count == 2)
            {
                return new ReadOnlyDictionary<int, SdlUniversalTouchSurfaceTarget>(
                    new Dictionary<int, SdlUniversalTouchSurfaceTarget>
                    {
                        [info.Touchpads[0].TouchpadIndex] = SdlUniversalTouchSurfaceTarget.Left,
                        [info.Touchpads[1].TouchpadIndex] = SdlUniversalTouchSurfaceTarget.Right,
                    });
            }

            // Do not assign more complex layouts without verified device metadata.
            return new ReadOnlyDictionary<int, SdlUniversalTouchSurfaceTarget>(
                new Dictionary<int, SdlUniversalTouchSurfaceTarget>());
        }
    }

    internal sealed class SdlUniversalStateTranslator
    {
        private static readonly IReadOnlyDictionary<string, UniversalInputId> ButtonMap =
            new Dictionary<string, UniversalInputId>(StringComparer.OrdinalIgnoreCase)
            {
                ["South"] = UniversalInputId.FaceButtonSouth,
                ["East"] = UniversalInputId.FaceButtonEast,
                ["West"] = UniversalInputId.FaceButtonWest,
                ["North"] = UniversalInputId.FaceButtonNorth,
                ["DpadUp"] = UniversalInputId.DPadUp,
                ["DpadDown"] = UniversalInputId.DPadDown,
                ["DpadLeft"] = UniversalInputId.DPadLeft,
                ["DpadRight"] = UniversalInputId.DPadRight,
                ["LeftShoulder"] = UniversalInputId.LeftShoulder,
                ["RightShoulder"] = UniversalInputId.RightShoulder,
                ["LeftStick"] = UniversalInputId.LeftStickClick,
                ["RightStick"] = UniversalInputId.RightStickClick,
                ["LeftStickTouch"] = UniversalInputId.LeftStickTouch,
                ["RightStickTouch"] = UniversalInputId.RightStickTouch,
                ["LeftStickTouchSensor"] = UniversalInputId.LeftStickTouch,
                ["RightStickTouchSensor"] = UniversalInputId.RightStickTouch,
                ["LeftStickCapsense"] = UniversalInputId.LeftStickTouch,
                ["RightStickCapsense"] = UniversalInputId.RightStickTouch,
                ["Start"] = UniversalInputId.Menu,
                ["Back"] = UniversalInputId.View,
                ["Guide"] = UniversalInputId.System,
                ["Touchpad"] = UniversalInputId.PrimaryTouchSurfaceClick,
                ["RightPaddle1"] = UniversalInputId.RightRearPrimary,
                ["LeftPaddle1"] = UniversalInputId.LeftRearPrimary,
                ["RightPaddle2"] = UniversalInputId.RightRearSecondary,
                ["LeftPaddle2"] = UniversalInputId.LeftRearSecondary,
                ["Misc1"] = UniversalInputId.MiscButton1,
                ["Misc2"] = UniversalInputId.MiscButton2,
                ["Misc3"] = UniversalInputId.MiscButton3,
                ["Misc4"] = UniversalInputId.MiscButton4,
                ["Misc5"] = UniversalInputId.MiscButton5,
                ["Misc6"] = UniversalInputId.MiscButton6,
            };

        private readonly ISdlTouchpadMappingPolicy touchpadMappingPolicy;

        public SdlUniversalStateTranslator(ISdlTouchpadMappingPolicy touchpadMappingPolicy = null)
        {
            this.touchpadMappingPolicy = touchpadMappingPolicy ?? new DefaultSdlTouchpadMappingPolicy();
        }

        public UniversalDeviceIdentity CreateDeviceIdentity(SdlRawGamepadInfo info)
        {
            return new UniversalDeviceIdentity(
                UniversalControllerBackendIds.Sdl3,
                info.InstanceId.ToString(),
                info.BestEffortPersistentKey,
                info.VendorId,
                info.ProductId,
                info.SerialNumber,
                info.DevicePath,
                info.Guid,
                OriginalSteamControllerIdentity.IsOriginalSteamController(info.VendorId, info.ProductId),
                info.IdentityNotes);
        }

        public ControllerCapabilities CreateCapabilities(SdlRawGamepadInfo info)
        {
            List<ControllerInputDescriptor> descriptors = new List<ControllerInputDescriptor>();
            string nativeId = info.InstanceId.ToString();

            foreach (SdlRawButtonState button in info.Buttons.Where(item => item.Supported))
            {
                if (TryMapButton(info, button.Name, out UniversalInputId inputId))
                {
                    inputId = ApplyFaceButtonSwap(info, inputId);
                    AddDescriptor(descriptors, inputId, info, $"button:{button.Name}", button.Name);
                }
            }

            if (HasAxis(info, "LeftX") && HasAxis(info, "LeftY"))
            {
                AddDescriptor(descriptors, UniversalInputId.LeftStick, info, "axes:LeftX,LeftY", "Left Stick");
            }

            if (HasAxis(info, "RightX") && HasAxis(info, "RightY"))
            {
                AddDescriptor(descriptors, UniversalInputId.RightStick, info, "axes:RightX,RightY", "Right Stick");
            }

            if (HasAxis(info, "LeftTrigger"))
            {
                AddDescriptor(descriptors, UniversalInputId.LeftTrigger, info, "axis:LeftTrigger", "Left Trigger");
            }

            if (HasAxis(info, "RightTrigger"))
            {
                AddDescriptor(descriptors, UniversalInputId.RightTrigger, info, "axis:RightTrigger", "Right Trigger");
            }

            foreach (KeyValuePair<int, SdlUniversalTouchSurfaceTarget> mapping in touchpadMappingPolicy.MapTouchpads(info))
            {
                AddDescriptor(descriptors, TouchSurfaceId(mapping.Value), info, $"touchpad:{mapping.Key}", TouchLabel(mapping.Value));
                AddDescriptor(descriptors, TouchContactId(mapping.Value), info,
                    $"touchpad:{mapping.Key}:touch", $"{TouchLabel(mapping.Value)} Touch");
                if (mapping.Value == SdlUniversalTouchSurfaceTarget.Primary)
                {
                    AddDescriptor(descriptors, UniversalInputId.LeftTouchSurface, info, $"touchpad:{mapping.Key}:left", "Left Touchpad");
                    AddDescriptor(descriptors, UniversalInputId.RightTouchSurface, info, $"touchpad:{mapping.Key}:right", "Right Touchpad");
                    AddDescriptor(descriptors, UniversalInputId.LeftTouchSurfaceClick, info, $"touchpad:{mapping.Key}:left-click", "Left Touchpad Click");
                    AddDescriptor(descriptors, UniversalInputId.RightTouchSurfaceClick, info, $"touchpad:{mapping.Key}:right-click", "Right Touchpad Click");
                    AddDescriptor(descriptors, UniversalInputId.LeftTouchContact, info, $"touchpad:{mapping.Key}:left-touch", "Left Touchpad Touch");
                    AddDescriptor(descriptors, UniversalInputId.RightTouchContact, info, $"touchpad:{mapping.Key}:right-touch", "Right Touchpad Touch");
                }
                else
                {
                    AddDescriptor(descriptors, TouchClickId(mapping.Value), info,
                        $"touchpad:{mapping.Key}:click", $"{TouchLabel(mapping.Value)} Click");
                }
            }

            AddDualPadAliasDescriptors(descriptors, info);

            if (HasEnabledSensor(info, "Gyro"))
            {
                AddDescriptor(descriptors, UniversalInputId.Gyroscope, info, "sensor:Gyro", "Gyro");
            }

            if (HasEnabledSensor(info, "Accel"))
            {
                AddDescriptor(descriptors, UniversalInputId.Accelerometer, info, "sensor:Accel", "Accelerometer");
            }

            return new ControllerCapabilities(CreateDisplayInfo(info), descriptors,
                ResolveMotionSampleRate(info));
        }

        // The fastest enabled motion sensor decides how often this device has
        // something new to say. SDL reports it per sensor, and gyro and
        // accelerometer do not have to agree.
        private static double? ResolveMotionSampleRate(SdlRawGamepadInfo info)
        {
            if (info?.Sensors == null) return null;

            double best = 0.0;
            foreach (SdlRawSensorState sensor in info.Sensors)
            {
                if (sensor.Supported && sensor.Enabled && sensor.DataRateHz > best)
                {
                    best = sensor.DataRateHz;
                }
            }

            return best > 0.0 ? best : null;
        }

        public UniversalControllerStateSnapshot CreateState(
            SdlRawGamepadInfo info,
            ControllerCapabilities capabilities,
            bool connected,
            long sequence,
            DateTimeOffset timestampUtc)
        {
            if (!connected)
            {
                return new UniversalControllerStateSnapshot(
                    timestampUtc,
                    sequence,
                    false,
                    new Dictionary<UniversalInputId, UniversalInputValue>());
            }

            Dictionary<UniversalInputId, UniversalInputValue> values =
                new Dictionary<UniversalInputId, UniversalInputValue>();

            foreach (SdlRawButtonState button in info.Buttons.Where(item => item.Supported))
            {
                if (TryMapButton(info, button.Name, out UniversalInputId inputId))
                {
                    inputId = ApplyFaceButtonSwap(info, inputId);
                    if (capabilities.Supports(inputId))
                    {
                        values[inputId] = UniversalInputValue.DigitalButton(button.Pressed);
                    }
                }
            }

            AddDerivedDualPadButtonAliases(info, capabilities, values);

            AddStickValue(info, capabilities, values, UniversalInputId.LeftStick, "LeftX", "LeftY");
            AddStickValue(info, capabilities, values, UniversalInputId.RightStick, "RightX", "RightY");
            AddTriggerValue(info, capabilities, values, UniversalInputId.LeftTrigger, "LeftTrigger");
            AddTriggerValue(info, capabilities, values, UniversalInputId.RightTrigger, "RightTrigger");
            AddTouchpadValues(info, capabilities, values);
            AddSensorValue(info, capabilities, values, UniversalInputId.Gyroscope, "Gyro");
            AddSensorValue(info, capabilities, values, UniversalInputId.Accelerometer, "Accel");

            return new UniversalControllerStateSnapshot(
                timestampUtc,
                sequence,
                true,
                values);
        }

        public bool ShouldSuppressForNativeSteamController(SdlRawGamepadInfo info)
        {
            return OriginalSteamControllerIdentity.IsOriginalSteamController(info.VendorId, info.ProductId) ||
                IsKnownVirtualOutputController(info);
        }

        public static bool IsKnownVirtualOutputController(SdlRawGamepadInfo info)
        {
            string text = $"{info?.Name} {info?.MappingName} {info?.DevicePath}".ToLowerInvariant();
            bool hasKnownPhysicalHardwareId = HasKnownPhysicalHardwareId(info);
            bool hasExplicitVirtualMarker =
                text.Contains("fakerinput") ||
                text.Contains("viiper") ||
                text.Contains("vigem") ||
                text.Contains("nefarius");
            bool hasGenericVirtualMarker =
                !hasKnownPhysicalHardwareId &&
                text.Contains("virtual");
            bool hasUsbIpOutputIdentity =
                text.Contains("usbip") &&
                HasVirtualOutputIdentity(info, text);

            return hasExplicitVirtualMarker ||
                hasGenericVirtualMarker ||
                hasUsbIpOutputIdentity ||
                IsVirtualDevicePath(info?.DevicePath) ||
                (!hasKnownPhysicalHardwareId &&
                    (text.Contains("virtual xbox") ||
                    text.Contains("virtual dualshock") ||
                    text.Contains("virtual dualsense")));
        }

        private static bool HasVirtualOutputIdentity(SdlRawGamepadInfo info, string text)
        {
            if (info == null ||
                HasKnownPhysicalHardwareId(info))
            {
                return false;
            }

            return text.Contains("xbox 360 controller for windows") ||
                text.Contains("dualshock 4") ||
                text.Contains("ps4 controller") ||
                text.Contains("dualsense") ||
                text.Contains("switch pro controller 2");
        }

        private static bool HasKnownPhysicalHardwareId(SdlRawGamepadInfo info)
        {
            return (info.VendorId.HasValue && info.VendorId.Value != 0) ||
                (info.ProductId.HasValue && info.ProductId.Value != 0);
        }

        // Our own Xbox 360 output pad as SDL sees it: vendor and product of a real
        // Microsoft pad, and an XInput slot in place of a device path. A genuine
        // Xbox 360 controller is identical on all three counts, so this narrows
        // the field to candidates and cannot decide ownership by itself. The
        // caller settles that against VirtualOutputPadRegistry.
        private const ushort MicrosoftVendorId = 0x045E;
        private const ushort Xbox360ProductId = 0x028E;

        public static bool LooksLikeXInputXbox360Pad(SdlRawGamepadInfo info)
        {
            return info != null &&
                info.VendorId.HasValue && info.VendorId.Value == MicrosoftVendorId &&
                info.ProductId.HasValue && info.ProductId.Value == Xbox360ProductId &&
                (info.DevicePath ?? string.Empty).StartsWith("XInput", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsVirtualDevicePath(string devicePath)
        {
            if (string.IsNullOrWhiteSpace(devicePath))
            {
                return false;
            }

            try
            {
                return Util.CheckIfVirtualDevice(devicePath);
            }
            catch
            {
                return false;
            }
        }

        private static void AddDescriptor(
            List<ControllerInputDescriptor> descriptors,
            UniversalInputId inputId,
            SdlRawGamepadInfo info,
            string nativeElement,
            string nativeLabel)
        {
            if (descriptors.Any(item => item.InputId == inputId))
            {
                return;
            }

            UniversalInputMetadata metadata = UniversalInputCatalog.GetMetadata(inputId);
            descriptors.Add(new ControllerInputDescriptor(
                inputId,
                metadata.ValueKind,
                true,
                nativeLabel,
                string.Empty,
                new ControllerInputSource(
                    UniversalControllerBackendIds.Sdl3,
                    info.InstanceId.ToString(),
                    nativeElement)));
        }

        private static ControllerDisplayInfo CreateDisplayInfo(SdlRawGamepadInfo info)
        {
            string family = InferFamily(info);
            return new ControllerDisplayInfo(
                string.IsNullOrWhiteSpace(info.Name) ? $"SDL gamepad {info.InstanceId}" : info.Name,
                family,
                string.IsNullOrWhiteSpace(family) ? ControllerDisplayInfo.GenericGlyphFamily : family);
        }

        private static string InferFamily(SdlRawGamepadInfo info)
        {
            string text = $"{info.Name} {info.MappingName}".ToLowerInvariant();
            if (text.Contains("xbox")) return "xbox";
            if (text.Contains("playstation") || text.Contains("dualshock") || text.Contains("dualsense") || text.Contains("ps4") || text.Contains("ps5")) return "playstation";
            if (text.Contains("nintendo") || text.Contains("switch") || text.Contains("joy-con")) return "nintendo";
            if (text.Contains("steam")) return "steam";
            return "generic-sdl";
        }

        private static bool TryMapButton(
            SdlRawGamepadInfo info,
            string name,
            out UniversalInputId inputId)
        {
            if (HasTwoTouchpads(info) &&
                string.Equals(name, "Touchpad", StringComparison.OrdinalIgnoreCase))
            {
                inputId = UniversalInputId.LeftTouchSurfaceClick;
                return true;
            }

            return ButtonMap.TryGetValue(name ?? string.Empty, out inputId);
        }

        private static bool HasTwoTouchpads(SdlRawGamepadInfo info) =>
            info?.Touchpads?.Count == 2;

        private static UniversalInputId ApplyFaceButtonSwap(SdlRawGamepadInfo info, UniversalInputId inputId)
        {
            if (!UniversalLiveInputRoutingOptions.NintendoFaceButtonSwapEnabled ||
                InferFamily(info) == "playstation")
            {
                return inputId;
            }

            return inputId switch
            {
                UniversalInputId.FaceButtonSouth => UniversalInputId.FaceButtonEast,
                UniversalInputId.FaceButtonEast => UniversalInputId.FaceButtonSouth,
                UniversalInputId.FaceButtonWest => UniversalInputId.FaceButtonNorth,
                UniversalInputId.FaceButtonNorth => UniversalInputId.FaceButtonWest,
                _ => inputId,
            };
        }

        private static bool HasAxis(SdlRawGamepadInfo info, string name)
        {
            return info.Axes.Any(item => item.Supported &&
                string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        private static SdlRawAxisState Axis(SdlRawGamepadInfo info, string name)
        {
            return info.Axes.FirstOrDefault(item => item.Supported &&
                string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        private static bool HasEnabledSensor(SdlRawGamepadInfo info, string name)
        {
            return info.Sensors.Any(item => item.Supported &&
                item.EnableAttempted &&
                item.EnableSucceeded &&
                item.Enabled &&
                string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        private static SdlRawSensorState Sensor(SdlRawGamepadInfo info, string name)
        {
            return info.Sensors.FirstOrDefault(item => item.Supported &&
                item.EnableAttempted &&
                item.EnableSucceeded &&
                item.Enabled &&
                string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        private static void AddStickValue(
            SdlRawGamepadInfo info,
            ControllerCapabilities capabilities,
            Dictionary<UniversalInputId, UniversalInputValue> values,
            UniversalInputId inputId,
            string xName,
            string yName)
        {
            if (!capabilities.Supports(inputId)) return;

            SdlRawAxisState x = Axis(info, xName);
            SdlRawAxisState y = Axis(info, yName);
            if (x == null || y == null) return;

            values[inputId] = UniversalInputValue.Stick(
                UniversalValueNormalizer.NormalizeSignedAxis(x.RawValue),
                UniversalValueNormalizer.NormalizeSdlStickY(y.RawValue));
        }

        private static void AddTriggerValue(
            SdlRawGamepadInfo info,
            ControllerCapabilities capabilities,
            Dictionary<UniversalInputId, UniversalInputValue> values,
            UniversalInputId inputId,
            string axisName)
        {
            if (!capabilities.Supports(inputId)) return;
            SdlRawAxisState axis = Axis(info, axisName);
            if (axis != null)
            {
                values[inputId] = UniversalInputValue.AnalogAxis(
                    UniversalValueNormalizer.NormalizeSdlTrigger(axis.RawValue));
            }
        }

        private void AddTouchpadValues(
            SdlRawGamepadInfo info,
            ControllerCapabilities capabilities,
            Dictionary<UniversalInputId, UniversalInputValue> values)
        {
            foreach (KeyValuePair<int, SdlUniversalTouchSurfaceTarget> mapping in touchpadMappingPolicy.MapTouchpads(info))
            {
                UniversalInputId inputId = TouchSurfaceId(mapping.Value);
                if (!capabilities.Supports(inputId)) continue;

                SdlRawTouchpadState touchpad = info.Touchpads.FirstOrDefault(item => item.TouchpadIndex == mapping.Key);
                if (touchpad == null) continue;

                UniversalInputId clickInputId = TouchClickId(mapping.Value);
                bool clickPressed = capabilities.Supports(clickInputId) &&
                    values.TryGetValue(clickInputId, out UniversalInputValue clickValue) &&
                    clickValue.Pressed;

                values[inputId] = UniversalInputValue.TouchSurface(
                    touchpad.Fingers.Select(CreateContact),
                    clickPressed);

                UniversalInputId contactInputId = TouchContactId(mapping.Value);
                if (capabilities.Supports(contactInputId))
                {
                    values[contactInputId] = UniversalInputValue.DigitalButton(
                        touchpad.Fingers.Any(finger => finger.Active));
                }

                if (mapping.Value == SdlUniversalTouchSurfaceTarget.Primary)
                {
                    AddDerivedSinglePadHalf(values, capabilities, touchpad,
                        UniversalInputId.LeftTouchSurface,
                        UniversalInputId.LeftTouchSurfaceClick,
                        UniversalInputId.LeftTouchContact,
                        clickPressed,
                        left: true);
                    AddDerivedSinglePadHalf(values, capabilities, touchpad,
                        UniversalInputId.RightTouchSurface,
                        UniversalInputId.RightTouchSurfaceClick,
                        UniversalInputId.RightTouchContact,
                        clickPressed,
                        left: false);
                }
            }
        }

        // SDL reports the Steam Controller 2026's capacitive sensors as plain misc
        // buttons, so nothing downstream can tell which sensor a misc slot stands
        // for. The layout is fixed for the hardware, so publish the semantic input
        // alongside the misc button rather than leaving the stick touch and grip
        // sense bindings permanently unavailable.
        private static readonly IReadOnlyDictionary<string, UniversalInputId> SteamDualPadMiscAliases =
            new Dictionary<string, UniversalInputId>(StringComparer.OrdinalIgnoreCase)
            {
                ["Misc3"] = UniversalInputId.LeftStickTouch,
                ["Misc4"] = UniversalInputId.RightStickTouch,
                ["Misc5"] = UniversalInputId.LeftGripTouch,
                ["Misc6"] = UniversalInputId.RightGripTouch,
            };

        private static void AddDualPadAliasDescriptors(
            List<ControllerInputDescriptor> descriptors,
            SdlRawGamepadInfo info)
        {
            if (!IsSteamDualPadController(info)) return;

            foreach (KeyValuePair<string, UniversalInputId> alias in SteamDualPadMiscAliases)
            {
                if (info.Buttons.Any(item => item.Supported &&
                    string.Equals(item.Name, alias.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    AddDescriptor(descriptors, alias.Value, info, $"button:{alias.Key}", alias.Key);
                }
            }
        }

        private static void AddDerivedDualPadButtonAliases(
            SdlRawGamepadInfo info,
            ControllerCapabilities capabilities,
            Dictionary<UniversalInputId, UniversalInputValue> values)
        {
            if (!HasTwoTouchpads(info)) return;

            if (capabilities.Supports(UniversalInputId.RightTouchSurfaceClick) &&
                values.TryGetValue(UniversalInputId.MiscButton2, out UniversalInputValue rightClick))
            {
                values[UniversalInputId.RightTouchSurfaceClick] = rightClick;
            }

            if (!IsSteamDualPadController(info)) return;

            foreach (KeyValuePair<string, UniversalInputId> alias in SteamDualPadMiscAliases)
            {
                if (!capabilities.Supports(alias.Value)) continue;

                SdlRawButtonState button = info.Buttons.FirstOrDefault(item => item.Supported &&
                    string.Equals(item.Name, alias.Key, StringComparison.OrdinalIgnoreCase));
                if (button != null)
                {
                    values[alias.Value] = UniversalInputValue.DigitalButton(button.Pressed);
                }
            }
        }

        private static bool IsSteamDualPadController(SdlRawGamepadInfo info)
        {
            return HasTwoTouchpads(info) &&
                string.Equals(InferFamily(info), "steam", StringComparison.OrdinalIgnoreCase);
        }

        private static void AddDerivedSinglePadHalf(
            Dictionary<UniversalInputId, UniversalInputValue> values,
            ControllerCapabilities capabilities,
            SdlRawTouchpadState touchpad,
            UniversalInputId surfaceInput,
            UniversalInputId clickInput,
            UniversalInputId contactInput,
            bool physicalClickPressed,
            bool left)
        {
            UniversalTouchContact[] contacts = touchpad.Fingers
                .Where(finger => finger.Active && (left ? finger.X < 0.5f : finger.X >= 0.5f))
                .Select(CreateContact)
                .ToArray();

            bool halfTouched = contacts.Any();
            if (capabilities.Supports(contactInput))
            {
                values[contactInput] = UniversalInputValue.DigitalButton(halfTouched);
            }

            if (capabilities.Supports(surfaceInput))
            {
                values[surfaceInput] = UniversalInputValue.TouchSurface(
                    contacts,
                    physicalClickPressed && halfTouched);
            }

            // Single physical touchpads have one click switch. Side click
            // bindings fire only when that switch is pressed while an active
            // touch is on the same half. Dual-pad controllers bypass this
            // derived path and report independent pad clicks directly.
            if (capabilities.Supports(clickInput))
            {
                values[clickInput] = UniversalInputValue.DigitalButton(
                    physicalClickPressed && halfTouched);
            }
        }

        private static void AddSensorValue(
            SdlRawGamepadInfo info,
            ControllerCapabilities capabilities,
            Dictionary<UniversalInputId, UniversalInputValue> values,
            UniversalInputId inputId,
            string sensorName)
        {
            if (!capabilities.Supports(inputId)) return;

            SdlRawSensorState sensor = Sensor(info, sensorName);
            if (sensor == null)
            {
                values[inputId] = UniversalInputValue.TemporarilyUnavailable(
                    UniversalInputCatalog.GetMetadata(inputId).ValueKind);
                return;
            }

            float[] sensorValues = sensor.Values ?? Array.Empty<float>();
            double x = sensorValues.Length > 0 ? sensorValues[0] : 0;
            double y = sensorValues.Length > 1 ? sensorValues[1] : 0;
            double z = sensorValues.Length > 2 ? sensorValues[2] : 0;

            // SDL reports sensors in its own frame, which is not the one the
            // mapper's gyro frame is defined in. See SdlSensorConvention.
            values[inputId] = inputId == UniversalInputId.Gyroscope
                ? UniversalInputValue.Gyroscope(
                    SdlSensorConvention.GyroPitchToFrame(x),
                    SdlSensorConvention.GyroYawToFrame(y),
                    SdlSensorConvention.GyroRollToFrame(z))
                : UniversalInputValue.Accelerometer(
                    SdlSensorConvention.AccelXToFrame(x),
                    SdlSensorConvention.AccelYToFrame(y),
                    SdlSensorConvention.AccelZToFrame(z));
        }

        private static UniversalInputId TouchSurfaceId(SdlUniversalTouchSurfaceTarget target)
        {
            return target switch
            {
                SdlUniversalTouchSurfaceTarget.Left => UniversalInputId.LeftTouchSurface,
                SdlUniversalTouchSurfaceTarget.Right => UniversalInputId.RightTouchSurface,
                _ => UniversalInputId.PrimaryTouchSurface,
            };
        }

        // SDL reports finger positions with the origin at the pad's top-left, the
        // same way it reports a screen. Every touchpad action downstream was
        // written against the pad hardware convention, where Y grows towards the
        // top of the pad, so leaving SDL's Y alone inverted the vertical axis of
        // the whole touchpad feature set - directional bindings fired the opposite
        // cardinal, and pad mouse and stick modes moved the wrong way vertically.
        private static UniversalTouchContact CreateContact(SdlRawTouchFingerState finger)
        {
            return new UniversalTouchContact(
                finger.FingerIndex,
                finger.Active,
                finger.X,
                1.0 - finger.Y,
                finger.Pressure);
        }

        private static UniversalInputId TouchContactId(SdlUniversalTouchSurfaceTarget target)
        {
            return target switch
            {
                SdlUniversalTouchSurfaceTarget.Left => UniversalInputId.LeftTouchContact,
                SdlUniversalTouchSurfaceTarget.Right => UniversalInputId.RightTouchContact,
                _ => UniversalInputId.PrimaryTouchContact,
            };
        }

        private static UniversalInputId TouchClickId(SdlUniversalTouchSurfaceTarget target)
        {
            return target switch
            {
                SdlUniversalTouchSurfaceTarget.Left => UniversalInputId.LeftTouchSurfaceClick,
                SdlUniversalTouchSurfaceTarget.Right => UniversalInputId.RightTouchSurfaceClick,
                _ => UniversalInputId.PrimaryTouchSurfaceClick,
            };
        }

        private static string TouchLabel(SdlUniversalTouchSurfaceTarget target)
        {
            return target switch
            {
                SdlUniversalTouchSurfaceTarget.Left => "Left Touchpad",
                SdlUniversalTouchSurfaceTarget.Right => "Right Touchpad",
                _ => "Touchpad",
            };
        }
    }

    internal sealed class SdlUniversalControllerBackend : IUniversalControllerBackend
    {
        private sealed class TrackedDevice
        {
            public SdlGamepadHandle Handle { get; set; }
            public UniversalController Controller { get; set; }
            public SdlRawGamepadInfo Info { get; set; }
            public long Sequence { get; set; }
            public int MissedEnumerations { get; set; }
            public ControllerReportRateMeter ReportRate { get; } =
                new ControllerReportRateMeter();
            public DateTimeOffset RumbleSentUtc { get; set; }
        }

        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private readonly ISdlDiagnosticApi api;
        private readonly SdlUniversalStateTranslator translator;
        private readonly Func<DateTimeOffset> utcNow;
        private readonly object syncRoot = new object();
        private readonly Dictionary<uint, TrackedDevice> devices = new Dictionary<uint, TrackedDevice>();
        private readonly HashSet<uint> suppressedInstanceIds = new HashSet<uint>();

        // Instances recognised as this process's own virtual output pad. Held so
        // a device stays recognised across the enumeration reconcile that would
        // otherwise re-test it, and so the number of instances claimed can never
        // exceed the number of pads we actually plugged in: with a real Xbox 360
        // controller connected as well, the surplus one is still ours to use.
        private readonly HashSet<uint> claimedVirtualOutputInstanceIds = new HashSet<uint>();
        private static readonly TimeSpan EnumerationReconcileInterval = TimeSpan.FromMilliseconds(100);
        private const int MissedEnumerationsBeforeClose = 3;
        private DateTimeOffset nextEnumerationReconcileUtc = DateTimeOffset.MinValue;
        private IReadOnlyList<uint> lastEnumeratedInstanceIds = Array.Empty<uint>();
        private bool started;
        private bool disposed;

        private readonly List<TrackedDevice> refreshBuffer = new List<TrackedDevice>();

        // Held between calls and rebuilt only when the connected set changes.
        // UniversalControllerManager reads this on every mapping tick, and the
        // LINQ chain it replaces allocated an enumerator per operator, an array
        // and a wrapper each time to hand back a list that almost never
        // differed from the last one.
        private IReadOnlyList<IUniversalController> connectedSnapshot =
            Array.Empty<IUniversalController>();
        private bool connectedSnapshotStale = true;

        // ControllersChanged must never be raised while syncRoot is held.
        //
        // UniversalControllerManager handles it by taking its own lock and then
        // reading Controllers back off every backend, which takes syncRoot
        // again. Raising the event from under the lock therefore created the
        // pairing syncRoot then manager lock, while the manager refreshing its
        // list on any other thread holds the manager lock and then wants
        // syncRoot. Two threads reaching those in opposite orders wedge the
        // process: the mapping loop stops polling, so the controller goes
        // completely dead rather than merely missing a hotplug.
        //
        // Open/CloseDevice run under the lock, so they record that the set
        // moved and the public entry points raise a single coalesced event
        // after releasing it, which is what Start and Stop already did by hand.
        private bool controllersChangedPending;

        public string BackendName => UniversalControllerBackendIds.Sdl3;
        public IReadOnlyList<IUniversalController> Controllers
        {
            get
            {
                lock (syncRoot)
                {
                    if (connectedSnapshotStale)
                    {
                        connectedSnapshot = new ReadOnlyCollection<IUniversalController>(
                            devices.Values.Select(item => item.Controller)
                                .Where(item => item.ConnectionState == UniversalControllerConnectionState.Connected)
                                .Cast<IUniversalController>()
                                .ToArray());
                        connectedSnapshotStale = false;
                    }

                    return connectedSnapshot;
                }
            }
        }

        // Called whenever a device is added or removed, or a connection state
        // changes. Always with syncRoot held.
        private void InvalidateConnectedSnapshot()
        {
            connectedSnapshotStale = true;
        }

        // Records that the connected set moved. Callers run under syncRoot, so
        // the event itself is left for RaisePendingControllersChanged.
        private void QueueControllersChanged()
        {
            controllersChangedPending = true;
        }

        // Raises at most one ControllersChanged for everything queued since the
        // last call. Must only be called with syncRoot released.
        private void RaisePendingControllersChanged()
        {
            bool pending;
            lock (syncRoot)
            {
                pending = controllersChangedPending;
                controllersChangedPending = false;
            }

            if (pending)
            {
                ControllersChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public event EventHandler ControllersChanged;

        public SdlUniversalControllerBackend(
            ISdlDiagnosticApi api,
            SdlUniversalStateTranslator translator = null,
            Func<DateTimeOffset> utcNow = null)
        {
            this.api = api ?? throw new ArgumentNullException(nameof(api));
            this.translator = translator ?? new SdlUniversalStateTranslator();
            this.utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        }

        public bool Start(out string error)
        {
            ThrowIfDisposed();
            lock (syncRoot)
            {
                if (started)
                {
                    error = string.Empty;
                    return true;
                }

                if (!api.Initialise(out error))
                {
                    return false;
                }

                started = true;
            }

            string enumError = ReconcileEnumeratedDevices("initial enumeration");
            nextEnumerationReconcileUtc = utcNow().Add(EnumerationReconcileInterval);

            error = enumError ?? string.Empty;
            controllersChangedPending = true;
            RaisePendingControllersChanged();
            return true;
        }

        public void Refresh()
        {
            ThrowIfDisposed();
            lock (syncRoot)
            {
                // Nothing can be queued while stopped: Start and Stop both
                // drain on their way past, so returning here skips no event.
                if (!started) return;

                api.RefreshGamepads();
                api.RefreshSensors();
                while (api.PollEvent(out SdlDiagnosticEvent diagnosticEvent))
                {
                    HandleEvent(diagnosticEvent);
                }

                DateTimeOffset now = utcNow();
                if (now >= nextEnumerationReconcileUtc)
                {
                    ReconcileEnumeratedDevices("enumeration reconcile");
                    nextEnumerationReconcileUtc = now.Add(EnumerationReconcileInterval);
                }

                // Copied into a reused buffer because CloseDevice below can
                // remove entries while this is iterating. A fresh list here
                // meant one allocation per controller poll, 125 times a second.
                refreshBuffer.Clear();
                refreshBuffer.AddRange(devices.Values);

                foreach (TrackedDevice tracked in refreshBuffer)
                {
                    if (tracked.Controller.ConnectionState != UniversalControllerConnectionState.Connected)
                    {
                        continue;
                    }

                    try
                    {
                        // Closes an elapsed measurement window even when no
                        // report arrived, so a controller that has gone quiet
                        // stops advertising the rate it used to manage.
                        tracked.ReportRate.Tick(UniversalMonotonicClock.UtcNow);
                        tracked.Controller.PublishReportRate(tracked.ReportRate.MeasuredRateHz);

                        api.RefreshLiveState(tracked.Handle, tracked.Info);
                        tracked.Controller.PublishBatteryPercent(tracked.Info.BatteryPercent);
                        tracked.Sequence++;
                        tracked.Controller.PublishState(translator.CreateState(
                            tracked.Info,
                            tracked.Controller.Capabilities,
                            true,
                            tracked.Sequence,
                            UniversalMonotonicClock.UtcNow));
                        SendRumble(tracked, now);
                        SendTriggerEffect(tracked);
                    }
                    catch (Exception ex)
                    {
                        uint instanceId = tracked.Info.InstanceId;
                        CloseDevice(instanceId, "refresh failed");
                        logger.Warn($"SDL universal backend failed to refresh instance {instanceId}: {ex.Message}");
                    }
                }
            }

            RaisePendingControllersChanged();
        }

        public void Stop()
        {
            lock (syncRoot)
            {
                if (!started) return;
                foreach (uint instanceId in devices.Keys.ToArray())
                {
                    CloseDevice(instanceId, "backend stopped");
                }

                devices.Clear();
                InvalidateConnectedSnapshot();
                suppressedInstanceIds.Clear();
                claimedVirtualOutputInstanceIds.Clear();
                started = false;
                api.Shutdown();
                controllersChangedPending = true;
            }

            RaisePendingControllersChanged();
        }

        private void HandleEvent(SdlDiagnosticEvent diagnosticEvent)
        {
            switch (diagnosticEvent.Kind)
            {
                case SdlDiagnosticInputEventKind.DeviceAdded:
                    suppressedInstanceIds.Remove(diagnosticEvent.InstanceId);
                    OpenDevice(diagnosticEvent.InstanceId, "device added");
                    break;
                case SdlDiagnosticInputEventKind.DeviceRemoved:
                    suppressedInstanceIds.Remove(diagnosticEvent.InstanceId);
                    CloseDevice(diagnosticEvent.InstanceId, "device removed");
                    break;
                case SdlDiagnosticInputEventKind.DeviceRemapped:
                    suppressedInstanceIds.Remove(diagnosticEvent.InstanceId);
                    RebuildDevice(diagnosticEvent.InstanceId);
                    break;
                case SdlDiagnosticInputEventKind.UpdateComplete:
                    RecordReport(diagnosticEvent.InstanceId);
                    break;
            }
        }

        // One of these arrives per input report SDL processes for the device,
        // which is exactly the rate the mapping loop has to keep up with.
        private void RecordReport(uint instanceId)
        {
            if (!devices.TryGetValue(instanceId, out TrackedDevice tracked)) return;

            tracked.ReportRate.RecordReport(UniversalMonotonicClock.UtcNow);
            tracked.Controller.PublishReportRate(tracked.ReportRate.MeasuredRateHz);
        }

        private string ReconcileEnumeratedDevices(string reason)
        {
            IReadOnlyList<uint> instanceIds = api.EnumerateGamepads(out string enumError);

            // A controller that never comes back after a replug leaves no trace
            // otherwise: without this it is impossible to tell whether SDL stopped
            // reporting the device or the app stopped acting on what SDL reported.
            if (!instanceIds.SequenceEqual(lastEnumeratedInstanceIds))
            {
                logger.Info($"SDL universal backend enumeration changed ({reason}): [{string.Join(", ", instanceIds)}]");
                lastEnumeratedInstanceIds = instanceIds.ToArray();
            }

            foreach (uint instanceId in instanceIds)
            {
                if (!devices.ContainsKey(instanceId) &&
                    !suppressedInstanceIds.Contains(instanceId))
                {
                    OpenDevice(instanceId, reason);
                }
            }

            // Removal used to depend entirely on a GamepadRemoved event
            // arriving on this backend's poll. SDL's event queue is
            // process-wide, so any other consumer draining it (the diagnostics
            // window does) takes the event away, and a device that vanished
            // between polls stayed open and "connected" forever: its session
            // was never disposed and it kept its slot in the controller list.
            // The enumeration is authoritative, so trust it in both directions.
            //
            // Only trust an empty enumeration when it came back clean: an
            // enumeration that failed reports no devices, and dropping every
            // controller on a transient failure would be worse than waiting.
            if (instanceIds.Count == 0 && !string.IsNullOrWhiteSpace(enumError))
            {
                logger.Warn($"SDL universal backend enumeration reported: {enumError}");
                return enumError;
            }

            // A belt and braces refresh of the connected list. Adds, removals
            // and closes all invalidate it explicitly, but a controller can
            // also change state through PublishState without this class being
            // told, and reconciling runs only ten times a second, so paying for
            // one rebuild here bounds how stale the cache can get.
            InvalidateConnectedSnapshot();

            HashSet<uint> enumerated = new HashSet<uint>(instanceIds);
            foreach (TrackedDevice tracked in devices.Values.ToArray())
            {
                if (enumerated.Contains(tracked.Info.InstanceId))
                {
                    tracked.MissedEnumerations = 0;
                    continue;
                }

                // SDL can briefly stop reporting a device it is re-classifying
                // (a remap, for instance). Require a few consecutive misses so
                // a blip does not churn the session for a controller that is
                // still plugged in.
                tracked.MissedEnumerations++;
                if (tracked.MissedEnumerations >= MissedEnumerationsBeforeClose)
                {
                    CloseDevice(tracked.Info.InstanceId, "no longer enumerated");
                }
            }

            suppressedInstanceIds.RemoveWhere(item => !enumerated.Contains(item));
            claimedVirtualOutputInstanceIds.RemoveWhere(item => !enumerated.Contains(item));

            if (!string.IsNullOrWhiteSpace(enumError))
            {
                logger.Warn($"SDL universal backend enumeration reported: {enumError}");
            }

            return enumError;
        }

        private void OpenDevice(uint instanceId, string reason)
        {
            if (devices.TryGetValue(instanceId, out TrackedDevice existing))
            {
                if (existing.Controller.ConnectionState == UniversalControllerConnectionState.Connected)
                {
                    return;
                }

                // Re-opening over a disconnected entry replaced it wholesale and
                // dropped the old gamepad handle on the floor, so SDL kept the
                // device open for the rest of the session. Retire it properly.
                CloseDevice(instanceId, "reopening disconnected device");
            }

            SdlGamepadHandle handle = api.OpenGamepad(instanceId, out string error);
            if (handle.IsNull)
            {
                logger.Warn($"SDL universal backend failed to open instance {instanceId}: {error}");
                return;
            }

            SdlRawGamepadInfo info;
            try
            {
                info = api.QueryGamepadInfo(instanceId, handle);
            }
            catch (Exception ex)
            {
                try
                {
                    api.CloseGamepad(handle);
                }
                catch (Exception closeEx)
                {
                    logger.Warn($"SDL universal backend failed to close uninspected instance {instanceId}: {closeEx.Message}");
                }

                logger.Warn($"SDL universal backend failed to inspect instance {instanceId}: {ex.Message}");
                return;
            }

            if (translator.ShouldSuppressForNativeSteamController(info) ||
                IsOwnVirtualOutputPad(instanceId, info))
            {
                try
                {
                    api.CloseGamepad(handle);
                }
                catch (Exception ex)
                {
                    logger.Warn($"SDL universal backend failed to close suppressed instance {instanceId}: {ex.Message}");
                }

                logger.Info($"SDL universal backend suppressed non-authoritative instance {instanceId}: {info.Name}");
                suppressedInstanceIds.Add(instanceId);
                return;
            }

            ControllerCapabilities capabilities = translator.CreateCapabilities(info);
            UniversalDeviceIdentity deviceIdentity = translator.CreateDeviceIdentity(info);
            UniversalController controller = new UniversalController(
                new UniversalControllerIdentity(
                    Guid.NewGuid(),
                    BackendName,
                    instanceId.ToString(),
                    deviceIdentity,
                    DateTimeOffset.UtcNow),
                capabilities,
                translator.CreateState(info, capabilities, true, 1, UniversalMonotonicClock.UtcNow));
            controller.PublishRumbleSupport(SafeHasRumble(handle), "SDL reports no rumble motors for this controller");
            controller.PublishBatteryPercent(info.BatteryPercent);

            devices[instanceId] = new TrackedDevice
            {
                Handle = handle,
                Info = info,
                Controller = controller,
                Sequence = 1,
            };
            InvalidateConnectedSnapshot();

            logger.Info($"SDL universal backend opened instance {instanceId} ({reason}): {info.Name}");
            QueueControllersChanged();
        }

        // Whether this instance is the virtual pad this process plugged in for its
        // own gamepad output, rather than a controller the user wants to map.
        //
        // Nothing SDL reports can answer that: our Xbox 360 pad is meant to be
        // indistinguishable from a real one and succeeds. What settles it is that
        // we know how many we plugged in, and that the pads a user already has
        // connected are enumerated before any profile gets far enough to create
        // one. So a matching device that turns up while we hold an unclaimed pad
        // is ours, and once every pad we own is accounted for, matching devices
        // beyond that are real hardware and are left alone.
        //
        // Always called with syncRoot held.
        private bool IsOwnVirtualOutputPad(uint instanceId, SdlRawGamepadInfo info)
        {
            if (claimedVirtualOutputInstanceIds.Contains(instanceId))
            {
                return true;
            }

            if (!SdlUniversalStateTranslator.LooksLikeXInputXbox360Pad(info) ||
                claimedVirtualOutputInstanceIds.Count >= VirtualOutputPadRegistry.Xbox360PadCount)
            {
                return false;
            }

            claimedVirtualOutputInstanceIds.Add(instanceId);
            return true;
        }

        private void RebuildDevice(uint instanceId)
        {
            if (!devices.TryGetValue(instanceId, out TrackedDevice tracked))
            {
                return;
            }

            SdlRawGamepadInfo info;
            try
            {
                info = api.QueryGamepadInfo(instanceId, tracked.Handle);
            }
            catch (Exception ex)
            {
                CloseDevice(instanceId, "remap failed");
                logger.Warn($"SDL universal backend failed to remap instance {instanceId}: {ex.Message}");
                return;
            }

            tracked.Info = info;
            ControllerCapabilities capabilities = translator.CreateCapabilities(tracked.Info);
            tracked.Controller.PublishCapabilities(capabilities);
            tracked.Controller.PublishBatteryPercent(tracked.Info.BatteryPercent);
            tracked.Sequence++;
            tracked.Controller.PublishState(translator.CreateState(
                tracked.Info,
                capabilities,
                true,
                tracked.Sequence,
                UniversalMonotonicClock.UtcNow));
        }

        // A game's rumble (relayed by the mapper, UniversalController.SetRumble) to the physical gamepad. Each SDL rumble
        // has a duration; a held one is renewed before it runs out, and 0 stops it at once.
        internal const uint RumbleDurationMs = 2000;
        internal static readonly TimeSpan RumbleRenewInterval = TimeSpan.FromMilliseconds(1000);

        private void SendRumble(TrackedDevice tracked, DateTimeOffset now)
        {
            if (!tracked.Controller.SupportsRumble) return;
            bool changed = tracked.Controller.TryTakeRumble(out double low, out double high);
            bool held = low > 0.0 || high > 0.0;
            if (!changed && !(held && now - tracked.RumbleSentUtc >= RumbleRenewInterval)) return;
            if (!api.RumbleGamepad(tracked.Handle, (ushort)Math.Round(low * 0xFFFF), (ushort)Math.Round(high * 0xFFFF), held ? RumbleDurationMs : 0))
            {
                logger.Debug("SDL universal backend could not rumble " + tracked.Info.Name);
            }

            tracked.RumbleSentUtc = now;
        }


        // The DualSense adaptive trigger effects the mapper asked for (UniversalController.SetTriggerEffect), as JoyShockMapper's
        // SDLWrapper sends them: a DS5EffectsState_t with only the two trigger effects enabled (ucEnableBits1 0x04 right, 0x08
        // left), so the rumble and the lights are left alone. Other controllers refuse the packet.
        private void SendTriggerEffect(TrackedDevice tracked)
        {
            if (!tracked.Controller.TryTakeTriggerEffect(out byte[] left, out byte[] right) || left == null || right == null) return;
            byte[] packet = new byte[47];
            packet[0] = 0x04 | 0x08;
            Array.Copy(right, 0, packet, 10, Math.Min(11, right.Length));
            Array.Copy(left, 0, packet, 21, Math.Min(11, left.Length));
            try
            {
                api.SendGamepadEffect(tracked.Handle, packet);
            }
            catch (Exception ex)
            {
                logger.Debug("SDL universal backend could not send the trigger effect to " + tracked.Info.Name + ": " + ex.Message);
            }
        }

        private bool SafeHasRumble(SdlGamepadHandle handle)
        {
            try
            {
                return api.GamepadHasRumble(handle);
            }
            catch (Exception ex)
            {
                logger.Warn("SDL universal backend could not read the rumble capability: " + ex.Message);
                return false;
            }
        }

        private void CloseDevice(uint instanceId, string reason)
        {
            if (!devices.TryGetValue(instanceId, out TrackedDevice tracked))
            {
                return;
            }

            try
            {
                api.CloseGamepad(tracked.Handle);
            }
            catch (Exception ex)
            {
                logger.Warn($"SDL universal backend failed to close instance {instanceId}: {ex.Message}");
            }

            tracked.Controller.MarkDisconnected();
            devices.Remove(instanceId);
            InvalidateConnectedSnapshot();
            suppressedInstanceIds.Remove(instanceId);
            claimedVirtualOutputInstanceIds.Remove(instanceId);
            logger.Info($"SDL universal backend closed instance {instanceId} ({reason})");
            QueueControllersChanged();
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(SdlUniversalControllerBackend));
        }

        public void Dispose()
        {
            if (disposed) return;
            Stop();
            disposed = true;
        }
    }
}

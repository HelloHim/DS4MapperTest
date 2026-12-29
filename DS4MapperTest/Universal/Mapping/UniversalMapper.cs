using DS4MapperTest.ButtonActions;
using DS4MapperTest.Common;
using DS4MapperTest.DPadActions;
using DS4MapperTest.GyroActions;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.StickActions;
using DS4MapperTest.TouchpadActions;
using DS4MapperTest.TriggerActions;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Universal.Mapping
{
    public sealed class UniversalMapper : Mapper
    {
        // Single source of truth for which JoypadActionCodes an activation
        // trigger (gyro hold-to-enable/disable, chorded press, etc.) can
        // reference, and which universal input backs each one. Every entry
        // here must be one TryMapActivationCode already understands, since
        // that switch is what IsButtonActive polls at runtime.
        //
        // The misc buttons are here so everything on the Extra keybinds tab can
        // drive an activation too. Inputs with no JoypadActionCodes to carry
        // them (rear tertiary, grip touch, mute, quick access, misc axes) are
        // still left out: that enum is saved in profiles, so codes are only
        // ever appended to it.
        private static readonly (JoypadActionCodes Code, UniversalInputId Input)[] ActivationCandidates =
        {
            (JoypadActionCodes.BtnSouth, UniversalInputId.FaceButtonSouth),
            (JoypadActionCodes.BtnEast, UniversalInputId.FaceButtonEast),
            (JoypadActionCodes.BtnWest, UniversalInputId.FaceButtonWest),
            (JoypadActionCodes.BtnNorth, UniversalInputId.FaceButtonNorth),
            (JoypadActionCodes.BtnLShoulder, UniversalInputId.LeftShoulder),
            (JoypadActionCodes.BtnRShoulder, UniversalInputId.RightShoulder),
            (JoypadActionCodes.AxisLTrigger, UniversalInputId.LeftTrigger),
            (JoypadActionCodes.AxisRTrigger, UniversalInputId.RightTrigger),
            (JoypadActionCodes.LTFullPull, UniversalInputId.LeftTriggerFullPull),
            (JoypadActionCodes.RTFullPull, UniversalInputId.RightTriggerFullPull),
            (JoypadActionCodes.BtnLGrip, UniversalInputId.LeftRearPrimary),
            (JoypadActionCodes.BtnRGrip, UniversalInputId.RightRearPrimary),
            (JoypadActionCodes.BtnLGrip2, UniversalInputId.LeftRearSecondary),
            (JoypadActionCodes.BtnRGrip2, UniversalInputId.RightRearSecondary),
            (JoypadActionCodes.BtnThumbL, UniversalInputId.LeftStickClick),
            (JoypadActionCodes.BtnThumbR, UniversalInputId.RightStickClick),
            (JoypadActionCodes.LSTouch, UniversalInputId.LeftStickTouch),
            (JoypadActionCodes.RSTouch, UniversalInputId.RightStickTouch),
            (JoypadActionCodes.BtnLSideL, UniversalInputId.LeftSidePrimary),
            (JoypadActionCodes.BtnLSideR, UniversalInputId.LeftSideSecondary),
            (JoypadActionCodes.BtnRSideL, UniversalInputId.RightSidePrimary),
            (JoypadActionCodes.BtnRSideR, UniversalInputId.RightSideSecondary),
            (JoypadActionCodes.LPadTouch, UniversalInputId.LeftTouchSurface),
            (JoypadActionCodes.RPadTouch, UniversalInputId.RightTouchSurface),
            (JoypadActionCodes.LPadClick, UniversalInputId.LeftTouchSurfaceClick),
            (JoypadActionCodes.RPadClick, UniversalInputId.RightTouchSurfaceClick),
            (JoypadActionCodes.CenterPadTouch, UniversalInputId.PrimaryTouchSurface),
            (JoypadActionCodes.CenterPadClick, UniversalInputId.PrimaryTouchSurfaceClick),
            (JoypadActionCodes.BtnSelect, UniversalInputId.View),
            (JoypadActionCodes.BtnStart, UniversalInputId.Menu),
            (JoypadActionCodes.BtnMode, UniversalInputId.System),
            (JoypadActionCodes.BtnCapture, UniversalInputId.Capture),
            (JoypadActionCodes.MiscButton1, UniversalInputId.MiscButton1),
            (JoypadActionCodes.MiscButton2, UniversalInputId.MiscButton2),
            (JoypadActionCodes.MiscButton3, UniversalInputId.MiscButton3),
            (JoypadActionCodes.MiscButton4, UniversalInputId.MiscButton4),
            (JoypadActionCodes.MiscButton5, UniversalInputId.MiscButton5),
            (JoypadActionCodes.MiscButton6, UniversalInputId.MiscButton6),
            (JoypadActionCodes.MiscButton7, UniversalInputId.MiscButton7),
            (JoypadActionCodes.MiscButton8, UniversalInputId.MiscButton8),
            (JoypadActionCodes.MiscButton9, UniversalInputId.MiscButton9),
            (JoypadActionCodes.MiscButton10, UniversalInputId.MiscButton10),
            (JoypadActionCodes.MiscButton11, UniversalInputId.MiscButton11),
            (JoypadActionCodes.MiscButton12, UniversalInputId.MiscButton12),
            (JoypadActionCodes.MiscButton13, UniversalInputId.MiscButton13),
            (JoypadActionCodes.MiscButton14, UniversalInputId.MiscButton14),
            (JoypadActionCodes.MiscButton15, UniversalInputId.MiscButton15),
            (JoypadActionCodes.MiscButton16, UniversalInputId.MiscButton16),
        };

        private static readonly IReadOnlyDictionary<JoypadActionCodes, UniversalInputId> ActivationCodeToInput =
            ActivationCandidates.ToDictionary(pair => pair.Code, pair => pair.Input);

        // A single-pad controller reports its whole surface and that surface's
        // click under the same native label ("Touchpad"), which would leave two
        // identical rows in every activation list. Name them the way the rest of
        // the editor names that pad, and keep the touch/click distinction the
        // left and right region entries already spell out.
        //
        // The stick touch sensors need the same treatment for a different
        // reason: SDL publishes them as plain misc buttons, so their native
        // label is a meaningless "Misc3"/"Misc4" rather than anything a user
        // could match to a thumbstick.
        private static readonly IReadOnlyDictionary<JoypadActionCodes, string> ActivationLabelOverrides =
            new Dictionary<JoypadActionCodes, string>
            {
                [JoypadActionCodes.CenterPadTouch] = "Center Touchpad Touch",
                [JoypadActionCodes.CenterPadClick] = "Center Touchpad Click",
                [JoypadActionCodes.LSTouch] = "Left Stick Touch",
                [JoypadActionCodes.RSTouch] = "Right Stick Touch",
            };

        private UniversalControllerStateSnapshot currentSnapshot =
            UniversalControllerStateSnapshot.Disconnected();
        private UniversalControllerStateSnapshot previousSnapshot =
            UniversalControllerStateSnapshot.Disconnected();
        private TouchEventFrame previousPrimaryTouchFrame;
        private TouchEventFrame previousLeftTouchFrame;
        private TouchEventFrame previousRightTouchFrame;
        private readonly GyroCalibration gyroCalibration = new GyroCalibration();
        private bool stopped = true;

        public UniversalMapper(IUniversalController controller, UniversalProfile profile)
        {
            Controller = controller ?? throw new ArgumentNullException(nameof(controller));
            DeviceTypeOverride = ResolveDeviceType(controller);
            ConfigureUniversalBindings();
            RebuildActionTriggerItems();
            ActivateProfile(profile);
        }

        public IUniversalController Controller { get; }
        public UniversalCompiledProfile CompiledProfile { get; private set; }
        public override DeviceReaderBase BaseReader => null;
        public InputDeviceType DeviceTypeOverride { get; private set; }
        public override InputDeviceType DeviceType => DeviceTypeOverride;

        // The native Steam Controller backend feeds this mapper a frame its own
        // reader already built, so that one keeps its family's convention.
        // Everything else arrives through SDL, which normalises every
        // controller it supports into one frame regardless of the hardware, so
        // the family the device was identified as says nothing about how its
        // sensors are oriented.
        public override InputDeviceType GyroSensorConventionDeviceType =>
            Controller.Identity.BackendName == UniversalControllerBackendIds.SteamControllerNative
                ? DeviceTypeOverride
                : SdlSensorConvention.FrameDeviceType;
        public GyroCalibrationStatus GyroCalibrationStatus => gyroCalibration.Status;

        // The last frame handed to the gyro action. Exists so a test can assert
        // that calibration reaches the fields the gyro actions actually read,
        // rather than only that the arithmetic is right somewhere off to one
        // side, which is exactly how it came to be applied to the legacy
        // integer fields and not the angular ones.
        internal GyroEventFrame LastGyroFrameForTest { get; private set; }

        public void RequestGyroCalibration()
        {
            gyroCalibration.RequestCalibrationAfterDelay(1000);
        }

        public override void Start(VirtualKBMBase fakerInputHandler, VirtualKBMMapping eventInputMapping)
        {
            this.eventInputHandler = fakerInputHandler;
            this.eventInputMapping = eventInputMapping;
            stopped = false;
            RefreshViiperOutput();
        }

        public void ActivateProfile(UniversalProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));

            UniversalCompiledProfile compiled =
                UniversalProfileRuntimeCompiler.Compile(profile, Controller.Capabilities);

            if (actionProfile != null)
            {
                // Mode shifted parts go back first, so the old profile releases its own actions.
                modeShifts?.Reset();
                stickIgnoreUntilCentred.Clear();
                actionProfile.CurrentActionSet.ReleaseActions(this, true);
                ReleaseAllPendingReleaseFuns();
                SyncKeyboard();
                SyncMouseButtons();
                eventInputHandler?.Sync();
            }

            // The old profile's rumble does not carry over; a game still rumbling sends it again.
            SetRumble(0.0, 0.0);
            LoadProfileFromJson(compiled.LegacyJson, string.Empty);
            CompiledProfile = compiled;
            primaryTouchBound = profile.Bindings.Any(binding => binding.Input == UniversalInputId.PrimaryTouchSurface);
            loggedFirstVirtualState = false;
            if (eventInputHandler != null)
            {
                RefreshViiperOutput();
            }

            previousSnapshot = UniversalControllerStateSnapshot.Disconnected();
            virtualPressed.Clear();
            previousVirtualPressed.Clear();
            leftTriggerEffect.Reset();
            rightTriggerEffect.Reset();
        }

        public void ProcessSnapshot(UniversalControllerStateSnapshot snapshot)
        {
            if (stopped || quit) return;

            UniversalControllerStateSnapshot nextSnapshot =
                snapshot ?? UniversalControllerStateSnapshot.Disconnected(previousSnapshot.Sequence + 1);
            if (!nextSnapshot.IsConnected)
            {
                Stop(true);
                previousSnapshot = nextSnapshot;
                currentSnapshot = nextSnapshot;
                return;
            }

            mapperActionActive = true;
            currentSnapshot = nextSnapshot;
            mouseX = mouseY = 0.0;
            intermediateState = new IntermediateState();
            currentLatency = CalculateElapsedSeconds(currentSnapshot, previousSnapshot);
            currentRate = currentLatency > 0.0 ? 1.0 / currentLatency : 0.0;

            ProcessReleaseEvents();
            ProcessCycleChecks();

            ActionLayer currentLayer = actionProfile.CurrentActionSet.CurrentActionLayer;
            // Evaluate both trigger stages before any binding can use either as a
            // chord or gyro activation button, including a binding on the other trigger.
            PrepareTriggers(currentLayer);
            UpdateTriggerCalibration();
            SamplePressClock();
            ProcessActionSetButton(currentLayer);
            ProcessSticks(currentLayer);
            ProcessTriggers(currentLayer);
            ProcessButtons(currentLayer);
            ProcessDPad(currentLayer);
            ProcessTouchSurfaces(currentLayer);
            FlushTouchPassthrough();
            ProcessGyro(currentLayer);
            ProcessVirtualButtons(currentLayer);
            FlushJsmVirtualSticks();
            SendAdaptiveTriggers();

            gamepadSync = intermediateState.Dirty;
            ProcessSyncEvents();
            ProcessActionSetLayerChecks();
            SyncKeyboard();
            SyncMouseButtons();
            eventInputHandler?.Sync();

            previousSnapshot = currentSnapshot;
            mapperActionActive = false;
        }

        public override void Stop(bool finalSync = false)
        {
            if (stopped && quit) return;
            stopped = true;
            SetRumble(0.0, 0.0);
            base.Stop(finalSync);
            currentSnapshot = UniversalControllerStateSnapshot.Disconnected(previousSnapshot.Sequence + 1);
            previousSnapshot = currentSnapshot;
        }

        // Rumble from the game to the physical controller (JoyShockMapper's RUMBLE; the Other page's vibration
        // option, OutputGamepadSettings.ForceFeedbackEnabled). VIIPER calls these on its own threads with what the
        // game sent the virtual controller; the controller's backend sends it on (UniversalController.SetRumble).
        // The delegates live as long as the mapper, so VIIPER never holds a collected one; RemoveFeedback unhooks
        // them and stops the rumble when the option goes off, the device goes or the profile changes.
        public override void EstablishForceFeedback()
        {
            viiper360Feedback ??= (handle, leftMotor, rightMotor) => RelayRumble(leftMotor / 255.0, rightMotor / 255.0);
            viiperDS4Feedback ??= (handle, small, large, red, green, blue, flashOn, flashOff) => RelayRumble(large / 255.0, small / 255.0);
            viiperDSFeedback ??= (handle, small, large, red, green, blue, playerLeds) => RelayRumble(large / 255.0, small / 255.0);
            viiperNS2ProFeedback ??= (handle, output) => RelayRumble(ApproximateNS2ProRumbleRatio(output, true), ApproximateNS2ProRumbleRatio(output, false));
            if (!(Controller is UniversalController rumbling) || !rumbling.SupportsRumble)
            {
                string why = Controller is UniversalController known ? known.RumbleLimitation
                    : "the Steam Controller's own backend has trackpad haptics and no rumble motors, and the app does not turn rumble into haptic pulses";
                if (!loggedRumbleLimitation)
                {
                    loggedRumbleLimitation = true;
                    rumbleLogger.Info($"Vibration is on, but the game's rumble cannot reach {Controller?.DisplayInfo?.DisplayName ?? "this controller"}: {why}");
                }
            }
        }

        // Tests: the game's rumble as VIIPER would deliver it for each virtual controller type.
        internal void SimulateGameRumble(OutputContType type, byte large, byte small)
        {
            EstablishForceFeedback();
            switch (type)
            {
                case OutputContType.Xbox360: viiper360Feedback(0, large, small); break;
                case OutputContType.DualShock4: viiperDS4Feedback(0, small, large, 0, 0, 0, 0, 0); break;
                default: viiperDSFeedback(0, small, large, 0, 0, 0, 0); break;
            }
        }

        private bool loggedRumbleLimitation;
        private static readonly NLog.Logger rumbleLogger = NLog.LogManager.GetCurrentClassLogger();

        // Why the game's rumble cannot reach the physical controller, or null when it can.
        public string RumbleLimitation => Controller is UniversalController controller
            ? (controller.SupportsRumble ? null : controller.RumbleLimitation)
            : "the Steam Controller's own backend has trackpad haptics and no rumble motors, and the app does not turn rumble into haptic pulses";

        private void RelayRumble(double lowFrequency, double highFrequency)
        {
            if (actionProfile?.OutputGamepadSettings?.ForceFeedbackEnabled != true) return;
            SetRumble(lowFrequency, highFrequency);
        }

        public override void SetRumble(double ratioLeft, double ratioRight)
        {
            (Controller as UniversalController)?.SetRumble(ratioLeft, ratioRight);
        }

        private static readonly JoypadActionCodes[] pressClockCodes = ActivationCandidates.Select(pair => pair.Code).ToArray();
        protected override IReadOnlyList<JoypadActionCodes> PressClockCodes => pressClockCodes;

        public override bool IsButtonActive(JoypadActionCodes code)
        {
            if (code == JoypadActionCodes.AlwaysOn) return true;
            if (TryMapActivationCode(code, out UniversalInputId input))
            {
                if (input == UniversalInputId.LeftTrigger || input == UniversalInputId.LeftTriggerFullPull)
                {
                    return IsTriggerStagePressed("LeftTrigger", UniversalInputId.LeftTrigger,
                        UniversalInputId.LeftTriggerFullPull, input == UniversalInputId.LeftTriggerFullPull);
                }

                if (input == UniversalInputId.RightTrigger || input == UniversalInputId.RightTriggerFullPull)
                {
                    return IsTriggerStagePressed("RightTrigger", UniversalInputId.RightTrigger,
                        UniversalInputId.RightTriggerFullPull, input == UniversalInputId.RightTriggerFullPull);
                }

                return UniversalLegacyBindingMap.IsPressed(currentSnapshot, input) ||
                    TryGetAvailable(input, out UniversalInputValue activeValue) && activeValue.IsActive;
            }

            return false;
        }

        private bool IsTriggerStagePressed(string bindingId, UniversalInputId axis, UniversalInputId fullPull, bool full)
        {
            actionProfile.CurrentActionSet.CurrentActionLayer.triggerActionDict.TryGetValue(bindingId, out TriggerMapAction action);
            if (action is TriggerButtonAction button)
            {
                return !full && button.SoftPullPressed;
            }

            if (action is TriggerDualStageAction dualStage)
            {
                return full ? dualStage.fullPullActActive : dualStage.softPullActActive;
            }

            // Translate, Mouse and No Action have no button stages. Their physical
            // positions remain available as activation buttons.
            return full ? UniversalLegacyBindingMap.IsRuntimeButtonPressed(currentSnapshot, Controller.Capabilities, fullPull)
                : TryGetAvailable(axis, out UniversalInputValue value) && value.AxisValue > 0.0;
        }

        public override bool IsButtonsActiveDraft(IEnumerable<JoypadActionCodes> codes, bool andEval = true)
        {
            bool result = andEval;
            foreach (JoypadActionCodes code in codes ?? Enumerable.Empty<JoypadActionCodes>())
            {
                bool active = IsButtonActive(code);
                if (andEval && !active) return false;
                if (!andEval && active) return true;
                result = active;
            }

            return result;
        }

        public override ref TouchEventFrame GetPreviousTouchEventFrame(TouchpadActionCodes padID)
        {
            switch (padID)
            {
                case TouchpadActionCodes.Touch1:
                    return ref previousLeftTouchFrame;
                case TouchpadActionCodes.Touch2:
                    return ref previousRightTouchFrame;
                case TouchpadActionCodes.Touch3:
                    return ref previousPrimaryTouchFrame;
                default:
                    return ref previousPrimaryTouchFrame;
            }
        }

        public override double GetNormalisedTriggerPosition(TriggerSensitivityModifierTrigger trigger)
        {
            switch (trigger)
            {
                case TriggerSensitivityModifierTrigger.Left:
                    return TryGetAvailable(UniversalInputId.LeftTrigger, out UniversalInputValue left)
                        ? left.AxisValue
                        : 0.0;
                case TriggerSensitivityModifierTrigger.Right:
                    return TryGetAvailable(UniversalInputId.RightTrigger, out UniversalInputValue right)
                        ? right.AxisValue
                        : 0.0;
                default:
                    return 0.0;
            }
        }

        // Replaces the base Mapper's static "old Steam Controller defaults"
        // trigger list with one built from this specific controller's actual
        // capabilities, so activation dropdowns (gyro hold-to-enable/disable,
        // chorded press, etc.) only offer buttons the connected pad really
        // has, under that pad's own labels - e.g. separate Left/Right Stick
        // Click instead of a single ambiguous "Stick Click", and "Cross"
        // rather than "A" on a DualShock/DualSense.
        private void RebuildActionTriggerItems()
        {
            actionTriggerItems.Clear();
            actionTriggerItems.Add(new ActionTriggerItem("Always On", JoypadActionCodes.AlwaysOn));

            ControllerCapabilities capabilities = Controller.Capabilities;
            foreach ((JoypadActionCodes code, UniversalInputId input) in ActivationCandidates)
            {
                if (!UniversalLegacyBindingMap.SupportsRuntimeInput(capabilities, input)) continue;
                string label = ActivationLabelOverrides.TryGetValue(code, out string overrideLabel)
                    ? overrideLabel
                    : ControllerMiscLabelProvider.GetLabel(input, capabilities);
                actionTriggerItems.Add(new ActionTriggerItem(label, code));
            }
        }

        private void ConfigureUniversalBindings()
        {
            bindingList = UniversalLegacyBindingMap.CreateBindingList().ToList();
            bindingDict.Clear();
            foreach (InputBindingMeta binding in bindingList)
            {
                bindingDict[binding.id] = binding;
            }

            knownStickDefinitions.Clear();
            foreach (KeyValuePair<string, StickDefinition> item in UniversalLegacyBindingMap.CreateStickDefinitions())
            {
                knownStickDefinitions[item.Key] = item.Value;
            }

            knownTriggerDefinitions.Clear();
            foreach (KeyValuePair<string, TriggerDefinition> item in UniversalLegacyBindingMap.CreateTriggerDefinitions())
            {
                knownTriggerDefinitions[item.Key] = item.Value;
            }

            knownTouchpadDefinitions.Clear();
            foreach (KeyValuePair<string, TouchpadDefinition> item in UniversalLegacyBindingMap.CreateTouchpadDefinitions())
            {
                knownTouchpadDefinitions[item.Key] = item.Value;
            }

            knownGyroSensDefinitions.Clear();
            foreach (KeyValuePair<string, GyroSensDefinition> item in UniversalLegacyBindingMap.CreateGyroDefinitions())
            {
                knownGyroSensDefinitions[item.Key] = item.Value;
            }
        }

        private void ProcessActionSetButton(ActionLayer currentLayer)
        {
            if (currentLayer.actionSetActionDict.TryGetValue(
                actionProfile.CurrentActionSet.ActionButtonId,
                out ButtonMapAction currentSetAction))
            {
                currentSetAction.Prepare(this, true);
                if (currentSetAction.active) currentSetAction.Event(this);
            }
        }

        private void ProcessSticks(ActionLayer currentLayer)
        {
            ProcessStick(currentLayer, "LeftStick", UniversalInputId.LeftStick);
            ProcessStick(currentLayer, "RightStick", UniversalInputId.RightStick);
        }

        private void ProcessStick(ActionLayer currentLayer, string bindingId, UniversalInputId input)
        {
            UniversalVector2 vector = TryGetAvailable(input, out UniversalInputValue value)
                ? value.Vector2
                : default;
            (int X, int Y) axes = (UniversalLegacyBindingMap.ScaleStickAxis(vector.X), UniversalLegacyBindingMap.ScaleStickAxis(vector.Y));
            Profile profile = ActionProfile;
            bool left = input == UniversalInputId.LeftStick;
            bool invertX = profile != null && (left ? profile.LeftStickInvertX : profile.RightStickInvertX);
            bool invertY = profile != null && (left ? profile.LeftStickInvertY : profile.RightStickInvertY);
            StickActions.ControllerOrientationChoice orientation = profile?.ControllerOrientation ?? StickActions.ControllerOrientationChoice.Forward;
            bool transformed = invertX || invertY || orientation != StickActions.ControllerOrientationChoice.Forward;
            if (transformed)
            {
                axes = StickActions.StickInputTransform.Apply(axes.X, axes.Y, invertX, invertY, orientation);
            }

            // After a mode shift swapped the stick's action, the stick is ignored until it is back at the centre (JSM-docs, "Modeshifts"), so
            // letting go of the button does not flick or jump the view.
            if (stickIgnoreUntilCentred.Contains(bindingId))
            {
                if (Math.Sqrt((double)axes.X * axes.X + (double)axes.Y * axes.Y) > 0.1 * StickAxisUnits) axes = (0, 0);
                else stickIgnoreUntilCentred.Remove(bindingId);
            }

            // The last poll of this physical stick, whatever the stick is bound to (JoyShockMapper updates
            // Stick::lastX and lastY every poll, in every mode, main.cpp 868-881). Not reset by a profile change.
            if (!previousStickAxes.TryGetValue(input, out (int X, int Y) previous))
            {
                previous = (UniversalLegacyBindingMap.ScaleStickAxis(0.0), UniversalLegacyBindingMap.ScaleStickAxis(0.0));
            }

            // The last poll of the stick turned the same way (JoyShock.cpp 1113 to 1129), the one the next poll is compared to.
            previousStickAxes[input] = axes;
            if (!currentLayer.stickActionDict.TryGetValue(bindingId, out StickMapAction action)) return;
            PreviousStickAxes = previous;
            action.Prepare(this, axes.X, axes.Y);
            if (action.active) action.Event(this);
        }

        private readonly Dictionary<UniversalInputId, (int X, int Y)> previousStickAxes = new Dictionary<UniversalInputId, (int, int)>();

        // The virtual buttons pressed this poll and the last (UniversalLegacyBindingMap.VirtualButtons).
        private HashSet<UniversalInputId> virtualPressed = new HashSet<UniversalInputId>();
        private HashSet<UniversalInputId> previousVirtualPressed = new HashSet<UniversalInputId>();

        internal bool IsVirtualButtonPressed(UniversalInputId input) => virtualPressed.Contains(input);

        // Works out the virtual buttons from this poll's sticks, touch and motion, then runs the button action bound
        // to each, the way ProcessButtons runs a real button's.
        private void ProcessVirtualButtons(ActionLayer currentLayer)
        {
            (previousVirtualPressed, virtualPressed) = (virtualPressed, previousVirtualPressed);
            virtualPressed.Clear();
            UpdateStickRing(currentLayer, "LeftStick", UniversalInputId.LeftStick, UniversalInputId.LeftStickRing);
            UpdateStickRing(currentLayer, "RightStick", UniversalInputId.RightStick, UniversalInputId.RightStickRing);
            UpdateJsmTouchpad(currentLayer);
            UpdateJsmMotionStick(currentLayer);
            UpdateJsmMiniButtons();
            UpdateModeShifts(currentLayer);

            foreach (UniversalInputId input in UniversalLegacyBindingMap.VirtualButtons.Keys)
            {
                if (!UniversalLegacyBindingMap.TryGetBinding(input, out UniversalRuntimeBinding binding) ||
                    !currentLayer.buttonActionDict.TryGetValue(binding.LegacyBindingId, out ButtonMapAction action))
                {
                    continue;
                }

                bool pressed = virtualPressed.Contains(input);
                if (pressed || pressed != previousVirtualPressed.Contains(input))
                {
                    action.Prepare(this, pressed);
                }

                if (action.active) action.Event(this);
            }
        }

        // JoyShockMapper's LRING and RRING (StickActions.StickRing), from the stick as ProcessStick turned it.
        private void UpdateStickRing(ActionLayer currentLayer, string bindingId, UniversalInputId stick, UniversalInputId ring)
        {
            if (!currentLayer.buttonActionDict.ContainsKey(ring.ToString())) return;
            if (!previousStickAxes.TryGetValue(stick, out (int X, int Y) axes)) return;
            Profile profile = ActionProfile;
            bool left = stick == UniversalInputId.LeftStick;
            StickActions.StickRingMode mode = profile == null ? StickActions.StickRingMode.Outer
                : left ? profile.LeftStickRingMode : profile.RightStickRingMode;
            double inner = StickActions.StickRing.DefaultDeadZoneInner;
            double outer = StickActions.StickRing.DefaultDeadZoneOuter;
            if (currentLayer.stickActionDict.TryGetValue(bindingId, out StickMapAction action))
            {
                StickActions.StickRing.DeadZonesOf(action, ref inner, ref outer);
            }

            if (StickActions.StickRing.IsPressed(axes.X / StickAxisUnits, axes.Y / StickAxisUnits, mode, (float)inner, (float)outer))
            {
                virtualPressed.Add(ring);
            }
        }


        private readonly TouchpadActions.JsmTouchpad jsmTouchpad = new TouchpadActions.JsmTouchpad();

        // Whether the profile binds an action of its own to the primary touchpad.
        private bool primaryTouchBound;

        // JoyShockMapper's touchpad (TOUCHPAD_MODE GRID_AND_STICK or MOUSE) for a primary touchpad with no action of the
        // app's own: the grid buttons T1 to T25, the touch stick's directions and ring, and the touchpad mouse. The first
        // two contacts are JoyShockMapper's two touch points.
        private void UpdateJsmTouchpad(ActionLayer currentLayer)
        {
            Profile profile = ActionProfile;
            // An unbound touchpad gets the app's default passthrough (Mapper's default actions), which is not the profile's own.
            if (profile == null ||
                primaryTouchBound && currentLayer.touchpadActionDict.TryGetValue("PrimaryTouchSurface", out TouchpadMapAction pad) && !(pad is TouchpadNoAction))
            {
                jsmTouchpad.Reset();
                touchDrive0.Reset();
                touchDrive1.Reset();
                return;
            }

            (float X, float Y)? point0 = null, point1 = null;
            if (TryGetAvailable(UniversalInputId.PrimaryTouchSurface, out UniversalInputValue value))
            {
                // Positions from the top left (the source counts y from the bottom).
                IReadOnlyList<UniversalTouchContact> contacts = value.Contacts;
                if (contacts.Count > 0 && contacts[0].Active) point0 = ((float)contacts[0].X, (float)(1.0 - contacts[0].Y));
                if (contacts.Count > 1 && contacts[1].Active) point1 = ((float)contacts[1].X, (float)(1.0 - contacts[1].Y));
            }

            TouchpadActions.JsmTouchpadSettings settings = new TouchpadActions.JsmTouchpadSettings
            {
                Mode = profile.TouchpadMode,
                GridX = (float)profile.TouchGridSizeX,
                GridY = (float)profile.TouchGridSizeY,
                SensX = (float)profile.TouchpadSensX,
                SensY = (float)profile.TouchpadSensY,
                StickMode = profile.TouchStickMode,
                RingMode = profile.TouchRingMode,
                InvertX = profile.TouchStickInvertX,
                InvertY = profile.TouchStickInvertY,
                Radius = (float)profile.TouchStickRadius,
                InnerDeadzone = (float)profile.TouchDeadZoneInner,
                Orientation = profile.ControllerOrientation,
            };
            TouchpadActions.JsmTouchpadOutput output = jsmTouchpad.Process(settings, point0, point1);
            (StickActions.JsmVirtualStickKind touchKind, StickActionCodes touchTarget) = VirtualDriveOf(profile.TouchStickMode.ToString());
            touchDrive0.Update(touchKind, touchTarget, output.Stick0, profile, (float)currentLatency, JsmVirtualSticks, WriteJsmVirtualStick);
            touchDrive1.Update(touchKind, touchTarget, output.Stick1, profile, (float)currentLatency, JsmVirtualSticks, WriteJsmVirtualStick);
            currentLayer.stickActionDict.TryGetValue("TouchStick", out StickMapAction touchAction);
            DriveVirtualMouseStick(touchAction, IsMouseMode(profile.TouchStickMode), output.Stick0, UniversalInputId.TouchStickLeft, UniversalInputId.TouchStickRight);
            DriveVirtualMouseStick(SecondTouchStickAction(touchAction), IsMouseMode(profile.TouchStickMode), output.Stick1, UniversalInputId.TouchStickLeft, UniversalInputId.TouchStickRight);
            for (int i = 0; i < TouchpadActions.JsmTouchpad.MaxGridButtons; i++)
            {
                if ((output.Grid & (1 << i)) != 0) virtualPressed.Add((UniversalInputId)((int)UniversalInputId.TouchGrid1 + i));
            }

            if (output.Up) virtualPressed.Add(UniversalInputId.TouchStickUp);
            if (output.Down) virtualPressed.Add(UniversalInputId.TouchStickDown);
            if (output.Left) virtualPressed.Add(UniversalInputId.TouchStickLeft);
            if (output.Right) virtualPressed.Add(UniversalInputId.TouchStickRight);
            if (output.Ring) virtualPressed.Add(UniversalInputId.TouchStickRing);
            if (output.MouseX != 0.0f || output.MouseY != 0.0f)
            {
                SetRouteRelativeMouseSync(MouseOutputRoute.Trackpad, true);
                AddRouteRelativeMouseMotion(MouseOutputRoute.Trackpad, output.MouseX, output.MouseY);
            }
        }


        // The gravity direction this poll (GamepadMotion's, Mapper.UpdateMotionGravity), or null before it is known.
        private (float X, float Y, float Z)? motionGravityThisPoll;

        private static readonly string[] MotionButtonIds =
        {
            nameof(UniversalInputId.MotionStickUp), nameof(UniversalInputId.MotionStickDown), nameof(UniversalInputId.MotionStickLeft),
            nameof(UniversalInputId.MotionStickRight), nameof(UniversalInputId.MotionStickRing), nameof(UniversalInputId.LeanLeft),
            nameof(UniversalInputId.LeanRight),
        };

        // The gravity is worked out without a gyro action too when a motion stick or lean button is bound.
        private static bool UsesMotionButtons(ActionLayer currentLayer)
        {
            foreach (string id in MotionButtonIds)
            {
                if (currentLayer.buttonActionDict.TryGetValue(id, out ButtonMapAction action) && !(action is ButtonNoAction)) return true;
            }

            return false;
        }

        // SET_MOTION_STICK_NEUTRAL (GyroActions.JsmMotionNeutral): the gravity is turned by the neutral before the motion stick and the lean use it.
        private readonly GyroActions.JsmMotionNeutral motionNeutral = new GyroActions.JsmMotionNeutral();
        private bool motionNeutralPending;

        public override void RequestMotionStickNeutral() => motionNeutralPending = true;

        // The motion stick's raw deflection of the last poll (JoyShockMapper's Stick::lastX and lastY).
        private (float X, float Y) motionPreviousCal;
        private readonly StickActions.JsmVirtualDrive motionDrive = new StickActions.JsmVirtualDrive();
        private readonly StickActions.JsmVirtualDrive touchDrive0 = new StickActions.JsmVirtualDrive();
        private readonly StickActions.JsmVirtualDrive touchDrive1 = new StickActions.JsmVirtualDrive();

        private void WriteJsmVirtualStick(StickActionCodes stick, double x, double y)
        {
            GamepadFromStickInput(stick == StickActionCodes.LS ? jsmLeftStickOutput : jsmRightStickOutput, x, y, force: true);
        }

        // The stick modes that drive a virtual stick (main.cpp 1285-1375 and JoyShock::processStick): the stick itself through the
        // virtual stick output, the angle to an axis, winding, and (the motion stick's own) steering. STICK_POWER is 1 for the motion
        // and touch sticks (they have no action to keep it).
        internal static (StickActions.JsmVirtualStickKind Kind, StickActionCodes Target) VirtualDriveOf(string mode)
        {
            if (mode == null) return (StickActions.JsmVirtualStickKind.None, StickActionCodes.Empty);
            StickActionCodes target = mode.StartsWith("Left", StringComparison.Ordinal) ? StickActionCodes.LS : mode.StartsWith("Right", StringComparison.Ordinal) ? StickActionCodes.RS : StickActionCodes.Empty;
            if (target == StickActionCodes.Empty) return (StickActions.JsmVirtualStickKind.None, target);
            string shape = mode.Substring(mode.StartsWith("Left", StringComparison.Ordinal) ? 4 : 5);
            switch (shape)
            {
                case "Stick": return (StickActions.JsmVirtualStickKind.Stick, target);
                case "AngleToX": return (StickActions.JsmVirtualStickKind.AngleToX, target);
                case "AngleToY": return (StickActions.JsmVirtualStickKind.AngleToY, target);
                case "WindX": return (StickActions.JsmVirtualStickKind.WindX, target);
                case "SteerX": return (StickActions.JsmVirtualStickKind.SteerX, target);
                default: return (StickActions.JsmVirtualStickKind.None, StickActionCodes.Empty);
            }
        }

        private void DriveMotionVirtualStick(Profile profile, GyroActions.JsmMotionStickMode mode, GyroActions.JsmMotionStickOutput output)
        {
            (StickActions.JsmVirtualStickKind kind, StickActionCodes target) = VirtualDriveOf(mode.ToString());
            StickActions.JsmVirtualStickInput input = new StickActions.JsmVirtualStickInput
            {
                StickX = output.StickX, StickY = output.StickY, StickLength = output.StickLength,
                PreviousX = output.PreviousX, PreviousY = output.PreviousY,
            };
            if (kind == StickActions.JsmVirtualStickKind.SteerX)
            {
                MapperUtil.JsmVirtualStickShaping shaping = profile.OutputGamepadSettings?.VirtualSticks?.For(target) ?? new MapperUtil.JsmVirtualStickShaping();
                input.SteerWritten = GyroActions.JsmMotionStick.Steer(output, (float)profile.MotionDeadZoneInner, (float)profile.MotionDeadZoneOuter, 1.0f,
                    new StickActions.JsmUndeadzone((float)shaping.UndeadzoneInner, (float)shaping.UndeadzoneOuter, (float)shaping.Unpower), out input.SteerValue);
            }

            motionDrive.Update(kind, target, input, profile, (float)currentLatency, JsmVirtualSticks, WriteJsmVirtualStick);
        }



        // The mouse modes of the motion stick and the touch stick: the stick runs the stick action stored for it (the Motion Stick and
        // Touch Stick inputs), from the stick after the orientation and JoyShockMapper's dead zones, so the action has none of its own.
        private readonly HashSet<StickMapAction> virtualMouseActive = new HashSet<StickMapAction>();
        private StickMapAction touchStickSecondAction;
        private StickMapAction touchStickSecondSource;

        internal static bool IsMouseMode(GyroActions.JsmMotionStickMode mode) => mode >= GyroActions.JsmMotionStickMode.Aim;
        internal static bool IsMouseMode(TouchpadActions.JsmTouchStickMode mode) => mode >= TouchpadActions.JsmTouchStickMode.Aim;

        private void DriveVirtualMouseStick(StickMapAction action, bool mouseMode, in StickActions.JsmVirtualStickInput input, UniversalInputId pulseLeft, UniversalInputId pulseRight)
        {
            if (action == null) return;
            if (!mouseMode)
            {
                if (virtualMouseActive.Remove(action)) action.Release(this);
                return;
            }

            PreviousStickAxes = (UniversalLegacyBindingMap.ScaleStickAxis(input.PreviousX), UniversalLegacyBindingMap.ScaleStickAxis(input.PreviousY));
            action.Prepare(this, UniversalLegacyBindingMap.ScaleStickAxis(input.StickX), UniversalLegacyBindingMap.ScaleStickAxis(input.StickY));
            if (action is StickCircular scroll)
            {
                // SCROLL_WHEEL: a pulse is held over several polls, so the action stays running; the pulse presses the stick's left or right
                // virtual button (MLEFT and MRIGHT, TLEFT and TRIGHT), which carry the bindings the text gives them.
                virtualMouseActive.Add(action);
                if (action.active) action.Event(this);
                if (scroll.JsmPulseDirection < 0) virtualPressed.Add(pulseLeft);
                else if (scroll.JsmPulseDirection > 0) virtualPressed.Add(pulseRight);
            }
            else if (action.active)
            {
                virtualMouseActive.Add(action);
                action.Event(this);
            }
            else if (virtualMouseActive.Remove(action))
            {
                action.Release(this);
            }
        }

        // JoyShockMapper gives each touch point its own stick: the second finger runs a copy of the Touch Stick action.
        private StickMapAction SecondTouchStickAction(StickMapAction source)
        {
            if (source == null) return null;
            if (!ReferenceEquals(touchStickSecondSource, source))
            {
                touchStickSecondSource = source;
                touchStickSecondAction = source.DuplicateAction();
            }

            return touchStickSecondAction;
        }

        // JoyShockMapper's motion stick directions and ring, and leaning (GyroActions.JsmMotionStick).
        private void UpdateJsmMotionStick(ActionLayer currentLayer)
        {
            Profile profile = ActionProfile;
            if (profile == null || !(motionGravityThisPoll is (float X, float Y, float Z) rawGravity)) return;
            if (motionNeutralPending)
            {
                motionNeutral.SetFromGravity(rawGravity.X, rawGravity.Y, rawGravity.Z);
                motionNeutralPending = false;
            }

            (float X, float Y, float Z) gravity = motionNeutral.Apply(rawGravity.X, rawGravity.Y, rawGravity.Z);
            GyroActions.JsmMotionStickSettings settings = new GyroActions.JsmMotionStickSettings
            {
                Mode = profile.MotionStickMode,
                RingMode = profile.MotionRingMode,
                InvertX = profile.MotionStickInvertX,
                InvertY = profile.MotionStickInvertY,
                InnerDeadzone = (float)profile.MotionDeadZoneInner,
                OuterDeadzone = (float)profile.MotionDeadZoneOuter,
                LeanThreshold = (float)profile.LeanThreshold,
                Orientation = profile.ControllerOrientation,
            };
            GyroActions.JsmMotionStickOutput output = GyroActions.JsmMotionStick.Process(settings, gravity.X, gravity.Y, gravity.Z, motionPreviousCal.X, motionPreviousCal.Y);
            motionPreviousCal = (output.CalX, output.CalY);
            DriveMotionVirtualStick(profile, settings.Mode, output);
            currentLayer.stickActionDict.TryGetValue("MotionStick", out StickMapAction motionAction);
            DriveVirtualMouseStick(motionAction, IsMouseMode(settings.Mode), new StickActions.JsmVirtualStickInput
            {
                StickX = output.StickX, StickY = output.StickY, StickLength = output.StickLength, PreviousX = output.PreviousX, PreviousY = output.PreviousY,
            }, UniversalInputId.MotionStickLeft, UniversalInputId.MotionStickRight);
            if (output.Up) virtualPressed.Add(UniversalInputId.MotionStickUp);
            if (output.Down) virtualPressed.Add(UniversalInputId.MotionStickDown);
            if (output.Left) virtualPressed.Add(UniversalInputId.MotionStickLeft);
            if (output.Right) virtualPressed.Add(UniversalInputId.MotionStickRight);
            if (output.Ring) virtualPressed.Add(UniversalInputId.MotionStickRing);
            if (output.LeanLeft) virtualPressed.Add(UniversalInputId.LeanLeft);
            if (output.LeanRight) virtualPressed.Add(UniversalInputId.LeanRight);
        }

        private Jsm.ModeShifts.JsmModeShiftEngine modeShifts;

        // The sticks whose action a mode shift swapped: ignored until they are back at the centre.
        private readonly HashSet<string> stickIgnoreUntilCentred = new HashSet<string>(StringComparer.Ordinal);

        private Jsm.ModeShifts.JsmModeShiftEngine ModeShiftEngine => modeShifts ?? (modeShifts = new Jsm.ModeShifts.JsmModeShiftEngine(
            model => UniversalProfileRuntimeCompiler.Compile(model, Controller.Capabilities).LegacyJson,
            LoadVariantProfile,
            action => action.Release(this),
            OnModeShiftSwapped));

        // JoyShockMapper's mode shifts: settings that change while a button is held.
        private void UpdateModeShifts(ActionLayer currentLayer)
        {
            ModeShiftEngine.Update(ActionProfile, currentLayer, CompiledProfile?.SourceProfile, IsButtonActive);
        }

        // A profile made from JSON for a mode shift to take parts from, with the live one left as it was.
        private Profile LoadVariantProfile(string json)
        {
            Profile live = actionProfile;
            string file = profileFile;
            ActionSet set = EditActionSet;
            ActionLayer layer = EditLayer;
            try
            {
                LoadProfileFromJson(json, string.Empty);
                return actionProfile;
            }
            finally
            {
                actionProfile = live;
                profileFile = file;
                EditActionSet = set;
                EditLayer = layer;
            }
        }

        private void OnModeShiftSwapped(Jsm.ModeShifts.JsmModeShiftEngine.ActionKind kind, string id, MapAction from, MapAction to)
        {
            if (from is StickMapAction stick) virtualMouseActive.Remove(stick);
            if (kind == Jsm.ModeShifts.JsmModeShiftEngine.ActionKind.Stick && (id == "LeftStick" || id == "RightStick")) stickIgnoreUntilCentred.Add(id);
        }

        // LMINI and RMINI: pressed from the inputs the controller's mini shoulder buttons are on (JsmMiniButtons).
        private void UpdateJsmMiniButtons()
        {
            if (!JsmMiniButtons.TryGetSources(Controller.Identity.DeviceIdentity, out UniversalInputId left, out UniversalInputId right)) return;
            if (UniversalLegacyBindingMap.IsRuntimeButtonPressed(currentSnapshot, Controller.Capabilities, left)) virtualPressed.Add(UniversalInputId.LeftMini);
            if (UniversalLegacyBindingMap.IsRuntimeButtonPressed(currentSnapshot, Controller.Capabilities, right)) virtualPressed.Add(UniversalInputId.RightMini);
        }

        // The app's whole stick units for a stick pushed to the edge (UniversalLegacyBindingMap.ScaleStickAxis).
        private const float StickAxisUnits = 30000.0f;

        private void ProcessTriggers(ActionLayer currentLayer)
        {
            if (currentLayer.triggerActionDict.TryGetValue("LeftTrigger", out TriggerMapAction left) && left.active)
            {
                left.Event(this);
            }

            if (currentLayer.triggerActionDict.TryGetValue("RightTrigger", out TriggerMapAction right) && right.active)
            {
                right.Event(this);
            }
        }

        private void PrepareTriggers(ActionLayer currentLayer)
        {
            PrepareTrigger(currentLayer, "LeftTrigger", UniversalInputId.LeftTrigger, UniversalInputId.LeftTriggerFullPull);
            PrepareTrigger(currentLayer, "RightTrigger", UniversalInputId.RightTrigger, UniversalInputId.RightTriggerFullPull);
        }

        private void PrepareTrigger(
            ActionLayer currentLayer,
            string bindingId,
            UniversalInputId axisInput,
            UniversalInputId fullPullInput)
        {
            if (!currentLayer.triggerActionDict.TryGetValue(bindingId, out TriggerMapAction action)) return;
            TriggerEventFrame frame = new TriggerEventFrame
            {
                axisValue = TryGetAvailable(axisInput, out UniversalInputValue value)
                    ? UniversalLegacyBindingMap.ScaleAxisToByte(value.AxisValue)
                    : (short)0,
                fullClick = UniversalLegacyBindingMap.IsRuntimeButtonPressed(currentSnapshot, Controller.Capabilities, fullPullInput),
            };
            MapperUtil.DualStageEvaluatorState.DstState stageBefore = action is TriggerDualStageAction dualStage ? dualStage.StageState.Stage : default;
            action.Prepare(this, ref frame);
            UpdateTriggerEffect(axisInput == UniversalInputId.LeftTrigger, action, stageBefore, frame.axisValue);
        }


        // ---- JoyShockMapper's DualSense adaptive triggers ------------------------------------------------------

        private readonly MapperUtil.JsmTriggerEffectTracker leftTriggerEffect = new MapperUtil.JsmTriggerEffectTracker();
        private readonly MapperUtil.JsmTriggerEffectTracker rightTriggerEffect = new MapperUtil.JsmTriggerEffectTracker();
        private bool sentTriggerEffect;

        // The resistance that follows the trigger mode (JoyShockMapper's ON effect), from what the trigger action did this
        // poll: a dual stage trigger's stage, NO_FULL's soft press (a trigger button, or any other action with JoyShockMapper's
        // threshold 0), X_LT and X_RT's passthrough (a trigger translate).
        private void UpdateTriggerEffect(bool left, TriggerMapAction action, MapperUtil.DualStageEvaluatorState.DstState stageBefore, short axisValue)
        {
            Profile profile = ActionProfile;
            if (profile == null || !profile.AdaptiveTrigger) return;
            MapperUtil.JsmTriggerEffectTracker tracker = left ? leftTriggerEffect : rightTriggerEffect;
            byte offset = (byte)Math.Clamp((int)(left ? profile.LeftTriggerOffset : profile.RightTriggerOffset), 0, 255);
            byte range = (byte)Math.Clamp((int)(left ? profile.LeftTriggerRange : profile.RightTriggerRange), 0, 255);
            float position = axisValue / 255.0f;
            switch (action)
            {
                case TriggerDualStageAction dualStage:
                    tracker.UpdateDualStage(dualStage.StageState, stageBefore, dualStage.TriggerStateMode, position,
                        dualStage.HairTrigger ? -1.0f : (float)dualStage.DeadMod.DeadZone, offset, range);
                    break;
                case TriggerTranslate:
                    tracker.UpdateVirtualTrigger(offset, range);
                    break;
                case TriggerButtonAction button:
                    tracker.UpdateNoFull(button.SoftPullPressed, button.HairTrigger ? -1.0f : (float)button.DeadZone.DeadZone, offset, range);
                    break;
                default:
                    tracker.UpdateNoFull(position > 0.0f, 0.0f, offset, range);
                    break;
            }
        }

        // ADAPTIVE_TRIGGER: each trigger's effect (LEFT_TRIGGER_EFFECT, RIGHT_TRIGGER_EFFECT), or the resistance above for ON,
        // as JoyShockMapper sends them every poll (main.cpp 1542-1553); OFF clears both. Nothing is sent for a profile that
        // never turned them on.
        // CALIBRATE_TRIGGERS: the wizard reads the trigger positions and three buttons each poll and sends its own effects.
        private readonly MapperUtil.JsmTriggerCalibration triggerCalibration = new MapperUtil.JsmTriggerCalibration();
        private string lastCalibrationMessage = string.Empty;

        public override bool TriggerCalibrationActive => triggerCalibration.Active;
        public override string TriggerCalibrationMessage => triggerCalibration.Message;

        public override void StartTriggerCalibration()
        {
            triggerCalibration.Start();
            lastCalibrationMessage = string.Empty;
        }

        public override void StopTriggerCalibration()
        {
            if (!triggerCalibration.Active) return;
            triggerCalibration.Abandon();
            RaiseTriggerCalibrationChanged(new TriggerCalibrationEventArgs(triggerCalibration.Message, false, 0, 0, 0, 0));
        }

        private void UpdateTriggerCalibration()
        {
            if (!triggerCalibration.Active) return;
            float left = TryGetAvailable(UniversalInputId.LeftTrigger, out UniversalInputValue leftValue) ? (float)leftValue.AxisValue : 0.0f;
            float right = TryGetAvailable(UniversalInputId.RightTrigger, out UniversalInputValue rightValue) ? (float)rightValue.AxisValue : 0.0f;
            triggerCalibration.Update(currentLatency * 1000.0, left, right,
                UniversalLegacyBindingMap.IsPressed(currentSnapshot, UniversalInputId.DPadDown),
                UniversalLegacyBindingMap.IsPressed(currentSnapshot, UniversalInputId.FaceButtonSouth),
                UniversalLegacyBindingMap.IsPressed(currentSnapshot, UniversalInputId.System));
            if (triggerCalibration.Completed)
            {
                Profile profile = ActionProfile;
                if (profile != null)
                {
                    profile.LeftTriggerOffset = triggerCalibration.LeftOffset;
                    profile.LeftTriggerRange = triggerCalibration.LeftRange;
                    profile.RightTriggerOffset = triggerCalibration.RightOffset;
                    profile.RightTriggerRange = triggerCalibration.RightRange;
                }

                RaiseTriggerCalibrationChanged(new TriggerCalibrationEventArgs(triggerCalibration.Message, true,
                    triggerCalibration.LeftOffset, triggerCalibration.LeftRange, triggerCalibration.RightOffset, triggerCalibration.RightRange));
            }
            else if (triggerCalibration.Message != lastCalibrationMessage)
            {
                lastCalibrationMessage = triggerCalibration.Message;
                RaiseTriggerCalibrationChanged(new TriggerCalibrationEventArgs(triggerCalibration.Message, false, 0, 0, 0, 0));
            }
        }

        private void SendAdaptiveTriggers()
        {
            if (!(Controller is UniversalController controller)) return;
            if (triggerCalibration.Active)
            {
                controller.SetTriggerEffect(TriggerActions.DualSenseTriggerEffect.Load(triggerCalibration.LeftEffect), TriggerActions.DualSenseTriggerEffect.Load(triggerCalibration.RightEffect));
                sentTriggerEffect = true;
                return;
            }

            Profile profile = ActionProfile;
            bool on = profile != null && profile.AdaptiveTrigger;
            if (!on && !sentTriggerEffect) return;
            TriggerActions.AdaptiveTriggerSetting left = default, right = default;
            if (on)
            {
                left = profile.LeftTriggerEffect.Mode == TriggerActions.AdaptiveTriggerMode.On ? leftTriggerEffect.Effect : profile.LeftTriggerEffect;
                right = profile.RightTriggerEffect.Mode == TriggerActions.AdaptiveTriggerMode.On ? rightTriggerEffect.Effect : profile.RightTriggerEffect;
            }

            controller.SetTriggerEffect(TriggerActions.DualSenseTriggerEffect.Load(left), TriggerActions.DualSenseTriggerEffect.Load(right));
            sentTriggerEffect = on;
        }

        // JoyShockMapper's TOUCHPAD_DUAL_STAGE_MODE (TouchpadActions.JsmTouchpadDualStage): the touch binding is the soft stage and
        // the click binding the full stage. NO_SKIP, JoyShockMapper's default, leaves both bindings as the touchpad reports them.
        private readonly TouchpadActions.JsmTouchpadDualStage touchpadDualStage = new TouchpadActions.JsmTouchpadDualStage();
        private bool touchpadDualStageActive;

        private void UpdateTouchpadDualStage(ActionLayer currentLayer)
        {
            Profile profile = ActionProfile;
            touchpadDualStageActive = profile != null && profile.TouchpadDualStageMode != TouchpadActions.JsmTouchpadDualStageMode.NoSkip;
            if (!touchpadDualStageActive)
            {
                touchpadDualStage.Reset();
                return;
            }

            bool touched = UniversalLegacyBindingMap.IsRuntimeButtonPressed(currentSnapshot, Controller.Capabilities, UniversalInputId.PrimaryTouchContact);
            bool clicked = UniversalLegacyBindingMap.IsRuntimeButtonPressed(currentSnapshot, Controller.Capabilities, UniversalInputId.PrimaryTouchSurfaceClick);
            touchpadDualStage.Update(profile.TouchpadDualStageMode, touched, clicked, currentLatency, TouchpadSkipDelayMs(currentLayer));
        }

        // TRIGGER_SKIP_DELAY is kept by the trigger bindings that use a skip mode; the touchpad uses the first one, or JoyShockMapper's 150 ms.
        private static double TouchpadSkipDelayMs(ActionLayer currentLayer)
        {
            foreach (string id in new[] { "LeftTrigger", "RightTrigger" })
            {
                if (currentLayer.triggerActionDict.TryGetValue(id, out TriggerMapAction action) && action is TriggerDualStageAction dual &&
                    dual.TriggerStateMode >= TriggerDualStageAction.DualStageMode.MaySkip)
                {
                    return dual.TriggerSkipDelay;
                }
            }

            return TouchpadActions.JsmTouchpadDualStage.DefaultSkipDelayMs;
        }

        private void ProcessButtons(ActionLayer currentLayer)
        {
            UpdateTouchpadDualStage(currentLayer);
            foreach (UniversalRuntimeBinding binding in UniversalLegacyBindingMap.Bindings)
            {
                if (binding.ControlType != InputBindingMeta.InputControlType.Button ||
                    UniversalLegacyBindingMap.IsVirtualButton(binding.UniversalInput) ||
                    string.Equals(binding.LegacyBindingId, "DPad", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!currentLayer.buttonActionDict.TryGetValue(binding.LegacyBindingId, out ButtonMapAction action))
                {
                    continue;
                }

                bool pressed = UniversalLegacyBindingMap.IsRuntimeButtonPressed(currentSnapshot, Controller.Capabilities, binding.UniversalInput);
                bool wasPressed = UniversalLegacyBindingMap.IsRuntimeButtonPressed(previousSnapshot, Controller.Capabilities, binding.UniversalInput);
                if (touchpadDualStageActive)
                {
                    if (binding.UniversalInput == UniversalInputId.PrimaryTouchContact) { pressed = touchpadDualStage.Soft; wasPressed = touchpadDualStage.PreviousSoft; }
                    else if (binding.UniversalInput == UniversalInputId.PrimaryTouchSurfaceClick) { pressed = touchpadDualStage.Full; wasPressed = touchpadDualStage.PreviousFull; }
                }

                if (pressed || pressed != wasPressed)
                {
                    action.Prepare(this, pressed);
                }

                if (action.active) action.Event(this);
            }
        }

        private void ProcessDPad(ActionLayer currentLayer)
        {
            if (!currentLayer.dpadActionDict.TryGetValue("DPad", out DPadMapAction action)) return;
            DpadDirections dpad = UniversalLegacyBindingMap.ComposeDpad(currentSnapshot);
            DpadDirections previous = UniversalLegacyBindingMap.ComposeDpad(previousSnapshot);
            if (dpad != DpadDirections.Centered || dpad != previous ||
                action is DPadAction { CounterPressActive: true })
            {
                action.Prepare(this, dpad);
            }

            if (action.active) action.Event(this);
        }

        private void ProcessTouchSurfaces(ActionLayer currentLayer)
        {
            ProcessTouchSurface(currentLayer, "PrimaryTouchSurface", UniversalInputId.PrimaryTouchSurface, UniversalInputId.PrimaryTouchSurfaceClick, ref previousPrimaryTouchFrame);
            ProcessTouchSurface(currentLayer, "LeftTouchSurface", UniversalInputId.LeftTouchSurface, UniversalInputId.LeftTouchSurfaceClick, ref previousLeftTouchFrame);
            ProcessTouchSurface(currentLayer, "RightTouchSurface", UniversalInputId.RightTouchSurface, UniversalInputId.RightTouchSurfaceClick, ref previousRightTouchFrame);
        }

        private void ProcessTouchSurface(
            ActionLayer currentLayer,
            string bindingId,
            UniversalInputId surfaceInput,
            UniversalInputId clickInput,
            ref TouchEventFrame previousFrame)
        {
            if (!currentLayer.touchpadActionDict.TryGetValue(bindingId, out TouchpadMapAction action)) return;

            UniversalTouchContact first = null;
            UniversalTouchContact second = null;
            if (TryGetAvailable(surfaceInput, out UniversalInputValue value))
            {
                first = value.Contacts.FirstOrDefault(item => item.Active);
                second = value.Contacts.Where(item => item.Active).Skip(1).FirstOrDefault();
            }

            TouchEventFrame frame = new TouchEventFrame
            {
                X = first != null ? UniversalLegacyBindingMap.ScaleTouchAxis(first.X) : (short)0,
                Y = first != null ? UniversalLegacyBindingMap.ScaleTouchAxis(first.Y) : (short)0,
                X2 = second != null ? UniversalLegacyBindingMap.ScaleTouchAxis(second.X) : (short)0,
                Y2 = second != null ? UniversalLegacyBindingMap.ScaleTouchAxis(second.Y) : (short)0,
                Touch = first != null,
                Click = UniversalLegacyBindingMap.IsPressed(currentSnapshot, clickInput) ||
                    (value != null && value.TouchClickPressed),
                numTouches = (uint)(value?.Contacts.Count(item => item.Active) ?? 0),
                timeElapsed = currentLatency,
            };

            if (action.OutputsNativeTouch)
            {
                // The contacts as the virtual pad reports them: y from the top (the source counts it from the bottom).
                TouchPassthrough.Offer(value == null
                    ? Array.Empty<(int, bool, double, double)>()
                    : value.Contacts.Select(item => (item.ContactId, item.Active, item.X, 1.0 - item.Y)).ToList());
            }

            action.Prepare(this, ref frame);
            if (action.active) action.Event(this);
            previousFrame = frame;
        }

        private void ProcessGyro(ActionLayer currentLayer)
        {
            bool hasGyroAction = currentLayer.gyroActionDict.TryGetValue("Gyroscope", out GyroMapAction action);
            motionGravityThisPoll = null;
            if (!hasGyroAction && !UsesMotionButtons(currentLayer)) return;

            UniversalVector3 gyro = TryGetAvailable(UniversalInputId.Gyroscope, out UniversalInputValue gyroValue)
                ? gyroValue.Vector3
                : default;
            UniversalVector3 accel = TryGetAvailable(UniversalInputId.Accelerometer, out UniversalInputValue accelValue)
                ? accelValue.Vector3
                : default;
            double gyroYawDegrees = RadiansToDegrees(gyro.Y);
            double gyroPitchDegrees = RadiansToDegrees(gyro.X);
            double gyroRollDegrees = RadiansToDegrees(gyro.Z);

            int gyroYaw = ScaleLegacyGyro(gyroYawDegrees);
            int gyroPitch = ScaleLegacyGyro(gyroPitchDegrees);
            int gyroRoll = ScaleLegacyGyro(gyroRollDegrees);
            int accelX = ScaleLegacyAccel(accel.X);
            int accelY = ScaleLegacyAccel(accel.Y);
            int accelZ = ScaleLegacyAccel(accel.Z);
            gyroCalibration.Update(ref gyroYaw, ref gyroPitch, ref gyroRoll,
                ref accelX, ref accelY, ref accelZ);

            // The calibration offset has to reach the angular velocity fields,
            // not just the legacy integer ones. Gyro mouse, directional swipe
            // and the flick/joystick angular path all read AngGyro*, so leaving
            // those raw meant calibrating the gyro changed nothing a user could
            // feel: the drift it exists to remove went straight through to the
            // pointer. The native reader for the 2015 pad has always subtracted
            // first and derived its angular values from the corrected figure;
            // this is the same order.
            double yawOffsetDegrees = gyroCalibration.GyroOffsetXPrecise / LegacyGyroUnitsPerDegreePerSecond;
            double pitchOffsetDegrees = gyroCalibration.GyroOffsetYPrecise / LegacyGyroUnitsPerDegreePerSecond;
            double rollOffsetDegrees = gyroCalibration.GyroOffsetZPrecise / LegacyGyroUnitsPerDegreePerSecond;

            GyroEventFrame frame = new GyroEventFrame
            {
                GyroYaw = ClampLegacySensor(gyroYaw - gyroCalibration.gyro_offset_x),
                GyroPitch = ClampLegacySensor(gyroPitch - gyroCalibration.gyro_offset_y),
                GyroRoll = ClampLegacySensor(gyroRoll - gyroCalibration.gyro_offset_z),
                AngGyroYaw = gyroYawDegrees - yawOffsetDegrees,
                AngGyroPitch = gyroPitchDegrees - pitchOffsetDegrees,
                AngGyroRoll = gyroRollDegrees - rollOffsetDegrees,
                AccelX = ClampLegacySensor(accelX),
                AccelY = ClampLegacySensor(accelY),
                AccelZ = ClampLegacySensor(accelZ),
                AccelXG = accel.X / 9.80665,
                AccelYG = accel.Y / 9.80665,
                AccelZG = accel.Z / 9.80665,
                timeElapsed = currentLatency,
                elapsedReference = 125.0,
            };

            LastGyroFrameForTest = frame;

            // Gravity for the gyro spaces every poll; the sensors themselves only through a passthrough.
            UpdateMotionGravity(ref frame);
            if (frame.GravValid) motionGravityThisPoll = ((float)frame.GravX, (float)frame.GravY, (float)frame.GravZ);
            if (!hasGyroAction) return;
            action.Prepare(this, ref frame);
            if (action.OutputsNativeGyro && action.PassesMotion) WriteMotionState(ref frame);
            else ClearStateGyro();

            if (action.active) action.Event(this);
        }

        private bool TryGetAvailable(UniversalInputId input, out UniversalInputValue value)
        {
            if (currentSnapshot.TryGetValue(input, out value) &&
                value.Status == UniversalInputValueStatus.Available)
            {
                return true;
            }

            value = null;
            return false;
        }

        // The nominal poll period, used whenever a real interval cannot be
        // worked out.
        internal const double DefaultElapsedSeconds = 1.0 / 125.0;

        // Roughly six poll periods. Anything longer is a stall, a resume from
        // sleep or a clock adjustment, never real controller motion.
        internal const double MaxElapsedSeconds = 0.05;

        internal static double CalculateElapsedSeconds(
            UniversalControllerStateSnapshot current,
            UniversalControllerStateSnapshot previous)
        {
            if (previous == null || previous.Sequence == 0)
            {
                return DefaultElapsedSeconds;
            }

            double elapsed = (current.TimestampUtc - previous.TimestampUtc).TotalSeconds;
            if (elapsed <= 0.0) return DefaultElapsedSeconds;

            // Mouse and gyro output integrate this value, so an unbounded gap
            // is multiplied straight into a pointer movement. Suspending the
            // machine with a stick held off centre produced one frame carrying
            // the whole sleep duration, and the cursor crossed the screen the
            // moment the machine woke up.
            return elapsed > MaxElapsedSeconds ? MaxElapsedSeconds : elapsed;
        }

        private static InputDeviceType ResolveDeviceType(IUniversalController controller)
        {
            if (controller.Identity.BackendName == UniversalControllerBackendIds.SteamControllerNative)
            {
                return InputDeviceType.SteamController;
            }

            string family = controller.DisplayInfo?.GlyphFamily ?? string.Empty;
            string name = controller.DisplayInfo?.DisplayName ?? string.Empty;
            if (string.Equals(family, "playstation", StringComparison.OrdinalIgnoreCase))
            {
                return InputDeviceType.DualSense;
            }

            if (string.Equals(family, "nintendo", StringComparison.OrdinalIgnoreCase))
            {
                return name.IndexOf("joy", StringComparison.OrdinalIgnoreCase) >= 0
                    ? InputDeviceType.JoyCon
                    : InputDeviceType.SwitchPro;
            }

            if (name.IndexOf("8bitdo", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return InputDeviceType.EightBitDoUltimate2Wireless;
            }

            if (name.IndexOf("triton", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("steam controller 2026", StringComparison.OrdinalIgnoreCase) >= 0 ||
                SteamController2026Identity.IsSteamController2026(
                    controller.Identity.DeviceIdentity?.VendorId,
                    controller.Identity.DeviceIdentity?.ProductId))
            {
                return InputDeviceType.SteamControllerTriton;
            }

            return InputDeviceType.None;
        }

        private static bool TryMapActivationCode(JoypadActionCodes code, out UniversalInputId input)
        {
            return ActivationCodeToInput.TryGetValue(code, out input);
        }

        private static double RadiansToDegrees(double radians)
        {
            return radians * 180.0 / Math.PI;
        }

        // Legacy integer sensor units per degree per second. Shared so the
        // scale and its inverse cannot drift apart.
        internal const double LegacyGyroUnitsPerDegreePerSecond = 16.0;

        private static short ScaleLegacyGyro(double degreesPerSecond)
        {
            return (short)Math.Clamp(
                Math.Round(degreesPerSecond * LegacyGyroUnitsPerDegreePerSecond),
                short.MinValue, short.MaxValue);
        }

        private static short ScaleLegacyAccel(double metresPerSecondSquared)
        {
            return (short)Math.Clamp(Math.Round((metresPerSecondSquared / 9.80665) * 16384.0), short.MinValue, short.MaxValue);
        }

        private static short ClampLegacySensor(int value)
        {
            return (short)Math.Clamp(value, short.MinValue, short.MaxValue);
        }
    }
}

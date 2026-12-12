using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.StickActions;
using DS4MapperTest.StickModifiers;
using DS4MapperTest.ViewModels.StickActionPropViewModels;

namespace DS4MapperTest.ViewModels
{
    public class StickModeItem
    {
        public string DisplayName { get; }
        public int Index { get; }

        public StickModeItem(string displayName, int index)
        {
            DisplayName = displayName;
            Index = index;
        }
    }

    public class StickSideViewModel : INotifyPropertyChanged
    {
        private static readonly List<StickModeItem> sharedModeItems = new List<StickModeItem>
        {
            new StickModeItem("Unbound", 0),
            new StickModeItem("Joystick", 1),
            new StickModeItem("Directional Pad", 2),
            new StickModeItem("Joystick Mouse", 3),
            new StickModeItem("Flick Stick", 6),
            new StickModeItem("Hybrid Aim", 8),
            new StickModeItem("Mouse Ring", 9),
            new StickModeItem("Mouse Area", 10),
            new StickModeItem("Circular", 4),
            new StickModeItem("Absolute Mouse", 5),
            new StickModeItem("Virtual Stick", 14),
            new StickModeItem("Angle To X", 15),
            new StickModeItem("Angle To Y", 16),
            new StickModeItem("Wind X", 17),
            new StickModeItem("Flick Only", 11),
            new StickModeItem("Rotate Only", 12),
            new StickModeItem("Scroll Wheel", 13),
        };

        // The modes that are one action with a setting set: a Joystick with the virtual stick output (and its shape), a Flick Stick with its
        // flick mode, a Circular with its output. Each is a mode of the list; the action they share is the family.
        private static int FamilyOf(int modeIndex) => modeIndex switch
        {
            11 or 12 => 6,
            13 => 4,
            14 or 15 or 16 or 17 => 1,
            _ => modeIndex,
        };

        // The original Steam Controller registers its single stick as "Stick";
        // every other mapper uses "LS"/"RS"
        private static readonly string[] leftStickAliases = new string[] { "LS", "Stick", "LeftStick" };
        private static readonly string[] rightStickAliases = new string[] { "RS", "RightStick" };

        private readonly ProfileEditorTestViewModel owner;
        private readonly string side;
        private readonly ObservableCollection<StickExtraBindingItem> extraBindings =
            new ObservableCollection<StickExtraBindingItem>();

        private int selectedModeIndex = -1;
        private bool suppressModeChange;
        private object settingsViewModel;
        private StickPadActionPropViewModel padSettingsVM;
        private StickAnalogEmulationPropViewModel analogSettingsVM;

        public event PropertyChangedEventHandler PropertyChanged;

        public ProfileEditorTestViewModel Owner => owner;

        // This stick's JoyShockMapper settings, which apply in every stick mode: the axes and the ring button.
        public IReadOnlyList<JsmProfileSettingRow> JsmSettings => side == "LS" ? owner.LeftStickJsmSettings : owner.RightStickJsmSettings;

        // The axes go with the Joystick's settings, where its own Invert was, and the ring button's ring with the rings of the Directional Pad.
        public IReadOnlyList<JsmProfileSettingRow> AxisSettings => JsmSettings.Take(2).ToList();
        public IReadOnlyList<JsmProfileSettingRow> RingSettings => JsmSettings.Skip(2).ToList();
        public string Side => side;
        public string SideLabel => side == "LS" ? "Left Stick" : "Right Stick";
        public List<StickModeItem> ModeItems => sharedModeItems;
        public ObservableCollection<StickExtraBindingItem> ExtraBindings => extraBindings;
        public bool HasExtraBindings => extraBindings.Count > 0;

        public ObservableCollection<FaceButtonBindingItem> ClickBindingItems =>
            side == "LS" ? owner.LeftStickClickBinding : owner.RightStickClickBinding;

        public ObservableCollection<FaceButtonBindingItem> TouchBindingItems =>
            side == "LS" ? owner.LeftStickTouchBinding : owner.RightStickTouchBinding;

        public bool HasTouchBindingRows => TouchBindingItems.Count > 0;
        public bool HasTouchBindings => TouchBindingItems.Any(item => item.IsAvailable);
        public string TouchUnavailableMessage =>
            $"This {SideLabel.ToLowerInvariant()} does not report a capacitive touch sensor.";

        public StickBindingItemsTest BindingItem
        {
            get
            {
                foreach (string alias in side == "LS" ? leftStickAliases : rightStickAliases)
                {
                    StickBindingItemsTest item = owner.StickBindings.FirstOrDefault(binding =>
                        string.Equals(binding.BindingName, alias, StringComparison.OrdinalIgnoreCase));
                    if (item != null)
                    {
                        return item;
                    }
                }

                return null;
            }
        }

        public bool HasBinding => BindingItem != null;

        public StickMapAction CurrentAction => BindingItem?.MappedAction;

        public object SettingsViewModel
        {
            get => settingsViewModel;
            private set
            {
                settingsViewModel = value;
                OnPropertyChanged(nameof(SettingsViewModel));
                OnPropertyChanged(nameof(CurrentModeDescription));
                OnPropertyChanged(nameof(IsFlickStickMode));
                OnPropertyChanged(nameof(CurrentModeDisplayName));
            }
        }

        public string CurrentModeDescription =>
            settingsViewModel switch
            {
                StickTranslatePropViewModel translate => !translate.JsmOutput ? "Outputs standard analog joystick movement." :
                    translate.JsmShape == "AngleToX" ? "Turns the stick's angle into the virtual stick's X axis." :
                    translate.JsmShape == "AngleToY" ? "Turns the stick's angle into the virtual stick's Y axis." :
                    translate.JsmShape == "WindX" ? "Winds up the virtual stick's X axis as the stick is turned round." :
                    "Drives the virtual stick, shaped by the virtual stick settings.",
                StickPadActionPropViewModel => "Maps stick position to directional button outputs.",
                StickAnalogEmulationPropViewModel => "Maps stick position to directional button outputs.",
                StickMousePropViewModel => "Uses stick tilt for relative mouse output, similar to gyro mouse.",
                StickCircularPropViewModel circular => circular.OutputModeIndex == 1
                    ? "Pulses the clockwise or counter-clockwise binding each time the stick has turned far enough."
                    : "Uses circular stick movement for scroll-style clockwise and counter-clockwise output.",
                StickAbsMousePropViewModel => "Places the cursor inside a box by the stick's position (the app's own mode; MOUSE_AREA is Mouse Area).",
                StickFlickStickPropViewModel flick => flick.SelectedSubModeIndex == (int)FlickStickSubMode.FlickOnly ? "Flicks the camera to a stick angle instantly, with no turning while held."
                    : flick.SelectedSubModeIndex == (int)FlickStickSubMode.RotateOnly ? "Turns the camera as the stick is turned round, with no flick."
                    : "Flicks the camera to a stick angle instantly, with optional continued rotation while held.",
                StickHybridAimPropViewModel => "Combines aim-stick turn rate near centre with mouse-drag-like motion at the stick's edge.",
                StickMouseRingPropViewModel => "Places the mouse cursor on a ring around the centre of the screen in the stick's direction (MOUSE_RING).",
                StickMouseAreaPropViewModel => "Moves the mouse by how far the stick moves: pushing it out moves the cursor, bringing it back moves the cursor back (MOUSE_AREA).",
                _ => "This stick does not produce any output.",
            };

        public bool IsFlickStickMode => settingsViewModel is StickFlickStickPropViewModel;

        public string CurrentModeDisplayName =>
            (sharedModeItems.FirstOrDefault(item => item.Index == selectedModeIndex)
                ?? sharedModeItems[0]).DisplayName;

        public int SelectedModeIndex
        {
            get => selectedModeIndex;
            set
            {
                if (selectedModeIndex == value) return;
                selectedModeIndex = value;
                OnPropertyChanged(nameof(SelectedModeIndex));
                OnPropertyChanged(nameof(CurrentModeDisplayName));
                OnPropertyChanged(nameof(CurrentModeDescription));

                if (suppressModeChange) return;
                SwitchMode(value);
            }
        }

        public StickSideViewModel(ProfileEditorTestViewModel owner, string side)
        {
            this.owner = owner;
            this.side = side;

            Refresh();
        }

        public void Refresh()
        {
            int modeIndex = ResolveModeIndex(CurrentAction);

            suppressModeChange = true;
            SelectedModeIndex = modeIndex;
            suppressModeChange = false;

            RebuildSettingsViewModel();
            RebuildExtraBindings();

            OnPropertyChanged(nameof(HasBinding));
            OnPropertyChanged(nameof(ClickBindingItems));
            OnPropertyChanged(nameof(HasTouchBindingRows));
            OnPropertyChanged(nameof(HasTouchBindings));
            OnPropertyChanged(nameof(TouchBindingItems));
            OnPropertyChanged(nameof(TouchUnavailableMessage));
        }

        private static int ResolveModeIndex(StickMapAction action)
        {
            return action switch
            {
                StickTranslate translate => !translate.JsmOutput ? 1 : translate.JsmShape switch
                {
                    JsmStickShape.AngleToX => 15,
                    JsmStickShape.AngleToY => 16,
                    JsmStickShape.WindX => 17,
                    _ => 14,
                },
                StickPadAction => 2,
                StickMouse => 3,
                StickCircular circular => circular.OutputMode == StickCircular.CircularOutputMode.JsmPulses ? 13 : 4,
                StickAbsMouse => 5,
                StickFlickStick flick => flick.SubMode switch
                {
                    FlickStickSubMode.FlickOnly => 11,
                    FlickStickSubMode.RotateOnly => 12,
                    _ => 6,
                },
                StickHybridAim => 8,
                StickMouseRing => 9,
                StickMouseArea => 10,
                // Analogue emulation is a D-Pad sub-mode, not a separate stick mode.
                StickAnalogEmulationAction => 2,
                _ => 0,
            };
        }

        private void SwitchMode(int modeIndex)
        {
            StickMapAction oldAction = CurrentAction;
            if (oldAction == null || ResolveModeIndex(oldAction) == modeIndex) return;

            // Another mode of the same action: its setting is set, the action stays.
            if (FamilyOf(ResolveModeIndex(oldAction)) == FamilyOf(modeIndex))
            {
                ApplySubMode(modeIndex);
                return;
            }

            StickBindEditViewModel editVM = new StickBindEditViewModel(owner.DeviceMapper, oldAction);
            StickMapAction newAction = editVM.PrepareNewAction(FamilyOf(modeIndex));
            if (newAction == null) return;

            newAction.CopyBaseMapProps(oldAction);
            CarryOverSharedDigitalDirectionSettings(oldAction, newAction);
            editVM.MigrateActionId(newAction);
            editVM.SwitchAction(newAction);

            BindingItem?.UpdateAction(newAction);

            RebuildSettingsViewModel();
            ApplySubMode(modeIndex);
            RebuildExtraBindings();
        }

        // Sets what makes the mode of the list within its action: the virtual stick output and shape of a Joystick, the flick mode of a Flick Stick,
        // the output of a Circular.
        private void ApplySubMode(int modeIndex)
        {
            switch (settingsViewModel)
            {
                case StickTranslatePropViewModel translate:
                    translate.JsmOutput = modeIndex != 1;
                    if (modeIndex != 1) translate.JsmShape = modeIndex == 15 ? "AngleToX" : modeIndex == 16 ? "AngleToY" : modeIndex == 17 ? "WindX" : "Stick";
                    break;
                case StickFlickStickPropViewModel flick:
                    flick.SelectedSubModeIndex = modeIndex == 11 ? (int)FlickStickSubMode.FlickOnly : modeIndex == 12 ? (int)FlickStickSubMode.RotateOnly : (int)FlickStickSubMode.Standard;
                    break;
                case StickCircularPropViewModel circular:
                    circular.OutputModeIndex = modeIndex == 13 ? (int)StickCircular.CircularOutputMode.JsmPulses : (int)StickCircular.CircularOutputMode.Ticks;
                    break;
            }

            OnPropertyChanged(nameof(CurrentModeDescription));
        }

        // DPad and Analog Emulation both use the same four Up/Down/Left/Right bindings, the
        // same Counter Movement Release Press settings, and the same Dead Zone Type/Dead
        // Zone/Rotation stick-shaping settings. Switching between them shouldn't wipe those
        // out just because the rest of the mode's settings differ.
        private static void CarryOverSharedDigitalDirectionSettings(StickMapAction oldAction, StickMapAction newAction)
        {
            AxisDirButton[] oldDirs = null;
            CounterMovementReleasePressProcessor oldReleasePress = null;
            StickDeadZone oldDeadMod = null;
            int oldRotation = 0;

            if (oldAction is StickPadAction oldPad)
            {
                oldDirs = new AxisDirButton[4]
                {
                    oldPad.EventCodes4[(int)StickPadAction.DpadDirections.Up],
                    oldPad.EventCodes4[(int)StickPadAction.DpadDirections.Down],
                    oldPad.EventCodes4[(int)StickPadAction.DpadDirections.Left],
                    oldPad.EventCodes4[(int)StickPadAction.DpadDirections.Right],
                };
                oldReleasePress = oldPad.CounterMovementReleasePress;
                oldDeadMod = oldPad.DeadMod;
                oldRotation = oldPad.Rotation;
            }
            else if (oldAction is StickAnalogEmulationAction oldAnalog)
            {
                oldDirs = new AxisDirButton[4]
                {
                    oldAnalog.DirButtons[(int)StickAnalogEmulationAction.DirSlot.Up],
                    oldAnalog.DirButtons[(int)StickAnalogEmulationAction.DirSlot.Down],
                    oldAnalog.DirButtons[(int)StickAnalogEmulationAction.DirSlot.Left],
                    oldAnalog.DirButtons[(int)StickAnalogEmulationAction.DirSlot.Right],
                };
                oldReleasePress = oldAnalog.CounterMovementReleasePress;
                oldDeadMod = oldAnalog.DeadMod;
                oldRotation = oldAnalog.Rotation;
            }

            if (oldDirs == null) return;

            if (newAction is StickPadAction newPad)
            {
                newPad.EventCodes4[(int)StickPadAction.DpadDirections.Up] = oldDirs[0];
                newPad.EventCodes4[(int)StickPadAction.DpadDirections.Down] = oldDirs[1];
                newPad.EventCodes4[(int)StickPadAction.DpadDirections.Left] = oldDirs[2];
                newPad.EventCodes4[(int)StickPadAction.DpadDirections.Right] = oldDirs[3];
                CopyReleasePressSettings(oldReleasePress, newPad.CounterMovementReleasePress);
                CopyDeadZoneAndRotation(oldDeadMod, oldRotation, newPad.DeadMod, val => newPad.Rotation = val);
            }
            else if (newAction is StickAnalogEmulationAction newAnalog)
            {
                newAnalog.DirButtons[(int)StickAnalogEmulationAction.DirSlot.Up] = oldDirs[0];
                newAnalog.DirButtons[(int)StickAnalogEmulationAction.DirSlot.Down] = oldDirs[1];
                newAnalog.DirButtons[(int)StickAnalogEmulationAction.DirSlot.Left] = oldDirs[2];
                newAnalog.DirButtons[(int)StickAnalogEmulationAction.DirSlot.Right] = oldDirs[3];
                CopyReleasePressSettings(oldReleasePress, newAnalog.CounterMovementReleasePress);
                CopyDeadZoneAndRotation(oldDeadMod, oldRotation, newAnalog.DeadMod, val => newAnalog.Rotation = val);
            }
            else
            {
                return;
            }

            MarkCarriedSettingsChanged(newAction);
        }

        // A serializer only writes a setting the action lists in ChangedProperties, so a
        // value carried across the mode switch above is live in memory but absent from the
        // profile the next save produces: reloading brings the new mode back with stock
        // defaults and the carried settings gone. Flag everything carried over as changed
        // so what the panel shows after the switch is what actually gets stored.
        private static void MarkCarriedSettingsChanged(StickMapAction action)
        {
            // StickPadAction and StickAnalogEmulationAction spell these keys separately but
            // identically - they are the serialised setting names, shared by both modes for
            // the same reason the settings themselves are.
            foreach (string propertyName in carriedSettingPropertyNames)
            {
                if (!action.ChangedProperties.Contains(propertyName))
                {
                    action.ChangedProperties.Add(propertyName);
                }
            }
        }

        private static readonly string[] carriedSettingPropertyNames = new string[]
        {
            StickPadAction.PropertyKeyStrings.DEAD_ZONE_TYPE,
            StickPadAction.PropertyKeyStrings.DEAD_ZONE,
            StickPadAction.PropertyKeyStrings.SEPARATE_AXIS_DEAD_ZONES,
            StickPadAction.PropertyKeyStrings.DEAD_ZONE_X,
            StickPadAction.PropertyKeyStrings.DEAD_ZONE_Y,
            StickPadAction.PropertyKeyStrings.MAX_ZONE,
            StickPadAction.PropertyKeyStrings.ROTATION,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_ENABLED,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_USE_ARROW_KEYS,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_PRESET,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_MODE,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_FIXED_MS,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_VARIANCE_PERCENT,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_MIN_MS,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_MAX_MS,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_MODE,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_FIXED_MS,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_VARIANCE_PERCENT,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_MIN_MS,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_MAX_MS,
            StickPadAction.PropertyKeyStrings.COUNTER_MOVEMENT_MIN_HOLD_MS,
            StickPadAction.PropertyKeyStrings.REQUIRED_STICK_DEFLECTION_THRESHOLD,
        };

        private static void CopyReleasePressSettings(CounterMovementReleasePressProcessor src, CounterMovementReleasePressProcessor dst)
        {
            if (src == null || dst == null) return;

            dst.Enabled = src.Enabled;
            dst.UseArrowKeysForCounterMovementPresses = src.UseArrowKeysForCounterMovementPresses;
            dst.PressLengthPreset = src.PressLengthPreset;

            // Every representation of both timings is stored side by side and kept in sync
            // by whichever one the user edits, so the mode has to travel with its numbers:
            // copying only the ranges left the new action on its default Time Variance (%)
            // mode reading a fixed duration the user never chose.
            dst.CounterPressLengthMode = src.CounterPressLengthMode;
            dst.CounterPressLengthMs = src.CounterPressLengthMs;
            dst.CounterPressLengthVariancePercent = src.CounterPressLengthVariancePercent;
            dst.CounterPressLengthMinimumMs = src.CounterPressLengthMinimumMs;
            dst.CounterPressLengthMaximumMs = src.CounterPressLengthMaximumMs;

            dst.CounterPressStartDelayMode = src.CounterPressStartDelayMode;
            dst.CounterPressStartDelayMs = src.CounterPressStartDelayMs;
            dst.CounterPressStartDelayVariancePercent = src.CounterPressStartDelayVariancePercent;
            dst.CounterPressStartDelayMinimumMs = src.CounterPressStartDelayMinimumMs;
            dst.CounterPressStartDelayMaximumMs = src.CounterPressStartDelayMaximumMs;

            dst.MinimumHoldMs = src.MinimumHoldMs;
            dst.ArmingThreshold = src.ArmingThreshold;
        }

        private static void CopyDeadZoneAndRotation(StickDeadZone src, int srcRotation, StickDeadZone dst, Action<int> setRotation)
        {
            if (src == null || dst == null) return;

            dst.DeadZoneType = src.DeadZoneType;
            dst.DeadZone = src.DeadZone;
            // Both modes offer the same split-axis dead zone and max zone rows, so a stick
            // shaped on one of them has to arrive on the other still shaped the same way.
            dst.SeparateAxisDeadZones = src.SeparateAxisDeadZones;
            dst.DeadZoneX = src.DeadZoneX;
            dst.DeadZoneY = src.DeadZoneY;
            dst.MaxZone = src.MaxZone;
            setRotation(srcRotation);
        }

        // The Joystick's own Invert option is the stick's axes setting now (JoyShockMapper's LEFT_STICK_AXIS and RIGHT_STICK_AXIS, which turn the
        // axes in every stick mode). A profile saved with the option on keeps its net effect: the stick setting takes it over, and the action's is cleared.
        private void MoveJoystickInvertToTheStick(StickMapAction action) => MoveJoystickInvert(action, JsmSettings);

        internal static void MoveJoystickInvert(StickMapAction action, IReadOnlyList<JsmProfileSettingRow> rows)
        {
            if (!(action is StickTranslate translate) || (!translate.InvertX && !translate.InvertY)) return;
            if (translate.InvertX) rows[0].BoolValue = !rows[0].BoolValue;
            if (translate.InvertY) rows[1].BoolValue = !rows[1].BoolValue;
            translate.InvertX = false;
            translate.InvertY = false;
        }

        private void RebuildSettingsViewModel()
        {
            if (padSettingsVM != null)
            {
                padSettingsVM.SelectedPadModeIndexChanged -= PadSettingsVM_SelectedPadModeIndexChanged;
                padSettingsVM = null;
            }
            if (analogSettingsVM != null)
            {
                analogSettingsVM.SelectedPadModeIndexChanged -= AnalogSettingsVM_SelectedPadModeIndexChanged;
                analogSettingsVM = null;
            }

            StickMapAction action = CurrentAction;
            MoveJoystickInvertToTheStick(action);
            SettingsViewModel = action switch
            {
                StickTranslate => new StickTranslatePropViewModel(owner.DeviceMapper, action),
                StickPadAction => new StickPadActionPropViewModel(owner.DeviceMapper, action),
                StickMouse => new StickMousePropViewModel(owner.DeviceMapper, action),
                StickCircular => new StickCircularPropViewModel(owner.DeviceMapper, action),
                StickAbsMouse => new StickAbsMousePropViewModel(owner.DeviceMapper, action),
                StickFlickStick => new StickFlickStickPropViewModel(owner.DeviceMapper, action),
                StickAnalogEmulationAction => new StickAnalogEmulationPropViewModel(owner.DeviceMapper, action),
                StickHybridAim => new StickHybridAimPropViewModel(owner.DeviceMapper, action),
                StickMouseRing => new StickMouseRingPropViewModel(owner.DeviceMapper, action),
                StickMouseArea => new StickMouseAreaPropViewModel(owner.DeviceMapper, action),
                _ => (object)new StickNoActionPropViewModel(),
            };

            if (SettingsViewModel is StickPadActionPropViewModel padPropVM)
            {
                // ChangeStickPadMode is subscribed first inside the prop view
                // model constructor, so CurrentMode is already updated when
                // this handler fires
                padSettingsVM = padPropVM;
                padSettingsVM.SelectedPadModeIndexChanged += PadSettingsVM_SelectedPadModeIndexChanged;
            }
            else if (SettingsViewModel is StickAnalogEmulationPropViewModel analogPropVM)
            {
                analogSettingsVM = analogPropVM;
                analogPropVM.SelectedPadModeIndexChanged += AnalogSettingsVM_SelectedPadModeIndexChanged;
            }
        }

        private void PadSettingsVM_SelectedPadModeIndexChanged(object sender, EventArgs e)
        {
            if (padSettingsVM?.Action.CurrentMode == StickPadAction.DPadMode.AnalogEmulation)
            {
                SwitchDigitalPadMode(StickPadAction.DPadMode.AnalogEmulation);
                return;
            }

            RebuildExtraBindings();
        }

        private void AnalogSettingsVM_SelectedPadModeIndexChanged(object sender, EventArgs e)
        {
            StickAnalogEmulationPropViewModel analogVM = sender as StickAnalogEmulationPropViewModel;
            if (analogVM != null && analogVM.SelectedPadMode != StickPadAction.DPadMode.AnalogEmulation)
            {
                SwitchDigitalPadMode(analogVM.SelectedPadMode);
            }
        }

        private void SwitchDigitalPadMode(StickPadAction.DPadMode targetMode)
        {
            StickMapAction oldAction = CurrentAction;
            if (oldAction == null) return;

            bool useAnalogEmulation = targetMode == StickPadAction.DPadMode.AnalogEmulation;
            if ((useAnalogEmulation && oldAction is StickAnalogEmulationAction) ||
                (!useAnalogEmulation && oldAction is StickPadAction)) return;

            StickBindEditViewModel editVM = new StickBindEditViewModel(owner.DeviceMapper, oldAction);
            StickMapAction newAction = editVM.PrepareNewAction(useAnalogEmulation ? 7 : 2);
            if (newAction == null) return;

            newAction.CopyBaseMapProps(oldAction);
            CarryOverSharedDigitalDirectionSettings(oldAction, newAction);
            if (newAction is StickPadAction newPad)
            {
                newPad.CurrentMode = targetMode;
            }

            editVM.MigrateActionId(newAction);
            editVM.SwitchAction(newAction);
            BindingItem?.UpdateAction(newAction);
            RebuildSettingsViewModel();
            RebuildExtraBindings();
        }

        private void RebuildExtraBindings()
        {
            extraBindings.Clear();

            switch (CurrentAction)
            {
                case StickPadAction:
                    break;
                case StickCircular:
                    extraBindings.Add(new StickExtraBindingItem(this, "CW", "Clockwise"));
                    extraBindings.Add(new StickExtraBindingItem(this, "CCW", "Counter-clockwise"));
                    break;
                case StickAbsMouse:
                    extraBindings.Add(new StickExtraBindingItem(this, "Ring", "Ring / Outer Ring"));
                    break;
                case StickAnalogEmulationAction:
                    break;
                default:
                    break;
            }

            OnPropertyChanged(nameof(HasExtraBindings));
        }

        internal ButtonAction PeekExtraButtonAction(string slotKey)
        {
            return CurrentAction switch
            {
                StickPadAction pad when TryDirIndex(slotKey, out int idx) => pad.EventCodes4[idx],
                StickCircular circ when slotKey == "CW" => circ.ClockWiseBtn,
                StickCircular circ when slotKey == "CCW" => circ.CounterClockwiseBtn,
                StickAbsMouse abs when slotKey == "Ring" => abs.RingButton,
                StickAnalogEmulationAction analog when TryAnalogDirIndex(slotKey, out int aidx) => analog.DirButtons[aidx],
                _ => null,
            };
        }

        internal ButtonAction EnsureEditableExtraButtonAction(string slotKey)
        {
            switch (CurrentAction)
            {
                case StickPadAction pad when TryDirIndex(slotKey, out int idx):
                    return EnsurePadDirButton(pad, idx);
                case StickCircular circ when slotKey == "CW":
                    return EnsureCircularButton(circ, true);
                case StickCircular circ when slotKey == "CCW":
                    return EnsureCircularButton(circ, false);
                case StickAbsMouse abs when slotKey == "Ring":
                    return EnsureAbsMouseRingButton(abs);
                case StickAnalogEmulationAction analog when TryAnalogDirIndex(slotKey, out int aidx):
                    return EnsureAnalogDirButton(analog, aidx);
                default:
                    return null;
            }
        }

        private ButtonAction EnsurePadDirButton(StickPadAction pad, int idx)
        {
            AxisDirButton existing = pad.EventCodes4[idx];
            bool usingParent = pad.UsingParentActionButton[idx];
            if (!usingParent && HasNormalPressFunc(existing)) return existing;

            AxisDirButton newButton = new AxisDirButton();
            if (existing != null)
            {
                newButton.CopyBaseProps(existing);
                newButton.CopyAction(existing);
            }
            EnsureRegularPressFunc(newButton);

            StickPadActionPropViewModel propVm = settingsViewModel as StickPadActionPropViewModel;
            Action<ButtonAction, ButtonAction> updater = GetPadUpdater(propVm, idx);
            updater?.Invoke(existing, newButton);
            return newButton;
        }

        private static Action<ButtonAction, ButtonAction> GetPadUpdater(StickPadActionPropViewModel propVm, int idx)
        {
            if (propVm == null) return null;
            return (StickPadAction.DpadDirections)idx switch
            {
                StickPadAction.DpadDirections.Up => propVm.UpdateUpDirAction,
                StickPadAction.DpadDirections.Down => propVm.UpdateDownDirAction,
                StickPadAction.DpadDirections.Left => propVm.UpdateLeftDirAction,
                StickPadAction.DpadDirections.Right => propVm.UpdateRightDirAction,
                StickPadAction.DpadDirections.UpLeft => propVm.UpdateUpLeftDirAction,
                StickPadAction.DpadDirections.UpRight => propVm.UpdateUpRightDirAction,
                StickPadAction.DpadDirections.DownLeft => propVm.UpdateDownLeftDirAction,
                StickPadAction.DpadDirections.DownRight => propVm.UpdateDownRightDirAction,
                _ => null,
            };
        }

        private ButtonAction EnsureCircularButton(StickCircular circ, bool clockwise)
        {
            TouchpadCircularButton existing = clockwise ? circ.ClockWiseBtn : circ.CounterClockwiseBtn;
            bool usingParent = circ.UseParentCircButtons[clockwise ? 0 : 1];
            if (!usingParent && HasNormalPressFunc(existing)) return existing;

            TouchpadCircularButton newButton = new TouchpadCircularButton();
            if (existing != null)
            {
                newButton.CopyBaseProps(existing);
                newButton.CopyAction(existing);
            }
            EnsureRegularPressFunc(newButton);

            StickCircularPropViewModel propVm = settingsViewModel as StickCircularPropViewModel;
            if (clockwise)
            {
                propVm?.UpdateClockWiseBtn(existing, newButton);
            }
            else
            {
                propVm?.UpdateCounterClockWiseBtn(existing, newButton);
            }

            return newButton;
        }

        private ButtonAction EnsureAbsMouseRingButton(StickAbsMouse abs)
        {
            AxisDirButton existing = abs.RingButton;
            bool usingParent = abs.UseParentRingButton;
            if (!usingParent && HasNormalPressFunc(existing)) return existing;

            AxisDirButton newButton = new AxisDirButton();
            if (existing != null)
            {
                newButton.CopyBaseProps(existing);
                newButton.CopyAction(existing);
            }
            EnsureRegularPressFunc(newButton);

            StickAbsMousePropViewModel propVm = settingsViewModel as StickAbsMousePropViewModel;
            propVm?.UpdateRingButton(existing, newButton);
            return newButton;
        }

        private ButtonAction EnsureAnalogDirButton(StickAnalogEmulationAction analog, int idx)
        {
            AxisDirButton existing = analog.DirButtons[idx];
            bool usingParent = analog.UsingParentActionButton[idx];
            if (!usingParent && HasNormalPressFunc(existing)) return existing;

            AxisDirButton newButton = new AxisDirButton();
            if (existing != null)
            {
                newButton.CopyBaseProps(existing);
                newButton.CopyAction(existing);
            }
            EnsureRegularPressFunc(newButton);

            StickAnalogEmulationPropViewModel propVm = settingsViewModel as StickAnalogEmulationPropViewModel;
            Action<ButtonAction, ButtonAction> updater = GetAnalogUpdater(propVm, idx);
            updater?.Invoke(existing, newButton);
            return newButton;
        }

        private static Action<ButtonAction, ButtonAction> GetAnalogUpdater(StickAnalogEmulationPropViewModel propVm, int idx)
        {
            if (propVm == null) return null;
            return (StickAnalogEmulationAction.DirSlot)idx switch
            {
                StickAnalogEmulationAction.DirSlot.Up => propVm.UpdateUpDirAction,
                StickAnalogEmulationAction.DirSlot.Down => propVm.UpdateDownDirAction,
                StickAnalogEmulationAction.DirSlot.Left => propVm.UpdateLeftDirAction,
                StickAnalogEmulationAction.DirSlot.Right => propVm.UpdateRightDirAction,
                _ => null,
            };
        }

        private static bool TryAnalogDirIndex(string slotKey, out int index)
        {
            index = slotKey switch
            {
                "Up" => (int)StickAnalogEmulationAction.DirSlot.Up,
                "Down" => (int)StickAnalogEmulationAction.DirSlot.Down,
                "Left" => (int)StickAnalogEmulationAction.DirSlot.Left,
                "Right" => (int)StickAnalogEmulationAction.DirSlot.Right,
                _ => -1,
            };

            return index >= 0;
        }

        private static bool TryDirIndex(string slotKey, out int index)
        {
            index = slotKey switch
            {
                "Up" => (int)StickPadAction.DpadDirections.Up,
                "Down" => (int)StickPadAction.DpadDirections.Down,
                "Left" => (int)StickPadAction.DpadDirections.Left,
                "Right" => (int)StickPadAction.DpadDirections.Right,
                "UpLeft" => (int)StickPadAction.DpadDirections.UpLeft,
                "UpRight" => (int)StickPadAction.DpadDirections.UpRight,
                "DownLeft" => (int)StickPadAction.DpadDirections.DownLeft,
                "DownRight" => (int)StickPadAction.DpadDirections.DownRight,
                _ => -1,
            };

            return index >= 0;
        }

        private static bool HasNormalPressFunc(ButtonAction action)
        {
            return action != null && action.ActionFuncs.OfType<NormalPressFunc>().Any();
        }

        internal static void EnsureRegularPressFunc(ButtonAction action)
        {
            if (action.ActionFuncs.OfType<NormalPressFunc>().Any()) return;

            action.ActionFuncs.Insert(0, new NormalPressFunc(
                new OutputActionData(OutputActionData.ActionType.Empty, 0)));
            MarkFunctionsChanged(action);
        }

        internal static void MarkFunctionsChanged(ButtonAction action)
        {
            if (action == null) return;
            if (!action.ChangedProperties.Contains(ButtonAction.PropertyKeyStrings.FUNCTIONS))
            {
                action.ChangedProperties.Add(ButtonAction.PropertyKeyStrings.FUNCTIONS);
            }
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public class StickExtraBindingItem : INotifyPropertyChanged
    {
        private readonly StickSideViewModel owner;
        private readonly ObservableCollection<StickExtraFuncItem> functionItems =
            new ObservableCollection<StickExtraFuncItem>();

        public event PropertyChangedEventHandler PropertyChanged;

        public StickSideViewModel Owner => owner;
        public string SlotKey { get; }
        public string DisplayName { get; }
        public ObservableCollection<StickExtraFuncItem> FunctionItems => functionItems;

        public bool HasHoldPress => HasFunc<HoldPressFunc>();
        public bool HasDoublePress => HasFunc<DoublePressFunc>();
        public bool HasDistancePress => HasFunc<DistanceFunc>();
        public bool HasChordedPress => HasFunc<ChordedPressFunc>();
        public bool HasSimultaneousPress => HasFunc<SimultaneousPressFunc>();
        public bool HasStartPress => HasFunc<StartPressFunc>();
        public bool HasReleaseOnly => HasFunc<ReleaseOnlyFunc>();
        public bool HasReleasePress => HasFunc<ReleaseFunc>();
        public bool CanAddHoldPress => !HasHoldPress;
        public bool CanAddDoublePress => !HasDoublePress;
        public bool CanAddDistancePress => !HasDistancePress;
        public bool CanAddChordedPress => !HasChordedPress;
        public bool CanAddSimultaneousPress => !HasSimultaneousPress;
        public bool CanAddStartPress => !HasStartPress;
        public bool CanAddReleaseOnly => !HasReleaseOnly;
        public bool CanAddReleasePress => !HasReleasePress;

        public StickExtraBindingItem(StickSideViewModel owner, string slotKey, string displayName)
        {
            this.owner = owner;
            SlotKey = slotKey;
            DisplayName = displayName;

            RefreshFunctions();
        }

        public ButtonAction CurrentButtonAction() => owner.PeekExtraButtonAction(SlotKey);

        public void RefreshFunctions()
        {
            functionItems.Clear();

            ButtonAction buttonAction = CurrentButtonAction();
            functionItems.Add(new StickExtraFuncItem(this, FaceBindingFuncKind.Regular));

            if (buttonAction != null)
            {
                foreach (ActionFunc func in buttonAction.ActionFuncs)
                {
                    switch (func)
                    {
                        case HoldPressFunc:
                            functionItems.Add(new StickExtraFuncItem(this, FaceBindingFuncKind.Hold));
                            break;
                        case DoublePressFunc:
                            functionItems.Add(new StickExtraFuncItem(this, FaceBindingFuncKind.Double));
                            break;
                        case DistanceFunc:
                            functionItems.Add(new StickExtraFuncItem(this, FaceBindingFuncKind.Distance));
                            break;
                        case ChordedPressFunc:
                            functionItems.Add(new StickExtraFuncItem(this, FaceBindingFuncKind.Chorded));
                            break;
                        case SimultaneousPressFunc:
                            functionItems.Add(new StickExtraFuncItem(this, FaceBindingFuncKind.SimultaneousPress));
                            break;
                        case StartPressFunc:
                            functionItems.Add(new StickExtraFuncItem(this, FaceBindingFuncKind.Start));
                            break;
                        case ReleaseOnlyFunc:
                            functionItems.Add(new StickExtraFuncItem(this, FaceBindingFuncKind.ReleaseOnly));
                            break;
                        case ReleaseFunc:
                            functionItems.Add(new StickExtraFuncItem(this, FaceBindingFuncKind.Release));
                            break;
                    }
                }
            }

            RaiseAvailabilityChanged();
        }

        public StickExtraFuncItem AddExtraBinding(FaceBindingFuncKind kind)
        {
            if (kind == FaceBindingFuncKind.Regular || HasKind(kind)) return null;

            ButtonAction buttonAction = owner.EnsureEditableExtraButtonAction(SlotKey);
            if (buttonAction == null) return null;

            ActionFunc func = CreateFunc(kind);
            if (func == null) return null;

            owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
            {
                buttonAction.Release(owner.Owner.DeviceMapper, ignoreReleaseActions: true);
                buttonAction.ActionFuncs.Add(func);
                StickSideViewModel.MarkFunctionsChanged(buttonAction);
            });

            RefreshFunctions();
            return functionItems.FirstOrDefault(item => item.Kind == kind);
        }

        public void RemoveBinding(StickExtraFuncItem item)
        {
            if (item == null || item.Kind == FaceBindingFuncKind.Regular || item.Func == null) return;

            ButtonAction buttonAction = owner.EnsureEditableExtraButtonAction(SlotKey);
            if (buttonAction == null) return;

            int index = buttonAction.ActionFuncs.IndexOf(item.Func);
            if (index < 0) return;

            owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
            {
                buttonAction.Release(owner.Owner.DeviceMapper, ignoreReleaseActions: true);
                buttonAction.ActionFuncs.RemoveAt(index);
                StickSideViewModel.MarkFunctionsChanged(buttonAction);
            });

            RefreshFunctions();
        }

        public EditFaceBindingContext PrepareEdit(StickExtraFuncItem item)
        {
            if (item == null) return null;

            ButtonAction buttonAction = owner.EnsureEditableExtraButtonAction(SlotKey);
            if (buttonAction == null) return null;

            ActionFunc func = item.Func;
            if (func == null)
            {
                func = CreateFunc(item.Kind);
                owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    buttonAction.Release(owner.Owner.DeviceMapper, ignoreReleaseActions: true);
                    buttonAction.ActionFuncs.Add(func);
                    StickSideViewModel.MarkFunctionsChanged(buttonAction);
                });

                RefreshFunctions();
                item = functionItems.FirstOrDefault(temp => temp.Kind == item.Kind);
            }

            return new EditFaceBindingContext(owner.Owner.DeviceMapper, buttonAction, item?.Func ?? func);
        }

        public void RefreshAfterEdit() => RefreshFunctions();

        private bool HasKind(FaceBindingFuncKind kind)
        {
            return kind switch
            {
                FaceBindingFuncKind.Hold => HasHoldPress,
                FaceBindingFuncKind.Double => HasDoublePress,
                FaceBindingFuncKind.Distance => HasDistancePress,
                FaceBindingFuncKind.Chorded => HasChordedPress,
                FaceBindingFuncKind.SimultaneousPress => HasSimultaneousPress,
                FaceBindingFuncKind.Start => HasStartPress,
                FaceBindingFuncKind.ReleaseOnly => HasReleaseOnly,
                FaceBindingFuncKind.Release => HasReleasePress,
                _ => false,
            };
        }

        private bool HasFunc<TFunc>() where TFunc : ActionFunc
        {
            return CurrentButtonAction() is ButtonAction action &&
                action.ActionFuncs.OfType<TFunc>().Any();
        }

        private static ActionFunc CreateFunc(FaceBindingFuncKind kind)
        {
            OutputActionData emptyOutput = new OutputActionData(OutputActionData.ActionType.Empty, 0);

            return kind switch
            {
                FaceBindingFuncKind.Regular => new NormalPressFunc(emptyOutput),
                FaceBindingFuncKind.Hold => CreateOutputFunc(HoldPressFunc.CreateForEditor(), emptyOutput),
                FaceBindingFuncKind.Double => CreateOutputFunc(new DoublePressFunc()
                {
                    DurationMs = DoublePressFunc.DEFAULT_TAP_WINDOW_MS,
                }, emptyOutput),
                FaceBindingFuncKind.Distance => CreateOutputFunc(new DistanceFunc(), emptyOutput),
                FaceBindingFuncKind.Chorded => CreateOutputFunc(new ChordedPressFunc(), emptyOutput),
                FaceBindingFuncKind.SimultaneousPress => CreateOutputFunc(new SimultaneousPressFunc(), emptyOutput),
                FaceBindingFuncKind.Start => CreateOutputFunc(new StartPressFunc(), emptyOutput),
                FaceBindingFuncKind.ReleaseOnly => CreateOutputFunc(new ReleaseOnlyFunc(), emptyOutput),
                FaceBindingFuncKind.Release => CreateOutputFunc(new ReleaseFunc(), emptyOutput),
                _ => null,
            };
        }

        private static ActionFunc CreateOutputFunc(ActionFunc func, OutputActionData output)
        {
            func.OutputActions.Add(output);
            return func;
        }

        private void RaiseAvailabilityChanged()
        {
            OnPropertyChanged(nameof(HasHoldPress));
            OnPropertyChanged(nameof(HasDoublePress));
            OnPropertyChanged(nameof(HasDistancePress));
            OnPropertyChanged(nameof(HasChordedPress));
            OnPropertyChanged(nameof(HasSimultaneousPress));
            OnPropertyChanged(nameof(HasStartPress));
            OnPropertyChanged(nameof(HasReleaseOnly));
            OnPropertyChanged(nameof(HasReleasePress));
            OnPropertyChanged(nameof(CanAddHoldPress));
            OnPropertyChanged(nameof(CanAddDoublePress));
            OnPropertyChanged(nameof(CanAddDistancePress));
            OnPropertyChanged(nameof(CanAddChordedPress));
            OnPropertyChanged(nameof(CanAddSimultaneousPress));
            OnPropertyChanged(nameof(CanAddStartPress));
            OnPropertyChanged(nameof(CanAddReleaseOnly));
            OnPropertyChanged(nameof(CanAddReleasePress));
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public class StickExtraFuncItem : INotifyPropertyChanged, IQuickBindTarget,
        IActionOutputListOwner
    {
        private readonly StickExtraBindingItem owner;
        private readonly ObservableCollection<ActionOutputItem> outputItems =
            new ObservableCollection<ActionOutputItem>();

        public event PropertyChangedEventHandler PropertyChanged;

        public StickExtraBindingItem Owner => owner;
        public FaceBindingFuncKind Kind { get; }
        public ObservableCollection<ActionOutputItem> OutputItems => outputItems;

        public ActionFunc Func => FindFunc(owner.CurrentButtonAction(), Kind);

        public bool IsExtraBinding => Kind != FaceBindingFuncKind.Regular && Func != null;
        public bool CanRemove => IsExtraBinding;
        public bool IsTurboEnabled => SupportsTurbo && TurboEnabled;
        public bool SupportsToggle => Func is NormalPressFunc || Func is HoldPressFunc || Func is DoublePressFunc || Func is StartPressFunc || Func is ReleaseFunc;
        public bool SupportsTurbo => Func is NormalPressFunc || Func is HoldPressFunc || Func is StartPressFunc;
        public bool SupportsFireDelay => Func is NormalPressFunc;
        public bool SupportsHoldTime => Func is HoldPressFunc;
        public bool SupportsTapWindow => Func is DoublePressFunc;
        public bool SupportsReleaseOptions => Func is ReleaseFunc;
        public bool SupportsDistanceOptions => Func is DistanceFunc;
        public bool SupportsChordOptions => Func is ChordedPressFunc;
        public bool SupportsSimultaneousPressOptions => Func is SimultaneousPressFunc;

        public string DisplayName => Kind switch
        {
            FaceBindingFuncKind.Regular => "Regular Press",
            FaceBindingFuncKind.Hold => "Hold Press",
            FaceBindingFuncKind.Double => "Double Press",
            FaceBindingFuncKind.Distance => "Distance",
            FaceBindingFuncKind.Chorded => "Chorded Press",
            FaceBindingFuncKind.SimultaneousPress => "Simultaneous Press",
            FaceBindingFuncKind.Start => "Start/Instant Press",
            FaceBindingFuncKind.ReleaseOnly => "Release only",
            FaceBindingFuncKind.Release => "Release Press",
            _ => "Binding",
        };

        public string DisplayBind
        {
            get
            {
                string result = Func?.DescribeOutputActions(owner.Owner.Owner.DeviceMapper);
                return string.IsNullOrWhiteSpace(result) ? "Unbound" : result;
            }
        }

        public bool ToggleEnabled
        {
            get => Func?.toggleEnabled ?? false;
            set
            {
                ActionFunc currentFunc = Func;
                if (currentFunc == null || currentFunc.toggleEnabled == value) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    ActionFunc target = FindFunc(editable, Kind);
                    if (target == null) return;

                    target.toggleEnabled = value;
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(ToggleEnabled));
            }
        }

        // These buttons cannot carry the "S,HOLD_PRESS_TIME" and "S,TURBO_PERIOD" lines: their times stay in the app, and the page says so.
        public string PerButtonTimingWarning => (Func is HoldPressFunc || IsTurboEnabled) ? PerButtonTimingEditor.NoTextForm(JoypadActionCodes.Empty) : null;
        public bool HasPerButtonTimingWarning => PerButtonTimingWarning != null;
        public bool SupportsInstantTap => Func is HoldPressFunc;

        // Hold Press only: one short tap when the hold time passes, instead of holding the key until the release.
        public bool InstantTap
        {
            get => Func is HoldPressFunc hold && hold.InstantTap;
            set
            {
                if (!SupportsInstantTap || InstantTap == value) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    if (FindFunc(editable, Kind) is HoldPressFunc target) target.InstantTap = value;
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(InstantTap));
            }
        }

        public bool TurboEnabled
        {
            get
            {
                return Func switch
                {
                    NormalPressFunc normalPress => normalPress.TurboEnabled,
                    HoldPressFunc holdPress => holdPress.TurboEnabled,
                    StartPressFunc startPress => startPress.TurboEnabled,
                    _ => false,
                };
            }
            set
            {
                if (!SupportsTurbo || TurboEnabled == value) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    ActionFunc target = FindFunc(editable, Kind);
                    switch (target)
                    {
                        case NormalPressFunc normalPress:
                            if (value && normalPress.TurboDurationMs <= 0) normalPress.TurboDurationMs = StartPressFunc.DEFAULT_TURBO_DURATION_MS;
                            normalPress.TurboEnabled = value;
                            break;
                        case HoldPressFunc holdPress:
                            if (value && holdPress.TurboDurationMs <= 0) holdPress.TurboDurationMs = StartPressFunc.DEFAULT_TURBO_DURATION_MS;
                            holdPress.TurboEnabled = value;
                            break;
                        case StartPressFunc startPress:
                            if (value && startPress.TurboDurationMs <= 0) startPress.TurboDurationMs = StartPressFunc.DEFAULT_TURBO_DURATION_MS;
                            startPress.TurboEnabled = value;
                            break;
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(TurboEnabled));
                OnPropertyChanged(nameof(IsTurboEnabled));
                OnPropertyChanged(nameof(PerButtonTimingWarning));
                OnPropertyChanged(nameof(HasPerButtonTimingWarning));
            }
        }

        public int TurboDurationMs
        {
            get
            {
                return Func switch
                {
                    NormalPressFunc normalPress => normalPress.TurboDurationMs,
                    HoldPressFunc holdPress => holdPress.TurboDurationMs,
                    StartPressFunc startPress => startPress.TurboDurationMs,
                    _ => 0,
                };
            }
            set
            {
                if (!SupportsTurbo) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    ActionFunc target = FindFunc(editable, Kind);
                    switch (target)
                    {
                        case NormalPressFunc normalPress:
                            normalPress.TurboDurationMs = value;
                            break;
                        case HoldPressFunc holdPress:
                            holdPress.TurboDurationMs = value;
                            break;
                        case StartPressFunc startPress:
                            startPress.TurboDurationMs = value;
                            break;
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(TurboDurationMs));
            }
        }

        public int FireDelayMs
        {
            get => Func is NormalPressFunc normalPress ? normalPress.FireDelayMs : 0;
            set
            {
                if (Func is not NormalPressFunc) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    if (FindFunc(editable, Kind) is NormalPressFunc normalPress)
                    {
                        normalPress.FireDelayMs = value;
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(FireDelayMs));
            }
        }

        public int HoldMs
        {
            get => Func is HoldPressFunc holdPress ? holdPress.DurationMs : 0;
            set
            {
                if (Func is not HoldPressFunc) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    if (FindFunc(editable, Kind) is HoldPressFunc holdPress)
                    {
                        holdPress.DurationMs = value;
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(HoldMs));
            }
        }

        public int TapWindowMs
        {
            get => Func is DoublePressFunc doublePress ? doublePress.DurationMs : 0;
            set
            {
                if (Func is not DoublePressFunc) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    if (FindFunc(editable, Kind) is DoublePressFunc doublePress)
                    {
                        doublePress.DurationMs = value;
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(TapWindowMs));
            }
        }

        public int FirstPressLimitMs
        {
            get => Func is DoublePressFunc doublePress ? doublePress.FirstPressLimitMs : 0;
            set
            {
                if (Func is not DoublePressFunc) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    if (FindFunc(editable, Kind) is DoublePressFunc doublePress)
                    {
                        doublePress.FirstPressLimitMs = Math.Max(0, value);
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(FirstPressLimitMs));
            }
        }

        public string ReleaseDelayMs
        {
            get => Func is ReleaseFunc releaseFunc ? releaseFunc.DelayDurationMs.ToString() : "0";
            set
            {
                if (Func is not ReleaseFunc || !int.TryParse(value, out int temp)) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    if (FindFunc(editable, Kind) is ReleaseFunc releaseFunc)
                    {
                        releaseFunc.DelayDurationMs = temp;
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(ReleaseDelayMs));
            }
        }

        public bool MaxHoldTimeEnabled
        {
            get => Func is ReleaseFunc releaseFunc && releaseFunc.MaxHoldTimeEnabled;
            set
            {
                if (Func is not ReleaseFunc currentReleaseFunc || currentReleaseFunc.MaxHoldTimeEnabled == value) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    if (FindFunc(editable, Kind) is ReleaseFunc releaseFunc)
                    {
                        releaseFunc.MaxHoldTimeEnabled = value;
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(MaxHoldTimeEnabled));
            }
        }

        public string MaxHoldTimeMs
        {
            get => Func is ReleaseFunc releaseFunc ? releaseFunc.MaxHoldTimeMs.ToString() : "0";
            set
            {
                if (Func is not ReleaseFunc || !int.TryParse(value, out int temp)) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    if (FindFunc(editable, Kind) is ReleaseFunc releaseFunc)
                    {
                        releaseFunc.MaxHoldTimeMs = temp;
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(MaxHoldTimeMs));
            }
        }

        public string DistanceName
        {
            get => Func is DistanceFunc distanceFunc ? distanceFunc.Name : "";
            set
            {
                if (Func is not DistanceFunc) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    if (FindFunc(editable, Kind) is DistanceFunc distanceFunc)
                    {
                        distanceFunc.Name = value;
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(DistanceName));
            }
        }

        public double DistanceValue
        {
            get => Func is DistanceFunc distanceFunc ? distanceFunc.distance : 0.0;
            set
            {
                if (Func is not DistanceFunc currentDistanceFunc || double.IsNaN(value)) return;
                double clampedValue = Math.Clamp(value, 0.0, 1.0);
                if (currentDistanceFunc.distance == clampedValue) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    if (FindFunc(editable, Kind) is DistanceFunc distanceFunc)
                    {
                        distanceFunc.distance = clampedValue;
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(DistanceValue));
            }
        }

        public List<ActionTriggerItem> ChordTriggerItems =>
            ChordedPressFuncUi.BuildTriggerItems(owner.Owner.Owner.DeviceMapper);

        public JoypadActionCodes ChordTrigger
        {
            get => Func is ChordedPressFunc chordedPress ? chordedPress.TriggerButton : JoypadActionCodes.Empty;
            set
            {
                if (Func is not ChordedPressFunc || ChordTrigger == value) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    if (FindFunc(editable, Kind) is ChordedPressFunc chordedPress)
                    {
                        chordedPress.TriggerButton = value;
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(ChordTrigger));
            }
        }

        // Stick Action Pad directions have no JoypadActionCodes identity of their own (they
        // aren't in mapper.ActionTriggerItems), so unlike every other binding surface this
        // Sim Press pairing cannot be auto-mirrored onto its trigger button - it still works
        // standalone (the trigger button's own press is checked live), matching how Chorded
        // Press already behaves for this same binding.
        public List<ActionTriggerItem> SimultaneousPressTriggerItems =>
            ChordedPressFuncUi.BuildTriggerItems(owner.Owner.Owner.DeviceMapper);

        public JoypadActionCodes SimultaneousPressTrigger
        {
            get => Func is SimultaneousPressFunc simultaneousPress ? simultaneousPress.TriggerButton : JoypadActionCodes.Empty;
            set
            {
                if (Func is not SimultaneousPressFunc || SimultaneousPressTrigger == value) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    if (FindFunc(editable, Kind) is SimultaneousPressFunc simultaneousPress)
                    {
                        simultaneousPress.TriggerButton = value;
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(SimultaneousPressTrigger));
            }
        }

        public int SimultaneousPressTimeMs
        {
            get => Func is SimultaneousPressFunc simultaneousPress ? simultaneousPress.SimultaneousPressTimeMs : SimultaneousPressFunc.DEFAULT_SIM_PRESS_MS;
            set
            {
                if (Func is not SimultaneousPressFunc) return;

                owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.Owner.EnsureEditableExtraButtonAction(owner.SlotKey);
                    if (FindFunc(editable, Kind) is SimultaneousPressFunc simultaneousPress)
                    {
                        simultaneousPress.SimultaneousPressTimeMs = value;
                    }
                    StickSideViewModel.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(SimultaneousPressTimeMs));
            }
        }

        public StickExtraFuncItem(StickExtraBindingItem owner, FaceBindingFuncKind kind)
        {
            this.owner = owner;
            Kind = kind;
            RefreshOutputItems();
        }

        public void AddOutputAction()
        {
            EditFaceBindingContext ctx = owner.PrepareEdit(this);
            if (ctx?.Func == null || ctx.Action == null) return;

            owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
            {
                ctx.Action.Release(owner.Owner.Owner.DeviceMapper, ignoreReleaseActions: true);
                ctx.Func.OutputActions.Add(new OutputActionData(OutputActionData.ActionType.Empty, 0));
                StickSideViewModel.MarkFunctionsChanged(ctx.Action);
            });

            owner.RefreshAfterEdit();
        }

        public void RemoveOutputAction(ActionOutputItem item)
        {
            if (item == null) return;

            EditFaceBindingContext ctx = owner.PrepareEdit(this);
            if (ctx?.Func == null || ctx.Action == null) return;
            int index = item.Index;
            if (index <= 0 || index >= ctx.Func.OutputActions.Count) return;

            owner.Owner.Owner.DeviceMapper.ProcessMappingChangeAction(() =>
            {
                ctx.Action.Release(owner.Owner.Owner.DeviceMapper, ignoreReleaseActions: true);
                ctx.Func.OutputActions.RemoveAt(index);
                QuickBindActionApplier.DisableTurboIfUnbound(ctx.Func);
                StickSideViewModel.MarkFunctionsChanged(ctx.Action);
            });

            owner.RefreshAfterEdit();
        }

        private EditFaceBindingContext PrepareEdit(ActionOutputItem item)
        {
            EditFaceBindingContext ctx = owner.PrepareEdit(this);
            if (ctx?.Func == null) return ctx;

            int index = item?.Index ?? 0;
            while (ctx.Func.OutputActions.Count <= index)
            {
                ctx.Func.OutputActions.Add(new OutputActionData(OutputActionData.ActionType.Empty, 0));
            }

            return new EditFaceBindingContext(ctx.Mapper, ctx.Action, ctx.Func, index);
        }

        private void RefreshOutputItems()
        {
            outputItems.Clear();
            int count = Math.Max(1, Func?.OutputActions.Count ?? 0);
            for (int i = 0; i < count; i++)
            {
                outputItems.Add(new ActionOutputItem(this, i));
            }
        }

        // IQuickBindTarget
        Mapper IQuickBindTarget.Mapper => owner.Owner.Owner.DeviceMapper;
        string IQuickBindTarget.RowLabel => owner.DisplayName;
        string IQuickBindTarget.SlotLabel => DisplayName;
        bool IQuickBindTarget.IsComplexBinding => !QuickBindActionApplier.IsSimpleFunc(Func);
        EditFaceBindingContext IQuickBindTarget.GetEditContext() => owner.PrepareEdit(this);
        void IQuickBindTarget.NotifyBindingChanged() => owner.RefreshAfterEdit();

        Mapper IActionOutputListOwner.Mapper => owner.Owner.Owner.DeviceMapper;
        string IActionOutputListOwner.RowLabel => owner.DisplayName;
        string IActionOutputListOwner.SlotLabel => DisplayName;
        ActionFunc IActionOutputListOwner.Func => Func;
        EditFaceBindingContext IActionOutputListOwner.PrepareEdit(ActionOutputItem item) => PrepareEdit(item);
        void IActionOutputListOwner.AddOutputAction() => AddOutputAction();
        void IActionOutputListOwner.RemoveOutputAction(ActionOutputItem item) => RemoveOutputAction(item);
        void IActionOutputListOwner.NotifyBindingChanged() => owner.RefreshAfterEdit();

        private static ActionFunc FindFunc(ButtonAction action, FaceBindingFuncKind kind)
        {
            if (action == null) return null;

            return kind switch
            {
                FaceBindingFuncKind.Regular => action.ActionFuncs.OfType<NormalPressFunc>().FirstOrDefault(),
                FaceBindingFuncKind.Hold => action.ActionFuncs.OfType<HoldPressFunc>().FirstOrDefault(),
                FaceBindingFuncKind.Double => action.ActionFuncs.OfType<DoublePressFunc>().FirstOrDefault(),
                FaceBindingFuncKind.Distance => action.ActionFuncs.OfType<DistanceFunc>().FirstOrDefault(),
                FaceBindingFuncKind.Chorded => action.ActionFuncs.OfType<ChordedPressFunc>().FirstOrDefault(),
                FaceBindingFuncKind.SimultaneousPress => action.ActionFuncs.OfType<SimultaneousPressFunc>().FirstOrDefault(),
                FaceBindingFuncKind.Start => action.ActionFuncs.OfType<StartPressFunc>().FirstOrDefault(),
                FaceBindingFuncKind.ReleaseOnly => action.ActionFuncs.OfType<ReleaseOnlyFunc>().FirstOrDefault(),
                FaceBindingFuncKind.Release => action.ActionFuncs.OfType<ReleaseFunc>().FirstOrDefault(),
                _ => null,
            };
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}

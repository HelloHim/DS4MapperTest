using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.DPadActions;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.ViewModels.DPadActionPropViewModels;

namespace DS4MapperTest.ViewModels
{
    public enum DPadTopLevelMode
    {
        ActionPad,
        Translate,
        NoAction,
    }

    public enum DPadDirectionKind
    {
        Up,
        Down,
        Left,
        Right,
    }

    public class DPadKeybindsViewModel : INotifyPropertyChanged
    {
        private readonly ProfileEditorTestViewModel owner;
        private readonly ObservableCollection<DPadDirectionBindingItem> directions =
            new ObservableCollection<DPadDirectionBindingItem>();
        private readonly List<PadModeItem> padModeItems = new List<PadModeItem>
        {
            new PadModeItem("Standard", DPadAction.DPadMode.Standard),
            new PadModeItem("Eight Way", DPadAction.DPadMode.EightWay),
            new PadModeItem("Four Way Cardinal", DPadAction.DPadMode.FourWayCardinal),
            new PadModeItem("Four Way Diagonal", DPadAction.DPadMode.FourWayDiagonal),
        };
        private readonly List<DPadTopLevelModeItem> topLevelModeItems = new List<DPadTopLevelModeItem>
        {
            new DPadTopLevelModeItem("Action Pad", DPadTopLevelMode.ActionPad),
            new DPadTopLevelModeItem("Translate", DPadTopLevelMode.Translate),
            new DPadTopLevelModeItem("No Action", DPadTopLevelMode.NoAction),
        };
        private readonly List<DPadOutputItem> outputDPadItems = new List<DPadOutputItem>
        {
            new DPadOutputItem("Unbound", DPadActionCodes.Empty),
            new DPadOutputItem("X360 D-Pad", DPadActionCodes.DPad1),
            new DPadOutputItem("D-Pad 2", DPadActionCodes.DPad2),
        };

        private bool suppressPadModeChange;
        private bool suppressTopLevelModeChange;
        private int selectedPadModeIndex;
        private int selectedTopLevelModeIndex;

        public event PropertyChangedEventHandler PropertyChanged;

        public ProfileEditorTestViewModel Owner => owner;
        public DPadCounterMovementViewModel CounterMovement { get; }
        public ObservableCollection<DPadDirectionBindingItem> Directions => directions;
        public List<PadModeItem> PadModeItems => padModeItems;
        public List<DPadTopLevelModeItem> TopLevelModeItems => topLevelModeItems;
        public List<DPadOutputItem> OutputDPadItems => outputDPadItems;
        public bool HasDPadBindings => owner.HasDPadBindings;
        public bool ShowDPadEmptyState => !HasDPadBindings;

        public int SelectedTopLevelModeIndex
        {
            get => selectedTopLevelModeIndex;
            set
            {
                if (selectedTopLevelModeIndex == value) return;
                selectedTopLevelModeIndex = value;
                OnPropertyChanged(nameof(SelectedTopLevelModeIndex));

                if (suppressTopLevelModeChange || value < 0 || value >= topLevelModeItems.Count) return;
                owner.SetDPadTopLevelMode(topLevelModeItems[value].Mode);
                Refresh();
            }
        }

        public int SelectedPadModeIndex
        {
            get => selectedPadModeIndex;
            set
            {
                if (selectedPadModeIndex == value) return;
                selectedPadModeIndex = value;
                OnPropertyChanged(nameof(SelectedPadModeIndex));

                if (suppressPadModeChange || value < 0 || value >= padModeItems.Count) return;
                owner.SetDPadMode(padModeItems[value].DPadMode);
                RefreshBehaviourState();
            }
        }

        public bool IsActionPad => owner.GetCurrentDPadMapAction() is DPadAction;
        public bool IsTranslate => owner.GetCurrentDPadMapAction() is DPadTranslate;
        public bool IsNoAction => owner.GetCurrentDPadMapAction() is DPadNoAction;

        public string ModeHelperText
        {
            get
            {
                return owner.GetCurrentDPadMapAction() switch
                {
                    DPadAction => "Bind each D-Pad direction to actions.",
                    DPadTranslate => "Translate D-Pad input using the existing DS4MapperTest translate settings.",
                    DPadNoAction => "Disable D-Pad action output for this profile set/layer.",
                    _ => "Select how this D-Pad input should behave.",
                };
            }
        }

        public string TranslateName
        {
            get => owner.GetCurrentDPadMapAction() is DPadTranslate action ? action.Name : "";
            set => owner.SetDPadTranslateName(value);
        }

        public DPadActionCodes TranslateOutputDPad
        {
            get => owner.GetCurrentDPadMapAction() is DPadTranslate action
                ? action.OutputAction.DpadCode
                : DPadActionCodes.Empty;
            set => owner.SetDPadTranslateOutputDPad(value);
        }

        public DPadKeybindsViewModel(ProfileEditorTestViewModel owner)
        {
            this.owner = owner;
            CounterMovement = new DPadCounterMovementViewModel(owner);

            directions.Add(new DPadDirectionBindingItem(this, DPadDirectionKind.Up, "D-Pad Up"));
            directions.Add(new DPadDirectionBindingItem(this, DPadDirectionKind.Down, "D-Pad Down"));
            directions.Add(new DPadDirectionBindingItem(this, DPadDirectionKind.Left, "D-Pad Left"));
            directions.Add(new DPadDirectionBindingItem(this, DPadDirectionKind.Right, "D-Pad Right"));

            Refresh();
        }

        public void Refresh()
        {
            DPadMapAction current = owner.GetCurrentDPadMapAction();
            DPadTopLevelMode topLevelMode = current switch
            {
                DPadAction => DPadTopLevelMode.ActionPad,
                DPadTranslate => DPadTopLevelMode.Translate,
                DPadNoAction => DPadTopLevelMode.NoAction,
                _ => DPadTopLevelMode.NoAction,
            };
            int topLevelIndex = topLevelModeItems.FindIndex(item => item.Mode == topLevelMode);

            suppressTopLevelModeChange = true;
            SelectedTopLevelModeIndex = topLevelIndex >= 0 ? topLevelIndex : 0;
            suppressTopLevelModeChange = false;

            DPadAction.DPadMode mode = current is DPadAction dpadAction
                ? dpadAction.CurrentMode
                : DPadAction.DPadMode.Standard;

            int index = padModeItems.FindIndex(item => item.DPadMode == mode);

            suppressPadModeChange = true;
            SelectedPadModeIndex = index >= 0 ? index : 0;
            suppressPadModeChange = false;

            foreach (DPadDirectionBindingItem item in directions)
            {
                item.RefreshFunctions();
            }

            CounterMovement.Refresh();
            RefreshBehaviourState();
        }

        private void RefreshBehaviourState()
        {
            OnPropertyChanged(nameof(HasDPadBindings));
            OnPropertyChanged(nameof(ShowDPadEmptyState));
            OnPropertyChanged(nameof(IsActionPad));
            OnPropertyChanged(nameof(IsTranslate));
            OnPropertyChanged(nameof(IsNoAction));
            OnPropertyChanged(nameof(ModeHelperText));
            OnPropertyChanged(nameof(TranslateName));
            OnPropertyChanged(nameof(TranslateOutputDPad));
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public class DPadDirectionBindingItem : INotifyPropertyChanged
    {
        private readonly DPadKeybindsViewModel owner;
        private readonly ObservableCollection<DPadDirectionFuncItem> functionItems =
            new ObservableCollection<DPadDirectionFuncItem>();

        public event PropertyChangedEventHandler PropertyChanged;

        public DPadKeybindsViewModel Owner => owner;
        public ProfileEditorTestViewModel ProfileVm => owner.Owner;
        public DPadDirectionKind Kind { get; }
        public string DisplayName { get; }
        public ObservableCollection<DPadDirectionFuncItem> FunctionItems => functionItems;

        // This direction's own JoypadActionCodes identity, used to mirror a Sim Press pairing
        // onto whichever button is picked as its trigger (and back).
        internal JoypadActionCodes OwnTriggerCode => Kind switch
        {
            DPadDirectionKind.Up => JoypadActionCodes.BtnDPadUp,
            DPadDirectionKind.Down => JoypadActionCodes.BtnDPadDown,
            DPadDirectionKind.Left => JoypadActionCodes.BtnDPadLeft,
            DPadDirectionKind.Right => JoypadActionCodes.BtnDPadRight,
            _ => JoypadActionCodes.Empty,
        };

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

        public DPadDirectionBindingItem(DPadKeybindsViewModel owner, DPadDirectionKind kind, string displayName)
        {
            this.owner = owner;
            Kind = kind;
            DisplayName = displayName;

            RefreshFunctions();
        }

        public ButtonAction CurrentButtonAction()
        {
            return ProfileVm.PeekDPadDirectionAction(Kind);
        }

        public string TranslatedOutputDisplay()
        {
            return ProfileVm.GetDPadTranslatedDirectionDisplay(Kind);
        }


        public void RefreshFunctions()
        {
            functionItems.Clear();

            ButtonAction buttonAction = CurrentButtonAction();
            functionItems.Add(new DPadDirectionFuncItem(this, FaceBindingFuncKind.Regular));

            if (buttonAction != null)
            {
                foreach (ActionFunc func in buttonAction.ActionFuncs)
                {
                    switch (func)
                    {
                        case HoldPressFunc:
                            functionItems.Add(new DPadDirectionFuncItem(this, FaceBindingFuncKind.Hold));
                            break;
                        case DoublePressFunc:
                            functionItems.Add(new DPadDirectionFuncItem(this, FaceBindingFuncKind.Double));
                            break;
                        case DistanceFunc:
                            functionItems.Add(new DPadDirectionFuncItem(this, FaceBindingFuncKind.Distance));
                            break;
                        case ChordedPressFunc:
                            functionItems.Add(new DPadDirectionFuncItem(this, FaceBindingFuncKind.Chorded));
                            break;
                        case SimultaneousPressFunc:
                            functionItems.Add(new DPadDirectionFuncItem(this, FaceBindingFuncKind.SimultaneousPress));
                            break;
                        case StartPressFunc:
                            functionItems.Add(new DPadDirectionFuncItem(this, FaceBindingFuncKind.Start));
                            break;
                        case ReleaseOnlyFunc:
                            functionItems.Add(new DPadDirectionFuncItem(this, FaceBindingFuncKind.ReleaseOnly));
                            break;
                        case ReleaseFunc:
                            functionItems.Add(new DPadDirectionFuncItem(this, FaceBindingFuncKind.Release));
                            break;
                    }
                }
            }

            RaiseAvailabilityChanged();
        }

        public DPadDirectionFuncItem AddExtraBinding(FaceBindingFuncKind kind)
        {
            if (kind == FaceBindingFuncKind.Regular || HasKind(kind)) return null;

            ButtonAction buttonAction = ProfileVm.EnsureEditableDPadDirectionAction(Kind);
            ActionFunc func = CreateFunc(kind);
            if (func == null) return null;

            ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
            {
                buttonAction.Release(ProfileVm.DeviceMapper, ignoreReleaseActions: true);
                buttonAction.ActionFuncs.Add(func);
                MarkFunctionsChanged(buttonAction);
            });

            owner.Refresh();
            return functionItems.FirstOrDefault(item => item.Kind == kind);
        }

        public void RemoveBinding(DPadDirectionFuncItem item)
        {
            if (item == null || item.Kind == FaceBindingFuncKind.Regular || item.Func == null) return;

            ButtonAction buttonAction = ProfileVm.EnsureEditableDPadDirectionAction(Kind);
            int index = buttonAction.ActionFuncs.IndexOf(item.Func);
            if (index < 0) return;

            JoypadActionCodes simultaneousPressTrigger = item.Func is SimultaneousPressFunc simultaneousPressFunc ?
                simultaneousPressFunc.TriggerButton : JoypadActionCodes.Empty;

            ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
            {
                buttonAction.Release(ProfileVm.DeviceMapper, ignoreReleaseActions: true);
                buttonAction.ActionFuncs.RemoveAt(index);
                MarkFunctionsChanged(buttonAction);
            });

            owner.Refresh();

            if (simultaneousPressTrigger != JoypadActionCodes.Empty)
            {
                ProfileVm.RemoveSimultaneousPressMirror(OwnTriggerCode, simultaneousPressTrigger);
            }
        }

        public EditFaceBindingContext PrepareEdit(DPadDirectionFuncItem item)
        {
            if (item == null) return null;

            ButtonAction buttonAction = ProfileVm.EnsureEditableDPadDirectionAction(Kind);
            ActionFunc func = item.Func;

            if (func == null)
            {
                func = CreateFunc(item.Kind);
                ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    buttonAction.Release(ProfileVm.DeviceMapper, ignoreReleaseActions: true);
                    buttonAction.ActionFuncs.Add(func);
                    MarkFunctionsChanged(buttonAction);
                });

                RefreshFunctions();
                item = functionItems.FirstOrDefault(temp => temp.Kind == item.Kind);
            }

            return new EditFaceBindingContext(ProfileVm.DeviceMapper, buttonAction, item?.Func ?? func);
        }

        public void RefreshAfterEdit()
        {
            owner.Refresh();
        }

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
            return CurrentButtonAction() is ButtonAction buttonAction &&
                buttonAction.ActionFuncs.OfType<TFunc>().Any();
        }

        private static ActionFunc CreateFunc(FaceBindingFuncKind kind)
        {
            OutputActionData emptyOutput =
                new OutputActionData(OutputActionData.ActionType.Empty, 0);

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

        internal static void MarkFunctionsChanged(ButtonAction action)
        {
            if (action == null) return;
            if (!action.ChangedProperties.Contains(ButtonAction.PropertyKeyStrings.FUNCTIONS))
            {
                action.ChangedProperties.Add(ButtonAction.PropertyKeyStrings.FUNCTIONS);
            }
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

    public class DPadDirectionFuncItem : INotifyPropertyChanged, IQuickBindTarget,
        IActionOutputListOwner
    {
        private readonly DPadDirectionBindingItem owner;
        private readonly ObservableCollection<ActionOutputItem> outputItems =
            new ObservableCollection<ActionOutputItem>();

        public event PropertyChangedEventHandler PropertyChanged;

        public DPadDirectionBindingItem Owner => owner;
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
                if (Func == null && Kind == FaceBindingFuncKind.Regular)
                {
                    string translatedResult = owner.TranslatedOutputDisplay();
                    if (!string.IsNullOrWhiteSpace(translatedResult))
                    {
                        return translatedResult;
                    }
                }


                string result = Func?.DescribeOutputActions(owner.ProfileVm.DeviceMapper);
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

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    ActionFunc target = FindFunc(editable, Kind);
                    if (target == null) return;

                    target.toggleEnabled = value;
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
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

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    if (FindFunc(editable, Kind) is HoldPressFunc target) target.InstantTap = value;
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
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

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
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
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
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

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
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
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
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

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    if (FindFunc(editable, Kind) is NormalPressFunc normalPress)
                    {
                        normalPress.FireDelayMs = value;
                    }
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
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

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    if (FindFunc(editable, Kind) is HoldPressFunc holdPress)
                    {
                        holdPress.DurationMs = value;
                    }
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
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

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    if (FindFunc(editable, Kind) is DoublePressFunc doublePress)
                    {
                        doublePress.DurationMs = value;
                    }
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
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

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    if (FindFunc(editable, Kind) is DoublePressFunc doublePress)
                    {
                        doublePress.FirstPressLimitMs = Math.Max(0, value);
                    }
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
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

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    if (FindFunc(editable, Kind) is ReleaseFunc releaseFunc)
                    {
                        releaseFunc.DelayDurationMs = temp;
                    }
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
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

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    if (FindFunc(editable, Kind) is ReleaseFunc releaseFunc)
                    {
                        releaseFunc.MaxHoldTimeEnabled = value;
                    }
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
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

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    if (FindFunc(editable, Kind) is ReleaseFunc releaseFunc)
                    {
                        releaseFunc.MaxHoldTimeMs = temp;
                    }
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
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

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    if (FindFunc(editable, Kind) is DistanceFunc distanceFunc)
                    {
                        distanceFunc.Name = value;
                    }
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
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

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    if (FindFunc(editable, Kind) is DistanceFunc distanceFunc)
                    {
                        distanceFunc.distance = clampedValue;
                    }
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(DistanceValue));
            }
        }

        public List<ActionTriggerItem> ChordTriggerItems =>
            ChordedPressFuncUi.BuildTriggerItems(owner.ProfileVm.DeviceMapper);

        public JoypadActionCodes ChordTrigger
        {
            get => Func is ChordedPressFunc chordedPress ? chordedPress.TriggerButton : JoypadActionCodes.Empty;
            set
            {
                if (Func is not ChordedPressFunc || ChordTrigger == value) return;

                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    if (FindFunc(editable, Kind) is ChordedPressFunc chordedPress)
                    {
                        chordedPress.TriggerButton = value;
                    }
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(ChordTrigger));
            }
        }

        public List<ActionTriggerItem> SimultaneousPressTriggerItems =>
            ChordedPressFuncUi.BuildTriggerItems(owner.ProfileVm.DeviceMapper);

        public JoypadActionCodes SimultaneousPressTrigger
        {
            get => Func is SimultaneousPressFunc simultaneousPress ? simultaneousPress.TriggerButton : JoypadActionCodes.Empty;
            set
            {
                if (Func is not SimultaneousPressFunc currentSimultaneousPress || currentSimultaneousPress.TriggerButton == value) return;

                JoypadActionCodes oldTrigger = currentSimultaneousPress.TriggerButton;
                SimultaneousPressFunc editedFunc = null;
                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    if (FindFunc(editable, Kind) is SimultaneousPressFunc simultaneousPress)
                    {
                        simultaneousPress.TriggerButton = value;
                        editedFunc = simultaneousPress;
                    }
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(SimultaneousPressTrigger));

                if (oldTrigger != JoypadActionCodes.Empty && oldTrigger != value)
                {
                    owner.ProfileVm.RemoveSimultaneousPressMirror(owner.OwnTriggerCode, oldTrigger);
                }

                if (value != JoypadActionCodes.Empty && editedFunc != null)
                {
                    owner.ProfileVm.ApplySimultaneousPressMirror(owner.OwnTriggerCode, editedFunc);
                }
            }
        }

        public int SimultaneousPressTimeMs
        {
            get => Func is SimultaneousPressFunc simultaneousPress ? simultaneousPress.SimultaneousPressTimeMs : SimultaneousPressFunc.DEFAULT_SIM_PRESS_MS;
            set
            {
                if (Func is not SimultaneousPressFunc currentSimultaneousPress || currentSimultaneousPress.SimultaneousPressTimeMs == value) return;

                SimultaneousPressFunc editedFunc = null;
                owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
                {
                    ButtonAction editable = owner.ProfileVm.EnsureEditableDPadDirectionAction(owner.Kind);
                    if (FindFunc(editable, Kind) is SimultaneousPressFunc simultaneousPress)
                    {
                        simultaneousPress.SimultaneousPressTimeMs = value;
                        editedFunc = simultaneousPress;
                    }
                    DPadDirectionBindingItem.MarkFunctionsChanged(editable);
                });
                OnPropertyChanged(nameof(SimultaneousPressTimeMs));

                if (editedFunc != null && editedFunc.TriggerButton != JoypadActionCodes.Empty)
                {
                    owner.ProfileVm.ApplySimultaneousPressMirror(owner.OwnTriggerCode, editedFunc);
                }
            }
        }

        public DPadDirectionFuncItem(DPadDirectionBindingItem owner, FaceBindingFuncKind kind)
        {
            this.owner = owner;
            Kind = kind;
            RefreshOutputItems();
        }

        public void AddOutputAction()
        {
            EditFaceBindingContext ctx = owner.PrepareEdit(this);
            if (ctx?.Func == null || ctx.Action == null) return;

            owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
            {
                ctx.Action.Release(owner.ProfileVm.DeviceMapper, ignoreReleaseActions: true);
                ctx.Func.OutputActions.Add(new OutputActionData(OutputActionData.ActionType.Empty, 0));
                DPadDirectionBindingItem.MarkFunctionsChanged(ctx.Action);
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

            owner.ProfileVm.DeviceMapper.ProcessMappingChangeAction(() =>
            {
                ctx.Action.Release(owner.ProfileVm.DeviceMapper, ignoreReleaseActions: true);
                ctx.Func.OutputActions.RemoveAt(index);
                QuickBindActionApplier.DisableTurboIfUnbound(ctx.Func);
                DPadDirectionBindingItem.MarkFunctionsChanged(ctx.Action);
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
        Mapper IQuickBindTarget.Mapper => owner.ProfileVm.DeviceMapper;
        string IQuickBindTarget.RowLabel => owner.DisplayName;
        string IQuickBindTarget.SlotLabel => DisplayName;
        bool IQuickBindTarget.IsComplexBinding => !QuickBindActionApplier.IsSimpleFunc(Func);
        EditFaceBindingContext IQuickBindTarget.GetEditContext() => owner.PrepareEdit(this);
        void IQuickBindTarget.NotifyBindingChanged() => owner.RefreshAfterEdit();

        Mapper IActionOutputListOwner.Mapper => owner.ProfileVm.DeviceMapper;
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

    public class DPadTopLevelModeItem
    {
        public string DisplayName { get; }
        public DPadTopLevelMode Mode { get; }

        public DPadTopLevelModeItem(string displayName, DPadTopLevelMode mode)
        {
            DisplayName = displayName;
            Mode = mode;
        }
    }

    public class DPadOutputItem
    {
        public string DisplayName { get; }
        public DPadActionCodes Code { get; }

        public DPadOutputItem(string displayName, DPadActionCodes code)
        {
            DisplayName = displayName;
            Code = code;
        }
    }
}

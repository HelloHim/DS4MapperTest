using System;
using System.Collections.Generic;
using System.ComponentModel;
using DS4MapperTest.DPadActions;
using DS4MapperTest.StickActions;
using DS4MapperTest.TouchpadActions;
using DS4MapperTest.ViewModels.Common;
using Keys = DS4MapperTest.DPadActions.DPadAction.PropertyKeyStrings;

namespace DS4MapperTest.ViewModels
{
    /// <summary>
    /// The Counter Movement Release Press settings of the D-Pad Action Pad. Property names
    /// match the stick view model so both use CounterMovementReleasePressControl.
    /// </summary>
    public class DPadCounterMovementViewModel : INotifyPropertyChanged
    {
        private static readonly string[] settingKeys =
        {
            Keys.COUNTER_MOVEMENT_ENABLED,
            Keys.COUNTER_MOVEMENT_USE_ARROW_KEYS,
            Keys.COUNTER_MOVEMENT_PRESS_LENGTH_PRESET,
            Keys.COUNTER_MOVEMENT_PRESS_LENGTH_MODE,
            Keys.COUNTER_MOVEMENT_PRESS_LENGTH_FIXED_MS,
            Keys.COUNTER_MOVEMENT_PRESS_LENGTH_VARIANCE_PERCENT,
            Keys.COUNTER_MOVEMENT_PRESS_LENGTH_MIN_MS,
            Keys.COUNTER_MOVEMENT_PRESS_LENGTH_MAX_MS,
            Keys.COUNTER_MOVEMENT_START_DELAY_MODE,
            Keys.COUNTER_MOVEMENT_START_DELAY_FIXED_MS,
            Keys.COUNTER_MOVEMENT_START_DELAY_VARIANCE_PERCENT,
            Keys.COUNTER_MOVEMENT_START_DELAY_MIN_MS,
            Keys.COUNTER_MOVEMENT_START_DELAY_MAX_MS,
            Keys.COUNTER_MOVEMENT_MIN_HOLD_MS,
        };

        private readonly ProfileEditorTestViewModel owner;

        public event PropertyChangedEventHandler PropertyChanged;

        public DPadCounterMovementViewModel(ProfileEditorTestViewModel owner)
        {
            this.owner = owner;
        }

        private DPadAction Action => owner.GetCurrentDPadMapAction() as DPadAction;

        // Defaults shown while the D-Pad is not an Action Pad.
        private readonly TouchpadCounterMovementReleasePress fallback = new TouchpadCounterMovementReleasePress();
        private TouchpadCounterMovementReleasePress Settings => Action?.CounterMovementReleasePress ?? fallback;

        // A D-Pad is digital, so there is no stick deflection to require.
        public bool ShowStickDeflectionSetting => false;

        public void Refresh() =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

        private void Change(Action<DPadAction> change)
        {
            DPadAction action = owner.EnsureActionPadAction();
            if (action == null) return;

            owner.DeviceMapper.ProcessMappingChangeAction(() =>
            {
                action.Release(owner.DeviceMapper, ignoreReleaseActions: true);
                change(action);
                foreach (string key in settingKeys)
                {
                    action.ChangedProperties.Add(key);
                    action.RaiseNotifyPropertyChange(owner.DeviceMapper, key);
                }
            });

            Refresh();
        }

        private void ChangeSettings(Action<TouchpadCounterMovementReleasePress> change) =>
            Change(action => change(action.CounterMovementReleasePress));

        public bool CounterMovementReleasePressEnabled
        {
            get => Settings.Enabled;
            set
            {
                if (Settings.Enabled == value) return;
                ChangeSettings(settings =>
                {
                    settings.Enabled = value;
                    // Enabling starts from the same CS2 range preset as the sticks.
                    if (value)
                    {
                        settings.CounterPressLengthMode = CounterPressLengthMode.MinimumAndMaximum;
                        settings.ApplyCs2Preset();
                    }
                });
            }
        }

        public bool UseArrowKeysForCounterMovementPresses
        {
            get => Action?.UseArrowKeysForCounterMovementPresses ?? false;
            set
            {
                if (UseArrowKeysForCounterMovementPresses == value) return;
                Change(action => action.UseArrowKeysForCounterMovementPresses = value);
            }
        }

        public List<EnumChoiceSelection<CounterPressLengthMode>> PressLengthModeItems { get; } =
            new List<EnumChoiceSelection<CounterPressLengthMode>>()
            {
                new EnumChoiceSelection<CounterPressLengthMode>("Fixed", CounterPressLengthMode.Fixed),
                new EnumChoiceSelection<CounterPressLengthMode>("Time Variance (%)", CounterPressLengthMode.WaitVariancePercentage),
                new EnumChoiceSelection<CounterPressLengthMode>("Time Variance (Range)", CounterPressLengthMode.MinimumAndMaximum),
            };

        public CounterPressLengthMode CounterPressLengthMode
        {
            get => Settings.CounterPressLengthMode;
            set
            {
                if (Settings.CounterPressLengthMode == value) return;
                ChangeSettings(settings => settings.CounterPressLengthMode = value);
            }
        }

        public string CounterPressLengthModeDescription => CounterPressLengthMode switch
        {
            CounterPressLengthMode.Fixed => "Uses the same total duration for every qualifying release.",
            CounterPressLengthMode.WaitVariancePercentage => "Varies the total duration below and above the fixed value by the selected percentage.",
            _ => "Selects a total duration at random from the specified inclusive range.",
        };

        public bool ShowFixedModeFields => CounterPressLengthMode == CounterPressLengthMode.Fixed;
        public bool ShowWaitVariancePercentageModeFields => CounterPressLengthMode == CounterPressLengthMode.WaitVariancePercentage;
        public bool ShowMinimumAndMaximumModeFields => CounterPressLengthMode == CounterPressLengthMode.MinimumAndMaximum;

        public List<EnumChoiceSelection<CounterMovementPressLengthPreset>> PressLengthPresetItems { get; } =
            new List<EnumChoiceSelection<CounterMovementPressLengthPreset>>()
            {
                new EnumChoiceSelection<CounterMovementPressLengthPreset>("Custom", CounterMovementPressLengthPreset.Custom),
                new EnumChoiceSelection<CounterMovementPressLengthPreset>("CS2", CounterMovementPressLengthPreset.CS2),
            };

        public CounterMovementPressLengthPreset PressLengthPreset
        {
            get => Settings.EffectivePressLengthPreset;
            set
            {
                if (Settings.EffectivePressLengthPreset == value) return;
                ChangeSettings(settings =>
                {
                    if (value == CounterMovementPressLengthPreset.CS2) settings.ApplyCs2Preset();
                    else settings.PressLengthPreset = CounterMovementPressLengthPreset.Custom;
                });
            }
        }

        // Editing a duration by hand always drops the preset to Custom.
        private void ChangePressLength(Action<TouchpadCounterMovementReleasePress> change) =>
            ChangeSettings(settings =>
            {
                change(settings);
                settings.PressLengthPreset = CounterMovementPressLengthPreset.Custom;
            });

        public int CounterPressLengthMs
        {
            get => Settings.CounterPressLengthMs;
            set
            {
                if (Settings.CounterPressLengthMs == value) return;
                ChangePressLength(s => s.ApplyFixedAndPercentage(value, s.CounterPressLengthVariancePercent));
            }
        }

        public int CounterPressLengthVariancePercent
        {
            get => Settings.CounterPressLengthVariancePercent;
            set
            {
                if (Settings.CounterPressLengthVariancePercent == value) return;
                ChangePressLength(s => s.ApplyFixedAndPercentage(s.CounterPressLengthMs, value));
            }
        }

        public int CounterPressLengthMinimumMs
        {
            get => Settings.CounterPressLengthMinimumMs;
            set
            {
                if (Settings.CounterPressLengthMinimumMs == value) return;
                ChangePressLength(s => s.ApplyMinimumAndMaximum(value, s.CounterPressLengthMaximumMs));
            }
        }

        public int CounterPressLengthMaximumMs
        {
            get => Settings.CounterPressLengthMaximumMs;
            set
            {
                if (Settings.CounterPressLengthMaximumMs == value) return;
                ChangePressLength(s => s.ApplyMinimumAndMaximum(s.CounterPressLengthMinimumMs, value));
            }
        }

        public List<EnumChoiceSelection<CounterPressStartDelayMode>> StartDelayModeItems { get; } =
            new List<EnumChoiceSelection<CounterPressStartDelayMode>>()
            {
                new EnumChoiceSelection<CounterPressStartDelayMode>("Fixed", CounterPressStartDelayMode.Fixed),
                new EnumChoiceSelection<CounterPressStartDelayMode>("Time Variance (%)", CounterPressStartDelayMode.WaitVariancePercentage),
                new EnumChoiceSelection<CounterPressStartDelayMode>("Time Variance (Range)", CounterPressStartDelayMode.MinimumAndMaximum),
            };

        public CounterPressStartDelayMode CounterPressStartDelayMode
        {
            get => Settings.CounterPressStartDelayMode;
            set
            {
                if (Settings.CounterPressStartDelayMode == value) return;
                ChangeSettings(settings => settings.CounterPressStartDelayMode = value);
            }
        }

        public string CounterPressStartDelayModeDescription => CounterPressStartDelayMode switch
        {
            CounterPressStartDelayMode.Fixed => "Uses the same neutral delay before every generated opposite press.",
            CounterPressStartDelayMode.WaitVariancePercentage => "Varies the neutral delay below and above the fixed value by the selected percentage.",
            _ => "Selects a neutral delay at random from the specified inclusive range.",
        };

        public bool ShowStartDelayFixedModeFields => CounterPressStartDelayMode == CounterPressStartDelayMode.Fixed;
        public bool ShowStartDelayWaitVariancePercentageModeFields => CounterPressStartDelayMode == CounterPressStartDelayMode.WaitVariancePercentage;
        public bool ShowStartDelayMinimumAndMaximumModeFields => CounterPressStartDelayMode == CounterPressStartDelayMode.MinimumAndMaximum;

        public int CounterPressStartDelayMs
        {
            get => Settings.CounterPressStartDelayMs;
            set
            {
                if (Settings.CounterPressStartDelayMs == value) return;
                ChangeSettings(s =>
                {
                    s.ApplyStartDelayFixedAndPercentage(value, s.CounterPressStartDelayVariancePercent);
                    s.NormalizeRanges();
                });
            }
        }

        public int CounterPressStartDelayVariancePercent
        {
            get => Settings.CounterPressStartDelayVariancePercent;
            set
            {
                if (Settings.CounterPressStartDelayVariancePercent == value) return;
                ChangeSettings(s =>
                {
                    s.ApplyStartDelayFixedAndPercentage(s.CounterPressStartDelayMs, value);
                    s.NormalizeRanges();
                });
            }
        }

        public int CounterPressStartDelayMinimumMs
        {
            get => Settings.CounterPressStartDelayMinimumMs;
            set
            {
                if (Settings.CounterPressStartDelayMinimumMs == value) return;
                ChangeSettings(s => s.ApplyStartDelayMinimumAndMaximum(value, s.CounterPressStartDelayMaximumMs));
            }
        }

        public int CounterPressStartDelayMaximumMs
        {
            get => Settings.CounterPressStartDelayMaximumMs;
            set
            {
                if (Settings.CounterPressStartDelayMaximumMs == value) return;
                ChangeSettings(s => s.ApplyStartDelayMinimumAndMaximum(s.CounterPressStartDelayMinimumMs, value));
            }
        }

        public int CounterMovementMinimumHoldMs
        {
            get => Settings.MinimumHoldMs;
            set
            {
                if (Settings.MinimumHoldMs == value) return;
                ChangeSettings(settings => settings.MinimumHoldMs = value);
            }
        }
    }
}

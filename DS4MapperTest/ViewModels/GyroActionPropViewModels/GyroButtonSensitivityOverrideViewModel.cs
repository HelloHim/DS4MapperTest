using DS4MapperTest.Common;
using DS4MapperTest.GyroActions;
using DS4MapperTest.MapperUtil;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace DS4MapperTest.ViewModels.GyroActionPropViewModels
{
    // Backs the "Button Sensitivity Override" card. Until one of its values is edited the
    // override mirrors the base sensitivity settings; the first edit snapshots the base
    // values (so every other field still matches) and from then on the override is
    // independent until Revert is pressed.
    public class GyroButtonSensitivityOverrideViewModel : INotifyPropertyChanged
    {
        private const double EPSILON = 1e-9;

        private static readonly string[] valuePropertyNames =
        {
            nameof(IsCustomised), nameof(StatusText),
            nameof(AccelCurveChoice), nameof(SelectedTabIndex), nameof(StaticSensUsed), nameof(AccelCurveUsed),
            nameof(UsesMaxThreshold), nameof(PowerCurveUsed), nameof(NaturalCurveUsed),
            nameof(Sensitivity), nameof(VerticalSensitivity), nameof(VerticalScaleMultiplier),
            nameof(MinAccelXSens), nameof(MaxAccelXSens), nameof(MinAccelYSens), nameof(MaxAccelYSens),
            nameof(MinGyroThreshold), nameof(MaxGyroThreshold),
            nameof(PowerCurveVRef), nameof(PowerCurveExponent), nameof(NaturalVHalf),
        };

        private readonly GyroMouseActionPropViewModel owner;
        private readonly List<GyroTriggerButtonItem> buttonItems = new List<GyroTriggerButtonItem>();

        public event PropertyChangedEventHandler PropertyChanged;

        public GyroButtonSensitivityOverrideViewModel(GyroMouseActionPropViewModel owner)
        {
            this.owner = owner;

            foreach (ActionTriggerItem item in owner.Mapper.ActionTriggerItems)
            {
                if (item.Code == JoypadActionCodes.AlwaysOn) continue;
                buttonItems.Add(new GyroTriggerButtonItem(item.DisplayName, item.Code));
            }

            foreach (JoypadActionCodes code in Settings.triggerButtons ?? Array.Empty<JoypadActionCodes>())
            {
                GyroTriggerButtonItem match = buttonItems.Find((item) => item.Code == code);
                if (match != null) match.Enabled = true;
            }

            buttonItems.ForEach((item) => item.EnabledChanged += ButtonItem_EnabledChanged);

            if (!string.IsNullOrWhiteSpace(owner.BaseAction?.MappingId) &&
                verticalScaleModeByMappingId.TryGetValue(owner.BaseAction.MappingId, out bool savedMode))
            {
                verticalScaleIsAbsoluteMode = savedMode;
            }

            RevertCommand = new BasicActionCommand((parameter) => Revert());

            // The base settings can change underneath us. While the override mirrors them the
            // displayed values have to follow.
            owner.ActionPropertyChanged += (sender, e) =>
            {
                if (!Settings.customised) RaiseValuePropertiesChanged();
            };
        }

        private GyroMouse Action => owner.Action;
        private ref ButtonSensitivityOverrideSettings Settings =>
            ref Action.mouseParams.buttonSensitivityOverride;
        private GyroSensitivityValues Current => Settings.Resolve(Action.mouseParams);

        public BasicActionCommand RevertCommand { get; }

        public bool Enabled
        {
            get => Settings.enabled;
            set
            {
                if (Settings.enabled == value) return;
                Settings.enabled = value;
                Commit(nameof(Enabled));
            }
        }

        public List<GyroTriggerButtonItem> ButtonItems => buttonItems;

        public bool AnyButtonSelected
        {
            get => !Settings.andCond;
            set { if (value) SetAndCond(false); }
        }

        public bool AllButtonsSelected
        {
            get => Settings.andCond;
            set { if (value) SetAndCond(true); }
        }

        public bool NoButtonsSelected => !Settings.HasButtons;

        // Several buttons choose whether any or all of them has to be held.
        public bool HasSeveralButtons => Settings.triggerButtons != null && Settings.triggerButtons.Length > 1;

        public bool IsCustomised => Settings.customised;

        public string StatusText => Settings.customised
            ? "Customised. These values no longer follow the base sensitivity settings."
            : "Matching the base sensitivity settings. Edit any value to customise.";

        private readonly List<AccelCurveChoiceItem> accelCurveChoiceItems = new List<AccelCurveChoiceItem>()
        {
            new AccelCurveChoiceItem("None", GyroMouseAccelCurveChoice.None),
            new AccelCurveChoiceItem("Linear", GyroMouseAccelCurveChoice.Linear),
            new AccelCurveChoiceItem("Quadratic", GyroMouseAccelCurveChoice.Quadratic),
            new AccelCurveChoiceItem("Cubic", GyroMouseAccelCurveChoice.Cubic),
            new AccelCurveChoiceItem("Power", GyroMouseAccelCurveChoice.Power),
            new AccelCurveChoiceItem("Natural", GyroMouseAccelCurveChoice.Natural),
        };
        public List<AccelCurveChoiceItem> AccelCurveChoiceItems => accelCurveChoiceItems;

        public GyroMouseAccelCurveChoice AccelCurveChoice
        {
            get => Current.accelCurve;
            set
            {
                if (!owner.ModelReady || Current.accelCurve == value) return;
                Settings.Customise(Action.mouseParams);
                Settings.values.accelCurve = value;
                Commit();
            }
        }

        // 0 = Static Sensitivity tab, 1 = Acceleration Curve tab. Picking a tab picks the
        // matching mode, as the base sensitivity tabs do: static is an unbound curve, and
        // the curve tab starts from Linear.
        public int SelectedTabIndex
        {
            get => Current.accelCurve == GyroMouseAccelCurveChoice.None ? 0 : 1;
            set
            {
                if (value == 0)
                {
                    AccelCurveChoice = GyroMouseAccelCurveChoice.None;
                }
                else if (value == 1 && Current.accelCurve == GyroMouseAccelCurveChoice.None)
                {
                    AccelCurveChoice = GyroMouseAccelCurveChoice.Linear;
                }
            }
        }

        public bool StaticSensUsed => Current.accelCurve == GyroMouseAccelCurveChoice.None;
        public bool AccelCurveUsed => Current.accelCurve != GyroMouseAccelCurveChoice.None;
        public bool PowerCurveUsed => Current.accelCurve == GyroMouseAccelCurveChoice.Power;
        public bool NaturalCurveUsed => Current.accelCurve == GyroMouseAccelCurveChoice.Natural;
        public bool UsesMaxThreshold => Current.accelCurve is GyroMouseAccelCurveChoice.Linear
            or GyroMouseAccelCurveChoice.Quadratic or GyroMouseAccelCurveChoice.Cubic;

        public double Sensitivity
        {
            get => Current.sensitivity;
            set
            {
                double clamped = Math.Clamp(value, 0.0, 100.0);
                if (!BeginEdit(Current.sensitivity, clamped)) return;

                // In multiplier mode the vertical value keeps its ratio to the horizontal one.
                double verticalMultiplier = VerticalScaleMultiplier;
                Settings.values.sensitivity = clamped;
                if (VerticalScaleIsMultiplierMode)
                {
                    double vertical = Math.Clamp(clamped * verticalMultiplier, 0.0, 100.0);
                    Settings.values.verticalSensitivity = vertical;
                    Settings.values.minAccelYSens = vertical;
                    Settings.values.maxAccelYSens = vertical;
                }
                // Static mode is an unbound curve, so keep the curve bounds in step. That way
                // switching to a curve starts from the static value, as the base settings do.
                Settings.values.minAccelXSens = clamped;
                Settings.values.maxAccelXSens = clamped;
                Commit();
            }
        }

        public double VerticalSensitivity
        {
            get => Current.verticalSensitivity;
            set
            {
                double clamped = Math.Clamp(value, 0.0, 100.0);
                if (!BeginEdit(Current.verticalSensitivity, clamped)) return;
                Settings.values.verticalSensitivity = clamped;
                Settings.values.minAccelYSens = clamped;
                Settings.values.maxAccelYSens = clamped;
                Commit();
            }
        }

        // Vertical sensitivity is edited either as an absolute value or as a multiplier of
        // the horizontal sensitivity, exactly like the base sensitivity settings. The
        // chosen mode is remembered per mapping for the session.
        private static readonly Dictionary<string, bool> verticalScaleModeByMappingId =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private bool verticalScaleIsAbsoluteMode = true;

        public bool VerticalScaleIsAbsoluteMode
        {
            get => verticalScaleIsAbsoluteMode;
            set { if (value) SetVerticalScaleMode(true); }
        }

        public bool VerticalScaleIsMultiplierMode
        {
            get => !verticalScaleIsAbsoluteMode;
            set { if (value) SetVerticalScaleMode(false); }
        }

        private void SetVerticalScaleMode(bool absolute)
        {
            if (verticalScaleIsAbsoluteMode == absolute) return;
            verticalScaleIsAbsoluteMode = absolute;
            string mappingId = owner.BaseAction?.MappingId;
            if (!string.IsNullOrWhiteSpace(mappingId)) verticalScaleModeByMappingId[mappingId] = absolute;
            foreach (string name in new[] { nameof(VerticalScaleIsAbsoluteMode), nameof(VerticalScaleIsMultiplierMode) })
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }

        public double VerticalScaleMultiplier
        {
            get
            {
                GyroSensitivityValues values = Current;
                if (Math.Abs(values.sensitivity) < 1e-10) return values.verticalSensitivity;
                return Math.Round(values.verticalSensitivity / values.sensitivity, 4);
            }
            set
            {
                double sensitivity = Current.sensitivity;
                double absolute = Math.Abs(sensitivity) < 1e-10 ? value : value * sensitivity;
                double clamped = Math.Clamp(absolute, 0.0, 100.0);
                if (!BeginEdit(Current.verticalSensitivity, clamped)) return;
                Settings.values.verticalSensitivity = clamped;
                Settings.values.minAccelYSens = clamped;
                Settings.values.maxAccelYSens = clamped;
                Commit();
            }
        }

        public double MinAccelXSens
        {
            get => Current.minAccelXSens;
            set
            {
                double clamped = Math.Clamp(value, 0.0, 100.0);
                if (!BeginEdit(Current.minAccelXSens, clamped)) return;
                Settings.values.minAccelXSens = clamped;
                Commit();
            }
        }

        public double MaxAccelXSens
        {
            get => Current.maxAccelXSens;
            set
            {
                double clamped = Math.Clamp(value, 0.0, 100.0);
                if (!BeginEdit(Current.maxAccelXSens, clamped)) return;
                Settings.values.maxAccelXSens = clamped;
                Commit();
            }
        }

        public double MinAccelYSens
        {
            get => Current.minAccelYSens;
            set
            {
                double clamped = Math.Clamp(value, 0.0, 100.0);
                if (!BeginEdit(Current.minAccelYSens, clamped)) return;
                Settings.values.minAccelYSens = clamped;
                Commit();
            }
        }

        public double MaxAccelYSens
        {
            get => Current.maxAccelYSens;
            set
            {
                double clamped = Math.Clamp(value, 0.0, 100.0);
                if (!BeginEdit(Current.maxAccelYSens, clamped)) return;
                Settings.values.maxAccelYSens = clamped;
                Commit();
            }
        }

        public double MinGyroThreshold
        {
            get => Current.minGyroThreshold;
            set
            {
                double clamped = Math.Clamp(value, 0.0, 500.0);
                if (!BeginEdit(Current.minGyroThreshold, clamped)) return;
                Settings.values.minGyroThreshold = clamped;
                Commit();
            }
        }

        public double MaxGyroThreshold
        {
            get => Current.maxGyroThreshold;
            set
            {
                double clamped = Math.Clamp(value, 0.0, 500.0);
                if (!BeginEdit(Current.maxGyroThreshold, clamped)) return;
                Settings.values.maxGyroThreshold = clamped;
                Commit();
            }
        }

        public double PowerCurveVRef
        {
            get => Current.powerVRef;
            set
            {
                double clamped = Math.Clamp(value, 0.1, 500.0);
                if (!BeginEdit(Current.powerVRef, clamped)) return;
                Settings.values.powerVRef = clamped;
                Commit();
            }
        }

        public double PowerCurveExponent
        {
            get => Current.powerExponent;
            set
            {
                double clamped = Math.Clamp(value, 1.0, 500.0);
                if (!BeginEdit(Current.powerExponent, clamped)) return;
                Settings.values.powerExponent = clamped;
                Commit();
            }
        }

        public double NaturalVHalf
        {
            get => Current.naturalVHalf;
            set
            {
                double clamped = Math.Clamp(value, 1.0, 500.0);
                if (!BeginEdit(Current.naturalVHalf, clamped)) return;
                Settings.values.naturalVHalf = clamped;
                Commit();
            }
        }

        // Makes the override independent of the base before a value changes. Returns false
        // when nothing should change: the view model is still settling (numeric controls
        // write their coerced value back while loading) or the value is unchanged.
        private bool BeginEdit(double current, double next)
        {
            if (!owner.ModelReady || Math.Abs(current - next) < EPSILON) return false;
            Settings.Customise(Action.mouseParams);
            return true;
        }

        // Makes the override match the base settings again, and keep following them.
        public void Revert()
        {
            Settings.customised = false;
            Settings.values = default;
            Commit();
        }

        private void SetAndCond(bool andCond)
        {
            if (Settings.andCond == andCond) return;
            Settings.andCond = andCond;
            Commit(nameof(AnyButtonSelected), nameof(AllButtonsSelected));
        }

        private void ButtonItem_EnabledChanged(object sender, EventArgs e)
        {
            List<JoypadActionCodes> codes = (Settings.triggerButtons ?? Array.Empty<JoypadActionCodes>()).ToList();
            GyroTriggerButtonItem item = (GyroTriggerButtonItem)sender;
            if (item.Enabled)
            {
                if (!codes.Contains(item.Code)) codes.Add(item.Code);
            }
            else
            {
                codes.Remove(item.Code);
            }

            Settings.triggerButtons = codes.ToArray();
            Commit(nameof(NoButtonsSelected), nameof(HasSeveralButtons));
        }

        private void Commit(params string[] extraProperties)
        {
            owner.NotifyButtonSensitivityOverrideChanged();
            RaiseValuePropertiesChanged();
            foreach (string name in extraProperties)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }

        private void RaiseValuePropertiesChanged()
        {
            foreach (string name in valuePropertyNames)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }
    }
}

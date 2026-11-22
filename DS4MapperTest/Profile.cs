using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.Common;
using DS4MapperTest.GyroActions;
using static DS4MapperTest.Mapper;
using DS4MapperTest.DS4Library;

namespace DS4MapperTest
{
    public enum CalibMode
    {
        RwcMode,
        CountsMode,
    }

    public class Profile
    {
        protected List<ActionSet> actionSets = new List<ActionSet>(8);
        public List<ActionSet> ActionSets
        {
            get => actionSets; set => actionSets = value;
        }

        private ActionSet currentActionSet;
        public ActionSet CurrentActionSet { get => currentActionSet; }

        private ActionSet defaultActionSet;
        public ActionSet DefaultActionSet { get => defaultActionSet; }

        private int currentActionSetIndex = 0;
        public int CurrentActionSetIndex
        {
            get => currentActionSetIndex;
        }

        // When each activation button went down (Simultaneous Press pairing).
        private readonly MapperUtil.ButtonPressClock pressClock = new MapperUtil.ButtonPressClock();
        public MapperUtil.ButtonPressClock PressClock => pressClock;

        protected Dictionary<string, CycleButton> cycleBindings =
            new Dictionary<string, CycleButton>();
        public Dictionary<string, CycleButton> CycleBindings => cycleBindings;

        protected string name;
        public string Name { get => name; set => name = value; }

        protected string description;
        public string Description { get => description; set => description = value; }

        protected DateTime creationDate;
        public DateTime CreationDate { get => creationDate; set => creationDate = value; }

        protected string controllerType;
        public string ControllerType { get => controllerType; set => controllerType = value; }

        private EmulatedControllerSettings outputGamepadSettings = new EmulatedControllerSettings();
        public EmulatedControllerSettings OutputGamepadSettings
        {
            get => outputGamepadSettings;
            set => outputGamepadSettings = value;
        }

        private LightbarSettings lightbarSettings = new LightbarSettings();
        public LightbarSettings LightbarSettings
        {
            get => lightbarSettings;
            set => lightbarSettings = value;
        }

        // JoyShockMapper's COUNTER_OS_MOUSE_SPEED: divide the gyro and stick mouse motion by the OS pointer speed multiplier.
        // Off is IGNORE_OS_MOUSE_SPEED, JoyShockMapper's default.
        public bool CounterOsMouseSpeed { get; set; }

        // JoyShockMapper's LEFT_STICK_AXIS and RIGHT_STICK_AXIS (INVERTED turns the stick axis round, for every stick mode)
        // and CONTROLLER_ORIENTATION: applied to each stick poll before the stick actions see it (StickInputTransform).
        public bool LeftStickInvertX { get; set; }
        public bool LeftStickInvertY { get; set; }
        public bool RightStickInvertX { get; set; }
        public bool RightStickInvertY { get; set; }
        public StickActions.ControllerOrientationChoice ControllerOrientation { get; set; }

        // Default calibration matches the VALORANT preset at an In-Game
        // Sensitivity of 1.0, so a brand-new profile shows that preset selected
        // with no further setup needed (see GameCalibPreset.Valorant).
        private double calibRwc = GameCalibPreset.Valorant.RWC;
        public double CalibRwc
        {
            get => calibRwc;
            set
            {
                if (calibRwc == value) return;
                calibRwc = value;
                CalibRwcChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        public event EventHandler CalibRwcChanged;

        private double calibInGameSens = 1.0;
        public double CalibInGameSens
        {
            get => calibInGameSens;
            set
            {
                if (calibInGameSens == value) return;
                calibInGameSens = value;
                CalibInGameSensChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        public event EventHandler CalibInGameSensChanged;

        private double calibCounts = GameCalibPreset.Valorant.RWC * 360.0;
        public double CalibCounts
        {
            get => calibCounts;
            set
            {
                if (calibCounts == value) return;
                calibCounts = value;
                CalibCountsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        public event EventHandler CalibCountsChanged;

        private CalibMode calibMode = CalibMode.CountsMode;
        public CalibMode CalibMode
        {
            get => calibMode;
            set
            {
                if (calibMode == value) return;
                calibMode = value;
                CalibModeChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        public event EventHandler CalibModeChanged;

        private string calibPresetName = GameCalibPreset.Valorant.Name;
        public string CalibPresetName
        {
            get => calibPresetName;
            set
            {
                string next = GameCalibPreset.FindByName(value)?.Name ??
                    GameCalibPreset.Custom.Name;
                if (calibPresetName == next) return;
                calibPresetName = next;
                CalibPresetNameChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        public event EventHandler CalibPresetNameChanged;

        public bool dirty;
        public bool Dirty
        {
            get => dirty;
            set
            {
                dirty = value;
                DirtyChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        public event EventHandler DirtyChanged;

        public Profile()
        {
            // Add one empty ActionSet by default
            ActionSet actionSet = new ActionSet(0, "Set 1");
            actionSets.Add(actionSet);

            currentActionSet = actionSet;
            defaultActionSet = currentActionSet;
        }

        public void ResetAliases()
        {
            currentActionSet = null;
            currentActionSetIndex = 0;
            defaultActionSet = null;
            if (actionSets.Count > 0)
            {
                currentActionSet = actionSets[0];
                defaultActionSet = currentActionSet;

                foreach(ActionSet set in actionSets)
                {
                    set.ResetAliases();
                }
            }
        }

        public void SwitchSets(int index, Mapper mapper)
        {
            if (index >= 0 && index < actionSets.Count)
            {
                currentActionSet.ReleaseActions(mapper);
                currentActionSet = actionSets[index];
                currentActionSetIndex = index;
            }
        }
    }

    public class EmulatedControllerSettings
    {
        public enum OutputControllerTypeTest : ushort
        {
            Xbox360,
            //DS4,
        }

        // Default to making a virtual X360 controller after loading a profile
        [JsonIgnore]
        public bool enabled = true;
        [JsonIgnore]
        public OutputContType outputGamepad = OutputContType.Xbox360;
        [JsonIgnore]
        public bool forceFeedbackEnabled = false;

        public bool Enabled
        {
            get => enabled;
            set => enabled = value;
        }

        [JsonConverter(typeof(StringEnumConverter))]
        public OutputContType OutputGamepad
        {
            get => outputGamepad;
            set
            {
                if (outputGamepad == value) return;
                outputGamepad = value;
                OutputGamepadChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        public event EventHandler OutputGamepadChanged;

        public bool ShouldSerializeOutputGamepad()
        {
            return enabled;
        }

        public bool ForceFeedbackEnabled
        {
            get => forceFeedbackEnabled;
            set => forceFeedbackEnabled = value;
        }
        public bool ShouldSerializeForceFeedbackEnabled()
        {
            return enabled;
        }

        // JoyShockMapper's virtual stick settings (VIRTUAL_STICK_CALIBRATION and the LEFT_/RIGHT_STICK_UNDEADZONE_*,
        // _UNPOWER and _VIRTUAL_SCALE settings). They shape every stick, joystick and gyro output that uses the
        // JoyShockMapper virtual stick (MapperUtil.JsmVirtualStickMixer). Written only when not the defaults.
        private MapperUtil.JsmVirtualStickSettings virtualSticks = new MapperUtil.JsmVirtualStickSettings();
        public MapperUtil.JsmVirtualStickSettings VirtualSticks
        {
            get => virtualSticks;
            set => virtualSticks = value ?? new MapperUtil.JsmVirtualStickSettings();
        }

        public bool ShouldSerializeVirtualSticks()
        {
            return virtualSticks != null && !virtualSticks.IsDefault;
        }
    }

    public class InputBindingMeta
    {
        public enum InputControlType : uint
        {
            None,
            Button,
            Axis,
            Stick,
            DPad,
            Trigger,
            Touchpad,
            TouchpadRegion,
            Gyro
        }

        public InputControlType controlType;
        public string id;
        public string displayName;

        public InputBindingMeta(string id, string displayName, InputControlType type)
        {
            this.id = id;
            this.displayName = displayName;
            this.controlType = type;
        }
    }
}

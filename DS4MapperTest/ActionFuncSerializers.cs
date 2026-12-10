using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.MapperUtil;

namespace DS4MapperTest
{
    [JsonConverter(typeof(ActionFuncTypeConverter))]
    public class ActionFuncSerializer
    {
        protected string type = "Invalid";

        protected ActionFunc actionFunc;
        [JsonProperty(Required = Required.Always, Order = -3)]
        public string Type { get => type; }

        [JsonIgnore]
        public ActionFunc ActionFunc
        {
            get => actionFunc; set => actionFunc = value;
        }

        protected List<OutputActionDataSerializer> actionDataSerializers =
            new List<OutputActionDataSerializer>();
        [JsonProperty("OutputActions", Required = Required.Always, Order = -2)]
        public List<OutputActionDataSerializer> ActionDataSerializers
        {
            get => actionDataSerializers;
            set => actionDataSerializers = value;
        }

        public ActionFuncSerializer()
        {
            this.actionFunc = new NormalPressFunc(new MapperUtil.OutputActionData(MapperUtil.OutputActionData.ActionType.Empty, 0));
        }

        public ActionFuncSerializer(ActionFunc tempFunc)
        {
            this.actionFunc = tempFunc;
        }

        // Deserialize
        public void PopulateFunc()
        {
            actionFunc.OutputActions.Clear();
            foreach(OutputActionDataSerializer serializer in actionDataSerializers)
            {
                actionFunc.OutputActions.Add(serializer.OutputData);
            }
        }

        // Serialize
        public void PopulateOutputActionData()
        {
            foreach(OutputActionData data in actionFunc.OutputActions)
            {
                actionDataSerializers.Add(new OutputActionDataSerializer(data));
            }
        }
    }

    public class NormalPressFuncSerializer : ActionFuncSerializer
    {
        public class NormalPressSettings
        {
            private NormalPressFunc pressFunc;

            public bool Toggle
            {
                get => pressFunc.toggleEnabled;
                set => pressFunc.toggleEnabled = value;
            }

            public bool ShouldSerializeToggle()
            {
                return pressFunc.toggleEnabled == true;
            }

            public bool TurboEnabled
            {
                get => pressFunc.TurboEnabled;
                set => pressFunc.TurboEnabled = value;
            }
            public bool ShouldSerializeTurboEnabled()
            {
                return pressFunc.TurboEnabled == true;
            }

            public int TurboDurationMs
            {
                get => pressFunc.TurboDurationMs;
                set => pressFunc.TurboDurationMs = value;
            }
            public bool ShouldSerializeTurboDurationMs()
            {
                return pressFunc.TurboDurationMs != NormalPressFunc.DEFAULT_TURBO_DURATION_MS;
            }

            public bool Interruptable
            {
                get => pressFunc.Interruptable;
                set => pressFunc.Interruptable = value;
            }
            public bool ShouldSerializeInterruptable() => !pressFunc.Interruptable;

            public int FireDelayMs
            {
                get => pressFunc.FireDelayMs;
                set => pressFunc.FireDelayMs = value;
            }

            public bool ShouldSerializeFireDelayMs
            {
                get => pressFunc.FireDelayMs != NormalPressFunc.FIRE_DELAY_MS_DEFAULT;
            }

            public bool IsDefault()
            {
                return pressFunc.toggleEnabled == false &&
                    pressFunc.TurboEnabled == false &&
                    pressFunc.TurboDurationMs == NormalPressFunc.DEFAULT_TURBO_DURATION_MS &&
                    pressFunc.FireDelayMs == NormalPressFunc.FIRE_DELAY_MS_DEFAULT &&
                    pressFunc.Interruptable;
            }

            public NormalPressSettings(NormalPressFunc actionFunc)
            {
                this.pressFunc = actionFunc;
            }
        }

        private const string typeString = "NormalPress";

        private NormalPressFunc pressFunc = new NormalPressFunc();
        [JsonIgnore]
        public NormalPressFunc PressFunc { get => pressFunc; set => pressFunc = value; }

        private NormalPressSettings settings;
        public NormalPressSettings Settings
        {
            get => settings;
            set => settings = value;
        }
        public bool ShouldSerializeSettings()
        {
            return !settings.IsDefault();
        }

        public NormalPressFuncSerializer(): base()
        {
            this.type = typeString;
            actionFunc = pressFunc;
            settings = new NormalPressSettings(pressFunc);
        }

        public NormalPressFuncSerializer(ActionFunc tempFunc) : base(tempFunc)
        {
            if (tempFunc is NormalPressFunc temp)
            {
                pressFunc = temp;
                this.type = typeString;
                actionFunc = pressFunc;
                settings = new NormalPressSettings(pressFunc);

                PopulateOutputActionData();
            }
        }
    }

    public class HoldPressFuncSerializer : ActionFuncSerializer
    {
        public class HoldPressSettings
        {
            private HoldPressFunc holdPressFunc;

            [JsonProperty("HoldTime")]
            public int Duration
            {
                get => holdPressFunc.DurationMs;
                set => holdPressFunc.DurationMs = value;
            }
            // Always written. It used to be left out when it was 30, which is not
            // the default (HoldPressFunc.DEFAULT_DURATION_MS), so a 30 ms hold
            // came back as 450 ms after a save.
            public bool ShouldSerializeDuration()
            {
                return true;
            }

            public bool Toggle
            {
                get => holdPressFunc.toggleEnabled;
                set => holdPressFunc.toggleEnabled = value;
            }
            public bool Interruptable
            {
                get => !holdPressFunc.LegacyNonInterruptable;
                set => holdPressFunc.LegacyNonInterruptable = !value;
            }
            // Read for old profiles only; the setting now lives on the regular press.
            public bool ShouldSerializeInterruptable() => false;
            public bool ShouldSerializeToggle()
            {
                return holdPressFunc.toggleEnabled == true;
            }

            public bool TurboEnabled
            {
                get => holdPressFunc.TurboEnabled;
                set => holdPressFunc.TurboEnabled = value;
            }
            public bool ShouldSerializeTurboEnabled()
            {
                return holdPressFunc.TurboEnabled == true;
            }

            public bool InstantTap
            {
                get => holdPressFunc.InstantTap;
                set => holdPressFunc.InstantTap = value;
            }
            public bool ShouldSerializeInstantTap()
            {
                return holdPressFunc.InstantTap;
            }

            public int TurboDurationMs
            {
                get => holdPressFunc.TurboDurationMs;
                set => holdPressFunc.TurboDurationMs = value;
            }
            public bool ShouldSerializeTurboDurationMs()
            {
                return holdPressFunc.TurboDurationMs != NormalPressFunc.DEFAULT_TURBO_DURATION_MS;
            }

            // HoldTime is always written, so the settings are never left out.
            public bool IsDefault()
            {
                return false;
            }

            public HoldPressSettings(HoldPressFunc actionFunc)
            {
                this.holdPressFunc = actionFunc;
            }
        }

        private const string typeString = "HoldPress";
        private HoldPressFunc holdPressFunc = new HoldPressFunc();
        private HoldPressSettings settings;

        [JsonIgnore]
        public HoldPressFunc HoldPressFunc
        {
            get => holdPressFunc; set => holdPressFunc = value;
        }

        public HoldPressSettings Settings
        {
            get => settings;
            set => settings = value;
        }
        public bool ShouldSerializeSettings()
        {
            return !settings.IsDefault();
        }

        public HoldPressFuncSerializer() : base()
        {
            this.type = typeString;
            actionFunc = holdPressFunc;
            settings = new HoldPressSettings(holdPressFunc);
        }

        public HoldPressFuncSerializer(ActionFunc tempFunc) : base(tempFunc)
        {
            if (tempFunc is HoldPressFunc temp)
            {
                holdPressFunc = temp;
                this.type = typeString;
                actionFunc = holdPressFunc;
                settings = new HoldPressSettings(holdPressFunc);

                PopulateOutputActionData();
            }
        }
    }

    public class DoublePressFuncSerializer : ActionFuncSerializer
    {
        public class DoublePressSettings
        {
            private DoublePressFunc doublePressFunc;

            public int DurationMs
            {
                get => doublePressFunc.DurationMs;
                set => doublePressFunc.DurationMs = value;
            }
            // Always written. It used to be left out when it was 0, which is not
            // the default (DoublePressFunc.DEFAULT_TAP_WINDOW_MS), so a 0 ms
            // window came back as 150 ms after a save.
            public bool ShouldSerializeDurationMs()
            {
                return true;
            }

            public bool Toggle
            {
                get => doublePressFunc.toggleEnabled;
                set => doublePressFunc.toggleEnabled = value;
            }

            // 0 (left out): the window starts at the first release, however long the first
            // press was. Profiles from before this setting load as 0 and keep that behaviour.
            public int FirstPressLimitMs
            {
                get => doublePressFunc.FirstPressLimitMs;
                set => doublePressFunc.FirstPressLimitMs = Math.Max(0, value);
            }
            public bool ShouldSerializeFirstPressLimitMs()
            {
                return doublePressFunc.FirstPressLimitMs != ActionUtil.DoublePressFunc.FIRST_PRESS_LIMIT_DEFAULT;
            }

            public bool Interruptable
            {
                get => !doublePressFunc.LegacyNonInterruptable;
                set => doublePressFunc.LegacyNonInterruptable = !value;
            }
            // Read for old profiles only; the setting now lives on the regular press.
            public bool ShouldSerializeInterruptable() => false;
            public bool ShouldSerializeToggle()
            {
                return doublePressFunc.toggleEnabled == true;
            }

            // DurationMs is always written, so the settings are never left out.
            public bool IsDefault()
            {
                return false;
            }

            public DoublePressSettings(DoublePressFunc actionFunc)
            {
                doublePressFunc = actionFunc;
            }
        }

        private const string typeString = "DoublePress";
        private DoublePressFunc doublePressFunc = new DoublePressFunc();
        private DoublePressSettings settings;

        [JsonIgnore]
        public DoublePressFunc DoublePressFunc
        {
            get => doublePressFunc; set => doublePressFunc = value;
        }

        public DoublePressSettings Settings
        {
            get => settings;
            set => settings = value;
        }
        public bool ShouldSerializeSettings()
        {
            return !settings.IsDefault();
        }

        public DoublePressFuncSerializer() : base()
        {
            this.type = typeString;
            actionFunc = doublePressFunc;
            settings = new DoublePressSettings(doublePressFunc);
        }

        public DoublePressFuncSerializer(ActionFunc tempFunc) : base(tempFunc)
        {
            if (tempFunc is DoublePressFunc temp)
            {
                doublePressFunc = temp;
                this.type = typeString;
                actionFunc = doublePressFunc;
                settings = new DoublePressSettings(doublePressFunc);

                PopulateOutputActionData();
            }
        }
    }

    public class ReleaseFuncSerializer : ActionFuncSerializer
    {
        // Old profiles may still contain "Duration" (the removed Min Duration) and
        // "Interruptable" - both are simply not mapped to any property here, so
        // Newtonsoft's default MissingMemberHandling.Ignore drops them silently on load.
        // Neither is ever written back out by the new implementation.
        public class ReleaseFuncSettings
        {
            private ReleaseFunc releaseFuncInstance;

            public int DelayDuration
            {
                get => releaseFuncInstance.DelayDurationMs;
                set => releaseFuncInstance.DelayDurationMs = value;
            }
            public bool ShouldSerializeDelayDuration()
            {
                return releaseFuncInstance.DelayDurationMs != ReleaseFunc.DELAY_DURATION_DEFAULT;
            }

            public bool Toggle
            {
                get => releaseFuncInstance.toggleEnabled;
                set => releaseFuncInstance.toggleEnabled = value;
            }
            public bool ShouldSerializeToggle()
            {
                return releaseFuncInstance.toggleEnabled == true;
            }

            public bool MaxHoldTimeEnabled
            {
                get => releaseFuncInstance.MaxHoldTimeEnabled;
                set => releaseFuncInstance.MaxHoldTimeEnabled = value;
            }
            public bool ShouldSerializeMaxHoldTimeEnabled()
            {
                return releaseFuncInstance.MaxHoldTimeEnabled == true;
            }

            public int MaxHoldTimeMs
            {
                get => releaseFuncInstance.MaxHoldTimeMs;
                set => releaseFuncInstance.MaxHoldTimeMs = value;
            }
            public bool ShouldSerializeMaxHoldTimeMs()
            {
                return releaseFuncInstance.MaxHoldTimeMs != ReleaseFunc.MAX_HOLD_TIME_DEFAULT;
            }

            public bool IsDefault()
            {
                return releaseFuncInstance.DelayDurationMs == ReleaseFunc.DELAY_DURATION_DEFAULT &&
                    releaseFuncInstance.toggleEnabled == false &&
                    releaseFuncInstance.MaxHoldTimeEnabled == false &&
                    releaseFuncInstance.MaxHoldTimeMs == ReleaseFunc.MAX_HOLD_TIME_DEFAULT;
            }

            public ReleaseFuncSettings(ReleaseFunc funcInstance)
            {
                releaseFuncInstance = funcInstance;
            }
        }

        private const string typeString = "Release";
        private ReleaseFunc releaseFuncInstance = new ReleaseFunc();
        private ReleaseFuncSettings settings;

        [JsonIgnore]
        public ReleaseFunc ReleaseFuncInstance
        {
            get => releaseFuncInstance; set => releaseFuncInstance = value;
        }

        [JsonProperty(PropertyName = "Settings")]
        public ReleaseFuncSettings Settings
        {
            get => settings;
            set => settings = value;
        }
        public bool ShouldSerializeSettings()
        {
            return !settings.IsDefault();
        }

        public ReleaseFuncSerializer() : base()
        {
            this.type = typeString;
            actionFunc = releaseFuncInstance;
            settings = new ReleaseFuncSettings(releaseFuncInstance);
        }

        public ReleaseFuncSerializer(ActionFunc tempFunc) : base(tempFunc)
        {
            if (tempFunc is ReleaseFunc temp)
            {
                this.releaseFuncInstance = temp;
                this.type = typeString;
                actionFunc = releaseFuncInstance;
                settings = new ReleaseFuncSettings(releaseFuncInstance);

                PopulateOutputActionData();
            }
        }
    }

    public class StartPressFuncSerializer : ActionFuncSerializer
    {
        public class StartPressFuncSettings
        {
            private StartPressFunc startPressFuncInstance;

            public int DurationMs
            {
                get => startPressFuncInstance.DurationMs;
                set => startPressFuncInstance.DurationMs = value;
            }
            // Always written. It used to be left out when it was 0, which is not
            // the default (40 ms), so a 0 ms start press came back as 30 ms.
            public bool ShouldSerializeDurationMs()
            {
                return true;
            }

            public bool Toggle
            {
                get => startPressFuncInstance.toggleEnabled;
                set => startPressFuncInstance.toggleEnabled = value;
            }
            public bool ShouldSerializeToggle()
            {
                return startPressFuncInstance.toggleEnabled == true;
            }

            public bool TurboEnabled
            {
                get => startPressFuncInstance.TurboEnabled;
                set => startPressFuncInstance.TurboEnabled = value;
            }
            public bool ShouldSerializeTurboEnabled()
            {
                return startPressFuncInstance.TurboEnabled;
            }

            public int TurboDurationMs
            {
                get => startPressFuncInstance.TurboDurationMs;
                set => startPressFuncInstance.TurboDurationMs = value;
            }
            public bool ShouldSerializeTurboDurationMs()
            {
                return startPressFuncInstance.TurboDurationMs != StartPressFunc.DEFAULT_TURBO_DURATION_MS;
            }


            // DurationMs is always written, so the settings are never left out.
            public bool IsDefault()
            {
                return false;
            }

            public StartPressFuncSettings(StartPressFunc funcInstance)
            {
                startPressFuncInstance = funcInstance;
            }
        }

        private const string typeString = "StartPress";
        private StartPressFunc startPressFuncInstance = new StartPressFunc();
        private StartPressFuncSettings settings;

        [JsonIgnore]
        public StartPressFunc StartPressFuncInstance
        {
            get => startPressFuncInstance; set => startPressFuncInstance = value;
        }

        [JsonProperty(PropertyName = "Settings")]
        public StartPressFuncSettings Settings
        {
            get => settings;
            set => settings = value;
        }
        public bool ShouldSerializeSettings()
        {
            return !settings.IsDefault();
        }

        // Deserialize
        public StartPressFuncSerializer() : base()
        {
            this.type = typeString;
            actionFunc = startPressFuncInstance;
            settings = new StartPressFuncSettings(startPressFuncInstance);
        }

        // Pre-serialize
        public StartPressFuncSerializer(ActionFunc tempFunc) : base(tempFunc)
        {
            if (tempFunc is StartPressFunc temp)
            {
                this.startPressFuncInstance = temp;
                this.type = typeString;
                actionFunc = startPressFuncInstance;
                settings = new StartPressFuncSettings(startPressFuncInstance);

                PopulateOutputActionData();
            }
        }
    }


    // "-K": Release only. It has no settings, only its outputs.
    public class ReleaseOnlyFuncSerializer : ActionFuncSerializer
    {
        private const string typeString = "ReleaseOnly";
        private ReleaseOnlyFunc releaseOnlyFuncInstance = new ReleaseOnlyFunc();

        [JsonIgnore]
        public ReleaseOnlyFunc ReleaseOnlyFuncInstance
        {
            get => releaseOnlyFuncInstance;
            set => releaseOnlyFuncInstance = value;
        }

        // Deserialize
        public ReleaseOnlyFuncSerializer() : base()
        {
            this.type = typeString;
            actionFunc = releaseOnlyFuncInstance;
        }

        // Pre-serialize
        public ReleaseOnlyFuncSerializer(ActionFunc tempFunc) : base(tempFunc)
        {
            if (tempFunc is ReleaseOnlyFunc temp)
            {
                this.releaseOnlyFuncInstance = temp;
                this.type = typeString;
                actionFunc = releaseOnlyFuncInstance;

                PopulateOutputActionData();
            }
        }
    }

    public class ChordedPressFuncSerializer : ActionFuncSerializer
    {
        public class ChordedPressSettings
        {
            private ChordedPressFunc chordedPressFunc;

            [JsonConverter(typeof(JoypadActionCodeConverter))]
            public JoypadActionCodes Trigger
            {
                get => chordedPressFunc.TriggerButton;
                set
                {
                    chordedPressFunc.TriggerButton = value;
                }
            }
            public bool ShouldSerializeTrigger()
            {
                return chordedPressFunc.TriggerButton != JoypadActionCodes.Empty;
            }

            public bool TurboEnabled
            {
                get => chordedPressFunc.TurboEnabled;
                set => chordedPressFunc.TurboEnabled = value;
            }
            public bool ShouldSerializeTurboEnabled()
            {
                return chordedPressFunc.TurboEnabled;
            }

            public int TurboDurationMs
            {
                get => chordedPressFunc.TurboDurationMs;
                set => chordedPressFunc.TurboDurationMs = value;
            }
            public bool ShouldSerializeTurboDurationMs()
            {
                return chordedPressFunc.TurboEnabled || chordedPressFunc.TurboDurationMs != ChordedPressFunc.DEFAULT_TURBO_DURATION_MS;
            }

            public bool IsDefault()
            {
                return chordedPressFunc.TriggerButton == JoypadActionCodes.Empty && !chordedPressFunc.TurboEnabled && chordedPressFunc.TurboDurationMs == ChordedPressFunc.DEFAULT_TURBO_DURATION_MS;
            }

            public ChordedPressSettings(ChordedPressFunc actionFunc)
            {
                this.chordedPressFunc = actionFunc;
            }
        }

        private const string typeString = "ChordedPress";

        private ChordedPressFunc chordedPressFunc = new ChordedPressFunc();
        [JsonIgnore]
        public ChordedPressFunc ChorededPressFunc { get => chordedPressFunc; set => chordedPressFunc = value; }

        private ChordedPressSettings settings;
        public ChordedPressSettings Settings
        {
            get => settings;
            set => settings = value;
        }
        public bool ShouldSerializeSettings()
        {
            return !settings.IsDefault();
        }

        public ChordedPressFuncSerializer() : base()
        {
            this.type = typeString;
            actionFunc = chordedPressFunc;
            settings = new ChordedPressSettings(chordedPressFunc);
        }

        public ChordedPressFuncSerializer(ActionFunc tempFunc) : base(tempFunc)
        {
            if (tempFunc is ChordedPressFunc temp)
            {
                chordedPressFunc = temp;
                this.type = typeString;
                actionFunc = chordedPressFunc;
                settings = new ChordedPressSettings(chordedPressFunc);

                PopulateOutputActionData();
            }
        }
    }

    public class SimultaneousPressFuncSerializer : ActionFuncSerializer
    {
        public class SimultaneousPressSettings
        {
            private SimultaneousPressFunc simultaneousPressFunc;

            [JsonConverter(typeof(JoypadActionCodeConverter))]
            public JoypadActionCodes Trigger
            {
                get => simultaneousPressFunc.TriggerButton;
                set
                {
                    simultaneousPressFunc.TriggerButton = value;
                }
            }
            public bool ShouldSerializeTrigger()
            {
                return simultaneousPressFunc.TriggerButton != JoypadActionCodes.Empty;
            }

            public int SimultaneousPressTimeMs
            {
                get => simultaneousPressFunc.SimultaneousPressTimeMs;
                set => simultaneousPressFunc.SimultaneousPressTimeMs = value;
            }
            public bool ShouldSerializeSimultaneousPressTimeMs()
            {
                return simultaneousPressFunc.SimultaneousPressTimeMs != ActionUtil.SimultaneousPressFunc.DEFAULT_SIM_PRESS_MS;
            }

            public bool Interruptable
            {
                get => !simultaneousPressFunc.LegacyNonInterruptable;
                set => simultaneousPressFunc.LegacyNonInterruptable = !value;
            }
            // Read for old profiles only; the setting now lives on the regular press.
            public bool ShouldSerializeInterruptable() => false;

            public bool IsDefault()
            {
                return simultaneousPressFunc.TriggerButton == JoypadActionCodes.Empty &&
                    simultaneousPressFunc.SimultaneousPressTimeMs == ActionUtil.SimultaneousPressFunc.DEFAULT_SIM_PRESS_MS;
            }

            public SimultaneousPressSettings(SimultaneousPressFunc actionFunc)
            {
                this.simultaneousPressFunc = actionFunc;
            }
        }

        private const string typeString = "SimultaneousPress";

        private SimultaneousPressFunc simultaneousPressFunc = new SimultaneousPressFunc();
        [JsonIgnore]
        public SimultaneousPressFunc SimultaneousPressFuncInstance { get => simultaneousPressFunc; set => simultaneousPressFunc = value; }

        private SimultaneousPressSettings settings;
        public SimultaneousPressSettings Settings
        {
            get => settings;
            set => settings = value;
        }
        public bool ShouldSerializeSettings()
        {
            return !settings.IsDefault();
        }

        public SimultaneousPressFuncSerializer() : base()
        {
            this.type = typeString;
            actionFunc = simultaneousPressFunc;
            settings = new SimultaneousPressSettings(simultaneousPressFunc);
        }

        public SimultaneousPressFuncSerializer(ActionFunc tempFunc) : base(tempFunc)
        {
            if (tempFunc is SimultaneousPressFunc temp)
            {
                simultaneousPressFunc = temp;
                this.type = typeString;
                actionFunc = simultaneousPressFunc;
                settings = new SimultaneousPressSettings(simultaneousPressFunc);

                PopulateOutputActionData();
            }
        }
    }

    public class AnalogFuncSerializer : ActionFuncSerializer
    {
        public class AnalogFuncSettings
        {
            private AnalogFunc analogFunc;

            public double MinOutput
            {
                get => analogFunc.MinOutput;
                set => analogFunc.MinOutput = Math.Clamp(value, 0.0, 1.0);
            }
            public bool ShouldSerializeMinOutput()
            {
                return analogFunc.MinOutput != AnalogFunc.DEFAULT_MIN_OUTPUT;
            }

            public double MaxOutput
            {
                get => analogFunc.MaxOutput;
                set => analogFunc.MaxOutput = Math.Clamp(value, 0.0, 1.0);
            }
            public bool ShouldSerializeMaxOutput()
            {
                return analogFunc.MaxOutput != AnalogFunc.DEFAULT_MAX_OUTPUT;
            }

            [JsonConverter(typeof(JoypadActionCodeConverter))]
            public JoypadActionCodes OutputAxis
            {
                get => analogFunc.OutputAxis;
                set
                {
                    if (value >= JoypadActionCodes.Axis1 &&
                        value <= JoypadActionCodes.AxisMax)
                    {
                        analogFunc.OutputAxis = value;
                    }
                    else
                    {
                        analogFunc.OutputAxis = JoypadActionCodes.Empty;
                    }
                }
            }
            public bool ShouldSerializeOutputAxis()
            {
                return analogFunc.OutputAxis != JoypadActionCodes.Empty;
            }

            public bool IsDefault()
            {
                return analogFunc.MinOutput == AnalogFunc.DEFAULT_MIN_OUTPUT &&
                    analogFunc.MaxOutput == AnalogFunc.DEFAULT_MAX_OUTPUT &&
                    analogFunc.OutputAxis == JoypadActionCodes.Empty;
            }

            public AnalogFuncSettings(AnalogFunc actionFunc)
            {
                this.analogFunc = actionFunc;
            }
        }

        private const string typeString = "Analog";

        private AnalogFunc analogFunc = new AnalogFunc();
        [JsonIgnore]
        public AnalogFunc AnalogActionFunc { get => analogFunc; set => analogFunc = value; }

        private AnalogFuncSettings settings;
        public AnalogFuncSettings Settings
        {
            get => settings;
            set => settings = value;
        }
        public bool ShouldSerializeSettings()
        {
            return !settings.IsDefault();
        }

        public AnalogFuncSerializer() : base()
        {
            this.type = typeString;
            actionFunc = analogFunc;
            settings = new AnalogFuncSettings(analogFunc);
        }

        public AnalogFuncSerializer(ActionFunc tempFunc) : base(tempFunc)
        {
            if (tempFunc is AnalogFunc temp)
            {
                analogFunc = temp;
                this.type = typeString;
                actionFunc = analogFunc;
                settings = new AnalogFuncSettings(analogFunc);

                PopulateOutputActionData();
            }
        }
    }

    public class DistanceFuncSerializer : ActionFuncSerializer
    {
        public class DistanceSettings
        {
            private DistanceFunc distanceFunc;

            public string Name
            {
                get => distanceFunc.Name;
                set => distanceFunc.Name = value;
            }
            public bool ShouldSerializeName()
            {
                return !string.IsNullOrEmpty(distanceFunc.Name);
            }

            public double Distance
            {
                get => distanceFunc.distance;
                set => distanceFunc.distance = Math.Clamp(value, 0.0, 1.0);
            }
            public bool ShouldSerializeDistance()
            {
                return distanceFunc.distance != DistanceFunc.DEFAULT_DISTANCE;
            }

            public bool IsDefault()
            {
                return string.IsNullOrEmpty(distanceFunc.Name) &&
                    distanceFunc.distance == DistanceFunc.DEFAULT_DISTANCE;
            }

            public DistanceSettings(DistanceFunc actionFunc)
            {
                this.distanceFunc = actionFunc;
            }
        }

        private const string typeString = "Distance";

        private DistanceFunc distanceFunc = new DistanceFunc();
        [JsonIgnore]
        public DistanceFunc DistanceFuncAct
        {
            get => distanceFunc; set => distanceFunc = value;
        }

        private DistanceSettings settings;
        public DistanceSettings Settings
        {
            get => settings;
            set => settings = value;
        }
        public bool ShouldSerializeSettings()
        {
            return !settings.IsDefault();
        }

        public DistanceFuncSerializer() : base()
        {
            this.type = typeString;
            actionFunc = distanceFunc;
            settings = new DistanceSettings(distanceFunc);
        }

        public DistanceFuncSerializer(ActionFunc tempFunc) : base(tempFunc)
        {
            if (tempFunc is DistanceFunc temp)
            {
                distanceFunc = temp;
                this.type = typeString;
                actionFunc = distanceFunc;
                settings = new DistanceSettings(distanceFunc);

                PopulateOutputActionData();
            }
        }
    }

    public class ActionFuncTypeConverter : JsonConverter
    {
        public override bool CanWrite => false;

        public override bool CanConvert(Type objectType)
        {
            return objectType == typeof(ActionFuncSerializer);
        }

        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            JObject j = JObject.Load(reader);

            string actionOutput = j["Type"]?.ToString();
            ActionFuncSerializer resultInstance = null;
            switch (actionOutput)
            {
                case "NormalPress":
                    NormalPressFuncSerializer instance = new NormalPressFuncSerializer();
                    JsonConvert.PopulateObject(j.ToString(), instance);
                    instance.ActionDataSerializers.RemoveAll((item) => item == null);
                    resultInstance = instance;
                    break;
                case "HoldPress":
                    HoldPressFuncSerializer holdInstance = new HoldPressFuncSerializer();
                    JsonConvert.PopulateObject(j.ToString(), holdInstance);
                    holdInstance.ActionDataSerializers.RemoveAll((item) => item == null);
                    resultInstance = holdInstance;
                    break;
                case "DoublePress":
                    DoublePressFuncSerializer doublePressInstance = new DoublePressFuncSerializer();
                    JsonConvert.PopulateObject(j.ToString(), doublePressInstance);
                    doublePressInstance.ActionDataSerializers.RemoveAll((item) => item == null);
                    resultInstance = doublePressInstance;
                    break;
                case "Release":
                    ReleaseFuncSerializer releaseInstance = new ReleaseFuncSerializer();
                    JsonConvert.PopulateObject(j.ToString(), releaseInstance);
                    releaseInstance.ActionDataSerializers.RemoveAll((item) => item == null);
                    resultInstance = releaseInstance;
                    break;
                case "ReleaseOnly":
                    ReleaseOnlyFuncSerializer releaseOnlyInstance = new ReleaseOnlyFuncSerializer();
                    JsonConvert.PopulateObject(j.ToString(), releaseOnlyInstance);
                    releaseOnlyInstance.ActionDataSerializers.RemoveAll((item) => item == null);
                    resultInstance = releaseOnlyInstance;
                    break;
                case "StartPress":
                    StartPressFuncSerializer startPressInstance = new StartPressFuncSerializer();
                    JsonConvert.PopulateObject(j.ToString(), startPressInstance);
                    startPressInstance.ActionDataSerializers.RemoveAll((item) => item == null);
                    resultInstance = startPressInstance;
                    break;
                case "ChordedPress":
                    ChordedPressFuncSerializer chordedInstance = new ChordedPressFuncSerializer();
                    JsonConvert.PopulateObject(j.ToString(), chordedInstance);
                    chordedInstance.ActionDataSerializers.RemoveAll((item) => item == null);
                    resultInstance = chordedInstance;
                    break;
                case "SimultaneousPress":
                    SimultaneousPressFuncSerializer simultaneousPressInstance = new SimultaneousPressFuncSerializer();
                    JsonConvert.PopulateObject(j.ToString(), simultaneousPressInstance);
                    simultaneousPressInstance.ActionDataSerializers.RemoveAll((item) => item == null);
                    resultInstance = simultaneousPressInstance;
                    break;
                case "Analog":
                    AnalogFuncSerializer analogInstance = new AnalogFuncSerializer();
                    JsonConvert.PopulateObject(j.ToString(), analogInstance);
                    analogInstance.ActionDataSerializers.RemoveAll((item) => item == null);
                    resultInstance = analogInstance;
                    break;
                case "Distance":
                    DistanceFuncSerializer distanceInstance = new DistanceFuncSerializer();
                    JsonConvert.PopulateObject(j.ToString(), distanceInstance);
                    distanceInstance.ActionDataSerializers.RemoveAll((item) => item == null);
                    resultInstance = distanceInstance;
                    break;
                default:
                    break;
            }

            resultInstance?.ActionDataSerializers.RemoveAll((item) => item == null);
            return resultInstance;
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            ActionFuncSerializer current = value as ActionFuncSerializer;
            switch (current.Type)
            {
                case "NormalPress":
                    if (current is NormalPressFuncSerializer funcSerializer)
                    {
                        serializer.Serialize(writer, funcSerializer);
                    }
                    
                    break;
                case "HoldPress":
                    if (current is HoldPressFuncSerializer holdFuncSerializer)
                    {
                        serializer.Serialize(writer, holdFuncSerializer);
                    }

                    break;
                case "DoublePress":
                    if (current is DoublePressFuncSerializer doublePressFuncSerializer)
                    {
                        serializer.Serialize(writer, doublePressFuncSerializer);
                    }

                    break;
                case "Release":
                    if (current is ReleaseFuncSerializer releaseFuncSerializer)
                    {
                        serializer.Serialize(writer, releaseFuncSerializer);
                    }

                    break;
                case "ReleaseOnly":
                    if (current is ReleaseOnlyFuncSerializer releaseOnlyFuncSerializer)
                    {
                        serializer.Serialize(writer, releaseOnlyFuncSerializer);
                    }

                    break;
                case "StartPress":
                    if (current is StartPressFuncSerializer startPressFuncSerializer)
                    {
                        serializer.Serialize(writer, startPressFuncSerializer);
                    }

                    break;
                case "ChordedPress":
                    if (current is ChordedPressFuncSerializer chordedFuncSerializer)
                    {
                        serializer.Serialize(writer, chordedFuncSerializer);
                    }

                    break;
                case "SimultaneousPress":
                    if (current is SimultaneousPressFuncSerializer simultaneousPressFuncSerializer)
                    {
                        serializer.Serialize(writer, simultaneousPressFuncSerializer);
                    }

                    break;
                case "Analog":
                    if (current is AnalogFuncSerializer analogFuncSerializer)
                    {
                        serializer.Serialize(writer, analogFuncSerializer);
                    }

                    break;
                case "Distance":
                    if (current is DistanceFuncSerializer distanceFuncSerializer)
                    {
                        serializer.Serialize(writer, distanceFuncSerializer);
                    }

                    break;
                default:
                    break;
            }
        }
    }
}

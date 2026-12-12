using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.Common;
using DS4MapperTest.GyroActions;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.StickActions;
using DS4MapperTest.TouchpadActions;

namespace DS4MapperTest
{
    public class LightbarSettingsSerializer
    {
        private LightbarSettings settings;

        [JsonConverter(typeof(StringEnumConverter))]
        public LightbarMode Mode
        {
            get => settings.Mode;
            set => settings.Mode = value;
        }

        public DS4Library.DS4Color SolidColor
        {
            get => settings.SolidColor;
            set => settings.SolidColor = value;
        }
        public bool ShouldSerializeSolidColor()
        {
            return settings.Mode == LightbarMode.SolidColor;
        }

        public DS4Library.DS4Color FlashColor
        {
            get => settings.FlashColor;
            set => settings.FlashColor = value;
        }
        public bool ShouldSerializeFlashColor()
        {
            return settings.Mode == LightbarMode.Flashing;
        }

        public int RainbowSecondsCycle
        {
            get => settings.rainbowSecondsCycle;
            set => settings.rainbowSecondsCycle = Math.Clamp(value, 0, 100);
        }
        public bool ShouldSerializeRainbowSecondsCycle()
        {
            return settings.Mode == LightbarMode.Rainbow;
        }

        public DS4Library.DS4Color BatteryFullColor
        {
            get => settings.BatteryFullColor;
            set => settings.BatteryFullColor = value;
        }
        public bool ShouldSerializeBatteryFullColor()
        {
            return settings.Mode == LightbarMode.Battery;
        }

        public DS4Library.DS4Color PulseColor
        {
            get => settings.PulseColor;
            set => settings.PulseColor = value;
        }
        public bool ShouldSerializePulseColor()
        {
            return settings.Mode == LightbarMode.Pulse;
        }

        public LightbarSettingsSerializer(LightbarSettings settings)
        {
            this.settings = settings;
        }
    }

    public class ProfileSerializer
    {

        private static VirtualKBMMapping eventInputMapper;
        public static VirtualKBMMapping EventInputMapper
        {
            get
            {
                return eventInputMapper;
            }
            set => eventInputMapper = value;
        }

        private const int CURRENT_SPEC_VERSION_NUMBER = 2;

        private Profile tempProfile;

        [JsonProperty(Required = Required.Always)]
        public string Name { get => tempProfile.Name; set => tempProfile.Name = value; }

        public string Description { get => tempProfile.Description; set => tempProfile.Description = value; }
        public bool ShouldSerializeDescription()
        {
            return !string.IsNullOrEmpty(tempProfile.Description);
        }

        //[JsonProperty(Required = Required.Always)]
        public DateTime CreationDate { get => tempProfile.CreationDate; set => tempProfile.CreationDate = value; }

        //[JsonIgnore]
        public string ControllerType { get => tempProfile.ControllerType; set => tempProfile.ControllerType = value; }
        public bool ShouldSerializeControllerType()
        {
            return !string.IsNullOrEmpty(tempProfile.ControllerType);
        }

        private int readProfileSpecVersionNumber = CURRENT_SPEC_VERSION_NUMBER;
        public int ProfileSpecVersion { get => CURRENT_SPEC_VERSION_NUMBER; set => readProfileSpecVersionNumber = value; }

        public EmulatedControllerSettings OutputGamepadSettings
        {
            get => tempProfile.OutputGamepadSettings;
            set => tempProfile.OutputGamepadSettings = value;
        }

        public bool CounterOsMouseSpeed
        {
            get => tempProfile.CounterOsMouseSpeed;
            set => tempProfile.CounterOsMouseSpeed = value;
        }
        public bool ShouldSerializeCounterOsMouseSpeed()
        {
            return tempProfile.CounterOsMouseSpeed;
        }

        public bool LeftStickInvertX
        {
            get => tempProfile.LeftStickInvertX;
            set => tempProfile.LeftStickInvertX = value;
        }
        public bool ShouldSerializeLeftStickInvertX() => tempProfile.LeftStickInvertX;

        public bool LeftStickInvertY
        {
            get => tempProfile.LeftStickInvertY;
            set => tempProfile.LeftStickInvertY = value;
        }
        public bool ShouldSerializeLeftStickInvertY() => tempProfile.LeftStickInvertY;

        public bool RightStickInvertX
        {
            get => tempProfile.RightStickInvertX;
            set => tempProfile.RightStickInvertX = value;
        }
        public bool ShouldSerializeRightStickInvertX() => tempProfile.RightStickInvertX;

        public bool RightStickInvertY
        {
            get => tempProfile.RightStickInvertY;
            set => tempProfile.RightStickInvertY = value;
        }
        public bool ShouldSerializeRightStickInvertY() => tempProfile.RightStickInvertY;

        // Saved by name; a name this version does not know loads as Forward.
        public string ControllerOrientation
        {
            get => tempProfile.ControllerOrientation.ToString();
            set => tempProfile.ControllerOrientation = StickActions.StickInputTransform.ParseOrientation(value);
        }
        public bool ShouldSerializeControllerOrientation() => tempProfile.ControllerOrientation != StickActions.ControllerOrientationChoice.Forward;

        public string LeftStickRingMode
        {
            get => tempProfile.LeftStickRingMode.ToString();
            set => tempProfile.LeftStickRingMode = StickActions.StickRing.Parse(value);
        }
        public bool ShouldSerializeLeftStickRingMode() => tempProfile.LeftStickRingMode != StickActions.StickRingMode.Outer;



        public string RightStickRingMode
        {
            get => tempProfile.RightStickRingMode.ToString();
            set => tempProfile.RightStickRingMode = StickActions.StickRing.Parse(value);
        }
        public bool ShouldSerializeRightStickRingMode() => tempProfile.RightStickRingMode != StickActions.StickRingMode.Outer;



        public string TouchpadMode
        {
            get => tempProfile.TouchpadMode.ToString();
            set => tempProfile.TouchpadMode = ParseTouchpadMode(value);
        }
        public bool ShouldSerializeTouchpadMode() => tempProfile.TouchpadMode != TouchpadActions.JsmTouchpadMode.GridAndStick;

        public double TouchGridSizeX
        {
            get => tempProfile.TouchGridSizeX;
            set => tempProfile.TouchGridSizeX = double.IsFinite(value) ? value : 2.0;
        }
        public bool ShouldSerializeTouchGridSizeX() => tempProfile.TouchGridSizeX != 2.0;

        public double TouchGridSizeY
        {
            get => tempProfile.TouchGridSizeY;
            set => tempProfile.TouchGridSizeY = double.IsFinite(value) ? value : 1.0;
        }
        public bool ShouldSerializeTouchGridSizeY() => tempProfile.TouchGridSizeY != 1.0;

        public double TouchpadSensX
        {
            get => tempProfile.TouchpadSensX;
            set => tempProfile.TouchpadSensX = double.IsFinite(value) ? value : 1.0;
        }
        public bool ShouldSerializeTouchpadSensX() => tempProfile.TouchpadSensX != 1.0;

        public double TouchpadSensY
        {
            get => tempProfile.TouchpadSensY;
            set => tempProfile.TouchpadSensY = double.IsFinite(value) ? value : 1.0;
        }
        public bool ShouldSerializeTouchpadSensY() => tempProfile.TouchpadSensY != 1.0;

        public string TouchStickMode
        {
            get => tempProfile.TouchStickMode.ToString();
            set => tempProfile.TouchStickMode = ParseTouchStickMode(value);
        }
        public bool ShouldSerializeTouchStickMode() => tempProfile.TouchStickMode != TouchpadActions.JsmTouchStickMode.NoMouse;

        public List<ProfileModeShift> ModeShifts
        {
            get => tempProfile.ModeShifts;
            set => tempProfile.ModeShifts = value ?? new List<ProfileModeShift>();
        }
        public bool ShouldSerializeModeShifts() => tempProfile.ModeShifts.Count > 0;

        public Newtonsoft.Json.Linq.JObject DormantStickDirections
        {
            get => tempProfile.DormantStickDirections;
            set => tempProfile.DormantStickDirections = value;
        }
        public bool ShouldSerializeDormantStickDirections() => tempProfile.DormantStickDirections != null && tempProfile.DormantStickDirections.HasValues;

        public double AngleToAxisDeadZoneInner
        {
            get => tempProfile.AngleToAxisDeadZoneInner;
            set => tempProfile.AngleToAxisDeadZoneInner = double.IsFinite(value) ? Math.Clamp(value, 0.0, 90.0) : 0.0;
        }
        public bool ShouldSerializeAngleToAxisDeadZoneInner() => tempProfile.AngleToAxisDeadZoneInner != 0.0;

        public double AngleToAxisDeadZoneOuter
        {
            get => tempProfile.AngleToAxisDeadZoneOuter;
            set => tempProfile.AngleToAxisDeadZoneOuter = double.IsFinite(value) ? Math.Clamp(value, 0.0, 90.0) : 10.0;
        }
        public bool ShouldSerializeAngleToAxisDeadZoneOuter() => tempProfile.AngleToAxisDeadZoneOuter != 10.0;

        public double WindStickRange
        {
            get => tempProfile.WindStickRange;
            set => tempProfile.WindStickRange = double.IsFinite(value) && value > 0.0 ? value : 900.0;
        }
        public bool ShouldSerializeWindStickRange() => tempProfile.WindStickRange != 900.0;

        public double WindStickPower
        {
            get => tempProfile.WindStickPower;
            set => tempProfile.WindStickPower = double.IsFinite(value) ? value : 1.0;
        }
        public bool ShouldSerializeWindStickPower() => tempProfile.WindStickPower != 1.0;

        public double UnwindRate
        {
            get => tempProfile.UnwindRate;
            set => tempProfile.UnwindRate = double.IsFinite(value) ? value : 1800.0;
        }
        public bool ShouldSerializeUnwindRate() => tempProfile.UnwindRate != 1800.0;

        public string TouchpadDualStageMode
        {
            get => tempProfile.TouchpadDualStageMode.ToString();
            set => tempProfile.TouchpadDualStageMode = ParseJsmEnum(value, TouchpadActions.JsmTouchpadDualStageMode.NoSkip);
        }
        public bool ShouldSerializeTouchpadDualStageMode() => tempProfile.TouchpadDualStageMode != TouchpadActions.JsmTouchpadDualStageMode.NoSkip;

        public string TouchRingMode
        {
            get => tempProfile.TouchRingMode.ToString();
            set => tempProfile.TouchRingMode = StickActions.StickRing.Parse(value);
        }
        public bool ShouldSerializeTouchRingMode() => tempProfile.TouchRingMode != StickActions.StickRingMode.Outer;

        public bool TouchStickInvertX
        {
            get => tempProfile.TouchStickInvertX;
            set => tempProfile.TouchStickInvertX = value;
        }
        public bool ShouldSerializeTouchStickInvertX() => tempProfile.TouchStickInvertX;

        public bool TouchStickInvertY
        {
            get => tempProfile.TouchStickInvertY;
            set => tempProfile.TouchStickInvertY = value;
        }
        public bool ShouldSerializeTouchStickInvertY() => tempProfile.TouchStickInvertY;

        public double TouchStickRadius
        {
            get => tempProfile.TouchStickRadius;
            set => tempProfile.TouchStickRadius = double.IsFinite(value) ? value : 300.0;
        }
        public bool ShouldSerializeTouchStickRadius() => tempProfile.TouchStickRadius != 300.0;

        public double TouchDeadZoneInner
        {
            get => tempProfile.TouchDeadZoneInner;
            set => tempProfile.TouchDeadZoneInner = double.IsFinite(value) ? value : 0.3;
        }
        public bool ShouldSerializeTouchDeadZoneInner() => tempProfile.TouchDeadZoneInner != 0.3;

        public string MotionStickMode
        {
            get => tempProfile.MotionStickMode.ToString();
            set => tempProfile.MotionStickMode = ParseMotionStickMode(value);
        }
        public bool ShouldSerializeMotionStickMode() => tempProfile.MotionStickMode != GyroActions.JsmMotionStickMode.NoMouse;

        public string MotionRingMode
        {
            get => tempProfile.MotionRingMode.ToString();
            set => tempProfile.MotionRingMode = StickActions.StickRing.Parse(value);
        }
        public bool ShouldSerializeMotionRingMode() => tempProfile.MotionRingMode != StickActions.StickRingMode.Outer;

        public bool MotionStickInvertX
        {
            get => tempProfile.MotionStickInvertX;
            set => tempProfile.MotionStickInvertX = value;
        }
        public bool ShouldSerializeMotionStickInvertX() => tempProfile.MotionStickInvertX;

        public bool MotionStickInvertY
        {
            get => tempProfile.MotionStickInvertY;
            set => tempProfile.MotionStickInvertY = value;
        }
        public bool ShouldSerializeMotionStickInvertY() => tempProfile.MotionStickInvertY;

        public double MotionDeadZoneInner
        {
            get => tempProfile.MotionDeadZoneInner;
            set => tempProfile.MotionDeadZoneInner = double.IsFinite(value) ? value : 15.0;
        }
        public bool ShouldSerializeMotionDeadZoneInner() => tempProfile.MotionDeadZoneInner != 15.0;

        public double MotionDeadZoneOuter
        {
            get => tempProfile.MotionDeadZoneOuter;
            set => tempProfile.MotionDeadZoneOuter = double.IsFinite(value) ? value : 135.0;
        }
        public bool ShouldSerializeMotionDeadZoneOuter() => tempProfile.MotionDeadZoneOuter != 135.0;

        public double LeanThreshold
        {
            get => tempProfile.LeanThreshold;
            set => tempProfile.LeanThreshold = double.IsFinite(value) ? value : 15.0;
        }
        public bool ShouldSerializeLeanThreshold() => tempProfile.LeanThreshold != 15.0;

        // "On" or "Off"; a profile of the app's own leaves it out (off).
        public string AdaptiveTrigger
        {
            get => tempProfile.AdaptiveTrigger ? "On" : "Off";
            set => tempProfile.AdaptiveTrigger = string.Equals(value, "On", StringComparison.OrdinalIgnoreCase);
        }
        public bool ShouldSerializeAdaptiveTrigger() => tempProfile.AdaptiveTrigger;

        // JoyShockMapper's text for the effect; one this version cannot read loads as ON.
        public string LeftTriggerEffect
        {
            get => tempProfile.LeftTriggerEffect.Format();
            set => tempProfile.LeftTriggerEffect = TriggerActions.AdaptiveTriggerSetting.TryParse(value, out TriggerActions.AdaptiveTriggerSetting effect) ? effect : default;
        }
        public bool ShouldSerializeLeftTriggerEffect() => tempProfile.LeftTriggerEffect.Mode != TriggerActions.AdaptiveTriggerMode.On;

        public string RightTriggerEffect
        {
            get => tempProfile.RightTriggerEffect.Format();
            set => tempProfile.RightTriggerEffect = TriggerActions.AdaptiveTriggerSetting.TryParse(value, out TriggerActions.AdaptiveTriggerSetting effect) ? effect : default;
        }
        public bool ShouldSerializeRightTriggerEffect() => tempProfile.RightTriggerEffect.Mode != TriggerActions.AdaptiveTriggerMode.On;

        public double LeftTriggerOffset
        {
            get => tempProfile.LeftTriggerOffset;
            set => tempProfile.LeftTriggerOffset = double.IsFinite(value) ? Math.Clamp(value, 0.0, 255.0) : 25.0;
        }
        public bool ShouldSerializeLeftTriggerOffset() => tempProfile.LeftTriggerOffset != 25.0;

        public double LeftTriggerRange
        {
            get => tempProfile.LeftTriggerRange;
            set => tempProfile.LeftTriggerRange = double.IsFinite(value) ? Math.Clamp(value, 0.0, 255.0) : 150.0;
        }
        public bool ShouldSerializeLeftTriggerRange() => tempProfile.LeftTriggerRange != 150.0;

        public double RightTriggerOffset
        {
            get => tempProfile.RightTriggerOffset;
            set => tempProfile.RightTriggerOffset = double.IsFinite(value) ? Math.Clamp(value, 0.0, 255.0) : 25.0;
        }
        public bool ShouldSerializeRightTriggerOffset() => tempProfile.RightTriggerOffset != 25.0;

        public double RightTriggerRange
        {
            get => tempProfile.RightTriggerRange;
            set => tempProfile.RightTriggerRange = double.IsFinite(value) ? Math.Clamp(value, 0.0, 255.0) : 150.0;
        }
        public bool ShouldSerializeRightTriggerRange() => tempProfile.RightTriggerRange != 150.0;

        // A name this version does not know loads as the default.
        private static T ParseJsmEnum<T>(string text, T fallback) where T : struct, Enum
        {
            return Enum.TryParse(text, true, out T parsed) && Enum.IsDefined(typeof(T), parsed) ? parsed : fallback;
        }

        private static TouchpadActions.JsmTouchpadMode ParseTouchpadMode(string text) => ParseJsmEnum(text, TouchpadActions.JsmTouchpadMode.GridAndStick);
        private static TouchpadActions.JsmTouchStickMode ParseTouchStickMode(string text) => ParseJsmEnum(text, TouchpadActions.JsmTouchStickMode.NoMouse);
        private static GyroActions.JsmMotionStickMode ParseMotionStickMode(string text) => ParseJsmEnum(text, GyroActions.JsmMotionStickMode.NoMouse);

        private bool calibExplicitlySet = false;

        public double CalibRwc
        {
            get => tempProfile.CalibRwc;
            set { tempProfile.CalibRwc = value; calibExplicitlySet = true; }
        }

        public double CalibInGameSens
        {
            get => tempProfile.CalibInGameSens;
            set { tempProfile.CalibInGameSens = value; calibExplicitlySet = true; }
        }

        public double CalibCounts
        {
            get => tempProfile.CalibCounts;
            set { tempProfile.CalibCounts = value; calibExplicitlySet = true; }
        }

        [JsonConverter(typeof(StringEnumConverter))]
        public CalibMode CalibMode
        {
            get => tempProfile.CalibMode;
            set => tempProfile.CalibMode = value;
        }
        // Only CountsMode needs no explicit entry: it is the default a freshly
        // constructed Profile already starts in, so an absent property still
        // deserializes to the right value. Writing the condition the other way
        // round meant RwcMode - the value a user actually had to choose - was
        // the one left out of the file, so it silently reverted to CountsMode
        // on every reload.
        public bool ShouldSerializeCalibMode()
        {
            return tempProfile.CalibMode != DS4MapperTest.CalibMode.CountsMode;
        }

        private bool calibPresetExplicitlySet = false;
        public string CalibPreset
        {
            get => tempProfile.CalibPresetName;
            set
            {
                tempProfile.CalibPresetName =
                    GameCalibPreset.FindByName(value)?.Name ??
                    GameCalibPreset.Custom.Name;
                calibPresetExplicitlySet = true;
            }
        }

        private LightbarSettingsSerializer lightbarSerializer;
        public LightbarSettingsSerializer LightbarSettings
        {
            get => lightbarSerializer;
            set => lightbarSerializer = value;
        }


        private List<CycleButtonBindingSerializer> cycleSerializers = new List<CycleButtonBindingSerializer>();
        public List<CycleButtonBindingSerializer> CycleBindings
        {
            get => cycleSerializers;
        }

        private List<ActionSetSerializer> actionSets = new List<ActionSetSerializer>();
        [JsonProperty(Required = Required.Always, PropertyName = "ActionSets")]
        public List<ActionSetSerializer> ActionSets
        {
            get => actionSets;
            set => actionSets = value;
        }

        private List<ProfileActionsMapping> actionMappings = new List<ProfileActionsMapping>();
        [JsonProperty("Mappings")]
        public List<ProfileActionsMapping> ActionMappings { get => actionMappings; set => actionMappings = value; }

        public ProfileSerializer(Profile tempProfile)
        {
            this.tempProfile = tempProfile;
            this.lightbarSerializer = new LightbarSettingsSerializer(tempProfile.LightbarSettings);

            foreach (CycleButton cycleBtn in tempProfile.CycleBindings.Values)
            {
                CycleButtonBindingSerializer cycleSerializer =
                    new CycleButtonBindingSerializer(tempProfile, cycleBtn);
                cycleSerializers.Add(cycleSerializer);
            }

            foreach (ActionSet actionSet in tempProfile.ActionSets)
            {
                ActionSetSerializer setSerializer =
                    new ActionSetSerializer(tempProfile, actionSet);
                actionSets.Add(setSerializer);
            }

            foreach(ActionSet actionSet in tempProfile.ActionSets)
            {
                foreach(ActionLayer layer in actionSet.ActionLayers)
                {
                    ProfileActionsMapping tempMapping = new ProfileActionsMapping()
                    {
                        ActionSet = actionSet.Index,
                        ActionLayer = layer.Index,
                    };

                    List<LayerMapping> tempLayerMapping = new List<LayerMapping>();
                    // Skip over unbound actions
                    foreach(KeyValuePair<string, MapAction> actionPair in
                        layer.normalActionDict.Where((item) => item.Value.Id != MapAction.DEFAULT_UNBOUND_ID))
                    {
                        LayerMapping layerMapping = new LayerMapping();
                        layerMapping.inputBinding = actionPair.Key;
                        layerMapping.ActionIndex = actionPair.Value.Id;

                        tempLayerMapping.Add(layerMapping);
                    }

                    // Re-order temp LayerMapping list based on asc ActionIndex value
                    List<LayerMapping> orderedList = tempLayerMapping.OrderBy((mapping) => mapping.ActionIndex).ToList();
                    tempMapping.LayerMappings.AddRange(orderedList);

                    actionMappings.Add(tempMapping);
                }
            }
        }

        public void PopulateProfile()
        {
            tempProfile.CycleBindings.Clear();
            foreach(CycleButtonBindingSerializer serializer in cycleSerializers)
            {
                serializer.PopulateProfileSet(tempProfile);
                if (tempProfile.CycleBindings.ContainsKey(serializer.CycleId))
                {
                    throw new JsonException($"Duplicate cycle id [{serializer.CycleId}] found in profile");
                }

                tempProfile.CycleBindings.Add(serializer.CycleId, serializer.TempCycleButton);
            }

            tempProfile.ActionSets.Clear();
            foreach (ActionSetSerializer serializer in actionSets)
            {
                serializer.PopulateProfileSet(tempProfile);
                tempProfile.ActionSets.Add(serializer.TempActionSet);
            }

            // If calibration was not in the JSON, seed it from the first GyroMouse or CameraTurn action.
            // Must iterate LayerActions (populated by PopulateLayer) not normalActionDict, which is
            // still empty at this point, SyncActions() hasn't been called yet.
            if (!calibExplicitlySet)
            {
                bool found = false;
                foreach (ActionSet set in tempProfile.ActionSets)
                {
                    foreach (ActionLayer layer in set.ActionLayers)
                    {
                        foreach (MapAction mapAction in layer.LayerActions)
                        {
                            if (mapAction is GyroMouse gyroMouse)
                            {
                                tempProfile.CalibRwc = gyroMouse.mouseParams.realWorldCalibration;
                                tempProfile.CalibInGameSens = gyroMouse.mouseParams.inGameSens;
                                if (gyroMouse.mouseParams.inGameSens > 0.0)
                                    tempProfile.CalibCounts = gyroMouse.mouseParams.realWorldCalibration * 360.0 / gyroMouse.mouseParams.inGameSens;
                                found = true;
                                break;
                            }
                        }
                        if (found) break;
                    }
                    if (found) break;
                }

                if (!found)
                {
                    foreach (ActionSet set in tempProfile.ActionSets)
                    {
                        foreach (ActionLayer layer in set.ActionLayers)
                        {
                            foreach (MapAction mapAction in layer.LayerActions)
                            {
                                if (mapAction is ButtonAction btnAction)
                                {
                                    foreach (ActionFunc func in btnAction.ActionFuncs)
                                    {
                                        foreach (OutputActionData data in func.OutputActions)
                                        {
                                            if (data.OutputType == OutputActionData.ActionType.CameraTurn)
                                            {
                                                tempProfile.CalibCounts = data.cameraTurnCounts360;
                                                tempProfile.CalibInGameSens = 1.0;
                                                tempProfile.CalibRwc = data.cameraTurnCounts360 / 360.0;
                                                found = true;
                                                break;
                                            }
                                        }
                                        if (found) break;
                                    }
                                }
                                if (found) break;
                            }
                            if (found) break;
                        }
                        if (found) break;
                    }
                }

                if (!found)
                {
                    foreach (ActionSet set in tempProfile.ActionSets)
                    {
                        foreach (ActionLayer layer in set.ActionLayers)
                        {
                            foreach (MapAction mapAction in layer.LayerActions)
                            {
                                if (mapAction is StickFlickStick sfs)
                                {
                                    tempProfile.CalibRwc = sfs.RealWorldCalibration;
                                    tempProfile.CalibInGameSens = sfs.InGameSens;
                                    if (sfs.InGameSens > 0.0)
                                        tempProfile.CalibCounts = sfs.RealWorldCalibration * 360.0 / sfs.InGameSens;
                                    found = true;
                                    break;
                                }
                                if (mapAction is TouchpadFlickStick tfs)
                                {
                                    tempProfile.CalibRwc = tfs.RealWorldCalibration;
                                    tempProfile.CalibInGameSens = tfs.InGameSens;
                                    if (tfs.InGameSens > 0.0)
                                        tempProfile.CalibCounts = tfs.RealWorldCalibration * 360.0 / tfs.InGameSens;
                                    found = true;
                                    break;
                                }
                            }
                            if (found) break;
                        }
                        if (found) break;
                    }
                }
            }

            if (!calibPresetExplicitlySet)
            {
                tempProfile.CalibPresetName =
                    GameCalibPreset.MatchByRwc(tempProfile.CalibRwc)?.Name ??
                    GameCalibPreset.Custom.Name;
            }

            // Push profile calibration to all GyroMouse and CameraTurn action instances.
            // Must use LayerActions because normalActionDict is empty until SyncActions() runs after
            // this method returns.
            foreach (ActionSet set in tempProfile.ActionSets)
            {
                foreach (ActionLayer layer in set.ActionLayers)
                {
                    foreach (MapAction mapAction in layer.LayerActions)
                    {
                        if (mapAction is GyroMouse gyroMouse)
                        {
                            gyroMouse.mouseParams.realWorldCalibration = tempProfile.CalibRwc;
                            gyroMouse.mouseParams.inGameSens = tempProfile.CalibInGameSens;
                            if (!gyroMouse.ChangedProperties.Contains(GyroMouse.PropertyKeyStrings.REAL_WORLD_CALIBRATION))
                                gyroMouse.ChangedProperties.Add(GyroMouse.PropertyKeyStrings.REAL_WORLD_CALIBRATION);
                            if (!gyroMouse.ChangedProperties.Contains(GyroMouse.PropertyKeyStrings.IN_GAME_SENS))
                                gyroMouse.ChangedProperties.Add(GyroMouse.PropertyKeyStrings.IN_GAME_SENS);
                        }

                        if (mapAction is ButtonAction ba)
                        {
                            foreach (ActionFunc func in ba.ActionFuncs)
                            {
                                foreach (OutputActionData data in func.OutputActions)
                                {
                                    if (data.OutputType == OutputActionData.ActionType.CameraTurn)
                                        data.cameraTurnCounts360 = tempProfile.CalibCounts;
                                }
                            }
                        }

                        if (mapAction is StickFlickStick sfs)
                        {
                            sfs.RealWorldCalibration = tempProfile.CalibRwc;
                            sfs.InGameSens = tempProfile.CalibInGameSens;
                            if (!sfs.ChangedProperties.Contains(StickFlickStick.PropertyKeyStrings.REAL_WORLD_CALIBRATION))
                                sfs.ChangedProperties.Add(StickFlickStick.PropertyKeyStrings.REAL_WORLD_CALIBRATION);
                            if (!sfs.ChangedProperties.Contains(StickFlickStick.PropertyKeyStrings.IN_GAME_SENS))
                                sfs.ChangedProperties.Add(StickFlickStick.PropertyKeyStrings.IN_GAME_SENS);
                        }

                        if (mapAction is TouchpadFlickStick tfs)
                        {
                            tfs.RealWorldCalibration = tempProfile.CalibRwc;
                            tfs.InGameSens = tempProfile.CalibInGameSens;
                            if (!tfs.ChangedProperties.Contains(TouchpadFlickStick.PropertyKeyStrings.REAL_WORLD_CALIBRATION))
                                tfs.ChangedProperties.Add(TouchpadFlickStick.PropertyKeyStrings.REAL_WORLD_CALIBRATION);
                            if (!tfs.ChangedProperties.Contains(TouchpadFlickStick.PropertyKeyStrings.IN_GAME_SENS))
                                tfs.ChangedProperties.Add(TouchpadFlickStick.PropertyKeyStrings.IN_GAME_SENS);
                        }
                    }
                }
            }
        }

        public bool ShouldSerializeActionMappings()
        {
            return actionMappings.Count > 0;
        }

        public bool ShouldSerializeCycleBindings()
        {
            return cycleSerializers.Count > 0;
        }


        [OnDeserializing]
        internal void OnDeserializingMethod(StreamingContext context)
        {
        }

        [OnDeserialized]
        internal void OnDeserializedMethod(StreamingContext context)
        {
        }
    }

    public class CycleButtonBindingSerializer
    {
        private string cycleId;
        public string CycleId
        {
            get => cycleId;
            set => cycleId = value;
        }

        private CycleButton tempCycleButton = new CycleButton("temp");
        [JsonIgnore]
        public CycleButton TempCycleButton
        {
            get => tempCycleButton;
        }

        private List<OutputActionDataSerializer> dataBinds =
            new List<OutputActionDataSerializer>();

        public List<OutputActionDataSerializer> CycleActions
        {
            get => dataBinds;
        }

        [JsonConstructor]
        public CycleButtonBindingSerializer()
        {
        }

        public CycleButtonBindingSerializer(Profile tempProfile, CycleButton cycleButton)
        {
            dataBinds.Clear();

            foreach(OutputActionData data in cycleButton.Actions)
            {
                dataBinds.Add(new OutputActionDataSerializer(data));
            }
        }

        public void PopulateProfileSet(Profile tempProfile)
        {
            tempCycleButton = new CycleButton(cycleId);
            foreach (OutputActionDataSerializer serializer in dataBinds)
            {
                if (!CycleButton.ValidDataBinding(serializer.ActionType))
                {
                    throw new JsonException($"Invalid output type [{serializer.ActionType}] for cycle binding");
                }

                tempCycleButton.Actions.Add(serializer.OutputData);
            }
        }
    }

    public class ActionSetSerializer
    {
        private static ActionSet currentSet;
        [JsonIgnore]
        internal static ActionSet CurrentSet => currentSet;

        private static ActionLayer topActionLayer;
        [JsonIgnore]
        internal static ActionLayer TopActionLayer
        {
            get => topActionLayer;
            set => topActionLayer = value;
        }

        private ActionSet tempActionSet = new ActionSet(0, "");
        [JsonIgnore]
        public ActionSet TempActionSet { get => tempActionSet; }

        [JsonProperty(Required = Required.Always)]
        public int Index { get => tempActionSet.Index; }

        [JsonProperty(Required = Required.Always)]
        public string Name { get => tempActionSet.Name; set => tempActionSet.Name = value; }

        public string Description { get => tempActionSet.Description; set => tempActionSet.Description = value; }
        public bool ShouldSerializeDescription()
        {
            return !string.IsNullOrEmpty(tempActionSet.Description);
        }

        private List<ActionLayerSerializer> actionLayers = new List<ActionLayerSerializer>();
        [JsonProperty(PropertyName = "ActionLayers", Required = Required.Always)]
        public List<ActionLayerSerializer> ActionLayers
        {
            get => actionLayers;
            set => actionLayers = value;
        }

        [JsonConstructor]
        public ActionSetSerializer()
        {
        }

        public ActionSetSerializer(Profile tempProfile, ActionSet tempActionSet)
        {
            this.tempActionSet = tempActionSet;

            foreach (ActionLayer tempActionLayer in tempActionSet.ActionLayers)
            {
                ActionLayerSerializer serializer = new ActionLayerSerializer(tempActionSet,
                    tempActionLayer);
                actionLayers.Add(serializer);
            }
        }

        public void PopulateProfileSet(Profile tempProfile)
        {
            tempActionSet.ActionLayers.Clear();
            foreach (ActionLayerSerializer serializer in actionLayers)
            {
                serializer.PopulateLayer();
                tempActionSet.ActionLayers.Add(serializer.ActionLayer);
            }
        }

        [OnDeserializing]
        internal void OnDeserializingMethod(StreamingContext context)
        {
            currentSet = tempActionSet;
            topActionLayer = null;
        }

        [OnDeserialized]
        internal void OnDeserializedMethod(StreamingContext context)
        {
            currentSet = null;
            topActionLayer = null;
        }
    }

    public class ActionLayerSerializer
    {
        private static int currentActionIndex = 0;
        [JsonIgnore]
        internal static int CurrentActionIndex
        {
            get => currentActionIndex;
            set => currentActionIndex = value;
        }

        private static ActionSet parentActionSet;
        [JsonIgnore]
        internal static ActionSet ParentActionSet => parentActionSet;


        private ActionLayer actionLayer = new ActionLayer(0);
        [JsonIgnore]
        public ActionLayer ActionLayer { get => actionLayer; }

        [JsonProperty(Required = Required.Always)]
        public int Index
        {
            get => actionLayer.Index; set => actionLayer.Index = value;
        }

        [JsonProperty(Required = Required.Always)]
        public string Name
        {
            get => actionLayer.Name;
            set => actionLayer.Name = value;
        }

        public string Description
        {
            get => actionLayer.Description; set => actionLayer.Description = value;
        }
        public bool ShouldSerializeDescription()
        {
            return !string.IsNullOrEmpty(actionLayer.Description);
        }

        private List<MapActionSerializer> mapActionSerializers =
            new List<MapActionSerializer>();
        [JsonProperty(PropertyName = "MappedActions")]
        public List<MapActionSerializer> MapActionSerializers
        {
            get => mapActionSerializers;
            set => mapActionSerializers = value;
        }

        [JsonConstructor]
        public ActionLayerSerializer()
        {
        }

        public ActionLayerSerializer(ActionSet tempActionSet, ActionLayer layer)
        {
            actionLayer = layer;
            parentActionSet = tempActionSet;

            List<MapAction> tempActionList = layer.LayerActions.OrderBy((item) => item.Id).ToList();
            foreach (MapAction action in tempActionList)
            {
                MapActionSerializer serializer = MapActionSerializerFactory.CreateSerializer(layer, action);
                if (serializer != null)
                {
                    mapActionSerializers.Add(serializer);
                }
            }
        }

        public void PopulateLayer()
        {
            actionLayer.LayerActions.Clear();
            foreach (MapActionSerializer serializer in mapActionSerializers)
            {
                // Make sure action parsing was successful
                if (serializer != null)
                {
                    serializer.PopulateMap();

                    if (actionLayer.LayerActions.FindIndex((act) => act.Id == serializer.MapAction.Id) != -1)
                    {
                        throw new JsonException($"Duplicate action index [{serializer.MapAction.Id}] on layer [{actionLayer.Index}]");
                    }

                    serializer.PostPopulateMap(parentActionSet, actionLayer);
                    actionLayer.LayerActions.Add(serializer.MapAction);
                }
            }
        }

        [OnDeserializing]
        internal void OnDeserializingMethod(StreamingContext context)
        {
            parentActionSet = ActionSetSerializer.CurrentSet;
            currentActionIndex = 0;
        }

        [OnDeserialized]
        internal void OnDeserializedMethod(StreamingContext context)
        {
            parentActionSet = null;
            if (ActionSetSerializer.TopActionLayer == null)
            {
                ActionSetSerializer.TopActionLayer = actionLayer;
            }
        }
    }

    public class ProfileActionsMapping
    {
        private int actionSet;
        [JsonProperty(Required = Required.Always)]
        public int ActionSet { get => actionSet; set => actionSet = value; }

        private int actionLayer;
        [JsonProperty(Required = Required.Always)]
        public int ActionLayer { get => actionLayer; set => actionLayer = value; }

        private List<LayerMapping> layerMappings = new List<LayerMapping>();
        [JsonProperty("InputMappings", Required = Required.Always)]
        public List<LayerMapping> LayerMappings { get => layerMappings; set => layerMappings = value; }
    }

    public class LayerMapping
    {
        [JsonIgnore]
        public string inputBinding;

        [JsonProperty("Input", Required = Required.Always, Order = 1)]
        public string InputBinding { get => inputBinding; set => inputBinding = value; }

        private int actionIndex;
        [JsonProperty("Action", Required = Required.Always, Order = 2)]
        public int ActionIndex { get => actionIndex; set => actionIndex = value; }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DS4MapperTest.AxisModifiers;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.MapperUtil;

namespace DS4MapperTest.TriggerActions
{
    public class TriggerDualStageAction : TriggerMapAction
    {
        public class PropertyKeyStrings
        {
            public const string NAME = "Name";
            public const string DEAD_ZONE = "DeadZone";
            public const string HAIR_TRIGGER = "HairTrigger";
            public const string MAX_ZONE = "MaxZone";
            public const string SOFTPULL_BUTTON = "SoftPullButton";
            public const string FULLPULL_BUTTON = "FullPullButton";
            public const string DUALSTAGE_MODE = "DualStageMode";
            public const string TRIGGER_SKIP_DELAY = "HipFireDelay";
            public const string ANTIDEAD_ZONE = "AntiDeadZone";
            public const string FORCE_HIP_FIRE_TIME = "ForceHipFireTime";
            public const string SOFT_PULL_HAPTICS_INTENSITY = "SoftPullHapticsIntensity";
            public const string FULL_PULL_HAPTICS_INTENSITY = "FullPullHapticsIntensity";
        }

        private HashSet<string> fullPropertySet = new HashSet<string>()
        {
            PropertyKeyStrings.NAME,
            PropertyKeyStrings.DEAD_ZONE,
            PropertyKeyStrings.HAIR_TRIGGER,
            PropertyKeyStrings.MAX_ZONE,
            PropertyKeyStrings.SOFTPULL_BUTTON,
            PropertyKeyStrings.FULLPULL_BUTTON,
            PropertyKeyStrings.DUALSTAGE_MODE,
            PropertyKeyStrings.TRIGGER_SKIP_DELAY,
            PropertyKeyStrings.ANTIDEAD_ZONE,
            PropertyKeyStrings.FORCE_HIP_FIRE_TIME,
            PropertyKeyStrings.SOFT_PULL_HAPTICS_INTENSITY,
            PropertyKeyStrings.FULL_PULL_HAPTICS_INTENSITY,
            //PropertyKeyStrings.OUTPUT_TRIGGER,
        };


        [Flags]
        public enum ActiveZoneButtons : ushort
        {
            None,
            SoftPull,
            FullPull
        }

        public enum DualStageMode : ushort
        {
            NoSkip,
            NoSkipExclusive,
            MaySkip,
            MustSkip,
            MaySkipR,
            MustSkipR,
        }

        public const string ACTION_TYPE_NAME = "TriggerDualStageAction";
        public const int DEFAULT_TRIGGER_SKIP_DELAY_MS = 150;

        public bool HairTrigger { get; set; }

        private double axisNorm;
        private AxisDeadZone deadMod;

        private DualStageEvaluatorState stageState = new DualStageEvaluatorState();
        internal DualStageEvaluatorState StageState => stageState;
        public bool softPullActActive;
        public bool fullPullActActive;
        public ActiveZoneButtons currentActiveButtons = ActiveZoneButtons.None;
        public ActiveZoneButtons previousActiveButtons = ActiveZoneButtons.None;

        private DualStageMode triggerStageMode;
        private double hipFireMs = DEFAULT_TRIGGER_SKIP_DELAY_MS;
        private bool fullPullClick;
        private bool forceHipTime;
        public bool ForceHipTime
        {
            get => forceHipTime;
            set => forceHipTime = value;
        }

        private AxisDirButton softPullActButton = new AxisDirButton();
        private AxisDirButton fullPullActButton = new AxisDirButton();
        private bool useParentSoftPullBtn;
        public bool UseParentSoftPullBtn
        {
            get => useParentSoftPullBtn;
            set => useParentSoftPullBtn = value;
        }

        private bool useParentFullPullBtn;
        public bool UseParentFullPullBtn
        {
            get => useParentFullPullBtn;
            set => useParentFullPullBtn = value;
        }

        public AxisDirButton SoftPullActButton
        {
            get => softPullActButton;
            set => softPullActButton = value;
        }

        public AxisDirButton FullPullActButton
        {
            get => fullPullActButton;
            set => fullPullActButton = value;
        }

        public DualStageMode TriggerStateMode
        {
            get => triggerStageMode;
            set => triggerStageMode = value;
        }

        public double TriggerSkipDelay
        {
            get => hipFireMs;
            set => hipFireMs = value;
        }

        private bool feedbackActive;
        private bool wasFeedbackActive;
        private bool softPullFeedbackActive;
        private bool wasSoftPullFeedbackActive;
        private HapticsIntensity softPullActionHapticsIntensity;
        private double softPullHapticsIntensityRatio;
        public HapticsIntensity SoftPullActionHapticsIntensity
        {
            get => softPullActionHapticsIntensity;
            set
            {
                softPullActionHapticsIntensity = value;
                softPullHapticsIntensityRatio = GetHapticsIntensityRatio(value);
            }
        }

        private HapticsIntensity fullPullActionHapticsIntensity;
        public HapticsIntensity FullPullActionHapticsIntensity
        {
            get => fullPullActionHapticsIntensity;
            set
            {
                fullPullActionHapticsIntensity = value;
                hapticsIntensityRatio = GetHapticsIntensityRatio(value);
            }
        }

        public AxisDeadZone DeadMod
        {
            get => deadMod;
        }

        public TriggerDualStageAction()
        {
            actionTypeName = ACTION_TYPE_NAME;
            deadMod = new AxisDeadZone(0.0, 1.0, 0.0);
        }

        public override void Prepare(Mapper mapper, ref TriggerEventFrame eventFrame, bool alterState = true)
        {
            int maxDir = triggerDefinition.trigAxis.max;
            deadMod.CalcOutValues(eventFrame.axisValue, maxDir, out axisNorm);
            if (triggerDefinition.trigAxis.hasClickButton)
            {
                // Trigger has dedicated click button. Check it
                fullPullClick = eventFrame.fullClick;
            }
            else
            {
                // Full pull is the physical end, independent of the soft max zone.
                fullPullClick = eventFrame.axisValue == maxDir;
            }

            ActiveZoneButtons currentStageBtns = DualStageEvaluator.ProcessCurrentStage(
                triggerStageMode, axisNorm, fullPullClick, forceHipTime, hipFireMs,
                stageState, HairTrigger, eventFrame.axisValue / (float)maxDir);

            this.softPullActActive = this.fullPullActActive = false;

            bool softPullActActive = (currentStageBtns & ActiveZoneButtons.SoftPull) != 0;
            if (softPullActActive)
            {
                this.softPullActActive = softPullActActive;
            }

            bool fullPullActActive = (currentStageBtns & ActiveZoneButtons.FullPull) != 0;
            if (fullPullActActive)
            {
                this.fullPullActActive = fullPullActActive;
            }

            currentActiveButtons = currentStageBtns;
            active = true;
            activeEvent = true;
        }

        public override void Event(Mapper mapper)
        {
            bool wasSoftPullActive = !softPullActActive &&
                (previousActiveButtons & ActiveZoneButtons.SoftPull) != 0;
            if (wasSoftPullActive)
            {
                softPullActButton.PrepareAnalog(mapper, 0.0, 0.0);
                softPullActButton.Event(mapper);

                if (softPullFeedbackActive)
                {
                    mapper.SetFeedback(mappingId, OFF_HAPTICS_INTENSITY_RATIO);
                    softPullFeedbackActive = false;
                }

                wasSoftPullFeedbackActive = false;
            }

            bool wasFullPullActive = !fullPullActActive &&
                (previousActiveButtons & ActiveZoneButtons.FullPull) != 0;
            if (wasFullPullActive)
            {
                if (feedbackActive)
                {
                    mapper.SetFeedback(mappingId, OFF_HAPTICS_INTENSITY_RATIO);
                    feedbackActive = false;
                }

                fullPullActButton.PrepareAnalog(mapper, 0.0, 0.0);
                fullPullActButton.Event(mapper);

                wasFeedbackActive = false;
            }

            if (softPullActActive)
            {
                softPullActButton.PrepareAnalog(mapper, axisNorm > 0.0 ? axisNorm : 1.0, 1.0);
                if (softPullActButton.active) softPullActButton.Event(mapper);

                if (!wasSoftPullFeedbackActive)
                {
                    mapper.SetFeedback(mappingId, softPullHapticsIntensityRatio);
                    wasSoftPullFeedbackActive = true;
                    softPullFeedbackActive = true;
                }
                else if (softPullFeedbackActive)
                {
                    mapper.SetFeedback(mappingId, OFF_HAPTICS_INTENSITY_RATIO);
                    softPullFeedbackActive = false;
                }
            }

            if (fullPullActActive)
            {
                fullPullActButton.PrepareAnalog(mapper, axisNorm > 0.0 ? axisNorm : 1.0, 1.0);
                if (fullPullActButton.active) fullPullActButton.Event(mapper);

                if (!wasFeedbackActive)
                {
                    mapper.SetFeedback(mappingId, hapticsIntensityRatio);
                    wasFeedbackActive = true;
                    feedbackActive = true;
                }
                else if (feedbackActive)
                {
                    mapper.SetFeedback(mappingId, OFF_HAPTICS_INTENSITY_RATIO);
                    feedbackActive = false;
                }
            }

            previousActiveButtons = currentActiveButtons;
        }

        public override void Release(Mapper mapper, bool resetState = true, bool ignoreReleaseActions = false)
        {
            if (softPullActActive)
            {
                softPullActButton.Release(mapper, resetState, ignoreReleaseActions);

                if (softPullFeedbackActive)
                {
                    mapper.SetFeedback(mappingId, OFF_HAPTICS_INTENSITY_RATIO);
                    softPullFeedbackActive = false;
                    wasSoftPullFeedbackActive = false;
                }
            }

            if (fullPullActActive)
            {
                fullPullActButton.Release(mapper, resetState, ignoreReleaseActions);

                if (feedbackActive)
                {
                    mapper.SetFeedback(mappingId, OFF_HAPTICS_INTENSITY_RATIO);
                    feedbackActive = false;
                    wasFeedbackActive = false;
                }
            }

            axisNorm = 0.0;
            softPullActActive = fullPullActActive = false;
            currentActiveButtons = ActiveZoneButtons.None;
            previousActiveButtons = currentActiveButtons;
            fullPullClick = false;
            stageState.ResetStageState();
            feedbackActive = wasFeedbackActive = false;
            softPullFeedbackActive = wasSoftPullFeedbackActive = false;
            active = activeEvent = false;
        }

        public override void SoftRelease(Mapper mapper, MapAction checkAction, bool resetState = true)
        {
            if (softPullActActive && !useParentSoftPullBtn)
            {
                softPullActButton.Release(mapper, resetState);

                if (softPullFeedbackActive)
                {
                    mapper.SetFeedback(mappingId, OFF_HAPTICS_INTENSITY_RATIO);
                    softPullFeedbackActive = false;
                }
            }

            if (fullPullActActive && !useParentFullPullBtn)
            {
                fullPullActButton.Release(mapper, resetState);

                if (feedbackActive)
                {
                    mapper.SetFeedback(mappingId, OFF_HAPTICS_INTENSITY_RATIO);
                    feedbackActive = false;
                }
            }

            axisNorm = 0.0;
            softPullActActive = fullPullActActive = false;
            currentActiveButtons = ActiveZoneButtons.None;
            previousActiveButtons = currentActiveButtons;
            fullPullClick = false;
            stageState.ResetStageState();
            feedbackActive = wasFeedbackActive = false;
            softPullFeedbackActive = wasSoftPullFeedbackActive = false;
            active = activeEvent = false;
        }

        public override void SoftCopyFromParent(TriggerMapAction parentAction)
        {
            if (parentAction is TriggerDualStageAction tempDualTrigAction)
            {
                base.SoftCopyFromParent(parentAction);

                this.parentAction = parentAction;
                mappingId = tempDualTrigAction.mappingId;

                tempDualTrigAction.NotifyPropertyChanged += TempDualTrigAction_NotifyPropertyChanged;

                // Determine the set with properties that should inherit
                // from the parent action
                IEnumerable<string> useParentProList =
                    fullPropertySet.Except(changedProperties);

                foreach (string parentPropType in useParentProList)
                {
                    switch(parentPropType)
                    {
                        case PropertyKeyStrings.NAME:
                            name = tempDualTrigAction.name;
                            break;
                        case PropertyKeyStrings.HAIR_TRIGGER:
                            HairTrigger = tempDualTrigAction.HairTrigger;
                            break;
                        case PropertyKeyStrings.DEAD_ZONE:
                            deadMod.DeadZone = tempDualTrigAction.deadMod.DeadZone;
                            break;
                        case PropertyKeyStrings.MAX_ZONE:
                            deadMod.MaxZone = tempDualTrigAction.deadMod.MaxZone;
                            break;
                        case PropertyKeyStrings.ANTIDEAD_ZONE:
                            deadMod.AntiDeadZone = tempDualTrigAction.deadMod.AntiDeadZone;
                            break;
                        case PropertyKeyStrings.SOFTPULL_BUTTON:
                            softPullActButton = tempDualTrigAction.softPullActButton != null ?
                                (AxisDirButton)tempDualTrigAction.softPullActButton.DuplicateAction() : null;
                            useParentSoftPullBtn = true;
                            break;
                        case PropertyKeyStrings.FULLPULL_BUTTON:
                            fullPullActButton = tempDualTrigAction.fullPullActButton != null ?
                                (AxisDirButton)tempDualTrigAction.fullPullActButton.DuplicateAction() : null;
                            useParentFullPullBtn = true;
                            break;
                        case PropertyKeyStrings.DUALSTAGE_MODE:
                            triggerStageMode = tempDualTrigAction.triggerStageMode;
                            break;
                        case PropertyKeyStrings.TRIGGER_SKIP_DELAY:
                            hipFireMs = tempDualTrigAction.hipFireMs;
                            break;
                        case PropertyKeyStrings.FORCE_HIP_FIRE_TIME:
                            forceHipTime = tempDualTrigAction.forceHipTime;
                            break;
                        case PropertyKeyStrings.SOFT_PULL_HAPTICS_INTENSITY:
                            SoftPullActionHapticsIntensity = tempDualTrigAction.softPullActionHapticsIntensity;
                            break;
                        case PropertyKeyStrings.FULL_PULL_HAPTICS_INTENSITY:
                            FullPullActionHapticsIntensity = tempDualTrigAction.fullPullActionHapticsIntensity;
                            break;
                        default:
                            break;
                    }
                }
            }
        }

        private void TempDualTrigAction_NotifyPropertyChanged(object sender, NotifyPropertyChangeArgs e)
        {
            CascadePropertyChange(e.Mapper, e.PropertyName);
        }

        protected override void CascadePropertyChange(Mapper mapper, string propertyName)
        {
            if (changedProperties.Contains(propertyName))
            {
                // Property already overrridden in action. Leave
                return;
            }
            else if (parentAction == null)
            {
                // No parent action. Leave
                return;
            }

            TriggerDualStageAction tempDualTrigAction = parentAction as TriggerDualStageAction;

            switch (propertyName)
            {
                case PropertyKeyStrings.NAME:
                    name = tempDualTrigAction.name;
                    break;
                case PropertyKeyStrings.HAIR_TRIGGER:
                    HairTrigger = tempDualTrigAction.HairTrigger;
                    break;
                case PropertyKeyStrings.DEAD_ZONE:
                    deadMod.DeadZone = tempDualTrigAction.deadMod.DeadZone;
                    break;
                case PropertyKeyStrings.MAX_ZONE:
                    deadMod.MaxZone = tempDualTrigAction.deadMod.MaxZone;
                    break;
                case PropertyKeyStrings.ANTIDEAD_ZONE:
                    deadMod.AntiDeadZone = tempDualTrigAction.deadMod.AntiDeadZone;
                    break;
                case PropertyKeyStrings.SOFTPULL_BUTTON:
                    softPullActButton = tempDualTrigAction.softPullActButton != null ?
                        (AxisDirButton)tempDualTrigAction.softPullActButton.DuplicateAction() : null;
                    useParentSoftPullBtn = true;
                    break;
                case PropertyKeyStrings.FULLPULL_BUTTON:
                    fullPullActButton = tempDualTrigAction.fullPullActButton != null ?
                        (AxisDirButton)tempDualTrigAction.fullPullActButton.DuplicateAction() : null;
                    useParentFullPullBtn = true;
                    break;
                case PropertyKeyStrings.DUALSTAGE_MODE:
                    triggerStageMode = tempDualTrigAction.triggerStageMode;
                    break;
                case PropertyKeyStrings.TRIGGER_SKIP_DELAY:
                    hipFireMs = tempDualTrigAction.hipFireMs;
                    break;
                case PropertyKeyStrings.FORCE_HIP_FIRE_TIME:
                    forceHipTime = tempDualTrigAction.forceHipTime;
                    break;
                case PropertyKeyStrings.SOFT_PULL_HAPTICS_INTENSITY:
                    SoftPullActionHapticsIntensity = tempDualTrigAction.softPullActionHapticsIntensity;
                    break;
                case PropertyKeyStrings.FULL_PULL_HAPTICS_INTENSITY:
                    FullPullActionHapticsIntensity = tempDualTrigAction.fullPullActionHapticsIntensity;
                    break;
                default:
                    break;
            }
        }
    }
}

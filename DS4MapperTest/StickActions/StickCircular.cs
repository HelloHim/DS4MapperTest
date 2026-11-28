using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.StickModifiers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DS4MapperTest.StickActions
{
    public class StickCircular : StickMapAction
    {
        public class PropertyKeyStrings
        {
            public const string NAME = "Name";
            public const string SCROLL_BUTTON_1 = "ScrollButton1";
            public const string SCROLL_BUTTON_2 = "ScrollButton2";
            public const string SENSITIVITY = "Sensitivity";
            public const string HAPTICS_INTENSITY = "HapticsIntensity";
            public const string OUTPUT_MODE = "OutputMode";
            public const string DEGREES_PER_PULSE = "DegreesPerPulse";
            public const string DEAD_ZONE = "DeadZone";
        }

        private HashSet<string> fullPropertySet = new HashSet<string>()
        {
            PropertyKeyStrings.NAME,
            PropertyKeyStrings.SCROLL_BUTTON_1,
            PropertyKeyStrings.SCROLL_BUTTON_2,
            PropertyKeyStrings.SENSITIVITY,
            PropertyKeyStrings.OUTPUT_MODE,
            PropertyKeyStrings.DEGREES_PER_PULSE,
            PropertyKeyStrings.DEAD_ZONE,
        };

        private enum ClickDirection
        {
            Clockwise,
            CounterClockwise,
        }

        private const double CLICK_ANGLE_THRESHOLD = 30.0;
        private const double CLICK_RAD_THRESHOLD = CLICK_ANGLE_THRESHOLD * Math.PI / 180.0;
        public const double DEFAULT_DEADZONE = 0.90;
        private const double DEFAULT_SENSITIVITY = 1.0;
        public const string ACTION_TYPE_NAME = "StickCircularAction";

        private double startAngleRad;
        private double currentAngleRad;
        private double travelAngleChangeRad;
        private double partialFeedAngleChangedRad;
        private bool partialAngleFeedEngage;
        private bool partialAngleFeedDone;

        private bool activeTicks;
        private bool feedbackActive;
        private bool actionActive;
        private ClickDirection currentClickDir;
        private ClickDirection previousClickDir;

        private TouchpadCircularButton clockwiseBtn;
        private TouchpadCircularButton counterClockwiseBtn;
        private TouchpadCircularButton activeCircBtn;

        public TouchpadCircularButton ClockWiseBtn
        {
            get => clockwiseBtn;
            set => clockwiseBtn = value;
        }

        public TouchpadCircularButton CounterClockwiseBtn
        {
            get => counterClockwiseBtn;
            set => counterClockwiseBtn = value;
        }

        private bool[] useParentCircButtons = new bool[2];
        public bool[] UseParentCircButtons => useParentCircButtons;

        private StickDeadZone deadMod;
        public StickDeadZone DeadMod => deadMod;

        private double sensitivity = DEFAULT_SENSITIVITY;
        public double Sensitivity
        {
            get => sensitivity;
            set => sensitivity = value;
        }

        // How rotation turns into output: the app's ticks (every 30 degrees divided by Sensitivity, several a poll
        // when the stick turns fast), or JoyShockMapper's SCROLL_WHEEL pulses.
        public enum CircularOutputMode
        {
            Ticks = 0,
            JsmPulses = 1,
        }

        public const double DefaultDegreesPerPulse = 30.0;
        public const double MaxDegreesPerPulse = 3600.0;

        // JoyShockMapper's MAGIC_TAP_DURATION (JoyShockMapper.h): a pulse is held at least this long.
        public const double PulseMilliseconds = 40.0;

        private CircularOutputMode outputMode = CircularOutputMode.Ticks;
        public CircularOutputMode OutputMode
        {
            get => outputMode;
            set => outputMode = Enum.IsDefined(typeof(CircularOutputMode), value) ? value : CircularOutputMode.Ticks;
        }

        // SCROLL_SENS: the degrees the stick turns for one pulse. A larger value gives fewer pulses.
        private double degreesPerPulse = DefaultDegreesPerPulse;
        public double DegreesPerPulse
        {
            get => degreesPerPulse;
            set => degreesPerPulse = double.IsFinite(value) && value > 0.0 ? Math.Min(value, MaxDegreesPerPulse) : degreesPerPulse;
        }

        // The pulse state (JoyShockMapper's ScrollAxis: _leftovers and _pressedBtn), and the action's own clock for
        // how long a pulse has been held.
        private double pulseLeftovers;
        private TouchpadCircularButton pulseButton;
        private double pulseClockMs;
        private double pulseStartMs;
        private TouchpadCircularButton pulsePress;
        private TouchpadCircularButton pulseRelease;

        private double xNorm = 0.0, yNorm = 0.0;
        private HapticsIntensity actionHapticsIntensity;
        public HapticsIntensity ActionHapticsIntensity
        {
            get => actionHapticsIntensity;
            set
            {
                actionHapticsIntensity = value;
                hapticsIntensityRatio = GetHapticsIntensityRatio(value);
            }
        }

        public StickCircular()
        {
            actionTypeName = ACTION_TYPE_NAME;

            OutputActionData clockwiseOutputAction =
                new OutputActionData(OutputActionData.ActionType.MouseWheel, (int)MouseWheelCodes.WheelDown);
            clockwiseOutputAction.OutputCodeStr = MouseWheelCodes.WheelDown.ToString();

            OutputActionData counterClockwiseOutputAction =
                new OutputActionData(OutputActionData.ActionType.MouseWheel, (int)MouseWheelCodes.WheelUp);
            counterClockwiseOutputAction.OutputCodeStr = MouseWheelCodes.WheelUp.ToString();

            changedProperties.Add(PropertyKeyStrings.SCROLL_BUTTON_1);
            changedProperties.Add(PropertyKeyStrings.SCROLL_BUTTON_2);

            clockwiseBtn = new TouchpadCircularButton();
            clockwiseBtn.ActionFuncs.AddRange(new ActionFunc[]
            {
                new NormalPressFunc(clockwiseOutputAction)
            });

            counterClockwiseBtn = new TouchpadCircularButton();
            counterClockwiseBtn.ActionFuncs.AddRange(new ActionFunc[]
            {
                new NormalPressFunc(counterClockwiseOutputAction),
            });

            deadMod = new StickDeadZone(DEFAULT_DEADZONE, 1.0, 0.0);
            hapticsIntensityRatio = GetHapticsIntensityRatio(actionHapticsIntensity);
        }

        public StickCircular(StickDefinition definition) : this()
        {
            this.stickDefinition = definition;
        }

        // JoyShockMapper's SCROLL_WHEEL (JoyShock.cpp processStick, bb69784, lines 1138-1158, and Stick.cpp
        // ScrollAxis::processScroll and reset): the angle the stick turned since the last poll, both after the dead zone,
        // is added up; past DegreesPerPulse a pulse presses the counter-clockwise (LLEFT, RLEFT) or clockwise (LRIGHT,
        // RRIGHT) binding for at least 40 ms, and one pulse's worth comes off the total. While a pulse is held the turning
        // still adds up, and the poll that releases it starts no new one. Back in the dead zone everything is released and
        // the total starts again. A poll whose previous position is exactly on an axis adds nothing, as in JoyShockMapper.
        private void PrepareJsmPulses(Mapper mapper, int axisXVal, int axisYVal)
        {
            pulseClockMs += mapper.CurrentLatency * 1000.0;
            pulsePress = pulseRelease = null;

            (int previousX, int previousY) = mapper.PreviousStickAxes;
            Processed(axisXVal, axisYVal, out double stickX, out double stickY);
            Processed(previousX, previousY, out double lastX, out double lastY);
            xNorm = stickX;
            yNorm = stickY;

            if (stickX == 0.0 && stickY == 0.0)
            {
                // ScrollAxis::reset.
                pulseLeftovers = 0.0;
                if (pulseButton != null) pulseRelease = pulseButton;
                pulseButton = null;
            }
            else if (lastX != 0.0 && lastY != 0.0)
            {
                double lastAngle = Math.Atan2(lastY, lastX) / Math.PI * 180.0;
                double angle = Math.Atan2(stickY, stickX) / Math.PI * 180.0;
                if (((lastAngle > 0) ^ (angle > 0)) && Math.Abs(angle - lastAngle) > 270.0)
                {
                    // Round the loop.
                    lastAngle = lastAngle > 0 ? lastAngle - 360.0 : lastAngle + 360.0;
                }

                ProcessScroll(angle - lastAngle);
            }

            active = pulsePress != null || pulseRelease != null;
            activeEvent = active;
        }

        // SCROLL_WHEEL on a virtual stick (the motion stick, the touch stick): the pulse held now, -1 counter-clockwise (left), 1 clockwise (right),
        // 0 none. The mapper presses the stick's left and right virtual buttons (MLEFT, MRIGHT, TLEFT, TRIGHT) for it.
        public int JsmPulseDirection => pulseButton == null ? 0 : ReferenceEquals(pulseButton, counterClockwiseBtn) ? -1 : 1;

        private void ProcessScroll(double distance)
        {
            pulseLeftovers += distance;
            if (pulseButton != null)
            {
                if (pulseClockMs - pulseStartMs < PulseMilliseconds)
                {
                    // Still pressed.
                    return;
                }

                // The pulse has lasted: release it, and start no new one this poll.
                pulseRelease = pulseButton;
                pulseButton = null;
            }
            else if (Math.Abs(pulseLeftovers) > degreesPerPulse)
            {
                pulseButton = pulseLeftovers > 0 ? counterClockwiseBtn : clockwiseBtn;
                pulsePress = pulseButton;
                pulseStartMs = pulseClockMs;
                pulseLeftovers = pulseLeftovers > 0 ? pulseLeftovers - degreesPerPulse : pulseLeftovers + degreesPerPulse;
            }
        }

        private void Processed(int axisXVal, int axisYVal, out double x, out double y)
        {
            int axisXMid = stickDefinition.xAxis.mid, axisYMid = stickDefinition.yAxis.mid;
            int axisXDir = axisXVal - axisXMid, axisYDir = axisYVal - axisYMid;
            int maxDirX = (axisXDir >= 0 ? stickDefinition.xAxis.max : stickDefinition.xAxis.min) - axisXMid;
            int maxDirY = (axisYDir >= 0 ? stickDefinition.yAxis.max : stickDefinition.yAxis.min) - axisYMid;
            deadMod.CalcOutValues(axisXDir, axisYDir, maxDirX, maxDirY, out x, out y);
        }

        private void EventJsmPulses(Mapper mapper)
        {
            if (pulseRelease != null)
            {
                pulseRelease.PrepareCircular(mapper, 0.0);
                pulseRelease.Event(mapper);
                if (feedbackActive)
                {
                    mapper.SetFeedback(mappingId, OFF_HAPTICS_INTENSITY_RATIO);
                    feedbackActive = false;
                }
            }

            if (pulsePress != null)
            {
                pulsePress.PrepareActions();
                pulsePress.PrepareCircular(mapper, 1.0);
                pulsePress.Event(mapper);
                mapper.SetFeedback(mappingId, hapticsIntensityRatio);
                feedbackActive = true;
            }

            pulsePress = pulseRelease = null;
            active = false;
            activeEvent = false;
        }

        private void ReleaseJsmPulses(Mapper mapper, bool resetState, bool ignoreReleaseActions)
        {
            if (pulseButton != null && pulseButton.active)
            {
                pulseButton.Release(mapper, resetState, ignoreReleaseActions);
            }

            pulseButton = pulsePress = pulseRelease = null;
            pulseLeftovers = 0.0;
        }

        public override void Prepare(Mapper mapper, int axisXVal, int axisYVal,
            bool alterState = true)
        {
            if (outputMode == CircularOutputMode.JsmPulses)
            {
                PrepareJsmPulses(mapper, axisXVal, axisYVal);
                return;
            }

            bool wasActive = this.xNorm != 0.0 || this.yNorm != 0.0;

            active = false;
            activeEvent = false;
            previousClickDir = currentClickDir;

            int axisXMid = stickDefinition.xAxis.mid, axisYMid = stickDefinition.yAxis.mid;
            int axisXDir = axisXVal - axisXMid, axisYDir = axisYVal - axisYMid;
            bool xNegative = axisXDir < 0;
            bool yNegative = axisYDir < 0;
            int maxDirX = (!xNegative ? stickDefinition.xAxis.max : stickDefinition.xAxis.min) - axisXMid;
            int maxDirY = (!yNegative ? stickDefinition.yAxis.max : stickDefinition.yAxis.min) - axisYMid;

            deadMod.CalcOutValues(axisXDir, axisYDir, maxDirX, maxDirY,
                out double xNorm, out double yNorm);

            bool inSafeZone = xNorm != 0.0 || yNorm != 0.0;
            bool isActive = inSafeZone;
            actionActive = isActive;

            if (!inSafeZone)
            {
                startAngleRad = 0;
                currentAngleRad = 0;
                travelAngleChangeRad = 0;
            }
            else if (isActive && !wasActive)
            {
                // Use raw axis values to find stick angle
                double angleRad = Math.Atan2(axisXDir, axisYDir);
                double angleDeg = (angleRad >= 0 ? angleRad : (2 * Math.PI + angleRad)) * 180 / Math.PI;

                startAngleRad = angleRad;
                currentAngleRad = angleRad;
                travelAngleChangeRad = 0;
            }
            else if (isActive)
            {
                double previousAngleRad = currentAngleRad;

                // Use raw axis values to find stick angle
                double angleRad = Math.Atan2(axisXDir, axisYDir);

                currentAngleRad = angleRad >= 0 ? angleRad : (2 * Math.PI + angleRad);
                double tempCurrentAngleRad = currentAngleRad;

                double diffAngle = tempCurrentAngleRad - previousAngleRad;
                // Negate wrapping between 0 to 2*PI. If change is larger than PI in one poll,
                // assume boundary change and adjust diffAngle accordingly
                if (diffAngle > Math.PI)
                {
                    diffAngle -= 2 * Math.PI;
                }
                else if (diffAngle < -Math.PI)
                {
                    diffAngle += 2 * Math.PI;
                }

                if (sensitivity != DEFAULT_SENSITIVITY)
                {
                    diffAngle *= sensitivity;
                }

                // Negate wrapping between PI to -PI on lower portion of Touchpad

                travelAngleChangeRad += diffAngle;
                partialFeedAngleChangedRad = travelAngleChangeRad;

                if (Math.Abs(travelAngleChangeRad) >= CLICK_RAD_THRESHOLD)
                {
                    active = true;
                    activeTicks = true;

                    currentClickDir = diffAngle > 0 ? ClickDirection.Clockwise : ClickDirection.CounterClockwise;
                }
                else if (!partialAngleFeedEngage &&
                    Math.Abs(partialFeedAngleChangedRad) >= (CLICK_RAD_THRESHOLD * 0.9))
                {
                    active = true;
                    partialAngleFeedEngage = true;
                    partialAngleFeedDone = false;
                }
            }
            else
            {
                startAngleRad = 0;
                currentAngleRad = 0;
                travelAngleChangeRad = 0;
                partialFeedAngleChangedRad = 0.0;
                partialAngleFeedEngage = false;
                partialAngleFeedDone = false;
            }

            this.xNorm = xNorm; this.yNorm = yNorm;
            active = true;
            activeEvent = true;
        }

        public override void Event(Mapper mapper)
        {
            if (outputMode == CircularOutputMode.JsmPulses)
            {
                EventJsmPulses(mapper);
                return;
            }

            // Check for previously activated output actions
            if (previousClickDir != currentClickDir || !activeTicks)
            {
                if (activeCircBtn != null)
                {
                    activeCircBtn.PrepareCircular(mapper, 0.0);
                    activeCircBtn.Event(mapper);

                }

                activeCircBtn = null;
            }

            if (!actionActive && feedbackActive)
            {
                mapper.SetFeedback(mappingId, OFF_HAPTICS_INTENSITY_RATIO);
                feedbackActive = false;
            }

            if (activeTicks)
            {

                TouchpadCircularButton tempBtn =
                    currentClickDir == ClickDirection.Clockwise ? clockwiseBtn : counterClockwiseBtn;

                int ticksSpeed = (int)(Math.Abs(travelAngleChangeRad) / CLICK_RAD_THRESHOLD);
                tempBtn.PrepareCircular(mapper, ticksSpeed);
                tempBtn.Event(mapper);
                activeCircBtn = tempBtn;
                mapper.SetFeedback(mappingId, hapticsIntensityRatio);

                travelAngleChangeRad = travelAngleChangeRad > 0 ?
                    travelAngleChangeRad - (ticksSpeed * CLICK_RAD_THRESHOLD) : travelAngleChangeRad + (ticksSpeed * CLICK_RAD_THRESHOLD);
                partialFeedAngleChangedRad = travelAngleChangeRad;

                activeTicks = false;
                feedbackActive = true;
                partialAngleFeedEngage = false;
                partialAngleFeedDone = false;
            }
            else if (partialAngleFeedEngage && !partialAngleFeedDone)
            {
                // Push a small bit of feedback for simulated resistance
                mapper.SetFeedback(mappingId, hapticsIntensityRatio * 0.25);
                partialAngleFeedDone = true;
            }

            active = false;
            activeEvent = false;
        }

        public override void Release(Mapper mapper, bool resetState = true, bool ignoreReleaseActions = false)
        {
            ReleaseJsmPulses(mapper, resetState, ignoreReleaseActions);
            if (activeCircBtn != null && activeCircBtn.active)
            {
                activeCircBtn.Release(mapper, resetState, ignoreReleaseActions);
            }

            if (feedbackActive)
            {
                mapper.SetFeedback(mappingId, OFF_HAPTICS_INTENSITY_RATIO);
                feedbackActive = false;
            }

            startAngleRad = 0;
            currentAngleRad = 0;
            travelAngleChangeRad = 0;
            partialAngleFeedEngage = false;
            partialFeedAngleChangedRad = 0.0;
            partialAngleFeedDone = false;
            currentClickDir = ClickDirection.Clockwise;
            xNorm = yNorm = 0.0;
            active = activeEvent = false;
        }

        public override void SoftRelease(Mapper mapper, MapAction checkAction, bool resetState = true)
        {
            if (pulseButton != null && !useParentCircButtons[pulseButton == clockwiseBtn ? 0 : 1])
            {
                ReleaseJsmPulses(mapper, resetState, false);
            }

            if (activeCircBtn != null && activeCircBtn.active &&
                !useParentCircButtons[(int)currentClickDir])
            {
                activeCircBtn.Release(mapper, resetState);
                if (feedbackActive)
                {
                    mapper.SetFeedback(mappingId, OFF_HAPTICS_INTENSITY_RATIO);
                    feedbackActive = false;
                }

                xNorm = yNorm = 0.0;

                startAngleRad = 0;
                currentAngleRad = 0;
                travelAngleChangeRad = 0;
                partialAngleFeedEngage = false;
                partialFeedAngleChangedRad = 0.0;
                partialAngleFeedDone = false;
                currentClickDir = ClickDirection.Clockwise;
            }
        }

        public override void SoftCopyFromParent(StickMapAction parentAction)
        {
            if (parentAction is StickCircular tempCirleAction)
            {
                base.SoftCopyFromParent(parentAction);

                tempCirleAction.NotifyPropertyChanged += TempCirleAction_NotifyPropertyChanged;

                // Determine the set with properties that should inherit
                // from the parent action
                IEnumerable<string> useParentProList =
                    fullPropertySet.Except(changedProperties);

                foreach (string parentPropType in useParentProList)
                {
                    switch (parentPropType)
                    {
                        case PropertyKeyStrings.NAME:
                            name = tempCirleAction.name;
                            break;
                        case PropertyKeyStrings.SCROLL_BUTTON_1:
                            useParentCircButtons[0] = true;
                            break;
                        case PropertyKeyStrings.SCROLL_BUTTON_2:
                            useParentCircButtons[1] = true;
                            break;
                        case PropertyKeyStrings.SENSITIVITY:
                            sensitivity = tempCirleAction.sensitivity;
                            break;
                        case PropertyKeyStrings.OUTPUT_MODE:
                            outputMode = tempCirleAction.outputMode;
                            break;
                        case PropertyKeyStrings.DEGREES_PER_PULSE:
                            degreesPerPulse = tempCirleAction.degreesPerPulse;
                            break;
                        case PropertyKeyStrings.DEAD_ZONE:
                            deadMod.DeadZone = tempCirleAction.deadMod.DeadZone;
                            break;
                        case PropertyKeyStrings.HAPTICS_INTENSITY:
                            ActionHapticsIntensity = tempCirleAction.actionHapticsIntensity;
                            break;
                        default:
                            break;
                    }
                }
            }
        }

        private void TempCirleAction_NotifyPropertyChanged(object sender, NotifyPropertyChangeArgs e)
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

            StickCircular tempCirleAction = parentAction as StickCircular;

            switch (propertyName)
            {
                case PropertyKeyStrings.NAME:
                    name = tempCirleAction.name;
                    break;
                case PropertyKeyStrings.SCROLL_BUTTON_1:
                    useParentCircButtons[0] = true;
                    break;
                case PropertyKeyStrings.SCROLL_BUTTON_2:
                    useParentCircButtons[1] = true;
                    break;
                case PropertyKeyStrings.SENSITIVITY:
                    sensitivity = tempCirleAction.sensitivity;
                    break;
                case PropertyKeyStrings.OUTPUT_MODE:
                    outputMode = tempCirleAction.outputMode;
                    break;
                case PropertyKeyStrings.DEGREES_PER_PULSE:
                    degreesPerPulse = tempCirleAction.degreesPerPulse;
                    break;
                case PropertyKeyStrings.DEAD_ZONE:
                    deadMod.DeadZone = tempCirleAction.deadMod.DeadZone;
                    break;
                case PropertyKeyStrings.HAPTICS_INTENSITY:
                    ActionHapticsIntensity = tempCirleAction.actionHapticsIntensity;
                    break;
                default:
                    break;
            }
        }

        public override StickMapAction DuplicateAction()
        {
            StickCircular copy = new StickCircular();
            copy.CopyBaseProps(this);
            copy.CopyBaseMapProps(this);
            copy.deadMod = new StickDeadZone(deadMod);
            copy.sensitivity = sensitivity;
            copy.outputMode = outputMode;
            copy.degreesPerPulse = degreesPerPulse;
            copy.ActionHapticsIntensity = actionHapticsIntensity;
            copy.clockwiseBtn = CopyCircularButton(clockwiseBtn);
            copy.counterClockwiseBtn = CopyCircularButton(counterClockwiseBtn);
            return copy;
        }

        private static TouchpadCircularButton CopyCircularButton(TouchpadCircularButton sourceBtn)
        {
            if (sourceBtn == null) return null;

            // ButtonAction.DuplicateAction returns a plain ButtonAction, which would
            // drop the circular button type these fields are declared as.
            TouchpadCircularButton copy = new TouchpadCircularButton();
            copy.CopyBaseProps(sourceBtn);
            foreach (ActionFunc func in sourceBtn.ActionFuncs)
            {
                copy.ActionFuncs.Add(ActionFuncCopyFactory.CopyFunc(func));
            }

            return copy;
        }
    }
}

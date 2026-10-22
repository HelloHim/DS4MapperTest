using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DS4MapperTest.StickModifiers;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Diagnostics;

namespace DS4MapperTest.StickActions
{
    public class StickPadAction : StickMapAction
    {
        public class PropertyKeyStrings
        {
            public const string NAME = "Name";

            public const string PAD_DIR_UP = "DirUp";
            public const string PAD_DIR_DOWN = "DirDown";
            public const string PAD_DIR_LEFT = "DirLeft";
            public const string PAD_DIR_RIGHT = "DirRight";

            public const string PAD_DIR_UPLEFT = "DirUpLeft";
            public const string PAD_DIR_UPRIGHT = "DirUpRight";
            public const string PAD_DIR_DOWNLEFT = "DirDownLeft";
            public const string PAD_DIR_DOWNRIGHT = "DirDownRight";

            public const string OUTER_RING_BUTTON = "OuterRingButton";

            public const string PAD_MODE = "PadMode";
            public const string DEAD_ZONE_TYPE = "DeadZoneType";
            public const string DEAD_ZONE = "DeadZone";
            public const string SEPARATE_AXIS_DEAD_ZONES = "SeparateAxisDeadZones";
            public const string DEAD_ZONE_X = "DeadZoneX";
            public const string DEAD_ZONE_Y = "DeadZoneY";
            public const string CIRCULAR_DEAD_ZONE = "CircularDeadZone";
            public const string MAX_ZONE = "MaxZone";
            public const string ROTATION = "Rotation";
            public const string DIAGONAL_RANGE = "DiagonalRange";

            public const string OUTER_RING_DEAD_ZONE = "OuterRingDeadZone";
            public const string OUTER_RING_INVERT = "OuterRingInvert";
            public const string INNER_RING_BUTTON = "InnerRingButton";
            public const string INNER_RING_DEAD_ZONE = "InnerRingDeadZone";
            public const string INNER_RING_INVERT = "InnerRingInvert";

            public const string COUNTER_MOVEMENT_ENABLED = "CounterMovementReleasePressEnabled";
            public const string COUNTER_MOVEMENT_USE_ARROW_KEYS = "UseArrowKeysForCounterMovementPresses";
            public const string COUNTER_MOVEMENT_PRESS_LENGTH_PRESET = "CounterMovementPressLengthPreset";
            public const string COUNTER_MOVEMENT_PRESS_LENGTH_MODE = "CounterPressLengthMode";
            public const string COUNTER_MOVEMENT_PRESS_LENGTH_FIXED_MS = "CounterPressLengthMs";
            public const string COUNTER_MOVEMENT_PRESS_LENGTH_VARIANCE_PERCENT = "CounterPressLengthVariancePercent";
            public const string COUNTER_MOVEMENT_PRESS_LENGTH_MIN_MS = "CounterPressLengthMinimumMs";
            public const string COUNTER_MOVEMENT_PRESS_LENGTH_MAX_MS = "CounterPressLengthMaximumMs";
            public const string COUNTER_MOVEMENT_START_DELAY_MODE = "CounterPressStartDelayMode";
            public const string COUNTER_MOVEMENT_START_DELAY_FIXED_MS = "CounterPressStartDelayMs";
            public const string COUNTER_MOVEMENT_START_DELAY_VARIANCE_PERCENT = "CounterPressStartDelayVariancePercent";
            public const string COUNTER_MOVEMENT_START_DELAY_MIN_MS = "CounterPressStartDelayMinimumMs";
            public const string COUNTER_MOVEMENT_START_DELAY_MAX_MS = "CounterPressStartDelayMaximumMs";
            // Kept under the counter-movement namespace so the serialised setting matches
            // the current UI label.
            public const string COUNTER_MOVEMENT_MIN_HOLD_MS = "CounterMovementMinimumHoldMs";
            public const string REQUIRED_STICK_DEFLECTION_THRESHOLD = "RequiredStickDeflectionThreshold";
        }

        private HashSet<string> fullPropertySet = new HashSet<string>()
        {
            PropertyKeyStrings.NAME,
            PropertyKeyStrings.PAD_MODE,
            PropertyKeyStrings.DEAD_ZONE_TYPE,
            PropertyKeyStrings.DEAD_ZONE,
            PropertyKeyStrings.SEPARATE_AXIS_DEAD_ZONES,
            PropertyKeyStrings.DEAD_ZONE_X,
            PropertyKeyStrings.DEAD_ZONE_Y,
            PropertyKeyStrings.CIRCULAR_DEAD_ZONE,
            PropertyKeyStrings.MAX_ZONE,
            PropertyKeyStrings.PAD_DIR_UP,
            PropertyKeyStrings.PAD_DIR_DOWN,
            PropertyKeyStrings.PAD_DIR_LEFT,
            PropertyKeyStrings.PAD_DIR_RIGHT,
            PropertyKeyStrings.PAD_DIR_UPLEFT,
            PropertyKeyStrings.PAD_DIR_UPRIGHT,
            PropertyKeyStrings.PAD_DIR_DOWNLEFT,
            PropertyKeyStrings.PAD_DIR_DOWNRIGHT,
            PropertyKeyStrings.OUTER_RING_BUTTON,
            PropertyKeyStrings.OUTER_RING_DEAD_ZONE,
            PropertyKeyStrings.OUTER_RING_INVERT,
            PropertyKeyStrings.INNER_RING_BUTTON,
            PropertyKeyStrings.INNER_RING_DEAD_ZONE,
            PropertyKeyStrings.INNER_RING_INVERT,
            PropertyKeyStrings.ROTATION,
            PropertyKeyStrings.DIAGONAL_RANGE,
            PropertyKeyStrings.COUNTER_MOVEMENT_ENABLED,
            PropertyKeyStrings.COUNTER_MOVEMENT_USE_ARROW_KEYS,
            PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_PRESET,
            PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_MODE,
            PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_FIXED_MS,
            PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_VARIANCE_PERCENT,
            PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_MIN_MS,
            PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_MAX_MS,
            PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_MODE,
            PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_FIXED_MS,
            PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_VARIANCE_PERCENT,
            PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_MIN_MS,
            PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_MAX_MS,
            PropertyKeyStrings.COUNTER_MOVEMENT_MIN_HOLD_MS,
            PropertyKeyStrings.REQUIRED_STICK_DEFLECTION_THRESHOLD,
        };

        public enum DPadMode : uint
        {
            Standard,
            EightWay,
            FourWayCardinal,
            FourWayDiagonal,
            // This is a UI selection marker. StickSideViewModel replaces the action with
            // StickAnalogEmulationAction before it can be processed or serialised.
            AnalogEmulation,
        }

        public enum PadRingSlot
        {
            Outer,
            Inner,
        }

        public enum DpadDirections : uint
        {
            Centered,
            Up = 1,
            Right = 2,
            UpRight = 3,
            Down = 4,
            DownRight = 6,
            Left = 8,
            UpLeft = 9,
            DownLeft = 12,
        }

        public const string ACTION_TYPE_NAME = "StickPadAction";

        // Cardinal direction codes. Use 0 for Centered and intermediate diagonals
        private AxisDirButton[] eventCodes4 = new AxisDirButton[13];
        private AxisDirButton[] usedFuncList;

        // Allow individual AxisDirButton instances to be overridden
        private AxisDirButton[] usedEventButtonsList = new AxisDirButton[13];

        private StickDeadZone deadMod;
        private DPadMode currentMode = DPadMode.Standard;
        private double xNorm = 0.0, yNorm = 0.0;
        private double prevXNorm = 0.0, prevYNorm = 0.0;
        private DpadDirections currentDir;
        private DpadDirections previousDir;
        // Specify the input state of the button
        private bool inputStatus;
        private AxisDirButton[] tmpBtnActions = new AxisDirButton[2];
        private Dictionary<AxisDirButton, DpadDirections> tmpActiveBtns = new Dictionary<AxisDirButton, DpadDirections>();
        private int[] tmpBtnDirs = new int[2];
        private List<AxisDirButton> removeBtnCandidates = new List<AxisDirButton>();

        /// <summary>
        /// A stick ring binding, modelled on JoyShockMapper's rings. The zone is measured across
        /// the usable stick range after the dead zone: 0 is the edge of the dead zone and 1 is
        /// full tilt. While the stick is out of the real dead zone the button is held at or beyond
        /// the zone, or, when inverted, inside it. Nothing ever fires inside the real dead zone.
        /// A ring with nothing bound does nothing.
        /// </summary>
        public sealed class RingZone
        {
            // JoyShockMapper's fixed ring radius.
            public const double DEFAULT_ZONE = 0.7;
            // JoyShockMapper's default OUTER ring fires beyond the radius and its INNER ring
            // fires inside it, so the inner ring starts out inverted.
            public const bool DEFAULT_OUTER_INVERT = false;
            public const bool DEFAULT_INNER_INVERT = true;
            private const double EPSILON = 1e-6;

            public AxisDirButton button = new AxisDirButton();
            public AxisDirButton usedButton;
            public bool invert;
            public double zone = DEFAULT_ZONE;
            public bool useParentButton;

            public RingZone(bool defaultInvert)
            {
                invert = defaultInvert;
            }

            /// <param name="outsideDeadZone">Whether the stick is out of the real stick dead zone</param>
            /// <param name="magnitude">Stick distance after the dead zone, 0 (dead zone edge) to 1 (full tilt)</param>
            public static bool IsActive(bool invert, double zone, bool outsideDeadZone, double magnitude)
            {
                if (!outsideDeadZone) return false;

                bool beyondZone = magnitude + EPSILON >= zone;
                return invert ? !beyondZone : beyondZone;
            }

            public bool IsActive(bool outsideDeadZone, double magnitude) =>
                IsActive(invert, zone, outsideDeadZone, magnitude);
        }

        private readonly RingZone outerRing = new RingZone(RingZone.DEFAULT_OUTER_INVERT);
        private readonly RingZone innerRing = new RingZone(RingZone.DEFAULT_INNER_INVERT);
        private double ringMagnitude;
        private bool ringOutsideDeadZone;

        public AxisDirButton OuterRingButton { get => outerRing.button; set => outerRing.button = value; }
        public double OuterRingDeadZone { get => outerRing.zone; set => outerRing.zone = Math.Clamp(value, 0.0, 1.0); }
        public bool OuterRingInvert { get => outerRing.invert; set => outerRing.invert = value; }
        public bool UsingParentOuterRingButton { get => outerRing.useParentButton; set => outerRing.useParentButton = value; }

        public AxisDirButton InnerRingButton { get => innerRing.button; set => innerRing.button = value; }
        public double InnerRingDeadZone { get => innerRing.zone; set => innerRing.zone = Math.Clamp(value, 0.0, 1.0); }
        public bool InnerRingInvert { get => innerRing.invert; set => innerRing.invert = value; }
        public bool UsingParentInnerRingButton { get => innerRing.useParentButton; set => innerRing.useParentButton = value; }

        private CounterMovementReleasePressProcessor counterMovementReleasePress = new CounterMovementReleasePressProcessor();
        public CounterMovementReleasePressProcessor CounterMovementReleasePress { get => counterMovementReleasePress; }

        public StickDeadZone DeadMod { get => deadMod; }
        public DPadMode CurrentMode { get => currentMode; set => currentMode = value; }
        public AxisDirButton[] EventCodes4 { get => eventCodes4; set => eventCodes4 = value; }

        // + = Clockwise. - = Counter-clockwise
        private int rotation;
        public int Rotation
        {
            get => rotation;
            set => rotation = value;
        }

        private const int DEFAULT_DIAGONAL_RANGE = 45;
        private int diagonalRange = DEFAULT_DIAGONAL_RANGE;
        public int DiagonalRange
        {
            get => diagonalRange;
            set => diagonalRange = value;
        }


        protected StickPadAction parentPadAction;
        protected bool useParentActions;
        protected bool[] useParentDataDraft2 = new bool[13];
        public bool[] UsingParentActionButton => useParentDataDraft2;

        public StickPadAction()
        {
            actionTypeName = ACTION_TYPE_NAME;
            stickDefinition = new StickDefinition(new StickDefinition.StickAxisData(), new StickDefinition.StickAxisData(), StickActionCodes.Empty);
            deadMod = new StickDeadZone(0.30, 1.0, 0.0);
            deadMod.DeadZoneType = StickDeadZone.DeadZoneTypes.Radial;
            FillDirectionButtons();
        }

        public StickPadAction(StickDefinition stickDefinition)
        {
            actionTypeName = ACTION_TYPE_NAME;
            this.stickDefinition = stickDefinition;
            deadMod = new StickDeadZone(0.30, 1.0, 0.0);
            deadMod.DeadZoneType = StickDeadZone.DeadZoneTypes.Radial;
            FillDirectionButtons();
        }

        public StickPadAction(StickPadAction parentAction)
        {
            actionTypeName = ACTION_TYPE_NAME;
            if (parentAction != null)
            {
                this.parentAction = parentAction;
                parentAction.hasLayeredAction = true;
                parentPadAction = parentAction;
                this.stickDefinition = new StickDefinition(parentAction.stickDefinition);
                this.deadMod = new StickDeadZone(parentAction.deadMod);
                mappingId = parentAction.mappingId;
                useParentActions = true;

                // Clone parentAction AxisDirButton instances so this layer owns
                // independent copies instead of aliasing the parent's objects
                int tempDir = (int)DpadDirections.Centered;
                foreach (AxisDirButton tempAction in parentAction.eventCodes4)
                {
                    AxisDirButton clonedAction = tempAction != null ?
                        (AxisDirButton)tempAction.DuplicateAction() : null;
                    usedEventButtonsList[tempDir] = clonedAction;
                    eventCodes4[tempDir] = clonedAction;
                    useParentDataDraft2[tempDir] = true;
                    tempDir++;
                }

                outerRing.useParentButton = true;
                innerRing.useParentButton = true;
                counterMovementReleasePress.Enabled = parentAction.counterMovementReleasePress.Enabled;
                counterMovementReleasePress.UseArrowKeysForCounterMovementPresses = parentAction.counterMovementReleasePress.UseArrowKeysForCounterMovementPresses;
                counterMovementReleasePress.PressLengthPreset = parentAction.counterMovementReleasePress.PressLengthPreset;
                counterMovementReleasePress.CounterPressLengthMinimumMs = parentAction.counterMovementReleasePress.CounterPressLengthMinimumMs;
                counterMovementReleasePress.CounterPressLengthMaximumMs = parentAction.counterMovementReleasePress.CounterPressLengthMaximumMs;
                counterMovementReleasePress.CounterPressStartDelayMinimumMs = parentAction.counterMovementReleasePress.CounterPressStartDelayMinimumMs;
                counterMovementReleasePress.CounterPressStartDelayMaximumMs = parentAction.counterMovementReleasePress.CounterPressStartDelayMaximumMs;
                counterMovementReleasePress.MinimumHoldMs = parentAction.counterMovementReleasePress.MinimumHoldMs;
                counterMovementReleasePress.ArmingThreshold = parentAction.counterMovementReleasePress.ArmingThreshold;
            }
        }

        private void FillDirectionButtons()
        {
            AxisDirButton.AxisDirection[] axisDirs = new AxisDirButton.AxisDirection[13]
            {
                AxisDirButton.AxisDirection.None, AxisDirButton.AxisDirection.YNeg, AxisDirButton.AxisDirection.XPos,
                AxisDirButton.AxisDirection.XY, AxisDirButton.AxisDirection.YPos, AxisDirButton.AxisDirection.None,
                AxisDirButton.AxisDirection.XY, AxisDirButton.AxisDirection.None, AxisDirButton.AxisDirection.XNeg,
                AxisDirButton.AxisDirection.XY, AxisDirButton.AxisDirection.None, AxisDirButton.AxisDirection.None,
                AxisDirButton.AxisDirection.XY,
            };
            for (int i = 0; i < eventCodes4.Length; i++)
            {
                AxisDirButton.AxisDirection tempDir = axisDirs[i];
                {
                    AxisDirButton tempBtn = new AxisDirButton();
                    tempBtn.Direction = axisDirs[i];
                    eventCodes4[i] = tempBtn;
                }
            }
        }

        public override void Prepare(Mapper mapper, int axisXVal, int axisYVal, bool alterState = true)
        {
            xNorm = 0.0; yNorm = 0.0;

            if (rotation != 0)
            {
                StickMethods.RotatedCoordinates(rotation, axisXVal, axisYVal,
                    stickDefinition, out axisXVal, out axisYVal);
            }

            int axisXMid = stickDefinition.xAxis.mid, axisYMid = stickDefinition.yAxis.mid;
            int axisXDir = axisXVal - axisXMid, axisYDir = axisYVal - axisYMid;
            bool xNegative = axisXDir < 0;
            bool yNegative = axisYDir < 0;
            int maxDirX = (!xNegative ? stickDefinition.xAxis.max : stickDefinition.xAxis.min) - axisXMid;
            int maxDirY = (!yNegative ? stickDefinition.yAxis.max : stickDefinition.yAxis.min) - axisYMid;
            bool inSafeZone;
            deadMod.CalcOutValues(axisXDir, axisYDir, maxDirX,
                    maxDirY, out xNorm, out yNorm);
            inSafeZone = deadMod.inSafeZone;

            // Ring zones compare the stick distance after the dead zone (0 at the dead zone edge,
            // 1 at full tilt), like JoyShockMapper, and only count out of the real dead zone.
            ringMagnitude = Math.Min(1.0, Math.Sqrt((xNorm * xNorm) + (yNorm * yNorm)));
            ringOutsideDeadZone = inSafeZone;
            ResolveRingButtons();

            if (inSafeZone)
            {
                {
                    DetermineDirection();
                }

                usedFuncList = eventCodes4;
            }
            else
            {
                currentDir = DpadDirections.Centered;

            }

            // Counter Movement Release Press sees the active D-Pad zone every tick (including the
            // ticks where the stick has already left the dead zone but is still physically
            // in motion) and may mask components out of currentDir while a pulse is
            // suppressing the stick's own returning direction. DetermineDirection already
            // applies the selected D-Pad sub-mode and hysteresis/diagonal range logic.
            currentDir = counterMovementReleasePress.Prepare(mapper, axisXDir, axisYDir, maxDirX, maxDirY, currentDir);

            {
                active = true;
                activeEvent = true;
                inputStatus = currentDir != DpadDirections.Centered;
            }
        }

        // A layered action shares its parent's ring button until the layer binds its own.
        private void ResolveRingButtons()
        {
            outerRing.usedButton = useParentActions && outerRing.useParentButton && parentPadAction != null ?
                parentPadAction.outerRing.button : outerRing.button;
            innerRing.usedButton = useParentActions && innerRing.useParentButton && parentPadAction != null ?
                parentPadAction.innerRing.button : innerRing.button;
        }

        private void EvaluateRing(Mapper mapper, RingZone ring)
        {
            AxisDirButton button = ring.usedButton;
            if (button == null) return;

            bool zoneActive = ring.IsActive(ringOutsideDeadZone, ringMagnitude);

            // Nothing bound: nothing to hold or release.
            if (button.ActionFuncs.Count == 0 && !button.active) return;

            // Treat as boolean button
            button.Prepare(mapper, zoneActive);
            if (button.active)
            {
                button.Event(mapper);
            }
        }

        private static void ReleaseRing(Mapper mapper, RingZone ring, bool resetState,
            bool ignoreReleaseActions)
        {
            ring.usedButton?.Release(mapper, resetState, ignoreReleaseActions);
        }

        // Only release a ring button the new layer action will not keep using itself.
        private static void SoftReleaseRing(Mapper mapper, RingZone ring, RingZone checkRing,
            bool resetState)
        {
            if (ring.usedButton == null || !ring.usedButton.active) return;

            if (!ring.useParentButton || checkRing == null || checkRing.usedButton != ring.usedButton)
            {
                ring.usedButton.Release(mapper, resetState);
            }
        }

        public override unsafe void Event(Mapper mapper)
        {
            int previousDirNum = (int)previousDir;

            // Release old buttons
            if (previousDir != DpadDirections.Centered)
            {
                bool onlyCardinal = previousDirNum % 3 != 0;
                if (onlyCardinal)
                {
                    AxisDirButton data = null;
                    if (currentMode == DPadMode.Standard)
                    {
                        if ((previousDir & currentDir) == 0)
                        {
                            data = usedFuncList[previousDirNum];
                        }
                    }
                    else if (currentMode == DPadMode.EightWay)
                    {
                        if (previousDir != currentDir)
                        {
                            data = usedFuncList[previousDirNum];
                        }
                    }
                    else if (currentMode == DPadMode.FourWayCardinal)
                    {
                        if ((previousDir == DpadDirections.Up) &&
                            (currentDir != DpadDirections.Up && currentDir != DpadDirections.UpRight))
                        {
                            // Map Up or UpRight to output Up direction
                            data = usedFuncList[previousDirNum];
                        }
                        else if ((previousDir == DpadDirections.Right) &&
                            (currentDir != DpadDirections.Right && currentDir != DpadDirections.DownRight))
                        {
                            // Map Right or DownRight to output Right direction
                            data = usedFuncList[previousDirNum];
                        }
                        else if ((previousDir == DpadDirections.Down) &&
                            (currentDir != DpadDirections.Down && currentDir != DpadDirections.DownLeft))
                        {
                            // Map Down or DownLeft to output Down direction
                            data = usedFuncList[previousDirNum];
                        }
                        else if ((previousDir == DpadDirections.Left) &&
                            (currentDir != DpadDirections.Left && currentDir != DpadDirections.UpLeft))
                        {
                            // Map Left or UpLeft to output Left direction
                            data = usedFuncList[previousDirNum];
                        }
                    }
                    else if (currentMode == DPadMode.FourWayDiagonal)
                    {
                        if (previousDir == DpadDirections.UpRight && currentDir != DpadDirections.UpRight)
                        {
                            data = usedFuncList[previousDirNum];
                        }
                        else if (previousDir == DpadDirections.DownRight && currentDir != DpadDirections.DownRight)
                        {
                            data = usedFuncList[previousDirNum];
                        }
                        else if (previousDir == DpadDirections.DownLeft && currentDir != DpadDirections.DownLeft)
                        {
                            data = usedFuncList[previousDirNum];
                        }
                        else if (previousDir == DpadDirections.UpLeft && currentDir != DpadDirections.UpLeft)
                        {
                            data = usedFuncList[previousDirNum];
                        }
                    }

                    if (data != null)
                    {
                        data.PrepareAnalog(mapper, 0.0, 0.0);
                        data.Event(mapper);

                        if (!data.active)
                        {
                            tmpActiveBtns.Remove(data);
                        }
                    }
                }
                else if (!onlyCardinal)
                {
                    int tempDir;
                    tmpBtnActions[0] = tmpBtnActions[1] = null;
                    int i = 0;

                    if (currentMode == DPadMode.Standard)
                    {
                        if ((previousDir & DpadDirections.Up) != 0 && (currentDir & DpadDirections.Up) == 0)
                        {
                            tempDir = (int)DpadDirections.Up;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if ((previousDir & DpadDirections.Down) != 0 && (currentDir & DpadDirections.Down) == 0)
                        {
                            tempDir = (int)DpadDirections.Down;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }

                        if ((previousDir & DpadDirections.Left) != 0 && (currentDir & DpadDirections.Left) == 0)
                        {
                            tempDir = (int)DpadDirections.Left;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if ((previousDir & DpadDirections.Right) != 0 && (currentDir & DpadDirections.Right) == 0)
                        {
                            tempDir = (int)DpadDirections.Right;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                    }
                    else if (currentMode == DPadMode.EightWay)
                    {
                        if (previousDir != currentDir)
                        {
                            tmpBtnActions[i] = usedFuncList[(int)previousDir]; i++;
                        }
                    }
                    else if (currentMode == DPadMode.FourWayCardinal)
                    {
                        if ((previousDir == DpadDirections.Up || previousDir == DpadDirections.UpRight) &&
                            (currentDir != DpadDirections.Up && currentDir != DpadDirections.UpRight))
                        {
                            // Map Up or UpRight to output Up direction
                            tempDir = (int)DpadDirections.Up;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if ((previousDir == DpadDirections.Right || previousDir == DpadDirections.DownRight) &&
                            (currentDir != DpadDirections.Right && currentDir != DpadDirections.DownRight))
                        {
                            // Map Right or DownRight to output Right direction
                            tempDir = (int)DpadDirections.Right;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if ((previousDir == DpadDirections.Down || previousDir == DpadDirections.DownLeft) &&
                            (currentDir != DpadDirections.Down && currentDir != DpadDirections.DownLeft))
                        {
                            // Map Down or DownLeft to output Down direction
                            tempDir = (int)DpadDirections.Down;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if ((previousDir == DpadDirections.Left || previousDir == DpadDirections.UpLeft) &&
                            (currentDir != DpadDirections.Left && currentDir != DpadDirections.UpLeft))
                        {
                            tempDir = (int)DpadDirections.Left;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                    }
                    else if (currentMode == DPadMode.FourWayDiagonal)
                    {
                        if (previousDir == DpadDirections.UpRight && currentDir != DpadDirections.UpRight)
                        {
                            tempDir = (int)DpadDirections.UpRight;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if (previousDir == DpadDirections.DownRight && currentDir != DpadDirections.DownRight)
                        {
                            tempDir = (int)DpadDirections.DownRight;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if (previousDir == DpadDirections.DownLeft && currentDir != DpadDirections.DownLeft)
                        {
                            tempDir = (int)DpadDirections.DownLeft;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if (previousDir == DpadDirections.UpLeft && currentDir != DpadDirections.UpLeft)
                        {
                            tempDir = (int)DpadDirections.UpLeft;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                    }

                    AxisDirButton data = null;
                    if (tmpBtnActions[0] != null)
                    {
                        data = tmpBtnActions[0];
                        data.PrepareAnalog(mapper, 0.0, 0.0);
                        data.Event(mapper);

                        if (!data.active)
                        {
                            tmpActiveBtns.Remove(data);
                        }
                    }
                    
                    if (tmpBtnActions[1] != null)
                    {
                        data = tmpBtnActions[1];
                        data.PrepareAnalog(mapper, 0.0, 0.0);
                        data.Event(mapper);

                        if (!data.active)
                        {
                            tmpActiveBtns.Remove(data);
                        }
                    }
                }
            }

            EvaluateRing(mapper, outerRing);
            EvaluateRing(mapper, innerRing);

            // Activate new buttons
            int currentDirNum = (int)currentDir;
            if (currentDir != DpadDirections.Centered)
            {
                bool onlyCardinal = currentDirNum % 3 != 0;
                bool changedDir = previousDir != currentDir;
                if (onlyCardinal)
                {
                    AxisDirButton data = null;
                    if (currentMode == DPadMode.Standard)
                    {
                            data = usedFuncList[currentDirNum];
                    }
                    else if (currentMode == DPadMode.EightWay)
                    {
                            data = usedFuncList[currentDirNum];
                    }
                    else if (currentMode == DPadMode.FourWayCardinal)
                    {
                        if (currentDir == DpadDirections.Up)// &&
                            //(previousDir != DpadDirections.Up && previousDir != DpadDirections.UpRight))
                        {
                            data = usedFuncList[currentDirNum];
                        }
                        else if (currentDir == DpadDirections.Right)// &&
                            //(previousDir != DpadDirections.Right && previousDir != DpadDirections.DownRight))
                        {
                            data = usedFuncList[currentDirNum];
                        }
                        else if (currentDir == DpadDirections.Down)// &&
                            //(previousDir != DpadDirections.Down && previousDir != DpadDirections.DownLeft))
                        {
                            data = usedFuncList[currentDirNum];
                        }
                        else if (currentDir == DpadDirections.Left)// &&
                            //(previousDir != DpadDirections.Left && previousDir != DpadDirections.UpLeft))
                        {
                            data = usedFuncList[currentDirNum];
                        }
                    }
                    else if (currentMode == DPadMode.FourWayDiagonal)
                    {
                        if (currentDir == DpadDirections.UpRight)
                        {
                            data = usedFuncList[currentDirNum];
                        }
                        else if (currentDir == DpadDirections.DownRight)
                        {
                            data = usedFuncList[currentDirNum];
                        }
                        else if (currentDir == DpadDirections.DownLeft)
                        {
                            data = usedFuncList[currentDirNum];
                        }
                        else if (currentDir == DpadDirections.UpLeft)
                        {
                            data = usedFuncList[currentDirNum];
                        }
                    }

                    if (data != null)
                    {
                        data.PrepareAnalog(mapper, ButtonAxisValue(data), ButtonAxisUnitValue(data));
                        data.Event(mapper);

                        if (changedDir && !tmpActiveBtns.ContainsKey(data))
                        {
                            tmpActiveBtns.Add(data, currentDir);
                        }
                    }
                }
                else if (!onlyCardinal)
                {
                    int tempDir;
                    tmpBtnActions[0] = tmpBtnActions[1] = null;
                    int i = 0;
                    AxisDirButton data = null;

                    if (currentMode == DPadMode.Standard)
                    {
                        if ((currentDir & DpadDirections.Up) != 0)// && (previousDir & DpadDirections.Up) == 0)
                        {
                            tempDir = (int)DpadDirections.Up;
                            tmpBtnDirs[i] = tempDir;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if ((currentDir & DpadDirections.Down) != 0)// && (previousDir & DpadDirections.Down) == 0)
                        {
                            tempDir = (int)DpadDirections.Down;
                            tmpBtnDirs[i] = tempDir;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }

                        if ((currentDir & DpadDirections.Left) != 0)// && (previousDir & DpadDirections.Left) == 0)
                        {
                            tempDir = (int)DpadDirections.Left;
                            tmpBtnDirs[i] = tempDir;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if ((currentDir & DpadDirections.Right) != 0)// && (previousDir & DpadDirections.Right) == 0)
                        {
                            tempDir = (int)DpadDirections.Right;
                            tmpBtnDirs[i] = tempDir;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                    }
                    else if (currentMode == DPadMode.EightWay)
                    {
                            tmpBtnDirs[i] = (int)currentDir;
                            tmpBtnActions[i] = usedFuncList[(int)currentDir]; i++;
                    }
                    else if (currentMode == DPadMode.FourWayCardinal)
                    {
                        if (currentDir == DpadDirections.Up || currentDir == DpadDirections.UpRight)
                        {
                            // Map Up or UpRight to output Up direction
                            tempDir = (int)DpadDirections.Up;
                            tmpBtnDirs[i] = tempDir;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if (currentDir == DpadDirections.Right || currentDir == DpadDirections.DownRight)
                        {
                            // Map Right or DownRight to output Right direction
                            tempDir = (int)DpadDirections.Right;
                            tmpBtnDirs[i] = tempDir;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if (currentDir == DpadDirections.Down || currentDir == DpadDirections.DownLeft)
                        {
                            // Map Down or DownLeft to output Down direction
                            tempDir = (int)DpadDirections.Down;
                            tmpBtnDirs[i] = tempDir;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if (currentDir == DpadDirections.Left || currentDir == DpadDirections.UpLeft)
                        {
                            // Map Left or UpLeft to output Left direction
                            tempDir = (int)DpadDirections.Left;
                            tmpBtnDirs[i] = tempDir;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                    }
                    else if (currentMode == DPadMode.FourWayDiagonal)
                    {
                        if (currentDir == DpadDirections.UpRight || currentDir == DpadDirections.UpRight)
                        {
                            tempDir = (int)DpadDirections.UpRight;
                            tmpBtnDirs[i] = tempDir;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if (currentDir == DpadDirections.DownRight)
                        {
                            tempDir = (int)DpadDirections.DownRight;
                            tmpBtnDirs[i] = tempDir;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if (currentDir == DpadDirections.DownLeft)
                        {
                            tempDir = (int)DpadDirections.DownLeft;
                            tmpBtnDirs[i] = tempDir;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                        else if (currentDir == DpadDirections.UpLeft)
                        {
                            tempDir = (int)DpadDirections.UpLeft;
                            tmpBtnDirs[i] = tempDir;
                            tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                        }
                    }


                    if (tmpBtnActions[0] != null)
                    {
                        data = tmpBtnActions[0];
                        data.PrepareAnalog(mapper, ButtonAxisValue(data), ButtonAxisUnitValue(data));
                        data.Event(mapper);

                        if (changedDir && !tmpActiveBtns.ContainsKey(data))
                        {
                            tmpActiveBtns.Add(data, (DpadDirections)tmpBtnDirs[0]);
                        }
                    }
                    
                    if (tmpBtnActions[1] != null)
                    {
                        data = tmpBtnActions[1];
                        data.PrepareAnalog(mapper, ButtonAxisValue(data), ButtonAxisUnitValue(data));
                        data.Event(mapper);

                        if (changedDir && !tmpActiveBtns.ContainsKey(data))
                        {
                            tmpActiveBtns.Add(data, (DpadDirections)tmpBtnDirs[1]);
                        }
                    }
                }
            }
            else if (tmpActiveBtns.Count > 0)
            {
                foreach (KeyValuePair<AxisDirButton, DpadDirections> pair in tmpActiveBtns)
                {
                    AxisDirButton data = pair.Key;
                    if (data != null)
                    {
                        data.PrepareAnalog(mapper, 0.0, 0.0);
                        data.Event(mapper);

                        if (!data.active)
                        {
                            removeBtnCandidates.Add(data);
                        }
                    }
                }

                foreach(AxisDirButton removeBtn in removeBtnCandidates)
                {
                    tmpActiveBtns.Remove(removeBtn);
                }

                removeBtnCandidates.Clear();
            }

            counterMovementReleasePress.Event(mapper, eventCodes4);

            prevXNorm = xNorm; prevYNorm = yNorm;
            previousDir = currentDir;
            bool ringBtnActive = (outerRing.usedButton != null && outerRing.usedButton.active) ||
                (innerRing.usedButton != null && innerRing.usedButton.active);
            active = currentDir != DpadDirections.Centered || ringBtnActive ||
                tmpActiveBtns.Count > 0;
            activeEvent = false;
        }


        public override void Release(Mapper mapper, bool resetState = true, bool ignoreReleaseActions = false)
        {
            counterMovementReleasePress.Cleanup(mapper, eventCodes4);

            if (active || tmpActiveBtns.Count > 0)
            {
                ReleaseRing(mapper, outerRing, resetState, ignoreReleaseActions);
                ReleaseRing(mapper, innerRing, resetState, ignoreReleaseActions);

                foreach (KeyValuePair<AxisDirButton, DpadDirections> pair in tmpActiveBtns)
                {
                    AxisDirButton data = pair.Key;

                    if (data != null)
                    {
                        data.Release(mapper, resetState, ignoreReleaseActions);
                    }
                }

                currentDir = DpadDirections.Centered;
                previousDir = currentDir;
            }

            inputStatus = false;

            if (resetState)
            {
                stateData.Reset();
            }
        }

        public void ReleaseOld(Mapper mapper, bool resetState = true)
        {
            if (currentDir != DpadDirections.Centered)
            {
                ReleaseRing(mapper, outerRing, resetState, false);
                ReleaseRing(mapper, innerRing, resetState, false);

                int currentDirNum = (int)currentDir;
                if (currentDirNum % 3 != 0)
                {
                    if (currentMode == DPadMode.Standard ||
                        currentMode == DPadMode.EightWay)
                    {
                        AxisDirButton data = usedFuncList[currentDirNum];
                        if (data != null)
                        {
                            data.PrepareAnalog(mapper, 0.0, 0.0);
                            data.Event(mapper);
                        }
                    }
                    else if (currentMode == DPadMode.FourWayCardinal)
                    {
                        ReleaseFourWayCardinalEvents(mapper);
                    }
                }
                else
                {
                    if (currentMode == DPadMode.Standard)
                    {
                        ReleaseStandardDiagonalEvents(mapper);
                    }
                    else if (currentMode == DPadMode.EightWay)
                    {
                        AxisDirButton data = usedFuncList[currentDirNum];
                        if (data != null)
                        {
                            data.PrepareAnalog(mapper, 0.0, 0.0);
                            data.Event(mapper);
                        }
                    }
                    else if (currentMode == DPadMode.FourWayCardinal)
                    {
                        ReleaseFourWayCardinalEvents(mapper);
                    }
                }

                currentDir = DpadDirections.Centered;
                previousDir = currentDir;
            }

            if (resetState)
            {
                stateData.Reset();
            }
        }

        public override void SoftRelease(Mapper mapper, MapAction checkAction,
            bool resetState = true)
        {
            counterMovementReleasePress.Cleanup(mapper, eventCodes4);

            if (active || tmpActiveBtns.Count > 0)
            {
                StickPadAction checkStickAction = checkAction as StickPadAction;

                SoftReleaseRing(mapper, outerRing, checkStickAction?.outerRing, resetState);
                SoftReleaseRing(mapper, innerRing, checkStickAction?.innerRing, resetState);

                foreach (KeyValuePair<AxisDirButton, DpadDirections> pair in tmpActiveBtns)
                {
                    AxisDirButton data = pair.Key;
                    DpadDirections dir = pair.Value;

                    int dirNum = (int)dir;

                    if (data != null && !useParentDataDraft2[dirNum])
                    {
                        data.Release(mapper, resetState);
                    }
                    else if (data != null && checkStickAction != null &&
                        checkStickAction.usedFuncList[dirNum] != data)
                    {
                        data.Release(mapper, resetState);
                    }
                }

                currentDir = DpadDirections.Centered;
                previousDir = currentDir;
            }

            inputStatus = false;

            if (resetState)
            {
                stateData.Reset();
            }
        }

        public void SoftReleaseOld(Mapper mapper, MapAction checkAction,
            bool resetState = true)
        {
            if (currentDir != DpadDirections.Centered)
            {
                StickPadAction checkStickAction = checkAction as StickPadAction;

                SoftReleaseRing(mapper, outerRing, checkStickAction?.outerRing, resetState);
                SoftReleaseRing(mapper, innerRing, checkStickAction?.innerRing, resetState);

                int currentDirNum = (int)currentDir;
                if (currentDirNum % 3 != 0)
                {
                    if (currentMode == DPadMode.Standard ||
                        currentMode == DPadMode.EightWay)
                    {
                        AxisDirButton data = usedFuncList[currentDirNum];
                        if (data != null && !useParentDataDraft2[currentDirNum])
                        {
                            data.PrepareAnalog(mapper, 0.0, 0.0);
                            data.Event(mapper);
                        }
                        else if (data != null && checkStickAction != null &&
                            checkStickAction.usedFuncList[currentDirNum] != data)
                        {
                            data.PrepareAnalog(mapper, 0.0, 0.0);
                            data.Event(mapper);
                        }
                    }
                    else if (currentMode == DPadMode.FourWayCardinal)
                    {
                        ReleaseFourWayCardinalEvents(mapper, true, checkStickAction);
                    }
                }
                else
                {
                    if (currentMode == DPadMode.Standard)
                    {
                        ReleaseStandardDiagonalEvents(mapper, checkSoft: true, checkStickAction: checkStickAction);
                    }
                    else if (currentMode == DPadMode.EightWay)
                    {
                        AxisDirButton data = usedFuncList[currentDirNum];
                        if (data != null && !useParentDataDraft2[currentDirNum])
                        {
                            data.PrepareAnalog(mapper, 0.0, 0.0);
                            data.Event(mapper);
                        }
                        else if (data != null && checkStickAction != null &&
                            checkStickAction.usedFuncList[currentDirNum] != data)
                        {
                            data.PrepareAnalog(mapper, 0.0, 0.0);
                            data.Event(mapper);
                        }

                    }
                    else if (currentMode == DPadMode.FourWayCardinal)
                    {
                        ReleaseFourWayCardinalEvents(mapper, true, checkStickAction);
                    }
                }

                currentDir = DpadDirections.Centered;
                previousDir = currentDir;
            }

            if (resetState)
            {
                stateData.Reset();
            }
        }

        private void ReleaseStandardDiagonalEvents(Mapper mapper, bool checkSoft=false,
            StickPadAction checkStickAction = null)
        {
            int tempDir;
            int outDir = 0; int outDir2 = 0;
            tmpBtnActions[0] = tmpBtnActions[1] = null;
            int i = 0;
            if ((currentDir & DpadDirections.Up) != 0)
            {
                tempDir = (int)DpadDirections.Up;
                tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                outDir = tempDir;
            }
            else if ((currentDir & DpadDirections.Down) != 0)
            {
                tempDir = (int)DpadDirections.Down;
                tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                outDir = tempDir;
            }

            if ((currentDir & DpadDirections.Left) != 0)
            {
                tempDir = (int)DpadDirections.Left;
                tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                if (i == 0)
                {
                    outDir = tempDir;
                }
                else
                {
                    outDir2 = tempDir;
                }
            }
            else if ((currentDir & DpadDirections.Right) != 0)
            {
                tempDir = (int)DpadDirections.Right;
                tmpBtnActions[i] = usedFuncList[tempDir]; i++;
                if (i == 0)
                {
                    outDir = tempDir;
                }
                else
                {
                    outDir2 = tempDir;
                }
            }

            AxisDirButton data = null;
            if (tmpBtnActions[0] != null)
            {
                data = tmpBtnActions[0];

                if (!(checkSoft && useParentDataDraft2[outDir]))
                {
                    data.PrepareAnalog(mapper, 0.0, 0.0);
                    data.Event(mapper);
                }
                else if (checkSoft && checkStickAction != null &&
                    checkStickAction.usedFuncList[outDir] != data)
                {
                    data.PrepareAnalog(mapper, 0.0, 0.0);
                    data.Event(mapper);
                }
            }

            if (tmpBtnActions[1] != null)
            {
                data = tmpBtnActions[1];

                if (!(checkSoft && useParentDataDraft2[outDir2]))
                {
                    data.PrepareAnalog(mapper, 0.0, 0.0);
                    data.Event(mapper);
                }
                else if (checkSoft && checkStickAction != null &&
                    checkStickAction.usedFuncList[outDir2] != data)
                {
                    data.PrepareAnalog(mapper, 0.0, 0.0);
                    data.Event(mapper);
                }
            }
        }

        private void ReleaseFourWayCardinalEvents(Mapper mapper, bool checkSoft=false, StickPadAction checkStickAction = null)
        {
            AxisDirButton data = null;
            int currentDirNum = (int)currentDir;
            int outDir = 0;
            if (currentDir == DpadDirections.Up || currentDir == DpadDirections.UpRight)
            {
                outDir = (int)DpadDirections.Up;
                data = usedFuncList[outDir];
            }
            else if (currentDir == DpadDirections.Right || currentDir == DpadDirections.DownRight)
            {
                outDir = (int)DpadDirections.Right;
                data = usedFuncList[outDir];
            }
            else if (currentDir == DpadDirections.Down || currentDir == DpadDirections.DownLeft)
            {
                outDir = (int)DpadDirections.Down;
                data = usedFuncList[outDir];
            }
            else if (currentDir == DpadDirections.Left || currentDir == DpadDirections.UpLeft)
            {
                outDir = (int)DpadDirections.Left;
                data = usedFuncList[outDir];
            }

            if (data != null)
            {
                if (!(checkSoft && useParentDataDraft2[outDir]))
                {
                    data.PrepareAnalog(mapper, 0.0, 0.0);
                    data.Event(mapper);
                }
                else if (checkSoft && checkStickAction != null &&
                    checkStickAction.usedFuncList[outDir] != data)
                {
                    data.PrepareAnalog(mapper, 0.0, 0.0);
                    data.Event(mapper);
                }
            }
        }

        private void DetermineDirection()
        {
            if (xNorm == 0.0 && yNorm == 0.0)
            {
                currentDir = DpadDirections.Centered;
            }
            else
            {
                if (currentMode != DPadMode.FourWayDiagonal)
                {

                    double currentDiagonalRange = diagonalRange;
                    double currentCardinalRange = 90.0 - currentDiagonalRange;
                    double CARDINAL_HALF_RANGE = currentCardinalRange / 2.0;

                    double upLeftEnd = 360 - CARDINAL_HALF_RANGE;
                    double upRightBegin = CARDINAL_HALF_RANGE;
                    double rightBegin = upRightBegin + currentDiagonalRange;
                    double downRightBegin = rightBegin + currentCardinalRange;
                    double downBegin = downRightBegin + currentDiagonalRange;
                    double downLeftBegin = downBegin + currentCardinalRange;
                    double leftBegin = downLeftBegin + currentDiagonalRange;
                    double upLeftBegin = leftBegin + currentCardinalRange;

                    double angleRad = Math.Atan2(xNorm, yNorm);
                    double angle = (angleRad >= 0 ? angleRad : (2 * Math.PI + angleRad)) * 180 / Math.PI;

                    if (angle == 0.0)
                    {
                        currentDir = DpadDirections.Up;
                    }
                    else if (angle > upLeftEnd || angle < upRightBegin)
                    {
                        currentDir = DpadDirections.Up;
                    }
                    else if (angle >= upRightBegin && angle < rightBegin)
                    {
                        currentDir = DpadDirections.UpRight;
                    }
                    else if (angle >= rightBegin && angle < downRightBegin)
                    {
                        currentDir = DpadDirections.Right;
                    }
                    else if (angle >= downRightBegin && angle < downBegin)
                    {
                        currentDir = DpadDirections.DownRight;
                    }
                    else if (angle >= downBegin && angle < downLeftBegin)
                    {
                        currentDir = DpadDirections.Down;
                    }
                    else if (angle >= downLeftBegin && angle < leftBegin)
                    {
                        currentDir = DpadDirections.DownLeft;
                    }
                    else if (angle >= leftBegin && angle < upLeftBegin)
                    {
                        currentDir = DpadDirections.Left;
                    }
                    else if (angle >= upLeftBegin && angle <= upLeftEnd)
                    {
                        currentDir = DpadDirections.UpLeft;
                    }
                }
                else if (currentMode == DPadMode.FourWayDiagonal)
                {
                    double currentDiagonalRange = 90;
                    double currentCardinalRange = 90.0 - currentDiagonalRange;
                    double CARDINAL_HALF_RANGE = currentCardinalRange / 2.0;

                    double upRightBegin = 0;
                    double downRightBegin = upRightBegin + currentDiagonalRange;
                    double downLeftBegin = downRightBegin + currentDiagonalRange;
                    double upLeftBegin = downLeftBegin + currentDiagonalRange;

                    double angleRad = Math.Atan2(xNorm, yNorm);
                    double angle = (angleRad >= 0 ? angleRad : (2 * Math.PI + angleRad)) * 180 / Math.PI;

                    if (angle == 0.0)
                    {
                        currentDir = DpadDirections.Up;
                    }
                    else if (angle > upRightBegin && angle < downRightBegin)
                    {
                        currentDir = DpadDirections.UpRight;
                    }
                    else if (angle >= downRightBegin && angle < downLeftBegin)
                    {
                        currentDir = DpadDirections.DownRight;
                    }
                    else if (angle >= downLeftBegin && angle < upLeftBegin)
                    {
                        currentDir = DpadDirections.DownLeft;
                    }
                    else if (angle >= upLeftBegin && angle < 360)
                    {
                        currentDir = DpadDirections.UpLeft;
                    }
                }
            }

        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double ButtonAxisValue(AxisDirButton button)
        {
            double result = 0.0;
            switch (button.Direction)
            {
                case AxisDirButton.AxisDirection.None:
                    break;
                case AxisDirButton.AxisDirection.XNeg:
                    result = xNorm;
                    break;
                case AxisDirButton.AxisDirection.XPos:
                    result = xNorm;
                    break;
                case AxisDirButton.AxisDirection.YNeg:
                    result = yNorm;
                    break;
                case AxisDirButton.AxisDirection.YPos:
                    result = yNorm;
                    break;
                case AxisDirButton.AxisDirection.XY:
                    result = Math.Sqrt((xNorm * xNorm) + (yNorm * yNorm));
                    break;
                default:
                    break;
            }

            result = Math.Abs(result);
            return result;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double ButtonAxisUnitValue(AxisDirButton button)
        {
            double result = 0.0;

            double angle = Math.Atan2(-yNorm, xNorm);
            double angCos = Math.Abs(Math.Cos(angle)),
                angSin = Math.Abs(Math.Sin(angle));

            switch (button.Direction)
            {
                case AxisDirButton.AxisDirection.None:
                    break;
                case AxisDirButton.AxisDirection.XNeg:
                    result = angCos;
                    break;
                case AxisDirButton.AxisDirection.XPos:
                    result = angCos;
                    break;
                case AxisDirButton.AxisDirection.YNeg:
                    result = angSin;
                    break;
                case AxisDirButton.AxisDirection.YPos:
                    result = angSin;
                    break;
                case AxisDirButton.AxisDirection.XY:
                    // Treat XY as a single unit vector
                    result = 1.0;
                    break;
                default:
                    break;
            }

            result = Math.Abs(result);
            return result;
        }

        public override StickMapAction DuplicateAction()
        {
            return new StickPadAction(this);
        }

        public override void SoftCopyFromParent(StickMapAction parentAction)
        {
            if (parentAction is StickPadAction tempPadAction)
            {
                base.SoftCopyFromParent(parentAction);

                this.parentAction = parentAction;
                tempPadAction.hasLayeredAction = true;
                parentPadAction = tempPadAction;

                this.stickDefinition = new StickDefinition(tempPadAction.stickDefinition);
                mappingId = tempPadAction.mappingId;
                useParentActions = true;

                tempPadAction.NotifyPropertyChanged += TempPadAction_NotifyPropertyChanged;

                // Determine the set with properties that should inherit
                // from the parent action
                IEnumerable<string> useParentProList =
                    fullPropertySet.Except(changedProperties);

                foreach (string parentPropType in useParentProList)
                {
                    switch(parentPropType)
                    {
                        case PropertyKeyStrings.NAME:
                            name = tempPadAction.name;
                            break;
                        case PropertyKeyStrings.DEAD_ZONE:
                            deadMod.DeadZone = tempPadAction.deadMod.DeadZone;
                            break;
                        case PropertyKeyStrings.SEPARATE_AXIS_DEAD_ZONES:
                            deadMod.SeparateAxisDeadZones = tempPadAction.deadMod.SeparateAxisDeadZones;
                            break;
                        case PropertyKeyStrings.DEAD_ZONE_X:
                            deadMod.DeadZoneX = tempPadAction.deadMod.DeadZoneX;
                            break;
                        case PropertyKeyStrings.DEAD_ZONE_Y:
                            deadMod.DeadZoneY = tempPadAction.deadMod.DeadZoneY;
                            break;
                        case PropertyKeyStrings.CIRCULAR_DEAD_ZONE:
                            deadMod.CircularDeadZone = tempPadAction.deadMod.CircularDeadZone;
                            break;
                        case PropertyKeyStrings.MAX_ZONE:
                            deadMod.MaxZone = tempPadAction.deadMod.MaxZone;
                            break;
                        case PropertyKeyStrings.PAD_MODE:
                            currentMode = tempPadAction.CurrentMode;
                            break;
                        case PropertyKeyStrings.PAD_DIR_UP:
                            {
                                int tempDir = (int)DpadDirections.Up;
                                eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                                    (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                                useParentDataDraft2[tempDir] = true;
                            }

                            break;
                        case PropertyKeyStrings.PAD_DIR_DOWN:
                            {
                                int tempDir = (int)DpadDirections.Down;
                                eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                                    (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                                useParentDataDraft2[tempDir] = true;
                            }

                            break;
                        case PropertyKeyStrings.PAD_DIR_LEFT:
                            {
                                int tempDir = (int)DpadDirections.Left;
                                eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                                    (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                                useParentDataDraft2[tempDir] = true;
                            }

                            break;
                        case PropertyKeyStrings.PAD_DIR_RIGHT:
                            {
                                int tempDir = (int)DpadDirections.Right;
                                eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                                    (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                                useParentDataDraft2[tempDir] = true;
                            }

                            break;
                        case PropertyKeyStrings.PAD_DIR_UPLEFT:
                            {
                                int tempDir = (int)DpadDirections.UpLeft;
                                eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                                    (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                                useParentDataDraft2[tempDir] = true;
                            }

                            break;
                        case PropertyKeyStrings.PAD_DIR_UPRIGHT:
                            {
                                int tempDir = (int)DpadDirections.UpRight;
                                eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                                    (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                                useParentDataDraft2[tempDir] = true;
                            }

                            break;
                        case PropertyKeyStrings.PAD_DIR_DOWNLEFT:
                            {
                                int tempDir = (int)DpadDirections.DownLeft;
                                eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                                    (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                                useParentDataDraft2[tempDir] = true;
                            }

                            break;
                        case PropertyKeyStrings.PAD_DIR_DOWNRIGHT:
                            {
                                int tempDir = (int)DpadDirections.DownRight;
                                eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                                    (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                                useParentDataDraft2[tempDir] = true;
                            }

                            break;
                        case PropertyKeyStrings.OUTER_RING_BUTTON:
                            outerRing.button = tempPadAction.outerRing.button != null ?
                                (AxisDirButton)tempPadAction.outerRing.button.DuplicateAction() : null;
                            outerRing.useParentButton = true;
                            break;
                        case PropertyKeyStrings.OUTER_RING_DEAD_ZONE:
                            outerRing.zone = tempPadAction.outerRing.zone;
                            break;
                        case PropertyKeyStrings.OUTER_RING_INVERT:
                            outerRing.invert = tempPadAction.outerRing.invert;
                            break;
                        case PropertyKeyStrings.INNER_RING_BUTTON:
                            innerRing.button = tempPadAction.innerRing.button != null ?
                                (AxisDirButton)tempPadAction.innerRing.button.DuplicateAction() : null;
                            innerRing.useParentButton = true;
                            break;
                        case PropertyKeyStrings.INNER_RING_DEAD_ZONE:
                            innerRing.zone = tempPadAction.innerRing.zone;
                            break;
                        case PropertyKeyStrings.INNER_RING_INVERT:
                            innerRing.invert = tempPadAction.innerRing.invert;
                            break;
                        case PropertyKeyStrings.ROTATION:
                            rotation = tempPadAction.rotation;
                            break;
                        case PropertyKeyStrings.DIAGONAL_RANGE:
                            diagonalRange = tempPadAction.diagonalRange;
                            break;
                        case PropertyKeyStrings.DEAD_ZONE_TYPE:
                            deadMod.DeadZoneType = tempPadAction.deadMod.DeadZoneType;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_ENABLED:
                            counterMovementReleasePress.Enabled = tempPadAction.counterMovementReleasePress.Enabled;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_USE_ARROW_KEYS:
                            counterMovementReleasePress.UseArrowKeysForCounterMovementPresses = tempPadAction.counterMovementReleasePress.UseArrowKeysForCounterMovementPresses;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_PRESET:
                            counterMovementReleasePress.PressLengthPreset = tempPadAction.counterMovementReleasePress.PressLengthPreset;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_MODE:
                            counterMovementReleasePress.CounterPressLengthMode = tempPadAction.counterMovementReleasePress.CounterPressLengthMode;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_FIXED_MS:
                            counterMovementReleasePress.CounterPressLengthMs = tempPadAction.counterMovementReleasePress.CounterPressLengthMs;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_VARIANCE_PERCENT:
                            counterMovementReleasePress.CounterPressLengthVariancePercent = tempPadAction.counterMovementReleasePress.CounterPressLengthVariancePercent;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_MIN_MS:
                            counterMovementReleasePress.CounterPressLengthMinimumMs = tempPadAction.counterMovementReleasePress.CounterPressLengthMinimumMs;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_MAX_MS:
                            counterMovementReleasePress.CounterPressLengthMaximumMs = tempPadAction.counterMovementReleasePress.CounterPressLengthMaximumMs;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_MODE:
                            counterMovementReleasePress.CounterPressStartDelayMode = tempPadAction.counterMovementReleasePress.CounterPressStartDelayMode;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_FIXED_MS:
                            counterMovementReleasePress.CounterPressStartDelayMs = tempPadAction.counterMovementReleasePress.CounterPressStartDelayMs;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_VARIANCE_PERCENT:
                            counterMovementReleasePress.CounterPressStartDelayVariancePercent = tempPadAction.counterMovementReleasePress.CounterPressStartDelayVariancePercent;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_MIN_MS:
                            counterMovementReleasePress.CounterPressStartDelayMinimumMs = tempPadAction.counterMovementReleasePress.CounterPressStartDelayMinimumMs;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_MAX_MS:
                            counterMovementReleasePress.CounterPressStartDelayMaximumMs = tempPadAction.counterMovementReleasePress.CounterPressStartDelayMaximumMs;
                            break;
                        case PropertyKeyStrings.COUNTER_MOVEMENT_MIN_HOLD_MS:
                            counterMovementReleasePress.MinimumHoldMs = tempPadAction.counterMovementReleasePress.MinimumHoldMs;
                            break;
                        case PropertyKeyStrings.REQUIRED_STICK_DEFLECTION_THRESHOLD:
                            counterMovementReleasePress.ArmingThreshold = tempPadAction.counterMovementReleasePress.ArmingThreshold;
                            break;
                        default:
                            break;
                    }
                }

                // Grab references to parentAction AxisDirButton instances
            }
        }

        private void TempPadAction_NotifyPropertyChanged(object sender, NotifyPropertyChangeArgs e)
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

            StickPadAction tempPadAction = parentAction as StickPadAction;

            switch (propertyName)
            {
                case PropertyKeyStrings.NAME:
                    name = tempPadAction.name;
                    break;
                case PropertyKeyStrings.DEAD_ZONE:
                    deadMod.DeadZone = tempPadAction.deadMod.DeadZone;
                    break;
                case PropertyKeyStrings.SEPARATE_AXIS_DEAD_ZONES:
                    deadMod.SeparateAxisDeadZones = tempPadAction.deadMod.SeparateAxisDeadZones;
                    break;
                case PropertyKeyStrings.DEAD_ZONE_X:
                    deadMod.DeadZoneX = tempPadAction.deadMod.DeadZoneX;
                    break;
                case PropertyKeyStrings.DEAD_ZONE_Y:
                    deadMod.DeadZoneY = tempPadAction.deadMod.DeadZoneY;
                    break;
                case PropertyKeyStrings.CIRCULAR_DEAD_ZONE:
                    deadMod.CircularDeadZone = tempPadAction.deadMod.CircularDeadZone;
                    break;
                case PropertyKeyStrings.MAX_ZONE:
                    deadMod.MaxZone = tempPadAction.deadMod.MaxZone;
                    break;
                case PropertyKeyStrings.PAD_MODE:
                    currentMode = tempPadAction.CurrentMode;
                    break;
                case PropertyKeyStrings.PAD_DIR_UP:
                    {
                        int tempDir = (int)DpadDirections.Up;
                        eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                            (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                        useParentDataDraft2[tempDir] = true;
                    }

                    break;
                case PropertyKeyStrings.PAD_DIR_DOWN:
                    {
                        int tempDir = (int)DpadDirections.Down;
                        eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                            (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                        useParentDataDraft2[tempDir] = true;
                    }

                    break;
                case PropertyKeyStrings.PAD_DIR_LEFT:
                    {
                        int tempDir = (int)DpadDirections.Left;
                        eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                            (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                        useParentDataDraft2[tempDir] = true;
                    }

                    break;
                case PropertyKeyStrings.PAD_DIR_RIGHT:
                    {
                        int tempDir = (int)DpadDirections.Right;
                        eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                            (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                        useParentDataDraft2[tempDir] = true;
                    }

                    break;
                case PropertyKeyStrings.PAD_DIR_UPLEFT:
                    {
                        int tempDir = (int)DpadDirections.UpLeft;
                        eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                            (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                        useParentDataDraft2[tempDir] = true;
                    }

                    break;
                case PropertyKeyStrings.PAD_DIR_UPRIGHT:
                    {
                        int tempDir = (int)DpadDirections.UpRight;
                        eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                            (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                        useParentDataDraft2[tempDir] = true;
                    }

                    break;
                case PropertyKeyStrings.PAD_DIR_DOWNLEFT:
                    {
                        int tempDir = (int)DpadDirections.DownLeft;
                        eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                            (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                        useParentDataDraft2[tempDir] = true;
                    }

                    break;
                case PropertyKeyStrings.PAD_DIR_DOWNRIGHT:
                    {
                        int tempDir = (int)DpadDirections.DownRight;
                        eventCodes4[tempDir] = tempPadAction.eventCodes4[tempDir] != null ?
                            (AxisDirButton)tempPadAction.eventCodes4[tempDir].DuplicateAction() : null;
                        useParentDataDraft2[tempDir] = true;
                    }

                    break;
                case PropertyKeyStrings.OUTER_RING_BUTTON:
                    outerRing.button = tempPadAction.outerRing.button != null ?
                        (AxisDirButton)tempPadAction.outerRing.button.DuplicateAction() : null;
                    outerRing.useParentButton = true;
                    break;
                case PropertyKeyStrings.OUTER_RING_DEAD_ZONE:
                    outerRing.zone = tempPadAction.outerRing.zone;
                    break;
                case PropertyKeyStrings.OUTER_RING_INVERT:
                    outerRing.invert = tempPadAction.outerRing.invert;
                    break;
                case PropertyKeyStrings.INNER_RING_BUTTON:
                    innerRing.button = tempPadAction.innerRing.button != null ?
                        (AxisDirButton)tempPadAction.innerRing.button.DuplicateAction() : null;
                    innerRing.useParentButton = true;
                    break;
                case PropertyKeyStrings.INNER_RING_DEAD_ZONE:
                    innerRing.zone = tempPadAction.innerRing.zone;
                    break;
                case PropertyKeyStrings.INNER_RING_INVERT:
                    innerRing.invert = tempPadAction.innerRing.invert;
                    break;
                case PropertyKeyStrings.ROTATION:
                    rotation = tempPadAction.rotation;
                    break;
                case PropertyKeyStrings.DIAGONAL_RANGE:
                    diagonalRange = tempPadAction.diagonalRange;
                    break;
                case PropertyKeyStrings.DEAD_ZONE_TYPE:
                    deadMod.DeadZoneType = tempPadAction.deadMod.DeadZoneType;
                    break;
                case PropertyKeyStrings.COUNTER_MOVEMENT_ENABLED:
                    counterMovementReleasePress.Enabled = tempPadAction.counterMovementReleasePress.Enabled;
                    break;
                case PropertyKeyStrings.COUNTER_MOVEMENT_USE_ARROW_KEYS:
                    counterMovementReleasePress.UseArrowKeysForCounterMovementPresses = tempPadAction.counterMovementReleasePress.UseArrowKeysForCounterMovementPresses;
                    break;
                case PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_PRESET:
                    counterMovementReleasePress.PressLengthPreset = tempPadAction.counterMovementReleasePress.PressLengthPreset;
                    break;
                case PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_MIN_MS:
                    counterMovementReleasePress.CounterPressLengthMinimumMs = tempPadAction.counterMovementReleasePress.CounterPressLengthMinimumMs;
                    break;
                case PropertyKeyStrings.COUNTER_MOVEMENT_PRESS_LENGTH_MAX_MS:
                    counterMovementReleasePress.CounterPressLengthMaximumMs = tempPadAction.counterMovementReleasePress.CounterPressLengthMaximumMs;
                    break;
                case PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_MODE:
                    counterMovementReleasePress.CounterPressStartDelayMode = tempPadAction.counterMovementReleasePress.CounterPressStartDelayMode;
                    break;
                case PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_FIXED_MS:
                    counterMovementReleasePress.CounterPressStartDelayMs = tempPadAction.counterMovementReleasePress.CounterPressStartDelayMs;
                    break;
                case PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_VARIANCE_PERCENT:
                    counterMovementReleasePress.CounterPressStartDelayVariancePercent = tempPadAction.counterMovementReleasePress.CounterPressStartDelayVariancePercent;
                    break;
                case PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_MIN_MS:
                    counterMovementReleasePress.CounterPressStartDelayMinimumMs = tempPadAction.counterMovementReleasePress.CounterPressStartDelayMinimumMs;
                    break;
                case PropertyKeyStrings.COUNTER_MOVEMENT_START_DELAY_MAX_MS:
                    counterMovementReleasePress.CounterPressStartDelayMaximumMs = tempPadAction.counterMovementReleasePress.CounterPressStartDelayMaximumMs;
                    break;
                case PropertyKeyStrings.COUNTER_MOVEMENT_MIN_HOLD_MS:
                    counterMovementReleasePress.MinimumHoldMs = tempPadAction.counterMovementReleasePress.MinimumHoldMs;
                    break;
                case PropertyKeyStrings.REQUIRED_STICK_DEFLECTION_THRESHOLD:
                    counterMovementReleasePress.ArmingThreshold = tempPadAction.counterMovementReleasePress.ArmingThreshold;
                    break;
                default:
                    break;
            }
        }
    }
}

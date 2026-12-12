using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Sensorit.Base;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.Common;
using DS4MapperTest.MapperUtil;

namespace DS4MapperTest.GyroActions
{
    public enum GyroMouseXAxisChoice
    {
        Yaw,
        Roll,
    }

    // Where the gyro mouse sends its result: JoyShockMapper's GYRO_OUTPUT. Mouse is the app's own behaviour.
    // LeftStick and RightStick send the same gyro velocity (sensitivity, thresholds, gyro space, gyro buttons
    // all as for the mouse) to that virtual stick through JoyShockMapper's virtual stick output
    // (MapperUtil.JsmVirtualStickMixer). PsMotion passes the controller's motion sensors to the virtual pad
    // as they are, whatever the gyro buttons say, and moves no mouse (JoyShockMapper main.cpp, bb69784,
    // lines 1097 to 1114).
    public enum GyroMouseOutputMode
    {
        Mouse,
        LeftStick,
        RightStick,
        PsMotion,
    }

    public enum GyroInvertAxisChoice
    {
        XAndY,
        XOnly,
        YOnly,
    }

    // Independent, trigger-gated final-output inversion for gyro mouse. Separate from
    // GyroOrientationSettings: this flips whichever value is already driving the mouse's
    // horizontal/vertical output, regardless of which gyro source feeds it.
    public struct GyroInvertSettings
    {
        public bool enabled;
        public GyroInvertAxisChoice axisChoice;
        public JoypadActionCodes[] triggerButtons;
        public bool andCond;
        public bool triggerActivates;
        public int activationHoldMs;

        public static GyroInvertSettings CreateDefault()
        {
            return new GyroInvertSettings()
            {
                enabled = false,
                axisChoice = GyroInvertAxisChoice.XOnly,
                triggerButtons = Array.Empty<JoypadActionCodes>(),
                andCond = false,
                triggerActivates = true,
                activationHoldMs = 0,
            };
        }
    }

    public static class GyroInvertApplier
    {
        public static void Apply(GyroInvertAxisChoice axisChoice, ref double x, ref double y)
        {
            switch (axisChoice)
            {
                case GyroInvertAxisChoice.XOnly:
                    x = -x;
                    break;
                case GyroInvertAxisChoice.YOnly:
                    y = -y;
                    break;
                case GyroInvertAxisChoice.XAndY:
                default:
                    x = -x;
                    y = -y;
                    break;
            }
        }
    }

    public enum GyroMouseAccelCurveChoice
    {
        None,
        Linear,
        Quadratic,
        Cubic,
        Power,
        Natural,
        // JoyShockMapper custom curve's ACCEL_CURVE SIGMOID and JUMP (JsmccCurves).
        Sigmoid,
        Jump,
    }

    public struct SmoothingFilterSettings
    {
        public const double DEFAULT_MIN_CUTOFF = 1.5;
        public const double DEFAULT_BETA = 0.8;

        public OneEuroFilter filterX;
        public OneEuroFilter filterY;

        public double minCutOff;
        public double beta;

        public SmoothingFilterSettings()
        {
            minCutOff = DEFAULT_MIN_CUTOFF;
            beta = DEFAULT_BETA;
        }

        public void Init()
        {
            filterX = new OneEuroFilter(minCutoff: minCutOff,
                beta: beta);
            filterY = new OneEuroFilter(minCutoff: minCutOff,
                beta: beta);
        }

        public void ResetFilters()
        {
            filterX.Reset();
            filterY.Reset();
        }

        public void UpdateSmoothingFilters()
        {
            filterX.MinCutoff = minCutOff;
            filterX.Beta = beta;
            filterX.Reset();

            filterY.MinCutoff = minCutOff;
            filterY.Beta = beta;
            filterY.Reset();
        }
    }

    // The subset of gyro mouse settings that make up "sensitivity": the static
    // sensitivities plus every acceleration curve parameter.
    public struct GyroSensitivityValues
    {
        public GyroMouseAccelCurveChoice accelCurve;
        public double sensitivity;
        public double verticalSensitivity;
        public double minAccelXSens;
        public double maxAccelXSens;
        public double minAccelYSens;
        public double maxAccelYSens;
        public double minGyroThreshold;
        public double maxGyroThreshold;
        public double powerVRef;
        public double powerExponent;
        public double naturalVHalf;

        public static GyroSensitivityValues FromParams(in GyroMouseParams source)
        {
            return new GyroSensitivityValues()
            {
                accelCurve = source.accelCurve,
                sensitivity = source.sensitivity,
                verticalSensitivity = source.verticalSensitivity,
                minAccelXSens = source.minAccelXSens,
                maxAccelXSens = source.maxAccelXSens,
                minAccelYSens = source.minAccelYSens,
                maxAccelYSens = source.maxAccelYSens,
                minGyroThreshold = source.minGyroThreshold,
                maxGyroThreshold = source.maxGyroThreshold,
                powerVRef = source.powerVRef,
                powerExponent = source.powerExponent,
                naturalVHalf = source.naturalVHalf,
            };
        }
    }

    // Sensitivity settings that replace the base ones while the configured buttons are
    // held. Until the user edits one of them the override simply mirrors the base
    // settings (customised == false), so it always starts out as a copy of the base.
    public struct ButtonSensitivityOverrideSettings
    {
        public const bool ENABLED_DEFAULT = false;

        public bool enabled;
        public JoypadActionCodes[] triggerButtons;
        public bool andCond;
        public bool customised;
        public GyroSensitivityValues values;

        public static ButtonSensitivityOverrideSettings CreateDefault()
        {
            return new ButtonSensitivityOverrideSettings()
            {
                enabled = ENABLED_DEFAULT,
                triggerButtons = Array.Empty<JoypadActionCodes>(),
                andCond = false,
                customised = false,
            };
        }

        // Values the override would apply right now: its own once customised,
        // otherwise a live copy of the base settings.
        public readonly GyroSensitivityValues Resolve(in GyroMouseParams baseParams)
        {
            return customised ? values : GyroSensitivityValues.FromParams(baseParams);
        }

        // Customising starts from the current base values, so editing one field
        // leaves every other field matching the base.
        public void Customise(in GyroMouseParams baseParams)
        {
            if (customised) return;
            values = GyroSensitivityValues.FromParams(baseParams);
            customised = true;
        }

        public readonly bool HasButtons => triggerButtons != null && triggerButtons.Length > 0;
    }

    public struct GyroMouseParams
    {
        public const bool JITTER_COMPENSATION_DEFAULT = true;
        public const double DEAD_ZONE_DEFAULT = 0.2;
        public const double REAL_WORLD_CALIBRATION_DEFAULT = 45.4545;
        public const double IN_GAME_SENS_DEFAULT = 0.54;
        public const double COUNTS_CALIBRATION_DEFAULT = 30303.0303;
        public const GyroMouseAccelCurveChoice ACCEL_CURVE_DEFAULT =
            GyroMouseAccelCurveChoice.None;
        public const double SENSITIVITY_DEFAULT = 4.0;
        public const double VERTICAL_SENSITIVITY_DEFAULT = 0.6;
        public const double MIN_ACCEL_SENS_DEFAULT = SENSITIVITY_DEFAULT;
        public const double MAX_ACCEL_SENS_DEFAULT = SENSITIVITY_DEFAULT;
        public const double MIN_GYRO_THRESHOLD_DEFAULT = 0.0;
        public const double MAX_GYRO_THRESHOLD_DEFAULT = 0.0;
        public const double GYRO_SMOOTH_TIME_DEFAULT = 0.125;
        public const double GYRO_SMOOTH_THRESHOLD_DEFAULT = 0.0;
        public const double GYRO_CUTOFF_SPEED_DEFAULT = 0.0;
        public const double GYRO_CUTOFF_RECOVERY_DEFAULT = 0.0;
        public const double POWER_VREF_DEFAULT = 1.0;
        public const double POWER_EXPONENT_DEFAULT = 1.0;
        public const double NATURAL_VHALF_DEFAULT = 20.0;
        // JoyShockMapper custom curve's own defaults for its gyro settings.
        public const double SIGMOID_MID_DEFAULT = 20.0;
        public const double SIGMOID_WIDTH_DEFAULT = 8.0;
        public const double JUMP_TAU_DEFAULT = 1.5;
        public const double GYRO_ONE_EURO_MIN_CUTOFF_DEFAULT = 6.0;
        public const double GYRO_ONE_EURO_SPEED_COEFF_DEFAULT = 0.3;
        public const double DECEL_BRAKE_STRENGTH_DEFAULT = 0.0;
        public const double DECEL_BRAKE_THRESHOLD_DEFAULT = 25.0;
        public const double GYRO_TRACKBALL_DECAY_DEFAULT = 1.0;
        public const bool MULTIPLIER_COMPENSATION_DEFAULT = false;
        public const double ACCELERATION_MULTIPLIER_DEFAULT = 1.0;
        public const double VERTICAL_ACCELERATION_MULTIPLIER_DEFAULT = 1.0;
        public const bool VERTICAL_ACCELERATION_SCALE_MODE_DEFAULT = true;
        public const bool USE_MOUSE_OFFSET_DEFAULT = false;

        public double deadzone;
        public double verticalDeadZone;
        // JoyShockMapper's GYRO_SMOOTH_TIME, GYRO_SMOOTH_THRESHOLD, GYRO_CUTOFF_SPEED and GYRO_CUTOFF_RECOVERY (JsmGyroFilter).
        public double gyroSmoothTime;
        public double gyroSmoothThreshold;
        public double gyroCutoffSpeed;
        public double gyroCutoffRecovery;
        // JoyShockMapper custom curve's gyro settings (JsmccGyro.cs): GYRO_SMOOTHING_DECAY, ONE_EURO_FILTER with
        // ONE_EURO_MIN_CUTOFF and ONE_EURO_SPEED_COEFF, DECEL_BRAKE_STRENGTH and DECEL_BRAKE_THRESHOLD. Not the app's
        // own smoothing filter below.
        public bool gyroSmoothingDecay;
        public bool gyroOneEuro;
        public double gyroOneEuroMinCutoff;
        public double gyroOneEuroSpeedCoeff;
        public double decelBrakeStrength;
        public double decelBrakeThreshold;
        // JoyShockMapper's TRACKBALL_DECAY: how fast the gyro trackball slows down (halving rate a second).
        public double gyroTrackballDecay;
        public double gyroAngleSnapDegrees;
        public bool gyroSmoothAngleSnap;
        public JoypadActionCodes[] gyroTriggerButtons;
        public bool andCond;
        public bool triggerActivates;
        public int activationHoldMs;
        public double realWorldCalibration;
        public double inGameSens;
        public GyroMouseAccelCurveChoice accelCurve;
        public double minGyroThreshold;
        public double maxGyroThreshold;
        public double minAccelXSens;
        public double maxAccelXSens;
        public double minAccelYSens;
        public double maxAccelYSens;
        public double powerVRef;
        public double powerExponent;
        public double naturalVHalf;
        // The Sigmoid and Jump curves' numbers (ACCEL_SIGMOID_MID, ACCEL_SIGMOID_WIDTH, ACCEL_JUMP_TAU). The button
        // sensitivity override uses these as well.
        public double sigmoidMid;
        public double sigmoidWidth;
        public double jumpTau;
        public double sensitivity;
        public double verticalSensitivity;
        // Legacy inversion/axis-selection fields. Retained only for backward-compatible
        // profile deserialisation and migration into `orientation` (see
        // GyroMouseSerializer.MigrateLegacyOrientation) - no longer read by Prepare/Event.
        public bool invertX;
        public bool invertY;
        public GyroMouseXAxisChoice useForXAxis;
        public GyroOrientationSettings orientation;
        public GyroInvertSettings invert;
        public double minThreshold;
        public bool toggleAction;
        public bool smoothing;
        public bool jitterCompensation;
        // Adds the small constant GyroSensDefinition.mouseOffset to any non zero motion.
        // Off unless a profile turns it on.
        public bool useMouseOffset;
        public bool multiplierCompensation;
        public double accelerationMultiplier;
        public double verticalAccelerationMultiplier;
        public bool verticalAccelerationScaleMode;
        public SmoothingFilterSettings smoothingFilterSettings;
        public TriggerSensitivityModifierSettings triggerSensitivityModifier;
        public ButtonSensitivityOverrideSettings buttonSensitivityOverride;
        public GyroMouseOutputMode outputMode;
        // The app's own: also pass the motion sensors to the virtual controller while the gyro drives the mouse or a
        // stick (JoyShockMapper passes them only with GYRO_OUTPUT = PS_MOTION). Off unless a profile turns it on.
        public bool motionPassthrough;
    }

    public class GyroMouse : GyroMapAction
    {
        public class PropertyKeyStrings
        {
            public const string NAME = "Name";
            public const string DEAD_ZONE = "DeadZone";
            public const string VERTICAL_DEAD_ZONE = "VerticalDeadZone";
            public const string GYRO_SMOOTH_TIME = "GyroSmoothTime";
            public const string GYRO_SMOOTH_THRESHOLD = "GyroSmoothThreshold";
            public const string GYRO_CUTOFF_SPEED = "GyroCutoffSpeed";
            public const string GYRO_CUTOFF_RECOVERY = "GyroCutoffRecovery";
            public const string GYRO_SMOOTHING_DECAY = "GyroSmoothingDecay";
            public const string GYRO_ONE_EURO = "GyroOneEuro";
            public const string GYRO_ONE_EURO_MIN_CUTOFF = "GyroOneEuroMinCutoff";
            public const string GYRO_ONE_EURO_SPEED_COEFF = "GyroOneEuroSpeedCoeff";
            public const string DECEL_BRAKE_STRENGTH = "DecelBrakeStrength";
            public const string DECEL_BRAKE_THRESHOLD = "DecelBrakeThreshold";
            public const string GYRO_TRACKBALL_DECAY = "GyroTrackballDecay";
            public const string ANGLE_SNAP_DEGREES = "AngleSnapDegrees";
            public const string SMOOTH_ANGLE_SNAP = "SmoothAngleSnap";
            public const string SENSITIVITY = "Sensitivity";
            public const string VERTICAL_SENSITIVITY = "VerticalSensitivity";
            public const string INVERT_X = "InvertX";
            public const string INVERT_Y = "InvertY";
            public const string X_AXIS = "XAxis";
            public const string GYRO_SPACE = "GyroSpace";
            public const string HORIZONTAL_CONTROL = "HorizontalControl";
            public const string VERTICAL_CONTROL = "VerticalControl";
            public const string HORIZONTAL_INVERT = "HorizontalInvert";
            public const string VERTICAL_INVERT = "VerticalInvert";
            public const string HORIZONTAL_YAW_CONTRIBUTION = "HorizontalYawContribution";
            public const string HORIZONTAL_ROLL_CONTRIBUTION = "HorizontalRollContribution";
            public const string VERTICAL_YAW_CONTRIBUTION = "VerticalYawContribution";
            public const string VERTICAL_ROLL_CONTRIBUTION = "VerticalRollContribution";
            public const string SPACE_INVERT_X = "GyroSpaceInvertX";
            public const string SPACE_INVERT_Y = "GyroSpaceInvertY";
            public const string INVERT_GYRO_ENABLED = "InvertGyroEnabled";
            public const string INVERT_GYRO_AXIS = "InvertGyroAxis";
            public const string INVERT_GYRO_TRIGGER_BUTTONS = "InvertGyroTriggerButtons";
            public const string INVERT_GYRO_TRIGGER_ACTIVATES = "InvertGyroTriggerActivates";
            public const string INVERT_GYRO_TRIGGER_EVAL_COND = "InvertGyroTriggerEvalCond";
            public const string INVERT_GYRO_ACTIVATION_HOLD_MS = "InvertGyroActivationHoldMs";
            public const string MIN_THRESHOLD = "MinThreshold";
            public const string REAL_WORLD_CALIBRATION = "RealWorldCalibration";
            public const string ACCEL_CURVE = "AccelCurve";
            public const string IN_GAME_SENS = "InGameSens";
            public const string MIN_ACCEL_X_SENS = "MinAccelXSens";
            public const string MAX_ACCEL_X_SENS = "MaxAccelXSens";
            public const string MIN_ACCEL_Y_SENS = "MinAccelYSens";
            public const string MAX_ACCEL_Y_SENS = "MaxAccelYSens";
            public const string MIN_GYRO_THRESHOLD = "MinGyroThreshold";
            public const string MAX_GYRO_THRESHOLD = "MaxGyroThreshold";
            public const string POWER_CURVE_VREF = "PowerCurveVRef";
            public const string POWER_CURVE_EXPONENT = "PowerCurveExponent";
            public const string NATURAL_CURVE_VHALF = "NaturalCurveVHalf";
            public const string SIGMOID_CURVE_MID = "SigmoidCurveMid";
            public const string SIGMOID_CURVE_WIDTH = "SigmoidCurveWidth";
            public const string JUMP_CURVE_TAU = "JumpCurveTau";

            public const string TRIGGER_BUTTONS = "Triggers";
            public const string TRIGGER_ACTIVATE = "TriggersActivate";
            public const string ACTIVATION_HOLD_MS = "ActivationHoldMs";
            public const string TRIGGER_EVAL_COND = "TriggersEvalCond";
            public const string TOGGLE_ACTION = "ToggleAction";
            public const string JITTER_COMPENSATION = "JitterCompensation";
            public const string USE_MOUSE_OFFSET = "UseMouseOffset";
            public const string MULTIPLIER_COMPENSATION = "MultiplierCompensation";
            public const string ACCELERATION_MULTIPLIER = "AccelerationMultiplier";
            public const string VERTICAL_ACCELERATION_MULTIPLIER = "VerticalAccelerationMultiplier";
            public const string VERTICAL_ACCELERATION_SCALE_MODE = "VerticalAccelerationScaleMode";
            public const string SMOOTHING_ENABLED = "SmoothingEnabled";
            public const string SMOOTHING_FILTER = "SmoothingFilter";
            public const string TRIGGER_SENSITIVITY_MODIFIER = "TriggerSensitivityModifier";
            public const string BUTTON_SENSITIVITY_OVERRIDE = "ButtonSensitivityOverride";
            public const string OUTPUT_MODE = "OutputMode";
            public const string MOTION_PASSTHROUGH = "MotionPassthrough";
        }

        private HashSet<string> fullPropertySet = new HashSet<string>()
        {
            PropertyKeyStrings.NAME,
            PropertyKeyStrings.DEAD_ZONE,
            PropertyKeyStrings.VERTICAL_DEAD_ZONE,
            PropertyKeyStrings.GYRO_SMOOTH_TIME,
            PropertyKeyStrings.GYRO_SMOOTH_THRESHOLD,
            PropertyKeyStrings.GYRO_CUTOFF_SPEED,
            PropertyKeyStrings.GYRO_CUTOFF_RECOVERY,
            PropertyKeyStrings.GYRO_SMOOTHING_DECAY,
            PropertyKeyStrings.GYRO_ONE_EURO,
            PropertyKeyStrings.GYRO_ONE_EURO_MIN_CUTOFF,
            PropertyKeyStrings.GYRO_ONE_EURO_SPEED_COEFF,
            PropertyKeyStrings.DECEL_BRAKE_STRENGTH,
            PropertyKeyStrings.DECEL_BRAKE_THRESHOLD,
            PropertyKeyStrings.GYRO_TRACKBALL_DECAY,
            PropertyKeyStrings.ANGLE_SNAP_DEGREES,
            PropertyKeyStrings.SMOOTH_ANGLE_SNAP,
            PropertyKeyStrings.SENSITIVITY,
            PropertyKeyStrings.VERTICAL_SENSITIVITY,
            PropertyKeyStrings.INVERT_X,
            PropertyKeyStrings.INVERT_Y,
            PropertyKeyStrings.X_AXIS,
            PropertyKeyStrings.GYRO_SPACE,
            PropertyKeyStrings.HORIZONTAL_CONTROL,
            PropertyKeyStrings.VERTICAL_CONTROL,
            PropertyKeyStrings.HORIZONTAL_INVERT,
            PropertyKeyStrings.VERTICAL_INVERT,
            PropertyKeyStrings.HORIZONTAL_YAW_CONTRIBUTION,
            PropertyKeyStrings.HORIZONTAL_ROLL_CONTRIBUTION,
            PropertyKeyStrings.VERTICAL_YAW_CONTRIBUTION,
            PropertyKeyStrings.VERTICAL_ROLL_CONTRIBUTION,
            PropertyKeyStrings.SPACE_INVERT_X,
            PropertyKeyStrings.SPACE_INVERT_Y,
            PropertyKeyStrings.INVERT_GYRO_ENABLED,
            PropertyKeyStrings.INVERT_GYRO_AXIS,
            PropertyKeyStrings.INVERT_GYRO_TRIGGER_BUTTONS,
            PropertyKeyStrings.INVERT_GYRO_TRIGGER_ACTIVATES,
            PropertyKeyStrings.INVERT_GYRO_TRIGGER_EVAL_COND,
            PropertyKeyStrings.INVERT_GYRO_ACTIVATION_HOLD_MS,
            PropertyKeyStrings.MIN_THRESHOLD,
            PropertyKeyStrings.REAL_WORLD_CALIBRATION,
            PropertyKeyStrings.IN_GAME_SENS,
            PropertyKeyStrings.ACCEL_CURVE,
            PropertyKeyStrings.MIN_ACCEL_X_SENS,
            PropertyKeyStrings.MAX_ACCEL_X_SENS,
            PropertyKeyStrings.MIN_ACCEL_Y_SENS,
            PropertyKeyStrings.MAX_ACCEL_Y_SENS,
            PropertyKeyStrings.MIN_GYRO_THRESHOLD,
            PropertyKeyStrings.MAX_GYRO_THRESHOLD,
            PropertyKeyStrings.POWER_CURVE_VREF,
            PropertyKeyStrings.POWER_CURVE_EXPONENT,
            PropertyKeyStrings.NATURAL_CURVE_VHALF,
            PropertyKeyStrings.SIGMOID_CURVE_MID,
            PropertyKeyStrings.SIGMOID_CURVE_WIDTH,
            PropertyKeyStrings.JUMP_CURVE_TAU,
            PropertyKeyStrings.TRIGGER_BUTTONS,
            PropertyKeyStrings.TRIGGER_ACTIVATE,
            PropertyKeyStrings.ACTIVATION_HOLD_MS,
            PropertyKeyStrings.TRIGGER_EVAL_COND,
            PropertyKeyStrings.TOGGLE_ACTION,
            PropertyKeyStrings.SMOOTHING_ENABLED,
            PropertyKeyStrings.SMOOTHING_FILTER,
            PropertyKeyStrings.TRIGGER_SENSITIVITY_MODIFIER,
            PropertyKeyStrings.BUTTON_SENSITIVITY_OVERRIDE,
            PropertyKeyStrings.MULTIPLIER_COMPENSATION,
            PropertyKeyStrings.ACCELERATION_MULTIPLIER,
            PropertyKeyStrings.VERTICAL_ACCELERATION_MULTIPLIER,
            PropertyKeyStrings.VERTICAL_ACCELERATION_SCALE_MODE,
            PropertyKeyStrings.USE_MOUSE_OFFSET,
            PropertyKeyStrings.OUTPUT_MODE,
            PropertyKeyStrings.MOTION_PASSTHROUGH,
        };

        public const string ACTION_TYPE_NAME = "GyroMouseAction";

        // PS_MOTION passes the sensors whatever the gyro buttons say (JoyShockMapper main.cpp 1108-1114); the
        // "also pass motion" option passes them all the time as well.
        public override bool OutputsNativeGyro => mouseParams.outputMode == GyroMouseOutputMode.PsMotion || mouseParams.motionPassthrough;
        public override bool PassesMotion => true;
        private const bool DEFAULT_SMOOTHING_ENABLED = false;

        private double xMotion;
        private double yMotion;
        public GyroMouseParams mouseParams;
        private bool previousTriggerActivated;
        private bool toggleActiveState;
        private readonly GyroActivationHold activationHold = new GyroActivationHold();
        private bool invertActive;
        private readonly GyroActivationHold invertActivationHold = new GyroActivationHold();
        private bool useParentSmoothingFilter;
        private readonly JsmGyroSmoother jsmGyroSmoother = new JsmGyroSmoother();
        private readonly JsmccDecaySmoother jsmccDecay = new JsmccDecaySmoother();
        private readonly JsmccOneEuro jsmccOneEuro = new JsmccOneEuro();
        private readonly JsmccDecelBrake jsmccBrake = new JsmccDecelBrake();
        private readonly JsmGyroTrackball jsmTrackball = new JsmGyroTrackball();
        // JSMCC's decelBrakeOmegaRaw: the gyro speed after smoothing and before the cutoff.
        private float decelOmegaRaw;

        public GyroMouse()
        {
            actionTypeName = ACTION_TYPE_NAME;
            mouseParams = new GyroMouseParams()
            {
                sensitivity = GyroMouseParams.SENSITIVITY_DEFAULT,
                deadzone = GyroMouseParams.DEAD_ZONE_DEFAULT,
                verticalDeadZone = 0.0,
                gyroSmoothTime = GyroMouseParams.GYRO_SMOOTH_TIME_DEFAULT,
                gyroSmoothThreshold = GyroMouseParams.GYRO_SMOOTH_THRESHOLD_DEFAULT,
                gyroCutoffSpeed = GyroMouseParams.GYRO_CUTOFF_SPEED_DEFAULT,
                gyroCutoffRecovery = GyroMouseParams.GYRO_CUTOFF_RECOVERY_DEFAULT,
                gyroSmoothingDecay = false,
                gyroOneEuro = false,
                gyroOneEuroMinCutoff = GyroMouseParams.GYRO_ONE_EURO_MIN_CUTOFF_DEFAULT,
                gyroOneEuroSpeedCoeff = GyroMouseParams.GYRO_ONE_EURO_SPEED_COEFF_DEFAULT,
                decelBrakeStrength = GyroMouseParams.DECEL_BRAKE_STRENGTH_DEFAULT,
                decelBrakeThreshold = GyroMouseParams.DECEL_BRAKE_THRESHOLD_DEFAULT,
                gyroTrackballDecay = GyroMouseParams.GYRO_TRACKBALL_DECAY_DEFAULT,
                gyroAngleSnapDegrees = 0.0,
                gyroSmoothAngleSnap = false,
                realWorldCalibration = GyroMouseParams.REAL_WORLD_CALIBRATION_DEFAULT,
                inGameSens = GyroMouseParams.IN_GAME_SENS_DEFAULT,
                accelCurve = GyroMouseParams.ACCEL_CURVE_DEFAULT,
                minGyroThreshold = GyroMouseParams.MIN_GYRO_THRESHOLD_DEFAULT,
                maxGyroThreshold = GyroMouseParams.MAX_GYRO_THRESHOLD_DEFAULT,
                minAccelXSens = GyroMouseParams.MIN_ACCEL_SENS_DEFAULT,
                minAccelYSens = GyroMouseParams.VERTICAL_SENSITIVITY_DEFAULT,
                maxAccelXSens = GyroMouseParams.MAX_ACCEL_SENS_DEFAULT,
                maxAccelYSens = GyroMouseParams.VERTICAL_SENSITIVITY_DEFAULT,
                powerExponent = GyroMouseParams.POWER_EXPONENT_DEFAULT,
                powerVRef = GyroMouseParams.POWER_VREF_DEFAULT,
                naturalVHalf = GyroMouseParams.NATURAL_VHALF_DEFAULT,
                sigmoidMid = GyroMouseParams.SIGMOID_MID_DEFAULT,
                sigmoidWidth = GyroMouseParams.SIGMOID_WIDTH_DEFAULT,
                jumpTau = GyroMouseParams.JUMP_TAU_DEFAULT,
                verticalSensitivity = GyroMouseParams.VERTICAL_SENSITIVITY_DEFAULT,
                triggerActivates = true,
                activationHoldMs = 0,
                andCond = false,
                gyroTriggerButtons = new JoypadActionCodes[1]
                {
                    JoypadActionCodes.AlwaysOn,
                },
                jitterCompensation = false,
                useMouseOffset = GyroMouseParams.USE_MOUSE_OFFSET_DEFAULT,
                smoothing = DEFAULT_SMOOTHING_ENABLED,
                multiplierCompensation = GyroMouseParams.MULTIPLIER_COMPENSATION_DEFAULT,
                accelerationMultiplier = GyroMouseParams.ACCELERATION_MULTIPLIER_DEFAULT,
                verticalAccelerationMultiplier = GyroMouseParams.VERTICAL_ACCELERATION_MULTIPLIER_DEFAULT,
                verticalAccelerationScaleMode = GyroMouseParams.VERTICAL_ACCELERATION_SCALE_MODE_DEFAULT,
                triggerSensitivityModifier = new TriggerSensitivityModifierSettings(
                    GyroMouseParams.SENSITIVITY_DEFAULT),
            };

            mouseParams.smoothingFilterSettings = new SmoothingFilterSettings();
            mouseParams.smoothingFilterSettings.Init();
            mouseParams.orientation = GyroOrientationSettings.CreateDefault();
            mouseParams.invert = GyroInvertSettings.CreateDefault();
            mouseParams.buttonSensitivityOverride = ButtonSensitivityOverrideSettings.CreateDefault();
            onlyOnPrimary = true;
        }

        public GyroMouse(GyroMouseParams mouseParams)
        {
            actionTypeName = ACTION_TYPE_NAME;
            this.mouseParams = mouseParams;
            onlyOnPrimary = true;
        }

        public GyroMouse(GyroMouse parentAction)
        {
            actionTypeName = ACTION_TYPE_NAME;
            this.parentAction = parentAction;
            this.mouseParams = parentAction.mouseParams;
            onlyOnPrimary = true;
        }

        public override void Prepare(Mapper mapper, ref GyroEventFrame gyroFrame, bool alterState = true)
        {
            GyroMouseOutputMode outputMode = mouseParams.outputMode;
            if (outputMode == GyroMouseOutputMode.PsMotion)
            {
                // The motion sensors go to the virtual pad as they are (the mapper passes them while the action is
                // active), ungated as in JoyShockMapper; no mouse.
                xMotion = yMotion = 0.0;
                mapper.ResetRouteMouseRemainder(MouseOutputRoute.Gyro);
                active = true;
                activeEvent = false;
                return;
            }

            StickActionCodes stickOutput = outputMode == GyroMouseOutputMode.LeftStick ? StickActionCodes.LS
                : outputMode == GyroMouseOutputMode.RightStick ? StickActionCodes.RS : StickActionCodes.Empty;
            JoypadActionCodes[] tempTriggerButtons = mouseParams.gyroTriggerButtons;
            bool triggerButtonActive = mapper.IsButtonsActiveDraft(tempTriggerButtons,
                mouseParams.andCond);

            bool triggerActivated = true;
            if (!mouseParams.triggerActivates && triggerButtonActive)
            {
                triggerActivated = false;
            }
            else if (mouseParams.triggerActivates && !triggerButtonActive)
            {
                triggerActivated = false;
            }

            if (mouseParams.toggleAction)
            {
                if (triggerActivated && triggerActivated != previousTriggerActivated)
                {
                    toggleActiveState = !toggleActiveState;
                }

                previousTriggerActivated = triggerActivated;
                triggerActivated = toggleActiveState;
            }
            else
            {
                previousTriggerActivated = triggerActivated;
            }

            triggerActivated = activationHold.Update(triggerActivated,
                mouseParams.activationHoldMs, gyroFrame.timeElapsed);

            // GYRO_ON and GYRO_OFF bindings, held, override the gyro button (the later press wins).
            bool? forcedGyro = mapper.GyroForcedState;
            if (forcedGyro.HasValue) triggerActivated = forcedGyro.Value;

            if (!triggerActivated)
            {
                // A gated gyro still drives its virtual stick, with no speed: JoyShockMapper zeroes the gyro and
                // still writes the stick (centred, or the physical stick alone).
                if (stickOutput != StickActionCodes.Empty) mapper.JsmVirtualSticks.AddGyro(stickOutput, 0.0, 0.0);
                jsmGyroSmoother.Reset();
                jsmccDecay.Reset();
                jsmccOneEuro.Reset();
                jsmccBrake.Reset();
                jsmTrackball.Reset();
                mapper.ResetRouteMouseRemainder(MouseOutputRoute.Gyro);
                mouseParams.smoothingFilterSettings.filterX.Filter(0.0, mapper.CurrentRate);
                mouseParams.smoothingFilterSettings.filterY.Filter(0.0, mapper.CurrentRate);

                active = false;
                activeEvent = false;
                return;
            }

            // Independent, trigger-gated final-output invert. Unrelated to the horizontal/
            // vertical source selection above - it just flips whichever value ends up
            // driving mouse X/Y, resolved here (where gyroFrame.timeElapsed is available
            // for the hold-time debounce) and applied in Event().
            bool invertTriggerButtonActive = mapper.IsButtonsActiveDraft(
                mouseParams.invert.triggerButtons, mouseParams.invert.andCond);

            bool invertRequested = true;
            if (!mouseParams.invert.triggerActivates && invertTriggerButtonActive)
            {
                invertRequested = false;
            }
            else if (mouseParams.invert.triggerActivates && !invertTriggerButtonActive)
            {
                invertRequested = false;
            }

            invertRequested = invertActivationHold.Update(invertRequested,
                mouseParams.invert.activationHoldMs, gyroFrame.timeElapsed);

            invertActive = mouseParams.invert.enabled && invertRequested;

            // The constant mouse offset is an opt-in setting; without it no constant term is added.
            double offset = mouseParams.useMouseOffset ? gyroSensDefinition.mouseOffset : 0.0;

            // While the override buttons are held, the override's sensitivity settings
            // stand in for the base ones for this frame.
            GyroSensitivityValues sens = GyroSensitivityValues.FromParams(mouseParams);
            ButtonSensitivityOverrideSettings sensOverride = mouseParams.buttonSensitivityOverride;
            if (sensOverride.enabled && sensOverride.HasButtons &&
                mapper.IsButtonsActiveDraft(sensOverride.triggerButtons, sensOverride.andCond))
            {
                sens = sensOverride.Resolve(mouseParams);
            }

            // Real world calibration over in-game sensitivity. The sensitivity
            // multiplier is deliberately not folded in here, it arrives later as
            // modSensMultiX/Y so that the accel curve can vary it per frame.
            double coefficient = (mouseParams.realWorldCalibration / mouseParams.inGameSens);
            double sensMulti = sens.sensitivity;
            double effectiveSensitivity = TriggerSensitivityModifier.Evaluate(
                mouseParams.triggerSensitivityModifier, sensMulti,
                mapper.GetNormalisedTriggerPosition(mouseParams.triggerSensitivityModifier.trigger));
            double triggerSensitivityScale = sensMulti > 0.0
                ? effectiveSensitivity / sensMulti : 1.0;
            double verticalTriggerSensitivityScale = mouseParams.triggerSensitivityModifier.modifyVerticalSensitivity
                ? triggerSensitivityScale : 1.0;
            double deadZone = mouseParams.deadzone;

            double timeElapsed = gyroFrame.timeElapsed;
            timeElapsed = timeElapsed - (mapper.remainderCutoff(timeElapsed * 10000.0, 1.0) / 10000.0);

            double tempDouble = 1.0;

            double deltaAngVelX;
            double deltaAngVelY;
            GyroSpaceChoice activeSpace = mouseParams.orientation.gyroSpace;
            if (activeSpace != GyroSpaceChoice.LocalSpace && !gyroFrame.GravValid)
            {
                // Gravity has not converged yet (first frames after connect).
                activeSpace = GyroSpaceChoice.LocalSpace;
            }

            if (activeSpace == GyroSpaceChoice.LocalSpace)
            {
                deltaAngVelX = GyroOrientationResolver.Resolve(mouseParams.orientation.horizontal,
                    gyroFrame.AngGyroYaw, gyroFrame.AngGyroRoll, gyroFrame.AngGyroPitch);
                deltaAngVelY = GyroOrientationResolver.Resolve(mouseParams.orientation.vertical,
                    gyroFrame.AngGyroYaw, gyroFrame.AngGyroRoll, gyroFrame.AngGyroPitch);
            }
            else
            {
                GyroMotionAxisAdapter.ToMotionSpace(mapper.GyroSensorConventionDeviceType,
                    gyroFrame.AngGyroYaw, gyroFrame.AngGyroPitch, gyroFrame.AngGyroRoll,
                    gyroFrame.AccelXG, gyroFrame.AccelYG, gyroFrame.AccelZG,
                    out double gmGyroX, out double gmGyroY, out double gmGyroZ,
                    out _, out _, out _);

                GyroSpaceResolver.Resolve(activeSpace,
                    gmGyroX, gmGyroY, gmGyroZ,
                    gyroFrame.GravX, gyroFrame.GravY, gyroFrame.GravZ,
                    out double spaceH, out double spaceV);

                GyroMotionAxisAdapter.FromMotionSpace(spaceH, spaceV,
                    out deltaAngVelX, out deltaAngVelY);

                // Gravity-space final-output invert. Local Space is untouched here: it
                // applies its inversion per source inside GyroOrientationResolver above.
                if (mouseParams.orientation.spaceInvertX) deltaAngVelX = -deltaAngVelX;
                if (mouseParams.orientation.spaceInvertY) deltaAngVelY = -deltaAngVelY;
            }

            ApplyJsmGyroFilters(ref deltaAngVelX, ref deltaAngVelY, timeElapsed);
            ApplyJsmTrackball(mapper, ref deltaAngVelX, ref deltaAngVelY, timeElapsed);

            // Angle/deadzone basis, derived from the deg/s vector directly rather than
            // from rounded raw counts. Rounding to int used to throw the angle off for
            // small movements; the space output is not integral so we must not round.
            double tempAngle = Math.Atan2(-deltaAngVelY, deltaAngVelX);
            double normX = Math.Abs(Math.Cos(tempAngle));
            double normY = Math.Abs(Math.Sin(tempAngle));
            int signX = Math.Sign(deltaAngVelX);
            int signY = Math.Sign(deltaAngVelY);

            double deadzoneX = Math.Abs(normX * deadZone);
            double deadzoneY = Math.Abs(normY * deadZone);

            if (Math.Abs(deltaAngVelX) > deadzoneX)
            {
                deltaAngVelX -= signX * deadzoneX;
            }
            else
            {
                deltaAngVelX = 0;
            }

            if (Math.Abs(deltaAngVelY) > deadzoneY)
            {
                deltaAngVelY -= signY * deadzoneY;
            }
            else
            {
                deltaAngVelY = 0;
            }

            if (mouseParams.verticalDeadZone > 0.0 && Math.Abs(deltaAngVelY) < mouseParams.verticalDeadZone) deltaAngVelY = 0;

            // JSMCC's decel brake looks at the gyro speed before the angle snap and scales the velocity after the curve.
            float decelMultiplier = jsmccBrake.Step(decelOmegaRaw,
                MathF.Sqrt((float)deltaAngVelX * (float)deltaAngVelX + (float)deltaAngVelY * (float)deltaAngVelY),
                (float)timeElapsed, (float)mouseParams.decelBrakeStrength, (float)mouseParams.decelBrakeThreshold);

            AngleSnapping.Apply(ref deltaAngVelX, ref deltaAngVelY,
                mouseParams.gyroAngleSnapDegrees, mouseParams.gyroSmoothAngleSnap);

            if (mouseParams.gyroAngleSnapDegrees > 0.0)
            {
                double snappedMagnitude = Math.Sqrt((deltaAngVelX * deltaAngVelX) +
                    (deltaAngVelY * deltaAngVelY));
                if (snappedMagnitude > 0.0)
                {
                    normX = Math.Abs(deltaAngVelX) / snappedMagnitude;
                    normY = Math.Abs(deltaAngVelY) / snappedMagnitude;
                    signX = Math.Sign(deltaAngVelX);
                    signY = Math.Sign(deltaAngVelY);
                }
            }

            double modSensMultiX = 1.0;
            double modSensMultiY = 1.0;
            if (sens.accelCurve == GyroMouseAccelCurveChoice.None)
            {
                modSensMultiX = sens.sensitivity;
                modSensMultiY = sens.sensitivity;
            }
            else
            {
                double activeMinThreshold = Math.Min(sens.minGyroThreshold,
                    sens.maxGyroThreshold);
                double activeMaxThreshold = Math.Max(sens.minGyroThreshold,
                    sens.maxGyroThreshold);
                double minXSens = sens.minAccelXSens;
                double maxXSens = sens.maxAccelXSens;
                double minYSens = sens.minAccelYSens;
                double maxYSens = sens.maxAccelYSens;

                modSensMultiX = minXSens;
                modSensMultiY = minYSens;

                if (IsJsmccCurve(sens.accelCurve))
                {
                    // JoyShockMapper custom curve's maths, in single precision, on the speed past the minimum
                    // threshold. Quadratic and Jump reach the top at the width of the threshold range.
                    float omega = MathF.Sqrt((float)deltaAngVelX * (float)deltaAngVelX + (float)deltaAngVelY * (float)deltaAngVelY);
                    float omegaAdjusted = MathF.Max(0.0f, omega - (float)activeMinThreshold);
                    float vSpan = (float)(activeMaxThreshold - activeMinThreshold);
                    float sMinX = (float)minXSens, sMaxX = (float)maxXSens, sMinY = (float)minYSens, sMaxY = (float)maxYSens;
                    switch (sens.accelCurve)
                    {
                        case GyroMouseAccelCurveChoice.Natural:
                            modSensMultiX = JsmccCurves.Natural(omegaAdjusted, sMinX, sMaxX, (float)sens.naturalVHalf);
                            modSensMultiY = JsmccCurves.Natural(omegaAdjusted, sMinY, sMaxY, (float)sens.naturalVHalf);
                            break;
                        case GyroMouseAccelCurveChoice.Power:
                            modSensMultiX = JsmccCurves.Power(omegaAdjusted, sMinX, sMaxX, (float)sens.powerVRef, (float)sens.powerExponent);
                            modSensMultiY = JsmccCurves.Power(omegaAdjusted, sMinY, sMaxY, (float)sens.powerVRef, (float)sens.powerExponent);
                            break;
                        case GyroMouseAccelCurveChoice.Quadratic:
                            modSensMultiX = JsmccCurves.Quadratic(omegaAdjusted, sMinX, sMaxX, vSpan);
                            modSensMultiY = JsmccCurves.Quadratic(omegaAdjusted, sMinY, sMaxY, vSpan);
                            break;
                        case GyroMouseAccelCurveChoice.Sigmoid:
                            modSensMultiX = JsmccCurves.Sigmoid(omegaAdjusted, sMinX, sMaxX, (float)mouseParams.sigmoidMid, (float)mouseParams.sigmoidWidth);
                            modSensMultiY = JsmccCurves.Sigmoid(omegaAdjusted, sMinY, sMaxY, (float)mouseParams.sigmoidMid, (float)mouseParams.sigmoidWidth);
                            break;
                        case GyroMouseAccelCurveChoice.Jump:
                            modSensMultiX = JsmccCurves.Jump(omegaAdjusted, sMinX, sMaxX, vSpan, (float)mouseParams.jumpTau);
                            modSensMultiY = JsmccCurves.Jump(omegaAdjusted, sMinY, sMaxY, vSpan, (float)mouseParams.jumpTau);
                            break;
                    }
                }
                else
                {
                    double minThresSquared = activeMinThreshold * activeMinThreshold;
                    double distSquared = (deltaAngVelX * deltaAngVelX) + (deltaAngVelY * deltaAngVelY);
                    bool isPastMinThreshold = distSquared >= minThresSquared;
                    if (isPastMinThreshold)
                    {
                        double dps_test = activeMaxThreshold - activeMinThreshold;
                        double dist = Math.Sqrt(distSquared);
                        double pastMinThreshold = dist - activeMinThreshold;
                        double alpha = 0.0;

                        switch (sens.accelCurve)
                        {
                            case GyroMouseAccelCurveChoice.Linear:
                                if (pastMinThreshold < dps_test)
                                {
                                    alpha = (dist - activeMinThreshold) / dps_test;
                                }
                                else
                                {
                                    alpha = 1.0;
                                }

                                break;

                            case GyroMouseAccelCurveChoice.Cubic:
                                if (pastMinThreshold < dps_test)
                                {
                                    alpha = (dist - activeMinThreshold) / dps_test;
                                    alpha = alpha * alpha * alpha;
                                }
                                else
                                {
                                    alpha = 1.0;
                                }

                                break;
                            default: break;
                        }

                        modSensMultiX = minXSens + (maxXSens - minXSens) * alpha;
                        modSensMultiY = minYSens + (maxYSens - minYSens) * alpha;
                    }
                }
            }

            if (decelMultiplier < 1.0f)
            {
                modSensMultiX *= decelMultiplier;
                modSensMultiY *= decelMultiplier;
            }

            // Find degrees displacement for gamepad poll
            double xAng = deltaAngVelX * timeElapsed;
            double yAng = deltaAngVelY * timeElapsed;

            double finalCoefficient = coefficient * modSensMultiX;
            double finalCoefficientY = coefficient * modSensMultiY;
            finalCoefficient *= triggerSensitivityScale;
            finalCoefficientY *= verticalTriggerSensitivityScale;
            if (mouseParams.multiplierCompensation)
            {
                double accelMultiplier = Math.Clamp(mouseParams.accelerationMultiplier,
                    0.01, 100.0);
                double verticalAccelMultiplier = Math.Clamp(
                    mouseParams.verticalAccelerationMultiplier, 0.01, 100.0);
                finalCoefficient /= accelMultiplier;
                finalCoefficientY /= verticalAccelMultiplier;
            }

            xMotion = deltaAngVelX != 0 ? finalCoefficient * (xAng * tempDouble)
                + (normX * (offset * signX)) : 0;

            yMotion = deltaAngVelY != 0 ? finalCoefficientY * (yAng * tempDouble)
                + (normY * (offset * signY)) : 0;

            if (sens.accelCurve == GyroMouseAccelCurveChoice.None)
            {
                double vertMultiplier = sens.sensitivity > 0.0
                    ? sens.verticalSensitivity / sens.sensitivity
                    : sens.verticalSensitivity;
                if (vertMultiplier != 1.0)
                {
                    yMotion = vertMultiplier * yMotion;
                }
            }

            if (stickOutput != StickActionCodes.Empty)
            {
                // JoyShockMapper's gyroXVelocity and gyroYVelocity: the gyro in degrees a second times the
                // sensitivity the curve chose, before the mouse calibration (real world calibration, in-game
                // sensitivity) and the poll time that only the mouse uses. Mouse space: x right, y down.
                double velocityX = 0.0, velocityY = 0.0;
                if (deltaAngVelX != 0.0) velocityX = modSensMultiX * triggerSensitivityScale * deltaAngVelX;
                if (deltaAngVelY != 0.0) velocityY = modSensMultiY * verticalTriggerSensitivityScale * deltaAngVelY;
                if (mouseParams.multiplierCompensation)
                {
                    velocityX /= Math.Clamp(mouseParams.accelerationMultiplier, 0.01, 100.0);
                    velocityY /= Math.Clamp(mouseParams.verticalAccelerationMultiplier, 0.01, 100.0);
                }

                if (sens.accelCurve == GyroMouseAccelCurveChoice.None)
                {
                    double stickVertMultiplier = sens.sensitivity > 0.0
                        ? sens.verticalSensitivity / sens.sensitivity
                        : sens.verticalSensitivity;
                    velocityY *= stickVertMultiplier;
                }

                if (invertActive)
                {
                    GyroInvertApplier.Apply(mouseParams.invert.axisChoice, ref velocityX, ref velocityY);
                }

                mapper.JsmVirtualSticks.AddGyro(stickOutput, velocityX, velocityY);
                mapper.ResetRouteMouseRemainder(MouseOutputRoute.Gyro);
                xMotion = yMotion = 0.0;
                active = false;
                activeEvent = false;
                return;
            }

            if (mouseParams.jitterCompensation)
            {
                // Possibly expose threshold later
                const double threshold = 0.48;
                const float thresholdF = (float)threshold;

                double absX = Math.Abs(xMotion);
                if (absX <= normX * threshold)
                {
                    xMotion = signX * Math.Pow(absX / thresholdF, 1.408) * threshold;
                }

                double absY = Math.Abs(yMotion);
                if (absY <= normY * threshold)
                {
                    yMotion = signY * Math.Pow(absY / thresholdF, 1.408) * threshold;
                }
            }

            if (xMotion != 0.0 || yMotion != 0.0)
            {
                active = true;
            }
            else
            {
                active = false;

                mouseParams.smoothingFilterSettings.filterX.Filter(0.0, mapper.CurrentRate);
                mouseParams.smoothingFilterSettings.filterY.Filter(0.0, mapper.CurrentRate);
            }

            activeEvent = true;
        }

        // The curves that run through JsmccCurves: JoyShockMapper custom curve's own five.
        private static bool IsJsmccCurve(GyroMouseAccelCurveChoice curve)
        {
            return curve == GyroMouseAccelCurveChoice.Natural || curve == GyroMouseAccelCurveChoice.Power ||
                curve == GyroMouseAccelCurveChoice.Quadratic || curve == GyroMouseAccelCurveChoice.Sigmoid ||
                curve == GyroMouseAccelCurveChoice.Jump;
        }

        // JoyShockMapper's gyro smoothing (or JSMCC's decay smoothing), JSMCC's One Euro filter, then the gyro cutoff,
        // on the gyro speed after the gyro space and before any sensitivity (main.cpp joyShockPollCallback). With
        // nothing set they are left out and what they keep is cleared.
        private void ApplyJsmGyroFilters(ref double deltaAngVelX, ref double deltaAngVelY, double timeElapsed)
        {
            float smoothThreshold = (float)mouseParams.gyroSmoothThreshold;
            float cutoffSpeed = (float)mouseParams.gyroCutoffSpeed;
            float cutoffRecovery = (float)mouseParams.gyroCutoffRecovery;
            bool decay = mouseParams.gyroSmoothingDecay;
            bool oneEuro = mouseParams.gyroOneEuro;
            bool brake = mouseParams.decelBrakeStrength > 0.0;
            if (smoothThreshold <= 0.0f && cutoffSpeed <= 0.0f && cutoffRecovery <= 0.0f && !decay && !oneEuro && !brake)
            {
                jsmGyroSmoother.Reset();
                jsmccDecay.Reset();
                jsmccOneEuro.Reset();
                decelOmegaRaw = 0.0f;
                return;
            }

            float x = (float)deltaAngVelX;
            float y = (float)deltaAngVelY;
            float deltaTime = (float)timeElapsed;
            if (decay)
            {
                jsmGyroSmoother.Reset();
                jsmccDecay.Apply(x, y, deltaTime, (float)mouseParams.gyroSmoothTime, smoothThreshold, out x, out y);
            }
            else
            {
                jsmccDecay.Reset();
                if (smoothThreshold > 0.0f)
                {
                    // The poll time is JoyShockMapper's TICK_TIME; here it is the time since the last gyro report.
                    jsmGyroSmoother.Apply(x, y, (float)mouseParams.gyroSmoothTime, smoothThreshold,
                        (float)(timeElapsed * 1000.0), out x, out y);
                }
                else
                {
                    jsmGyroSmoother.Reset();
                }
            }

            if (oneEuro)
            {
                jsmccOneEuro.Apply(x, y, deltaTime, (float)mouseParams.gyroOneEuroMinCutoff,
                    (float)mouseParams.gyroOneEuroSpeedCoeff, out x, out y);
            }
            else
            {
                jsmccOneEuro.Reset();
            }

            decelOmegaRaw = MathF.Sqrt(x * x + y * y);
            JsmGyroCutoff.Apply(ref x, ref y, cutoffSpeed, cutoffRecovery);
            deltaAngVelX = x;
            deltaAngVelY = y;
        }

        // JoyShockMapper's gyro trackball (GYRO_TRACKBALL, GYRO_TRACK_X, GYRO_TRACK_Y): it follows the smoothing and the
        // cutoff and comes before the angle snap and the curve. The samples keep filling while no binding holds it.
        private void ApplyJsmTrackball(Mapper mapper, ref double deltaAngVelX, ref double deltaAngVelY, double timeElapsed)
        {
            float x = (float)deltaAngVelX;
            float y = (float)deltaAngVelY;
            bool holdX = mapper.GyroTrackballXHeld;
            bool holdY = mapper.GyroTrackballYHeld;
            jsmTrackball.Apply(ref x, ref y, (float)timeElapsed, (float)mouseParams.gyroTrackballDecay, holdX, holdY);

            // Only a held axis takes the single precision value, so the gyro is untouched while nothing holds a trackball.
            if (holdX) deltaAngVelX = x;
            if (holdY) deltaAngVelY = y;

            // GYRO_INV_X, GYRO_INV_Y and GYRO_INVERT flip the gyro, after the trackball as in JoyShockMapper.
            if (mapper.GyroInvertXHeld) deltaAngVelX = -deltaAngVelX;
            if (mapper.GyroInvertYHeld) deltaAngVelY = -deltaAngVelY;
        }

        public override void Event(Mapper mapper)
        {
            double tempX = xMotion, tempY = yMotion;

            // Orientation-level inversion is resolved at the source in Prepare() via
            // GyroOrientationResolver, not here - legacy invertX/invertY are migration-only
            // and not read here. The independent, trigger-gated Gyro Invert feature flips
            // the final resolved output instead, applied here based on invertActive
            // (computed in Prepare(), where the trigger/hold-time state is evaluated).
            double outXMotion = tempX;
            double outYMotion = tempY;

            if (invertActive)
            {
                GyroInvertApplier.Apply(mouseParams.invert.axisChoice, ref outXMotion, ref outYMotion);
            }

            bool mouseSync = true;
            if (mouseParams.minThreshold != 1.0)
            {
                double distSqu = (xMotion * xMotion) + (yMotion * yMotion);
                if (distSqu <= (mouseParams.minThreshold * mouseParams.minThreshold))
                {
                    outXMotion = 0.0; outYMotion = 0.0;
                    mapper.ResetRouteMouseRemainder(MouseOutputRoute.Gyro);
                    mouseSync = false;
                }
            }

            if (mouseParams.smoothing)
            {
                mapper.GenerateMouseEventFilteredV2(mouseParams.smoothingFilterSettings.filterX,
                    mouseParams.smoothingFilterSettings.filterY,
                    ref outXMotion, ref outYMotion);

                mapper.AddLockableRouteRelativeMouseMotion(MouseOutputRoute.Gyro, outXMotion, outYMotion);
                mapper.SetRouteRelativeMouseSync(MouseOutputRoute.Gyro, mouseSync);
            }
            else
            {
                // Allow mapper to handle event
                mapper.AddLockableRouteRelativeMouseMotion(MouseOutputRoute.Gyro, outXMotion, outYMotion);
                mapper.SetRouteRelativeMouseSync(MouseOutputRoute.Gyro, mouseSync);
            }

            if (xMotion != 0.0 || yMotion != 0.0)
            {
                active = true;
            }
            else
            {
                active = false;
            }

            activeEvent = false;
        }

        public override void Release(Mapper mapper, bool resetState = true, bool ignoreReleaseActions = false)
        {
            xMotion = yMotion = 0.0;
            active = false;
            activeEvent = false;
            toggleActiveState = false;
            previousTriggerActivated = false;
            mouseParams.smoothingFilterSettings.filterX.Reset();
            mouseParams.smoothingFilterSettings.filterY.Reset();
        }

        public override void SoftRelease(Mapper mapper, MapAction checkAction, bool resetState = true)
        {
            xMotion = yMotion = 0.0;
            active = false;
            activeEvent = false;
            toggleActiveState = false;
            previousTriggerActivated = false;

            if (!useParentSmoothingFilter)
            {
                mouseParams.smoothingFilterSettings.filterX.Reset();
                mouseParams.smoothingFilterSettings.filterY.Reset();
            }
        }

        public override void BlankEvent(Mapper mapper)
        {
            mapper.ResetRouteMouseRemainder(MouseOutputRoute.Gyro);
            active = false;
            activeEvent = false;
            toggleActiveState = false;
            previousTriggerActivated = false;

            if (!useParentSmoothingFilter)
            {
                mouseParams.smoothingFilterSettings.filterX.Reset();
                mouseParams.smoothingFilterSettings.filterY.Reset();
            }
        }

        public override GyroMapAction DuplicateAction()
        {
            return new GyroMouse(this);
        }

        public override void SoftCopyFromParent(GyroMapAction parentAction)
        {
            if (parentAction is GyroMouse tempMouseAction)
            {
                base.SoftCopyFromParent(parentAction);

                this.parentAction = parentAction;
                tempMouseAction.hasLayeredAction = true;
                mappingId = tempMouseAction.mappingId;

                gyroSensDefinition = new GyroSensDefinition(tempMouseAction.gyroSensDefinition);

                tempMouseAction.NotifyPropertyChanged += TempMouseAction_NotifyPropertyChanged;

                // Determine the set with properties that should inherit
                // from the parent action
                IEnumerable<string> useParentProList =
                    fullPropertySet.Except(changedProperties);

                foreach (string parentPropType in useParentProList)
                {
                    switch(parentPropType)
                    {
                        case PropertyKeyStrings.NAME:
                            name = tempMouseAction.name;
                            break;
                        case PropertyKeyStrings.DEAD_ZONE:
                            mouseParams.deadzone = tempMouseAction.mouseParams.deadzone;
                            break;
                        case PropertyKeyStrings.VERTICAL_DEAD_ZONE:
                            mouseParams.verticalDeadZone = tempMouseAction.mouseParams.verticalDeadZone;
                            break;
                        case PropertyKeyStrings.GYRO_SMOOTH_TIME:
                            mouseParams.gyroSmoothTime = tempMouseAction.mouseParams.gyroSmoothTime;
                            break;
                        case PropertyKeyStrings.GYRO_SMOOTH_THRESHOLD:
                            mouseParams.gyroSmoothThreshold = tempMouseAction.mouseParams.gyroSmoothThreshold;
                            break;
                        case PropertyKeyStrings.GYRO_CUTOFF_SPEED:
                            mouseParams.gyroCutoffSpeed = tempMouseAction.mouseParams.gyroCutoffSpeed;
                            break;
                        case PropertyKeyStrings.GYRO_CUTOFF_RECOVERY:
                            mouseParams.gyroCutoffRecovery = tempMouseAction.mouseParams.gyroCutoffRecovery;
                            break;
                        case PropertyKeyStrings.GYRO_SMOOTHING_DECAY:
                            mouseParams.gyroSmoothingDecay = tempMouseAction.mouseParams.gyroSmoothingDecay;
                            break;
                        case PropertyKeyStrings.GYRO_ONE_EURO:
                            mouseParams.gyroOneEuro = tempMouseAction.mouseParams.gyroOneEuro;
                            break;
                        case PropertyKeyStrings.GYRO_ONE_EURO_MIN_CUTOFF:
                            mouseParams.gyroOneEuroMinCutoff = tempMouseAction.mouseParams.gyroOneEuroMinCutoff;
                            break;
                        case PropertyKeyStrings.GYRO_ONE_EURO_SPEED_COEFF:
                            mouseParams.gyroOneEuroSpeedCoeff = tempMouseAction.mouseParams.gyroOneEuroSpeedCoeff;
                            break;
                        case PropertyKeyStrings.DECEL_BRAKE_STRENGTH:
                            mouseParams.decelBrakeStrength = tempMouseAction.mouseParams.decelBrakeStrength;
                            break;
                        case PropertyKeyStrings.DECEL_BRAKE_THRESHOLD:
                            mouseParams.decelBrakeThreshold = tempMouseAction.mouseParams.decelBrakeThreshold;
                            break;
                        case PropertyKeyStrings.GYRO_TRACKBALL_DECAY:
                            mouseParams.gyroTrackballDecay = tempMouseAction.mouseParams.gyroTrackballDecay;
                            break;
                        case PropertyKeyStrings.ANGLE_SNAP_DEGREES:
                            mouseParams.gyroAngleSnapDegrees = tempMouseAction.mouseParams.gyroAngleSnapDegrees;
                            break;
                        case PropertyKeyStrings.SMOOTH_ANGLE_SNAP:
                            mouseParams.gyroSmoothAngleSnap = tempMouseAction.mouseParams.gyroSmoothAngleSnap;
                            break;
                        case PropertyKeyStrings.TRIGGER_BUTTONS:
                            mouseParams.gyroTriggerButtons = tempMouseAction.mouseParams.gyroTriggerButtons;
                            break;
                        case PropertyKeyStrings.TRIGGER_ACTIVATE:
                            mouseParams.triggerActivates = tempMouseAction.mouseParams.triggerActivates;
                            break;
                        case PropertyKeyStrings.ACTIVATION_HOLD_MS:
                            mouseParams.activationHoldMs = tempMouseAction.mouseParams.activationHoldMs;
                            break;
                        case PropertyKeyStrings.TRIGGER_EVAL_COND:
                            mouseParams.andCond = tempMouseAction.mouseParams.andCond;
                            break;
                        case PropertyKeyStrings.REAL_WORLD_CALIBRATION:
                            mouseParams.realWorldCalibration = tempMouseAction.mouseParams.realWorldCalibration;
                            break;
                        case PropertyKeyStrings.IN_GAME_SENS:
                            mouseParams.inGameSens = tempMouseAction.mouseParams.inGameSens;
                            break;
                        case PropertyKeyStrings.ACCEL_CURVE:
                            mouseParams.accelCurve = tempMouseAction.mouseParams.accelCurve;
                            break;
                        case PropertyKeyStrings.MIN_ACCEL_X_SENS:
                            mouseParams.minAccelXSens = tempMouseAction.mouseParams.minAccelXSens;
                            break;
                        case PropertyKeyStrings.MAX_ACCEL_X_SENS:
                            mouseParams.maxAccelXSens = tempMouseAction.mouseParams.maxAccelXSens;
                            break;
                        case PropertyKeyStrings.MIN_ACCEL_Y_SENS:
                            mouseParams.minAccelYSens = tempMouseAction.mouseParams.minAccelYSens;
                            break;
                        case PropertyKeyStrings.MAX_ACCEL_Y_SENS:
                            mouseParams.maxAccelYSens = tempMouseAction.mouseParams.maxAccelYSens;
                            break;
                        case PropertyKeyStrings.MIN_GYRO_THRESHOLD:
                            mouseParams.minGyroThreshold = tempMouseAction.mouseParams.minGyroThreshold;
                            break;
                        case PropertyKeyStrings.MAX_GYRO_THRESHOLD:
                            mouseParams.maxGyroThreshold = tempMouseAction.mouseParams.maxGyroThreshold;
                            break;
                        case PropertyKeyStrings.POWER_CURVE_VREF:
                            mouseParams.powerVRef = tempMouseAction.mouseParams.powerVRef;
                            break;
                        case PropertyKeyStrings.POWER_CURVE_EXPONENT:
                            mouseParams.powerExponent = tempMouseAction.mouseParams.powerExponent;
                            break;
                        case PropertyKeyStrings.NATURAL_CURVE_VHALF:
                            mouseParams.naturalVHalf = tempMouseAction.mouseParams.naturalVHalf;
                            break;
                        case PropertyKeyStrings.SIGMOID_CURVE_MID:
                            mouseParams.sigmoidMid = tempMouseAction.mouseParams.sigmoidMid;
                            break;
                        case PropertyKeyStrings.SIGMOID_CURVE_WIDTH:
                            mouseParams.sigmoidWidth = tempMouseAction.mouseParams.sigmoidWidth;
                            break;
                        case PropertyKeyStrings.JUMP_CURVE_TAU:
                            mouseParams.jumpTau = tempMouseAction.mouseParams.jumpTau;
                            break;
                        case PropertyKeyStrings.SENSITIVITY:
                            mouseParams.sensitivity = tempMouseAction.mouseParams.sensitivity;
                            break;
                        case PropertyKeyStrings.VERTICAL_SENSITIVITY:
                            mouseParams.verticalSensitivity = tempMouseAction.mouseParams.verticalSensitivity;
                            break;
                        case PropertyKeyStrings.INVERT_X:
                            mouseParams.invertX = tempMouseAction.mouseParams.invertX;
                            break;
                        case PropertyKeyStrings.INVERT_Y:
                            mouseParams.invertY = tempMouseAction.mouseParams.invertY;
                            break;
                        case PropertyKeyStrings.X_AXIS:
                            mouseParams.useForXAxis = tempMouseAction.mouseParams.useForXAxis;
                            break;
                        case PropertyKeyStrings.GYRO_SPACE:
                            mouseParams.orientation.gyroSpace = tempMouseAction.mouseParams.orientation.gyroSpace;
                            break;
                        case PropertyKeyStrings.HORIZONTAL_CONTROL:
                            mouseParams.orientation.horizontal.source = tempMouseAction.mouseParams.orientation.horizontal.source;
                            break;
                        case PropertyKeyStrings.VERTICAL_CONTROL:
                            mouseParams.orientation.vertical.source = tempMouseAction.mouseParams.orientation.vertical.source;
                            break;
                        case PropertyKeyStrings.HORIZONTAL_INVERT:
                            mouseParams.orientation.horizontal.invertSingle = tempMouseAction.mouseParams.orientation.horizontal.invertSingle;
                            break;
                        case PropertyKeyStrings.VERTICAL_INVERT:
                            mouseParams.orientation.vertical.invertSingle = tempMouseAction.mouseParams.orientation.vertical.invertSingle;
                            break;
                        case PropertyKeyStrings.HORIZONTAL_YAW_CONTRIBUTION:
                            mouseParams.orientation.horizontal.yawContribution = tempMouseAction.mouseParams.orientation.horizontal.yawContribution;
                            break;
                        case PropertyKeyStrings.HORIZONTAL_ROLL_CONTRIBUTION:
                            mouseParams.orientation.horizontal.rollContribution = tempMouseAction.mouseParams.orientation.horizontal.rollContribution;
                            break;
                        case PropertyKeyStrings.VERTICAL_YAW_CONTRIBUTION:
                            mouseParams.orientation.vertical.yawContribution = tempMouseAction.mouseParams.orientation.vertical.yawContribution;
                            break;
                        case PropertyKeyStrings.VERTICAL_ROLL_CONTRIBUTION:
                            mouseParams.orientation.vertical.rollContribution = tempMouseAction.mouseParams.orientation.vertical.rollContribution;
                            break;
                        case PropertyKeyStrings.SPACE_INVERT_X:
                            mouseParams.orientation.spaceInvertX = tempMouseAction.mouseParams.orientation.spaceInvertX;
                            break;
                        case PropertyKeyStrings.SPACE_INVERT_Y:
                            mouseParams.orientation.spaceInvertY = tempMouseAction.mouseParams.orientation.spaceInvertY;
                            break;
                        case PropertyKeyStrings.INVERT_GYRO_ENABLED:
                            mouseParams.invert.enabled = tempMouseAction.mouseParams.invert.enabled;
                            break;
                        case PropertyKeyStrings.INVERT_GYRO_AXIS:
                            mouseParams.invert.axisChoice = tempMouseAction.mouseParams.invert.axisChoice;
                            break;
                        case PropertyKeyStrings.INVERT_GYRO_TRIGGER_BUTTONS:
                            mouseParams.invert.triggerButtons = tempMouseAction.mouseParams.invert.triggerButtons;
                            break;
                        case PropertyKeyStrings.INVERT_GYRO_TRIGGER_ACTIVATES:
                            mouseParams.invert.triggerActivates = tempMouseAction.mouseParams.invert.triggerActivates;
                            break;
                        case PropertyKeyStrings.INVERT_GYRO_TRIGGER_EVAL_COND:
                            mouseParams.invert.andCond = tempMouseAction.mouseParams.invert.andCond;
                            break;
                        case PropertyKeyStrings.INVERT_GYRO_ACTIVATION_HOLD_MS:
                            mouseParams.invert.activationHoldMs = tempMouseAction.mouseParams.invert.activationHoldMs;
                            break;
                        case PropertyKeyStrings.MIN_THRESHOLD:
                            mouseParams.minThreshold = tempMouseAction.mouseParams.minThreshold;
                            break;
                        case PropertyKeyStrings.TOGGLE_ACTION:
                            mouseParams.toggleAction = tempMouseAction.mouseParams.toggleAction;
                            ResetToggleActiveState();
                            break;
                        case PropertyKeyStrings.JITTER_COMPENSATION:
                            mouseParams.jitterCompensation = tempMouseAction.mouseParams.jitterCompensation;
                            break;
                        case PropertyKeyStrings.USE_MOUSE_OFFSET:
                            mouseParams.useMouseOffset = tempMouseAction.mouseParams.useMouseOffset;
                            break;
                        case PropertyKeyStrings.SMOOTHING_ENABLED:
                            mouseParams.smoothing = tempMouseAction.mouseParams.smoothing;
                            break;
                        case PropertyKeyStrings.SMOOTHING_FILTER:
                            mouseParams.smoothingFilterSettings.minCutOff = tempMouseAction.mouseParams.smoothingFilterSettings.minCutOff;
                            mouseParams.smoothingFilterSettings.beta = tempMouseAction.mouseParams.smoothingFilterSettings.beta;
                            mouseParams.smoothingFilterSettings.UpdateSmoothingFilters();
                            useParentSmoothingFilter = true;
                            break;
                        case PropertyKeyStrings.BUTTON_SENSITIVITY_OVERRIDE:
                            mouseParams.buttonSensitivityOverride = tempMouseAction.mouseParams.buttonSensitivityOverride;
                            break;
                        case PropertyKeyStrings.OUTPUT_MODE:
                            mouseParams.outputMode = tempMouseAction.mouseParams.outputMode;
                            break;
                        case PropertyKeyStrings.MOTION_PASSTHROUGH:
                            mouseParams.motionPassthrough = tempMouseAction.mouseParams.motionPassthrough;
                            break;
                        case PropertyKeyStrings.MULTIPLIER_COMPENSATION:
                            mouseParams.multiplierCompensation = tempMouseAction.mouseParams.multiplierCompensation;
                            break;
                        case PropertyKeyStrings.ACCELERATION_MULTIPLIER:
                            mouseParams.accelerationMultiplier = tempMouseAction.mouseParams.accelerationMultiplier;
                            break;
                        case PropertyKeyStrings.VERTICAL_ACCELERATION_MULTIPLIER:
                            mouseParams.verticalAccelerationMultiplier = tempMouseAction.mouseParams.verticalAccelerationMultiplier;
                            break;
                        case PropertyKeyStrings.VERTICAL_ACCELERATION_SCALE_MODE:
                            mouseParams.verticalAccelerationScaleMode = tempMouseAction.mouseParams.verticalAccelerationScaleMode;
                            break;
                        default:
                            break;
                    }
                }
            }
        }

        private void TempMouseAction_NotifyPropertyChanged(object sender, NotifyPropertyChangeArgs e)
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

            GyroMouse tempMouseAction = parentAction as GyroMouse;

            switch (propertyName)
            {
                case PropertyKeyStrings.NAME:
                    name = tempMouseAction.name;
                    break;
                case PropertyKeyStrings.DEAD_ZONE:
                    mouseParams.deadzone = tempMouseAction.mouseParams.deadzone;
                    break;
                case PropertyKeyStrings.VERTICAL_DEAD_ZONE:
                    mouseParams.verticalDeadZone = tempMouseAction.mouseParams.verticalDeadZone;
                    break;
                case PropertyKeyStrings.GYRO_SMOOTH_TIME:
                    mouseParams.gyroSmoothTime = tempMouseAction.mouseParams.gyroSmoothTime;
                    break;
                case PropertyKeyStrings.GYRO_SMOOTH_THRESHOLD:
                    mouseParams.gyroSmoothThreshold = tempMouseAction.mouseParams.gyroSmoothThreshold;
                    break;
                case PropertyKeyStrings.GYRO_CUTOFF_SPEED:
                    mouseParams.gyroCutoffSpeed = tempMouseAction.mouseParams.gyroCutoffSpeed;
                    break;
                case PropertyKeyStrings.GYRO_CUTOFF_RECOVERY:
                    mouseParams.gyroCutoffRecovery = tempMouseAction.mouseParams.gyroCutoffRecovery;
                    break;
                case PropertyKeyStrings.GYRO_SMOOTHING_DECAY:
                    mouseParams.gyroSmoothingDecay = tempMouseAction.mouseParams.gyroSmoothingDecay;
                    break;
                case PropertyKeyStrings.GYRO_ONE_EURO:
                    mouseParams.gyroOneEuro = tempMouseAction.mouseParams.gyroOneEuro;
                    break;
                case PropertyKeyStrings.GYRO_ONE_EURO_MIN_CUTOFF:
                    mouseParams.gyroOneEuroMinCutoff = tempMouseAction.mouseParams.gyroOneEuroMinCutoff;
                    break;
                case PropertyKeyStrings.GYRO_ONE_EURO_SPEED_COEFF:
                    mouseParams.gyroOneEuroSpeedCoeff = tempMouseAction.mouseParams.gyroOneEuroSpeedCoeff;
                    break;
                case PropertyKeyStrings.DECEL_BRAKE_STRENGTH:
                    mouseParams.decelBrakeStrength = tempMouseAction.mouseParams.decelBrakeStrength;
                    break;
                case PropertyKeyStrings.DECEL_BRAKE_THRESHOLD:
                    mouseParams.decelBrakeThreshold = tempMouseAction.mouseParams.decelBrakeThreshold;
                    break;
                case PropertyKeyStrings.GYRO_TRACKBALL_DECAY:
                    mouseParams.gyroTrackballDecay = tempMouseAction.mouseParams.gyroTrackballDecay;
                    break;
                case PropertyKeyStrings.ANGLE_SNAP_DEGREES:
                    mouseParams.gyroAngleSnapDegrees = tempMouseAction.mouseParams.gyroAngleSnapDegrees;
                    break;
                case PropertyKeyStrings.SMOOTH_ANGLE_SNAP:
                    mouseParams.gyroSmoothAngleSnap = tempMouseAction.mouseParams.gyroSmoothAngleSnap;
                    break;
                case PropertyKeyStrings.TRIGGER_BUTTONS:
                    mouseParams.gyroTriggerButtons = tempMouseAction.mouseParams.gyroTriggerButtons;
                    break;
                case PropertyKeyStrings.TRIGGER_ACTIVATE:
                    mouseParams.triggerActivates = tempMouseAction.mouseParams.triggerActivates;
                    break;
                case PropertyKeyStrings.ACTIVATION_HOLD_MS:
                    mouseParams.activationHoldMs = tempMouseAction.mouseParams.activationHoldMs;
                    break;
                case PropertyKeyStrings.TRIGGER_EVAL_COND:
                    mouseParams.andCond = tempMouseAction.mouseParams.andCond;
                    break;
                case PropertyKeyStrings.REAL_WORLD_CALIBRATION:
                    mouseParams.realWorldCalibration = tempMouseAction.mouseParams.realWorldCalibration;
                    break;
                case PropertyKeyStrings.IN_GAME_SENS:
                    mouseParams.inGameSens = tempMouseAction.mouseParams.inGameSens;
                    break;
                case PropertyKeyStrings.ACCEL_CURVE:
                    mouseParams.accelCurve = tempMouseAction.mouseParams.accelCurve;
                    break;
                case PropertyKeyStrings.MIN_ACCEL_X_SENS:
                    mouseParams.minAccelXSens = tempMouseAction.mouseParams.minAccelXSens;
                    break;
                case PropertyKeyStrings.MAX_ACCEL_X_SENS:
                    mouseParams.maxAccelXSens = tempMouseAction.mouseParams.maxAccelXSens;
                    break;
                case PropertyKeyStrings.MIN_ACCEL_Y_SENS:
                    mouseParams.minAccelYSens = tempMouseAction.mouseParams.minAccelYSens;
                    break;
                case PropertyKeyStrings.MAX_ACCEL_Y_SENS:
                    mouseParams.maxAccelYSens = tempMouseAction.mouseParams.maxAccelYSens;
                    break;
                case PropertyKeyStrings.MIN_GYRO_THRESHOLD:
                    mouseParams.minGyroThreshold = tempMouseAction.mouseParams.minGyroThreshold;
                    break;
                case PropertyKeyStrings.MAX_GYRO_THRESHOLD:
                    mouseParams.maxGyroThreshold = tempMouseAction.mouseParams.maxGyroThreshold;
                    break;
                case PropertyKeyStrings.POWER_CURVE_VREF:
                    mouseParams.powerVRef = tempMouseAction.mouseParams.powerVRef;
                    break;
                case PropertyKeyStrings.POWER_CURVE_EXPONENT:
                    mouseParams.powerExponent = tempMouseAction.mouseParams.powerExponent;
                    break;
                case PropertyKeyStrings.NATURAL_CURVE_VHALF:
                    mouseParams.naturalVHalf = tempMouseAction.mouseParams.naturalVHalf;
                    break;
                case PropertyKeyStrings.SIGMOID_CURVE_MID:
                    mouseParams.sigmoidMid = tempMouseAction.mouseParams.sigmoidMid;
                    break;
                case PropertyKeyStrings.SIGMOID_CURVE_WIDTH:
                    mouseParams.sigmoidWidth = tempMouseAction.mouseParams.sigmoidWidth;
                    break;
                case PropertyKeyStrings.JUMP_CURVE_TAU:
                    mouseParams.jumpTau = tempMouseAction.mouseParams.jumpTau;
                    break;
                case PropertyKeyStrings.SENSITIVITY:
                    mouseParams.sensitivity = tempMouseAction.mouseParams.sensitivity;
                    break;
                case PropertyKeyStrings.VERTICAL_SENSITIVITY:
                    mouseParams.verticalSensitivity = tempMouseAction.mouseParams.verticalSensitivity;
                    break;
                case PropertyKeyStrings.INVERT_X:
                    mouseParams.invertX = tempMouseAction.mouseParams.invertX;
                    break;
                case PropertyKeyStrings.INVERT_Y:
                    mouseParams.invertY = tempMouseAction.mouseParams.invertY;
                    break;
                case PropertyKeyStrings.X_AXIS:
                    mouseParams.useForXAxis = tempMouseAction.mouseParams.useForXAxis;
                    break;
                case PropertyKeyStrings.GYRO_SPACE:
                    mouseParams.orientation.gyroSpace = tempMouseAction.mouseParams.orientation.gyroSpace;
                    break;
                case PropertyKeyStrings.HORIZONTAL_CONTROL:
                    mouseParams.orientation.horizontal.source = tempMouseAction.mouseParams.orientation.horizontal.source;
                    break;
                case PropertyKeyStrings.VERTICAL_CONTROL:
                    mouseParams.orientation.vertical.source = tempMouseAction.mouseParams.orientation.vertical.source;
                    break;
                case PropertyKeyStrings.HORIZONTAL_INVERT:
                    mouseParams.orientation.horizontal.invertSingle = tempMouseAction.mouseParams.orientation.horizontal.invertSingle;
                    break;
                case PropertyKeyStrings.VERTICAL_INVERT:
                    mouseParams.orientation.vertical.invertSingle = tempMouseAction.mouseParams.orientation.vertical.invertSingle;
                    break;
                case PropertyKeyStrings.HORIZONTAL_YAW_CONTRIBUTION:
                    mouseParams.orientation.horizontal.yawContribution = tempMouseAction.mouseParams.orientation.horizontal.yawContribution;
                    break;
                case PropertyKeyStrings.HORIZONTAL_ROLL_CONTRIBUTION:
                    mouseParams.orientation.horizontal.rollContribution = tempMouseAction.mouseParams.orientation.horizontal.rollContribution;
                    break;
                case PropertyKeyStrings.VERTICAL_YAW_CONTRIBUTION:
                    mouseParams.orientation.vertical.yawContribution = tempMouseAction.mouseParams.orientation.vertical.yawContribution;
                    break;
                case PropertyKeyStrings.VERTICAL_ROLL_CONTRIBUTION:
                    mouseParams.orientation.vertical.rollContribution = tempMouseAction.mouseParams.orientation.vertical.rollContribution;
                    break;
                case PropertyKeyStrings.SPACE_INVERT_X:
                    mouseParams.orientation.spaceInvertX = tempMouseAction.mouseParams.orientation.spaceInvertX;
                    break;
                case PropertyKeyStrings.SPACE_INVERT_Y:
                    mouseParams.orientation.spaceInvertY = tempMouseAction.mouseParams.orientation.spaceInvertY;
                    break;
                case PropertyKeyStrings.INVERT_GYRO_ENABLED:
                    mouseParams.invert.enabled = tempMouseAction.mouseParams.invert.enabled;
                    break;
                case PropertyKeyStrings.INVERT_GYRO_AXIS:
                    mouseParams.invert.axisChoice = tempMouseAction.mouseParams.invert.axisChoice;
                    break;
                case PropertyKeyStrings.INVERT_GYRO_TRIGGER_BUTTONS:
                    mouseParams.invert.triggerButtons = tempMouseAction.mouseParams.invert.triggerButtons;
                    break;
                case PropertyKeyStrings.INVERT_GYRO_TRIGGER_ACTIVATES:
                    mouseParams.invert.triggerActivates = tempMouseAction.mouseParams.invert.triggerActivates;
                    break;
                case PropertyKeyStrings.INVERT_GYRO_TRIGGER_EVAL_COND:
                    mouseParams.invert.andCond = tempMouseAction.mouseParams.invert.andCond;
                    break;
                case PropertyKeyStrings.INVERT_GYRO_ACTIVATION_HOLD_MS:
                    mouseParams.invert.activationHoldMs = tempMouseAction.mouseParams.invert.activationHoldMs;
                    break;
                case PropertyKeyStrings.MIN_THRESHOLD:
                    mouseParams.minThreshold = tempMouseAction.mouseParams.minThreshold;
                    break;
                case PropertyKeyStrings.TOGGLE_ACTION:
                    mouseParams.toggleAction = tempMouseAction.mouseParams.toggleAction;
                    ResetToggleActiveState();
                    break;
                case PropertyKeyStrings.JITTER_COMPENSATION:
                    mouseParams.jitterCompensation = tempMouseAction.mouseParams.jitterCompensation;
                    break;
                case PropertyKeyStrings.USE_MOUSE_OFFSET:
                    mouseParams.useMouseOffset = tempMouseAction.mouseParams.useMouseOffset;
                    break;
                case PropertyKeyStrings.SMOOTHING_ENABLED:
                    mouseParams.smoothing = tempMouseAction.mouseParams.smoothing;
                    break;
                case PropertyKeyStrings.SMOOTHING_FILTER:
                    mouseParams.smoothingFilterSettings.minCutOff = tempMouseAction.mouseParams.smoothingFilterSettings.minCutOff;
                    mouseParams.smoothingFilterSettings.beta = tempMouseAction.mouseParams.smoothingFilterSettings.beta;
                    mouseParams.smoothingFilterSettings.UpdateSmoothingFilters();
                    useParentSmoothingFilter = true;
                    break;
                case PropertyKeyStrings.BUTTON_SENSITIVITY_OVERRIDE:
                    mouseParams.buttonSensitivityOverride = tempMouseAction.mouseParams.buttonSensitivityOverride;
                    break;
                case PropertyKeyStrings.OUTPUT_MODE:
                    mouseParams.outputMode = tempMouseAction.mouseParams.outputMode;
                    break;
                case PropertyKeyStrings.MOTION_PASSTHROUGH:
                    mouseParams.motionPassthrough = tempMouseAction.mouseParams.motionPassthrough;
                    break;
                case PropertyKeyStrings.MULTIPLIER_COMPENSATION:
                    mouseParams.multiplierCompensation = tempMouseAction.mouseParams.multiplierCompensation;
                    break;
                case PropertyKeyStrings.ACCELERATION_MULTIPLIER:
                    mouseParams.accelerationMultiplier = tempMouseAction.mouseParams.accelerationMultiplier;
                    break;
                case PropertyKeyStrings.VERTICAL_ACCELERATION_MULTIPLIER:
                    mouseParams.verticalAccelerationMultiplier = tempMouseAction.mouseParams.verticalAccelerationMultiplier;
                    break;
                case PropertyKeyStrings.VERTICAL_ACCELERATION_SCALE_MODE:
                    mouseParams.verticalAccelerationScaleMode = tempMouseAction.mouseParams.verticalAccelerationScaleMode;
                    break;
                default:
                    break;
            }
        }

        private void ResetToggleActiveState()
        {
            toggleActiveState = false;
            previousTriggerActivated = false;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.AxisModifiers;
using DS4MapperTest.StickModifiers;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.MouseModifiers;
using System.Diagnostics;

namespace DS4MapperTest.StickActions
{
    // How Hybrid Aim's speeds are measured.
    public enum HybridAimUnits
    {
        // The app's own: degrees of camera turn, converted to mouse counts through the profile's angle
        // calibration (as the Joystick Mouse does).
        Degrees = 0,

        // JoyShockMapper's HYBRID_AIM: STICK_SENS and MOUSELIKE_FACTOR are mouse counts, with no calibration
        // (its README: "no calibration implemented yet").
        Counts = 1,
    }

    // JoyShockMapper's HYBRID_AIM stick mode (JoyShock.cpp processStick, bb69784, lines 1325-1469): a
    // stick-like term (speed from how far the stick is pushed) added to a mouse-like term (movement from how
    // far the stick moved this poll), with edge push (the mouse-like speed carries on while the stick is held
    // at its edge) and a return dead zone (output is held back while the stick heads back to the centre).
    //
    // The algorithm is JoyShockMapper's, step for step: the raw stick and its previous poll (the physical
    // stick's, whatever it was bound to), the inner and outer dead zones as radii, radial() returning 0 when
    // the stick is on an axis, angleBasedDeadzone() unclamped (it turns negative below the return dead zone
    // angle, which reverses the output), and a NaN from the trigonometry acting as a fully active dead zone.
    // The history JoyShockMapper keeps per stick is cleared when the action is released.
    //
    // STICK_POWER is StickPower, applied to the magnitude after the app's own output curve. The vertical speeds
    // are VerticalScale (STICK_SENS y / x) for the stick-like term and MouselikeVerticalScale (MOUSELIKE_FACTOR
    // y / x, VerticalScale when unset) for edge push and the mouse-like term. Fractions of a count are carried to
    // the next poll, as JoyShockMapper's moveMouse does.
    public class StickHybridAim : StickMapAction
    {
        public class PropertyKeyStrings
        {
            public const string NAME = "Name";
            public const string DEAD_ZONE = "DeadZone";
            public const string MAX_ZONE = "MaxZone";
            public const string OUTPUT_CURVE = "OutputCurve";
            public const string DEGREES_PER_SECOND = "DegreesPerSecond";
            public const string VERTICAL_SCALE = "VerticalScale";
            public const string MOUSELIKE_FACTOR = "MouselikeFactor";
            public const string MOUSELIKE_VERTICAL_SCALE = "MouselikeVerticalScale";
            public const string EDGE_PUSH_ENABLED = "EdgePushEnabled";
            public const string RETURN_DEADZONE_ENABLED = "ReturnDeadzoneEnabled";
            public const string RETURN_DEADZONE_ANGLE = "ReturnDeadzoneAngle";
            public const string RETURN_DEADZONE_CUTOFF_ANGLE = "ReturnDeadzoneCutoffAngle";
            public const string UNITS = "Units";
            public const string STICK_POWER = "StickPower";
        }

        private HashSet<string> fullPropertySet = new HashSet<string>()
        {
            PropertyKeyStrings.NAME,
            PropertyKeyStrings.DEAD_ZONE,
            PropertyKeyStrings.MAX_ZONE,
            PropertyKeyStrings.OUTPUT_CURVE,
            PropertyKeyStrings.DEGREES_PER_SECOND,
            PropertyKeyStrings.VERTICAL_SCALE,
            PropertyKeyStrings.MOUSELIKE_FACTOR,
            PropertyKeyStrings.MOUSELIKE_VERTICAL_SCALE,
            PropertyKeyStrings.EDGE_PUSH_ENABLED,
            PropertyKeyStrings.RETURN_DEADZONE_ENABLED,
            PropertyKeyStrings.RETURN_DEADZONE_ANGLE,
            PropertyKeyStrings.RETURN_DEADZONE_CUTOFF_ANGLE,
            PropertyKeyStrings.UNITS,
            PropertyKeyStrings.STICK_POWER,
        };

        public const string ACTION_TYPE_NAME = "StickHybridAimAction";

        // Matches JoyShockMapper's Stick::SMOOTHING_STEPS.
        private const int SMOOTHING_STEPS = 4;

        public const double DefaultDegreesPerSecond = StickMouse.DefaultDegreesPerSecond;
        public const double MaxDegreesPerSecond = StickMouse.MaxDegreesPerSecond;
        public const double DefaultVerticalScale = MouseMotionSettings.DefaultVerticalScale;
        public const double MaxVerticalScale = MouseMotionSettings.MaxVerticalScale;
        public const double DefaultMouselikeFactor = 180.0;
        public const double MaxMouselikeFactor = 3600.0;
        public const double DefaultReturnDeadzoneAngle = 45.0;
        public const double DefaultReturnDeadzoneCutoffAngle = 90.0;
        public const double DefaultStickPower = 1.0;
        public const double MaxStickPower = 10.0;

        // JoyShockMapper's own outer deadzone default (its setting is a margin of
        // 0.1 subtracted from 1.0). Leaving this at 1.0 would put the "pegged at
        // the edge" test out of reach of a real stick, which disables edge push
        // and pins smallestMagnitude at 0 for the lifetime of the action.
        public const double DefaultMaxZone = 0.9;
        public const double DefaultDeadZone = 0.10;

        private StickDeadZone deadMod;
        private MouseMotionSettings motion = new MouseMotionSettings();

        private double degreesPerSecond = DefaultDegreesPerSecond;
        private double mouselikeFactor = DefaultMouselikeFactor;
        private double? mouselikeVerticalScale;
        private bool edgePushEnabled = true;
        private bool returnDeadzoneEnabled = true;
        private double returnDeadzoneAngle = DefaultReturnDeadzoneAngle;
        private double returnDeadzoneCutoffAngle = DefaultReturnDeadzoneCutoffAngle;
        private HybridAimUnits units = HybridAimUnits.Degrees;
        private double stickPower = DefaultStickPower;

        // Per-frame carry-over state (mirrors JoyShockMapper's Stick struct).
        private float edgePushAmount = 0.0f;
        private float smallestMagnitude = 0.0f;
        private int smoothingCounter = 0;
        private float[] previousVelocitiesX = new float[SMOOTHING_STEPS];
        private float[] previousVelocitiesY = new float[SMOOTHING_STEPS];
        private float[] previousOutputX = new float[SMOOTHING_STEPS];
        private float[] previousOutputY = new float[SMOOTHING_STEPS];
        private float[] previousOutputRadial = new float[SMOOTHING_STEPS];

        // The counts not sent yet (JoyShockMapper's moveMouse accumulator).
        private float remainderX, remainderY;
        private int xMotion;
        private int yMotion;

        public StickDeadZone DeadMod { get => deadMod; }

        public StickOutCurve.Curve OutputCurve
        {
            get => motion.OutputCurve;
            set => motion.OutputCurve = value;
        }

        // The stick-like speed at full deflection: degrees a second (Degrees), or JoyShockMapper's STICK_SENS
        // (Counts: STICK_SENS / 2 counts a second).
        public double DegreesPerSecond
        {
            get => degreesPerSecond;
            set => degreesPerSecond = double.IsFinite(value)
                ? Math.Clamp(value, 0.0, MaxDegreesPerSecond)
                : DefaultDegreesPerSecond;
        }

        // The vertical stick-like speed relative to the horizontal (STICK_SENS y / x).
        public double VerticalScale
        {
            get => motion.VerticalScale;
            set => motion.VerticalScale = value;
        }

        // How far the stick's own movement turns: degrees (Degrees) or counts (Counts, MOUSELIKE_FACTOR) for a
        // travel from the centre to the edge.
        public double MouselikeFactor
        {
            get => mouselikeFactor;
            set => mouselikeFactor = double.IsFinite(value)
                ? Math.Clamp(value, 0.0, MaxMouselikeFactor)
                : DefaultMouselikeFactor;
        }

        // The vertical mouse-like and edge push speed relative to the horizontal (MOUSELIKE_FACTOR y / x); null
        // uses VerticalScale.
        public double? MouselikeVerticalScale
        {
            get => mouselikeVerticalScale;
            set => mouselikeVerticalScale = value is double scale && double.IsFinite(scale)
                ? Math.Clamp(scale, 0.0, MaxVerticalScale)
                : (double?)null;
        }

        public double EffectiveMouselikeVerticalScale => mouselikeVerticalScale ?? motion.VerticalScale;

        public bool EdgePushEnabled { get => edgePushEnabled; set => edgePushEnabled = value; }
        public bool ReturnDeadzoneEnabled { get => returnDeadzoneEnabled; set => returnDeadzoneEnabled = value; }

        public double ReturnDeadzoneAngle
        {
            get => returnDeadzoneAngle;
            set => returnDeadzoneAngle = Math.Clamp(value, 0.0, 180.0);
        }

        public double ReturnDeadzoneCutoffAngle
        {
            get => returnDeadzoneCutoffAngle;
            set => returnDeadzoneCutoffAngle = Math.Clamp(value, 0.0, 180.0);
        }

        public HybridAimUnits Units
        {
            get => units;
            set => units = Enum.IsDefined(typeof(HybridAimUnits), value) ? value : HybridAimUnits.Degrees;
        }

        // JoyShockMapper's STICK_POWER: the magnitude is raised to this power (1 is linear, 0 is full speed as soon
        // as the stick leaves the dead zone).
        public double StickPower
        {
            get => stickPower;
            set => stickPower = double.IsFinite(value) ? Math.Clamp(value, 0.0, MaxStickPower) : DefaultStickPower;
        }

        public StickHybridAim()
        {
            actionTypeName = ACTION_TYPE_NAME;
            deadMod = new StickDeadZone(DefaultDeadZone, DefaultMaxZone, 0.0);
            deadMod.CircleDead = true;
        }

        public StickHybridAim(StickDefinition stickDefinition)
        {
            actionTypeName = ACTION_TYPE_NAME;
            this.stickDefinition = stickDefinition;
            deadMod = new StickDeadZone(DefaultDeadZone, DefaultMaxZone, 0.0);
            deadMod.CircleDead = true;
        }

        public StickHybridAim(StickHybridAim parentAction)
        {
            actionTypeName = ACTION_TYPE_NAME;
            this.parentAction = parentAction;
            parentAction.hasLayeredAction = true;
            mappingId = parentAction.mappingId;
            this.stickDefinition = new StickDefinition(parentAction.stickDefinition);
            deadMod = new StickDeadZone(parentAction.deadMod);
            motion = new MouseMotionSettings(parentAction.motion);
            degreesPerSecond = parentAction.degreesPerSecond;
            mouselikeFactor = parentAction.mouselikeFactor;
            mouselikeVerticalScale = parentAction.mouselikeVerticalScale;
            edgePushEnabled = parentAction.edgePushEnabled;
            returnDeadzoneEnabled = parentAction.returnDeadzoneEnabled;
            returnDeadzoneAngle = parentAction.returnDeadzoneAngle;
            returnDeadzoneCutoffAngle = parentAction.returnDeadzoneCutoffAngle;
            units = parentAction.units;
            stickPower = parentAction.stickPower;
        }

        // JoyShockMapper's radial() (JoyShock.cpp 13-19): the signed projection of (vX, vY) on the direction of
        // (x, y), and 0 when the stick is exactly on an axis.
        private static float Radial(float vX, float vY, float x, float y)
        {
            if (x != 0.0f && y != 0.0f)
            {
                return (vX * x + vY * y) / MathF.Sqrt(x * x + y * y);
            }

            return 0.0f;
        }

        // JoyShockMapper's angleBasedDeadzone() (JoyShock.cpp 21-28), unclamped. NaN compares false: 0.
        private static float AngleBasedDeadzone(float theta, float returnDeadzone, float returnDeadzoneCutoff)
        {
            if (theta <= returnDeadzoneCutoff)
            {
                return (theta - returnDeadzone) / returnDeadzoneCutoff;
            }

            return 0.0f;
        }

        private static double ApplyCurveScalar(StickOutCurve.Curve curve, double value)
        {
            if (curve == StickOutCurve.Curve.Linear || value == 0.0)
            {
                return value;
            }

            StickOutCurve.CalcOutValue(curve, value, 0.0, out double curved, out _);
            return curved;
        }

        // The magnitude after the output curve and STICK_POWER (pow(magnitude, STICK_POWER) in JoyShockMapper).
        private float Shape(float magnitude) => motion.OutputCurve == StickOutCurve.Curve.Linear
            ? MathF.Pow(magnitude, (float)stickPower)
            : MathF.Pow((float)ApplyCurveScalar(motion.OutputCurve, magnitude), (float)stickPower);

        // An axis value as a fraction of its half range, as JoyShockMapper's stick values are.
        private static float Raw(int value, StickDefinition.StickAxisData axis)
        {
            int direction = value - axis.mid;
            int extent = (direction >= 0 ? axis.max : axis.min) - axis.mid;
            return extent != 0 ? (float)(direction / (double)Math.Abs(extent)) : 0.0f;
        }

        // In single precision, as JoyShockMapper works: the return dead zone's arccosine of a direction straight back to
        // the centre lands on either side of -1 by rounding, and JoyShockMapper's NaN there (a fully active dead zone)
        // only reproduces in the same precision.
        public override void Prepare(Mapper mapper, int axisXVal, int axisYVal,
            bool alterState = true)
        {
            active = false;
            activeEvent = false;

            float rawX = Raw(axisXVal, stickDefinition.xAxis);
            float rawY = Raw(axisYVal, stickDefinition.yAxis);
            (int previousX, int previousY) = mapper.PreviousStickAxes;
            float rawLastX = Raw(previousX, stickDefinition.xAxis);
            float rawLastY = Raw(previousY, stickDefinition.yAxis);

            float innerDeadzone = (float)deadMod.DeadZone;
            float outerDeadzone = (float)deadMod.MaxZone;

            float velocityX = rawX - rawLastX;
            float velocityY = -rawY + rawLastY;
            float velocityRadial = Radial(velocityX, velocityY, rawX, -rawY);
            float deflection = MathF.Sqrt(rawX * rawX + rawY * rawY);
            float previousDeflection = MathF.Sqrt(rawLastX * rawLastX + rawLastY * rawLastY);
            float magnitude = 0.0f;
            float angle = MathF.Atan2(-rawY, rawX);
            bool inDeadzone;

            if (deflection > innerDeadzone)
            {
                inDeadzone = false;
                magnitude = (deflection - innerDeadzone) / (outerDeadzone - innerDeadzone);

                if (deflection > outerDeadzone)
                {
                    // Clip the outward radial velocity.
                    if (velocityRadial > 0.0f)
                    {
                        float dot = velocityX * MathF.Sin(angle) + velocityY * -MathF.Cos(angle);
                        velocityX = dot * MathF.Sin(angle);
                        velocityY = dot * -MathF.Cos(angle);
                    }

                    magnitude = 1.0f;

                    // Entering the edge.
                    if (previousDeflection <= outerDeadzone)
                    {
                        float averageVelocityX = 0.0f, averageVelocityY = 0.0f;
                        int steps = 0;
                        int counter = smoothingCounter;
                        while (steps < SMOOTHING_STEPS)
                        {
                            averageVelocityX += previousVelocitiesX[counter];
                            averageVelocityY += previousVelocitiesY[counter];
                            counter = counter == 0 ? SMOOTHING_STEPS - 1 : counter - 1;
                            steps++;
                        }

                        if (edgePushEnabled)
                        {
                            edgePushAmount *= smallestMagnitude;
                            edgePushAmount += Radial(averageVelocityX, averageVelocityY, rawX, -rawY) / steps;
                            smallestMagnitude = 1.0f;
                        }
                    }
                }
            }
            else
            {
                edgePushAmount = 0.0f;
                inDeadzone = true;
            }

            if (magnitude < smallestMagnitude)
            {
                smallestMagnitude = magnitude;
            }

            // The speeds as counts. Counts: JoyShockMapper's own numbers. Degrees: through the angle calibration.
            double countsPerUnit = 1.0;
            if (units == HybridAimUnits.Degrees)
            {
                double countsPer360 = mapper.ActionProfile.CalibCounts;
                countsPerUnit = countsPer360 > 0.0 ? countsPer360 / 360.0 : 0.0;
            }

            float turnX = (float)(degreesPerSecond * countsPerUnit);
            float turnY = (float)(degreesPerSecond * motion.VerticalScale * countsPerUnit);
            float mouselikeX = (float)(mouselikeFactor * countsPerUnit);
            float mouselikeY = (float)(mouselikeFactor * EffectiveMouselikeVerticalScale * countsPerUnit);

            double latency = mapper.CurrentLatency;
            float deltaTime = (float)(latency - (mapper.remainderCutoff(latency * 10000.0, 1.0) / 10000.0));

            // JoyShockMapper: sticklikeFactor / 2 * pow(magnitude, STICK_POWER) * cos(angle) * deltaTime. The app's
            // degrees are a speed in full (no halving).
            float half = units == HybridAimUnits.Counts ? 2f : 1f;
            float shaped = Shape(magnitude);
            float outX = turnX / half * shaped * MathF.Cos(angle) * deltaTime;
            float outY = turnY / half * shaped * MathF.Sin(angle) * deltaTime;
            float shapedSmallest = Shape(smallestMagnitude);
            outX += mouselikeX * shapedSmallest * MathF.Cos(angle) * edgePushAmount;
            outY += mouselikeY * shapedSmallest * MathF.Sin(angle) * edgePushAmount;
            outX += mouselikeX * velocityX;
            outY += mouselikeY * velocityY;

            smoothingCounter = smoothingCounter < SMOOTHING_STEPS - 1 ? smoothingCounter + 1 : 0;
            previousVelocitiesX[smoothingCounter] = velocityX;
            previousVelocitiesY[smoothingCounter] = velocityY;
            previousOutputRadial[smoothingCounter] = Radial(outX, outY, rawX, -rawY);
            previousOutputX[smoothingCounter] = outX;
            previousOutputY[smoothingCounter] = outY;

            if (returnDeadzoneEnabled)
            {
                // 0 means the dead zone is fully active, 1 the output unaltered.
                float averageOutputX = 0.0f, averageOutputY = 0.0f;
                for (int i = 0; i < SMOOTHING_STEPS; i++)
                {
                    averageOutputX += previousOutputX[i];
                    averageOutputY += previousOutputY[i];
                }

                float averageOutput = MathF.Sqrt(averageOutputX * averageOutputX + averageOutputY * averageOutputY) / SMOOTHING_STEPS;
                averageOutputX /= SMOOTHING_STEPS;
                averageOutputY /= SMOOTHING_STEPS;

                float averageOutputRadial = 0.0f;
                for (int i = 0; i < SMOOTHING_STEPS; i++)
                {
                    averageOutputRadial += previousOutputRadial[i];
                }

                averageOutputRadial /= SMOOTHING_STEPS;

                float returnDeadzone1 = 1.0f;
                float returningDeadzone = (float)((float)returnDeadzoneAngle / 180f * Math.PI);
                float returningCutoff = (float)((float)returnDeadzoneCutoffAngle / 180f * Math.PI);

                if (averageOutputRadial < 0.0f)
                {
                    float angleOutputToCenter = (float)Math.Abs(Math.PI - MathF.Acos(
                        (averageOutputX * rawLastX + averageOutputY * -rawLastY) / (averageOutput * previousDeflection)));
                    returnDeadzone1 = AngleBasedDeadzone(angleOutputToCenter, returningDeadzone, returningCutoff);
                }

                float returnDeadzone2 = 1.0f;
                if (inDeadzone)
                {
                    if (averageOutputRadial < 0.0f)
                    {
                        // Inward: a dead zone from the tangent of the concentric circle.
                        float angleEquivalent = MathF.Abs(rawLastX * averageOutputY + -rawLastY * -averageOutputX) / averageOutput;
                        returnDeadzone2 = AngleBasedDeadzone(angleEquivalent, returningDeadzone, returningCutoff);
                    }
                    else
                    {
                        // Otherwise from the distance to the centre.
                        float angleEquivalent = MathF.Asin(previousDeflection / innerDeadzone);
                        returnDeadzone2 = AngleBasedDeadzone(angleEquivalent, returningDeadzone, returningCutoff);
                    }
                }

                // std::min({ a, b }): the first unless the second is smaller.
                float returnDeadzone = returnDeadzone2 < returnDeadzone1 ? returnDeadzone2 : returnDeadzone1;
                outX *= returnDeadzone;
                outY *= returnDeadzone;
                if (returnDeadzone == 0.0f)
                {
                    edgePushAmount = 0.0f;
                }
            }

            // moveMouse: add, send the whole counts (towards zero), keep the rest.
            if (float.IsFinite(outX)) remainderX += outX;
            if (float.IsFinite(outY)) remainderY += outY;
            xMotion = (int)remainderX;
            yMotion = (int)remainderY;
            remainderX -= xMotion;
            remainderY -= yMotion;

            active = xMotion != 0 || yMotion != 0;
            activeEvent = active;
        }

        public override void Event(Mapper mapper)
        {
            if (xMotion != 0 || yMotion != 0)
            {
                mapper.AddRouteRelativeMouseMotion(MouseOutputRoute.JoystickMouse, xMotion / mapper.OsMouseSpeedDivisor, yMotion / mapper.OsMouseSpeedDivisor);
                mapper.SetRouteRelativeMouseSync(MouseOutputRoute.JoystickMouse, true);
            }

            xMotion = yMotion = 0;
            active = false;
            activeEvent = false;
        }

        public override void Release(Mapper mapper, bool resetState = true, bool ignoreReleaseActions = false)
        {
            ResetMotionState();
            active = false;
            activeEvent = false;
        }

        public override void SoftRelease(Mapper mapper, MapAction _, bool resetState = true)
        {
            ResetMotionState();
            active = false;
            activeEvent = false;
        }

        private void ResetMotionState()
        {
            xMotion = yMotion = 0;
            remainderX = remainderY = 0.0f;
            edgePushAmount = 0.0f;
            smallestMagnitude = 0.0f;
            smoothingCounter = 0;
            Array.Clear(previousVelocitiesX, 0, SMOOTHING_STEPS);
            Array.Clear(previousVelocitiesY, 0, SMOOTHING_STEPS);
            Array.Clear(previousOutputX, 0, SMOOTHING_STEPS);
            Array.Clear(previousOutputY, 0, SMOOTHING_STEPS);
            Array.Clear(previousOutputRadial, 0, SMOOTHING_STEPS);
        }

        public override StickMapAction DuplicateAction()
        {
            return new StickHybridAim(this);
        }

        public override void SoftCopyFromParent(StickMapAction parentAction)
        {
            if (parentAction is StickHybridAim tempHybridAction)
            {
                base.SoftCopyFromParent(parentAction);

                this.parentAction = parentAction;
                tempHybridAction.hasLayeredAction = true;
                mappingId = tempHybridAction.mappingId;

                this.stickDefinition =
                    new StickDefinition(tempHybridAction.stickDefinition);

                tempHybridAction.NotifyPropertyChanged += TempHybridAction_NotifyPropertyChanged;

                IEnumerable<string> useParentProList =
                    fullPropertySet.Except(changedProperties);

                foreach (string parentPropType in useParentProList)
                {
                    ApplyParentProperty(tempHybridAction, parentPropType);
                }
            }
        }

        private void TempHybridAction_NotifyPropertyChanged(object sender, NotifyPropertyChangeArgs e)
        {
            CascadePropertyChange(e.Mapper, e.PropertyName);
        }

        protected override void CascadePropertyChange(Mapper mapper, string propertyName)
        {
            if (changedProperties.Contains(propertyName))
            {
                // Property already overridden in action. Leave
                return;
            }
            else if (parentAction == null)
            {
                // No parent action. Leave
                return;
            }

            StickHybridAim tempHybridAction = parentAction as StickHybridAim;
            ApplyParentProperty(tempHybridAction, propertyName);
        }

        private void ApplyParentProperty(StickHybridAim tempHybridAction, string propertyType)
        {
            switch (propertyType)
            {
                case PropertyKeyStrings.NAME:
                    name = tempHybridAction.name;
                    break;
                case PropertyKeyStrings.DEAD_ZONE:
                    deadMod.DeadZone = tempHybridAction.deadMod.DeadZone;
                    break;
                case PropertyKeyStrings.MAX_ZONE:
                    deadMod.MaxZone = tempHybridAction.deadMod.MaxZone;
                    break;
                case PropertyKeyStrings.OUTPUT_CURVE:
                    motion.OutputCurve = tempHybridAction.motion.OutputCurve;
                    break;
                case PropertyKeyStrings.DEGREES_PER_SECOND:
                    degreesPerSecond = tempHybridAction.degreesPerSecond;
                    break;
                case PropertyKeyStrings.VERTICAL_SCALE:
                    motion.VerticalScale = tempHybridAction.motion.VerticalScale;
                    break;
                case PropertyKeyStrings.MOUSELIKE_FACTOR:
                    mouselikeFactor = tempHybridAction.mouselikeFactor;
                    break;
                case PropertyKeyStrings.MOUSELIKE_VERTICAL_SCALE:
                    mouselikeVerticalScale = tempHybridAction.mouselikeVerticalScale;
                    break;
                case PropertyKeyStrings.EDGE_PUSH_ENABLED:
                    edgePushEnabled = tempHybridAction.edgePushEnabled;
                    break;
                case PropertyKeyStrings.RETURN_DEADZONE_ENABLED:
                    returnDeadzoneEnabled = tempHybridAction.returnDeadzoneEnabled;
                    break;
                case PropertyKeyStrings.RETURN_DEADZONE_ANGLE:
                    returnDeadzoneAngle = tempHybridAction.returnDeadzoneAngle;
                    break;
                case PropertyKeyStrings.RETURN_DEADZONE_CUTOFF_ANGLE:
                    returnDeadzoneCutoffAngle = tempHybridAction.returnDeadzoneCutoffAngle;
                    break;
                case PropertyKeyStrings.UNITS:
                    units = tempHybridAction.units;
                    break;
                case PropertyKeyStrings.STICK_POWER:
                    stickPower = tempHybridAction.stickPower;
                    break;
                default:
                    break;
            }
        }
    }
}

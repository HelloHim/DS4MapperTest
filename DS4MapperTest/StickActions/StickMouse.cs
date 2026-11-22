using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.AxisModifiers;
using DS4MapperTest.StickModifiers;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.MouseModifiers;
using System.Diagnostics;

namespace DS4MapperTest.StickActions
{
    public struct StickMouseParams
    {
        public int mouseSpeed;
    }

    public class StickMouse : StickMapAction
    {
        public class PropertyKeyStrings
        {
            public const string NAME = "Name";
            public const string DEAD_ZONE = "DeadZone";
            public const string MAX_ZONE = "MaxZone";
            public const string DIR_UP = "DirUp";
            public const string DIR_DOWN = "DirDown";
            public const string DIR_LEFT = "DirLeft";
            public const string DIR_RIGHT = "DirRight";
            public const string DIAGONAL_RANGE = "DiagonalRange";
            public const string OUTPUT_CURVE = "OutputCurve";
            public const string DEGREES_PER_SECOND = "DegreesPerSecond";
            public const string STICK_POWER = "StickPower";
            public const string STICK_ACCELERATION_RATE = "StickAccelerationRate";
            public const string STICK_ACCELERATION_CAP = "StickAccelerationCap";
            public const string DELTA_SETTINGS = "DeltaSettings";
            public const string VERTICAL_SCALE = "VerticalScale";
            public const string MULTIPLIER_COMPENSATION = "MultiplierCompensation";
            public const string ACCELERATION_MULTIPLIER = "AccelerationMultiplier";
            public const string VERTICAL_ACCELERATION_MULTIPLIER = "VerticalAccelerationMultiplier";
            public const string VERTICAL_ACCELERATION_SCALE_MODE = "VerticalAccelerationScaleMode";
        }

        private HashSet<string> fullPropertySet = new HashSet<string>()
        {
            PropertyKeyStrings.NAME,
            PropertyKeyStrings.DEAD_ZONE,
            PropertyKeyStrings.MAX_ZONE,
            PropertyKeyStrings.DIR_UP,
            PropertyKeyStrings.DIR_DOWN,
            PropertyKeyStrings.DIR_LEFT,
            PropertyKeyStrings.DIR_RIGHT,
            PropertyKeyStrings.DIAGONAL_RANGE,
            PropertyKeyStrings.OUTPUT_CURVE,
            PropertyKeyStrings.DEGREES_PER_SECOND,
            PropertyKeyStrings.STICK_POWER,
            PropertyKeyStrings.STICK_ACCELERATION_RATE,
            PropertyKeyStrings.STICK_ACCELERATION_CAP,
            PropertyKeyStrings.DELTA_SETTINGS,
            PropertyKeyStrings.VERTICAL_SCALE,
            PropertyKeyStrings.MULTIPLIER_COMPENSATION,
            PropertyKeyStrings.ACCELERATION_MULTIPLIER,
            PropertyKeyStrings.VERTICAL_ACCELERATION_MULTIPLIER,
            PropertyKeyStrings.VERTICAL_ACCELERATION_SCALE_MODE,
        };

        public const double DefaultDegreesPerSecond = 360.0;
        public const double MaxDegreesPerSecond = 7200.0;
        public const double DefaultVerticalScale = MouseMotionSettings.DefaultVerticalScale;
        public const double MaxVerticalScale = MouseMotionSettings.MaxVerticalScale;
        public const int DefaultDiagonalRange = 90;
        public const bool DefaultMultiplierCompensation = false;
        public const double DefaultAccelerationMultiplier = 1.0;
        public const double DefaultVerticalAccelerationMultiplier = 1.0;
        public const bool DefaultVerticalAccelerationScaleMode = true;
        public const double MinAccelerationMultiplier = 0.01;
        public const double MaxAccelerationMultiplier = 100.0;
        public const string ACTION_TYPE_NAME = "StickMouseAction";

        private StickDeadZone deadMod;
        private MouseMotionSettings motion = new MouseMotionSettings();
        private AxisDirButton[] dirButtons = new AxisDirButton[4];
        public AxisDirButton[] DirButtons { get => dirButtons; set => dirButtons = value; }
        private double xNorm = 0.0, yNorm = 0.0;
        private double xMotion;
        private double yMotion;
        private bool[] slotOn = new bool[4];
        public bool LegacyMouseSpeedLoaded { get; set; }

        public enum DirSlot : int
        {
            Up = 0,
            Down = 1,
            Left = 2,
            Right = 3,
        }
        // JoyShockMapper's STICK_POWER (JoyShock.cpp 1093): the length after the dead zone is raised to this power;
        // 1 is linear, 0 is full speed as soon as the stick leaves the dead zone.
        public const double DefaultStickPower = 1.0;
        public const double MaxStickPower = 10.0;
        private double stickPower = DefaultStickPower;
        public double StickPower
        {
            get => stickPower;
            set => stickPower = double.IsFinite(value) ? Math.Clamp(value, 0.0, MaxStickPower) : DefaultStickPower;
        }

        // JoyShockMapper's STICK_ACCELERATION_RATE and STICK_ACCELERATION_CAP (JoyShock.cpp, JoyShock::processStick, AIM):
        // while the stick is fully tilted its speed multiplier grows by the rate every second, up to the cap, and it goes
        // back to 1 as soon as the stick is not fully tilted. A rate of 0 (the default) is no acceleration.
        public const double DefaultStickAccelerationRate = 0.0;
        public const double DefaultStickAccelerationCap = 1000000.0;
        private double stickAccelerationRate = DefaultStickAccelerationRate;
        public double StickAccelerationRate
        {
            get => stickAccelerationRate;
            set => stickAccelerationRate = double.IsFinite(value) ? value : DefaultStickAccelerationRate;
        }

        private double stickAccelerationCap = DefaultStickAccelerationCap;
        public double StickAccelerationCap
        {
            get => stickAccelerationCap;
            set => stickAccelerationCap = double.IsFinite(value) ? value : DefaultStickAccelerationCap;
        }

        // The speed multiplier now (Stick::acceleration).
        private double stickAcceleration = 1.0;

        private double degreesPerSecond = DefaultDegreesPerSecond;
        public double DegreesPerSecond
        {
            get => degreesPerSecond;
            set => degreesPerSecond = double.IsFinite(value)
                ? Math.Clamp(value, 0.0, MaxDegreesPerSecond)
                : DefaultDegreesPerSecond;
        }

        public double VerticalScale
        {
            get => motion.VerticalScale;
            set => motion.VerticalScale = value;
        }

        private int diagonalRange = DefaultDiagonalRange;
        public int DiagonalRange
        {
            get => diagonalRange;
            set => diagonalRange = Math.Clamp(value, 0, 90);
        }

        private bool multiplierCompensation = DefaultMultiplierCompensation;
        public bool MultiplierCompensation
        {
            get => multiplierCompensation;
            set => multiplierCompensation = value;
        }

        private double accelerationMultiplier = DefaultAccelerationMultiplier;
        public double AccelerationMultiplier
        {
            get => accelerationMultiplier;
            set => accelerationMultiplier = Math.Clamp(value, MinAccelerationMultiplier, MaxAccelerationMultiplier);
        }

        private double verticalAccelerationMultiplier = DefaultVerticalAccelerationMultiplier;
        public double VerticalAccelerationMultiplier
        {
            get => verticalAccelerationMultiplier;
            set => verticalAccelerationMultiplier = Math.Clamp(value, MinAccelerationMultiplier, MaxAccelerationMultiplier);
        }

        private bool verticalAccelerationScaleMode = DefaultVerticalAccelerationScaleMode;
        public bool VerticalAccelerationScaleMode
        {
            get => verticalAccelerationScaleMode;
            set => verticalAccelerationScaleMode = value;
        }

        public StickDeadZone DeadMod { get => deadMod; }
        public StickOutCurve.Curve OutputCurve
        {
            get => motion.OutputCurve;
            set => motion.OutputCurve = value;
        }

        public MouseMotionSettings.DeltaAccelSettings MouseDeltaSettings
        {
            get => motion.DeltaSettings;
            set => motion.DeltaSettings = value;
        }

        public StickMouse()
        {
            actionTypeName = ACTION_TYPE_NAME;
            deadMod = new StickDeadZone(0.10, 1.0, 0.0);
            deadMod.CircleDead = true;
            FillDirectionButtons();
        }

        public StickMouse(StickDefinition stickDefinition)
        {
            actionTypeName = ACTION_TYPE_NAME;
            this.stickDefinition = stickDefinition;
            deadMod = new StickDeadZone(0.10, 1.0, 0.0);
            deadMod.CircleDead = true;
            FillDirectionButtons();
        }

        public StickMouse(StickMouse parentAction)
        {
            actionTypeName = ACTION_TYPE_NAME;
            this.parentAction = parentAction;
            parentAction.hasLayeredAction = true;
            mappingId = parentAction.mappingId;
            this.stickDefinition = new StickDefinition(parentAction.stickDefinition);
            deadMod = new StickDeadZone(parentAction.deadMod);
            motion = new MouseMotionSettings(parentAction.motion);
            degreesPerSecond = parentAction.degreesPerSecond;
            stickPower = parentAction.stickPower;
            stickAccelerationRate = parentAction.stickAccelerationRate;
            stickAccelerationCap = parentAction.stickAccelerationCap;
            multiplierCompensation = parentAction.multiplierCompensation;
            accelerationMultiplier = parentAction.accelerationMultiplier;
            verticalAccelerationMultiplier = parentAction.verticalAccelerationMultiplier;
            verticalAccelerationScaleMode = parentAction.verticalAccelerationScaleMode;
            for (int i = 0; i < dirButtons.Length; i++)
            {
                AxisDirButton srcBtn = parentAction.dirButtons[i];
                dirButtons[i] = srcBtn != null ? (AxisDirButton)srcBtn.DuplicateAction() : null;
            }
        }

        private void FillDirectionButtons()
        {
            AxisDirButton.AxisDirection[] axisDirs =
            {
                AxisDirButton.AxisDirection.YNeg,
                AxisDirButton.AxisDirection.YPos,
                AxisDirButton.AxisDirection.XNeg,
                AxisDirButton.AxisDirection.XPos,
            };

            for (int i = 0; i < dirButtons.Length; i++)
            {
                AxisDirButton tempBtn = new AxisDirButton();
                tempBtn.Direction = axisDirs[i];
                dirButtons[i] = tempBtn;
            }
        }

        double previousPointerX = 0.0;

        double previousPointerY = 0.0;

        double previousPointerRadial = 0.0;
        double accelCurrentMultiRadial = 0.0;
        double accelEasingMultiRadial = 0.0;
        double accelTravelRadial = 0.0;
        Stopwatch deltaEasingTimeRadial = new Stopwatch();
        double totalTravelRadial = 0.0;

        public override void Prepare(Mapper mapper, int axisXVal, int axisYVal,
            bool alterState = true)
        {
            active = false;
            activeEvent = false;

            xNorm = 0.0; yNorm = 0.0;
            int axisXMid = stickDefinition.xAxis.mid, axisYMid = stickDefinition.yAxis.mid;
            int axisXDir = axisXVal - axisXMid, axisYDir = axisYVal - axisYMid;
            bool xNegative = axisXDir < 0;
            bool yNegative = axisYDir < 0;
            int maxDirX = (!xNegative ? stickDefinition.xAxis.max : stickDefinition.xAxis.min) - axisXMid;
            int maxDirY = (!yNegative ? stickDefinition.yAxis.max : stickDefinition.yAxis.min) - axisYMid;
            deadMod.CalcOutValues(axisXDir, axisYDir, maxDirX,
                    maxDirY, out xNorm, out yNorm);

            // JoyShockMapper: pegged is the stick at or beyond the outer dead zone (the length is 1 after the zones).
            // The speed multiplier goes back to 1 on every poll that is not pegged, the neutral stick included.
            bool pegged = Math.Sqrt(xNorm * xNorm + yNorm * yNorm) >= 1.0 - 1e-9;
            if (!pegged)
            {
                stickAcceleration = 1.0;
            }

            if (xNorm != 0.0 || yNorm != 0.0)
            {
                if (motion.OutputCurve != StickOutCurve.Curve.Linear)
                {
                    StickOutCurve.CalcOutValue(motion.OutputCurve, xNorm, yNorm,
                        out xNorm, out yNorm);
                }

                if (stickPower != DefaultStickPower)
                {
                    double length = Math.Sqrt(xNorm * xNorm + yNorm * yNorm);
                    double warped = length > 0.0 ? Math.Pow(length, stickPower) / length : 0.0;
                    xNorm *= warped;
                    yNorm *= warped;
                }

                double rawXNorm = axisXDir / (double)maxDirX;
                double rawYNorm = axisYDir / (double)maxDirY;

                double r = Math.Atan2(-axisYDir, axisXDir);
                double unitXRatio = Math.Abs(Math.Cos(r));
                double unitYRatio = Math.Abs(Math.Sin(r));
                double capX = axisXDir >= 0.0 ? unitXRatio * 1.0 : unitXRatio * 1.0;
                double capY = axisYDir >= 0.0 ? unitYRatio * 1.0 : unitYRatio * 1.0;
                double absSideX = Math.Abs(rawXNorm); double absSideY = Math.Abs(rawYNorm);
                if (absSideX > capX) capX = absSideX;
                if (absSideY > capY) capY = absSideY;
                double tempRatioX = capX > 0 ? rawXNorm / capX : 0;
                double tempRatioY = capY > 0 ? rawYNorm / capY : 0;

                // Calculate delta acceleration slope and offset.
                bool testDeltaAccel = motion.DeltaSettings.Enabled;
                double testAccelMulti = motion.DeltaSettings.Multiplier;
                double testAccelMaxTravel = motion.DeltaSettings.MaxTravel;
                double testAccelMinTravel = motion.DeltaSettings.MinTravel;
                double testAccelEasingDuration = motion.DeltaSettings.EasingDuration;
                double minfactor = Math.Max(1.0, motion.DeltaSettings.MinFactor); // default 1.0
                double minTravelStop = Math.Max(0.1, testAccelMinTravel);

                double accelSlope = (testAccelMulti - minfactor) / (testAccelMaxTravel - testAccelMinTravel);
                double accelOffset = minfactor - (accelSlope * testAccelMinTravel);

                double outXNorm = xNorm, outYNorm = yNorm;
                double absX = Math.Abs(outXNorm);
                double absY = Math.Abs(outYNorm);

                double hyp = Math.Sqrt((rawXNorm * rawXNorm) + (rawYNorm * rawYNorm));

                if (testDeltaAccel)
                {
                    if (hyp > 0.0 &&
                        Math.Abs(hyp - previousPointerRadial) >= testAccelMinTravel &&
                        (hyp - previousPointerRadial >= 0.0))
                    {
                        double tempTravel = Math.Abs(hyp - previousPointerRadial);
                        double tempDist = tempTravel;

                        if (totalTravelRadial == 0.0)
                        {
                            totalTravelRadial = tempTravel;
                            accelEasingMultiRadial = (accelSlope * tempDist + accelOffset);
                        }
                        else
                        {
                            totalTravelRadial += tempDist;
                            double tempEasingDist = totalTravelRadial;
                            accelEasingMultiRadial = (accelSlope * tempEasingDist + accelOffset);
                        }

                        accelCurrentMultiRadial = (accelSlope * tempDist + accelOffset);
                        outXNorm = outXNorm * accelCurrentMultiRadial;
                        outYNorm = outYNorm * accelCurrentMultiRadial;
                        accelTravelRadial = tempTravel;

                        deltaEasingTimeRadial.Restart();

                        previousPointerRadial = hyp;
                        previousPointerX = rawXNorm;
                        previousPointerY = rawYNorm;

                    }
                    else if (hyp > 0.0 && accelCurrentMultiRadial > 0.0 &&
                        Math.Abs(previousPointerRadial - hyp) < minTravelStop &&
                        !(
                        (previousPointerX >= 0.0) != (rawXNorm >= 0.0) &&
                        (previousPointerY >= 0.0) != (rawYNorm >= 0.0))
                        )
                    {

                        double timeElapsed = deltaEasingTimeRadial.ElapsedMilliseconds;
                        double elapsedDiff = 1.0;
                        double tempAccel = accelCurrentMultiRadial;
                        double tempTravel = accelTravelRadial;

                        if (hyp - previousPointerRadial <= 0.0)
                        {
                            double tempmix2 = Math.Abs(hyp - previousPointerRadial);
                            tempmix2 = Math.Min(tempmix2, minTravelStop);
                            double tempmixslope = (testAccelMinTravel - tempTravel) / minTravelStop;
                            double tempshitintercept = tempTravel;
                            double finalmanham = (tempmixslope * tempmix2 + tempshitintercept);

                            tempTravel = finalmanham;
                            tempAccel = (accelSlope * (tempTravel) + accelOffset);
                        }

                        double elapsedDuration = testAccelEasingDuration * (accelEasingMultiRadial / testAccelMulti);
                        if (elapsedDuration > 0.0 && (timeElapsed * 0.001) < elapsedDuration)
                        {
                            elapsedDiff = ((timeElapsed * 0.001) / elapsedDuration);
                            elapsedDiff = (1.0 - tempAccel) * (elapsedDiff * elapsedDiff * elapsedDiff) + tempAccel;
                            outXNorm = elapsedDiff * outXNorm;
                            outYNorm = elapsedDiff * outYNorm;

                        }
                        else
                        {
                            // Easing time has ended. Reset values.
                            previousPointerRadial = hyp;
                            accelCurrentMultiRadial = 0.0;
                            accelTravelRadial = 0.0;
                            deltaEasingTimeRadial.Reset();
                            accelEasingMultiRadial = 0.0;
                            totalTravelRadial = 0.0;
                            previousPointerX = rawXNorm;
                            previousPointerY = rawYNorm;

                        }
                    }
                    else
                    {
                        previousPointerRadial = hyp;
                        accelCurrentMultiRadial = 0.0;
                        accelTravelRadial = 0.0;
                        accelEasingMultiRadial = 0.0;
                        totalTravelRadial = 0.0;
                        deltaEasingTimeRadial.Reset();
                        previousPointerX = rawXNorm;
                        previousPointerY = rawYNorm;
                    }
                }
                else
                {
                    previousPointerRadial = hyp;
                    previousPointerX = rawXNorm;
                    previousPointerY = rawYNorm;
                    accelCurrentMultiRadial = 0.0;
                    accelTravelRadial = 0.0;
                    accelEasingMultiRadial = 0.0;
                    totalTravelRadial = 0.0;
                    {
                        deltaEasingTimeRadial.Reset();
                    }
                }

                outXNorm *= stickAcceleration;
                outYNorm *= stickAcceleration;
                ApplyDiagonalRange(ref outXNorm, ref outYNorm);

                double timeDelta = mapper.CurrentLatency;
                timeDelta = timeDelta - (mapper.remainderCutoff(timeDelta * 10000.0, 1.0) / 10000.0);
                if (pegged)
                {
                    // Used by the next poll, as JoyShockMapper adds it after the movement.
                    stickAcceleration = Math.Min(stickAcceleration + stickAccelerationRate * timeDelta, stickAccelerationCap);
                }

                double countsPer360 = mapper.ActionProfile.CalibCounts;
                double horizontalCountsPerSecond = countsPer360 > 0.0
                    ? (degreesPerSecond / 360.0) * countsPer360
                    : 0.0;
                double verticalCountsPerSecond = horizontalCountsPerSecond *
                    motion.VerticalScale;

                xMotion = horizontalCountsPerSecond * timeDelta * outXNorm;
                yMotion = -verticalCountsPerSecond * timeDelta * outYNorm;

                if (multiplierCompensation)
                {
                    double accelMultiplier = Math.Clamp(accelerationMultiplier,
                        MinAccelerationMultiplier, MaxAccelerationMultiplier);
                    double verticalAccelMultiplier = Math.Clamp(verticalAccelerationMultiplier,
                        MinAccelerationMultiplier, MaxAccelerationMultiplier);
                    xMotion /= accelMultiplier;
                    yMotion /= verticalAccelMultiplier;
                }

                for (int i = 0; i < slotOn.Length; i++)
                {
                    slotOn[i] = false;
                }

                // Direction binds fire off the raw, dead zone-adjusted stick position (with
                // diagonal range applied the same way it shapes the D-Pad-style modes), not
                // off outXNorm/outYNorm: those have already been through the output curve,
                // delta acceleration and mouse-speed scaling, so a stick held steady past the
                // dead zone can settle back toward zero output there even though the stick
                // itself never returned to centre. double.Epsilon (~5E-324) is also not a
                // meaningful "outside the dead zone" tolerance; xNorm/yNorm are already exact
                // zero within the dead zone (StickDeadZone.CalcOutValues), so any genuinely
                // non-zero result here already means past it.
                double dirXNorm = xNorm, dirYNorm = yNorm;
                ApplyDiagonalRange(ref dirXNorm, ref dirYNorm);

                if (dirYNorm > 0.0)
                {
                    slotOn[(int)DirSlot.Up] = true;
                }
                else if (dirYNorm < 0.0)
                {
                    slotOn[(int)DirSlot.Down] = true;
                }

                if (dirXNorm > 0.0)
                {
                    slotOn[(int)DirSlot.Right] = true;
                }
                else if (dirXNorm < 0.0)
                {
                    slotOn[(int)DirSlot.Left] = true;
                }

                active = true;
                activeEvent = true;
            }
            else
            {
                xMotion = 0.0;
                yMotion = 0.0;
                active = false;
                activeEvent = false;
                for (int i = 0; i < slotOn.Length; i++)
                {
                    slotOn[i] = false;
                }
            }
        }

        public override void Event(Mapper mapper)
        {
            mapper.SetLockableRouteRelativeMouseMotion(MouseOutputRoute.JoystickMouse, xMotion, yMotion);
            mapper.SetRouteRelativeMouseSync(MouseOutputRoute.JoystickMouse, true);

            bool anyButtonActive = false;
            for (int i = 0; i < dirButtons.Length; i++)
            {
                AxisDirButton btn = dirButtons[i];
                if (btn == null) continue;

                double val = slotOn[i] ? 1.0 : 0.0;
                btn.PrepareAnalog(mapper, val, val);
                btn.Event(mapper);
                if (btn.active) anyButtonActive = true;
            }

            if (xNorm != 0.0 || yNorm != 0.0)
            {
                active = true;
            }
            else if (!anyButtonActive)
            {
                active = false;
            }

            activeEvent = false;
        }

        public override void Release(Mapper mapper, bool resetState = true, bool ignoreReleaseActions = false)
        {
            stickAcceleration = 1.0;
            xMotion = yMotion = 0.0;
            active = false;
            activeEvent = false;
            for (int i = 0; i < dirButtons.Length; i++)
            {
                AxisDirButton btn = dirButtons[i];
                if (btn == null) continue;

                btn.PrepareAnalog(mapper, 0.0, 0.0);
                btn.Event(mapper);
                btn.Release(mapper, resetState, ignoreReleaseActions);
            }

            for (int i = 0; i < slotOn.Length; i++)
            {
                slotOn[i] = false;
            }

        }

        public override StickMapAction DuplicateAction()
        {
            return new StickMouse(this);
        }

        private void ApplyDiagonalRange(ref double outXNorm, ref double outYNorm)
        {
            if (diagonalRange >= 90)
            {
                return;
            }

            double absX = Math.Abs(outXNorm);
            double absY = Math.Abs(outYNorm);
            if (absX <= double.Epsilon || absY <= double.Epsilon)
            {
                return;
            }

            double angle = Math.Atan2(absY, absX) * (180.0 / Math.PI);
            double halfRange = diagonalRange * 0.5;
            double diagonalStart = 45.0 - halfRange;
            double diagonalEnd = 45.0 + halfRange;
            if (angle >= diagonalStart && angle <= diagonalEnd)
            {
                return;
            }

            if (absX >= absY)
            {
                outYNorm = 0.0;
            }
            else
            {
                outXNorm = 0.0;
            }
        }

        public override void SoftRelease(Mapper mapper, MapAction _, bool resetState = true)
        {
            stickAcceleration = 1.0;
            xMotion = yMotion = 0.0;
            active = false;
            activeEvent = false;
            for (int i = 0; i < dirButtons.Length; i++)
            {
                AxisDirButton btn = dirButtons[i];
                if (btn == null) continue;

                btn.PrepareAnalog(mapper, 0.0, 0.0);
                btn.Event(mapper);
                btn.Release(mapper, resetState);
            }

            for (int i = 0; i < slotOn.Length; i++)
            {
                slotOn[i] = false;
            }
        }

        public override void SoftCopyFromParent(StickMapAction parentAction)
        {
            if (parentAction is StickMouse tempMouseAction)
            {
                base.SoftCopyFromParent(parentAction);

                this.parentAction = parentAction;
                tempMouseAction.hasLayeredAction = true;
                mappingId = tempMouseAction.mappingId;

                this.stickDefinition =
                    new StickDefinition(tempMouseAction.stickDefinition);

                tempMouseAction.NotifyPropertyChanged += TempMouseAction_NotifyPropertyChanged;

                // Determine the set with properties that should inherit
                // from the parent action
                IEnumerable<string> useParentProList =
                    fullPropertySet.Except(changedProperties);

                foreach (string parentPropType in useParentProList)
                {
                    switch (parentPropType)
                    {
                        case PropertyKeyStrings.NAME:
                            name = tempMouseAction.name;
                            break;
                        case PropertyKeyStrings.DEAD_ZONE:
                            deadMod.DeadZone = tempMouseAction.deadMod.DeadZone;
                            break;
                        case PropertyKeyStrings.MAX_ZONE:
                            deadMod.MaxZone = tempMouseAction.deadMod.MaxZone;
                            break;
                        case PropertyKeyStrings.DIR_UP:
                            CopyDirButton((int)DirSlot.Up, tempMouseAction);
                            break;
                        case PropertyKeyStrings.DIR_DOWN:
                            CopyDirButton((int)DirSlot.Down, tempMouseAction);
                            break;
                        case PropertyKeyStrings.DIR_LEFT:
                            CopyDirButton((int)DirSlot.Left, tempMouseAction);
                            break;
                        case PropertyKeyStrings.DIR_RIGHT:
                            CopyDirButton((int)DirSlot.Right, tempMouseAction);
                            break;
                        case PropertyKeyStrings.DIAGONAL_RANGE:
                            diagonalRange = tempMouseAction.diagonalRange;
                            break;
                        case PropertyKeyStrings.OUTPUT_CURVE:
                            motion.OutputCurve = tempMouseAction.motion.OutputCurve;
                            break;
                        case PropertyKeyStrings.DEGREES_PER_SECOND:
                            degreesPerSecond = tempMouseAction.degreesPerSecond;
                            break;
                        case PropertyKeyStrings.STICK_POWER:
                            stickPower = tempMouseAction.stickPower;
                            break;
                        case PropertyKeyStrings.STICK_ACCELERATION_RATE:
                            stickAccelerationRate = tempMouseAction.stickAccelerationRate;
                            break;
                        case PropertyKeyStrings.STICK_ACCELERATION_CAP:
                            stickAccelerationCap = tempMouseAction.stickAccelerationCap;
                            break;
                        case PropertyKeyStrings.DELTA_SETTINGS:
                            motion.DeltaSettings = new MouseMotionSettings.DeltaAccelSettings(tempMouseAction.motion.DeltaSettings);
                            break;
                        case PropertyKeyStrings.VERTICAL_SCALE:
                            motion.VerticalScale = tempMouseAction.motion.VerticalScale;
                            break;
                        case PropertyKeyStrings.MULTIPLIER_COMPENSATION:
                            multiplierCompensation = tempMouseAction.multiplierCompensation;
                            break;
                        case PropertyKeyStrings.ACCELERATION_MULTIPLIER:
                            accelerationMultiplier = tempMouseAction.accelerationMultiplier;
                            break;
                        case PropertyKeyStrings.VERTICAL_ACCELERATION_MULTIPLIER:
                            verticalAccelerationMultiplier = tempMouseAction.verticalAccelerationMultiplier;
                            break;
                        case PropertyKeyStrings.VERTICAL_ACCELERATION_SCALE_MODE:
                            verticalAccelerationScaleMode = tempMouseAction.verticalAccelerationScaleMode;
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

            StickMouse tempMouseAction = parentAction as StickMouse;

            switch (propertyName)
            {
                case PropertyKeyStrings.NAME:
                    name = tempMouseAction.name;
                    break;
                case PropertyKeyStrings.DEAD_ZONE:
                    deadMod.DeadZone = tempMouseAction.deadMod.DeadZone;
                    break;
                case PropertyKeyStrings.MAX_ZONE:
                    deadMod.MaxZone = tempMouseAction.deadMod.MaxZone;
                    break;
                case PropertyKeyStrings.DIR_UP:
                    CopyDirButton((int)DirSlot.Up, tempMouseAction);
                    break;
                case PropertyKeyStrings.DIR_DOWN:
                    CopyDirButton((int)DirSlot.Down, tempMouseAction);
                    break;
                case PropertyKeyStrings.DIR_LEFT:
                    CopyDirButton((int)DirSlot.Left, tempMouseAction);
                    break;
                case PropertyKeyStrings.DIR_RIGHT:
                    CopyDirButton((int)DirSlot.Right, tempMouseAction);
                    break;
                case PropertyKeyStrings.DIAGONAL_RANGE:
                    diagonalRange = tempMouseAction.diagonalRange;
                    break;
                case PropertyKeyStrings.OUTPUT_CURVE:
                    motion.OutputCurve = tempMouseAction.motion.OutputCurve;
                    break;
                case PropertyKeyStrings.DEGREES_PER_SECOND:
                    degreesPerSecond = tempMouseAction.degreesPerSecond;
                    break;
                case PropertyKeyStrings.STICK_POWER:
                    stickPower = tempMouseAction.stickPower;
                    break;
                case PropertyKeyStrings.STICK_ACCELERATION_RATE:
                    stickAccelerationRate = tempMouseAction.stickAccelerationRate;
                    break;
                case PropertyKeyStrings.STICK_ACCELERATION_CAP:
                    stickAccelerationCap = tempMouseAction.stickAccelerationCap;
                    break;
                case PropertyKeyStrings.DELTA_SETTINGS:
                    motion.DeltaSettings = new MouseMotionSettings.DeltaAccelSettings(tempMouseAction.motion.DeltaSettings);
                    break;
                case PropertyKeyStrings.VERTICAL_SCALE:
                    motion.VerticalScale = tempMouseAction.motion.VerticalScale;
                    break;
                case PropertyKeyStrings.MULTIPLIER_COMPENSATION:
                    multiplierCompensation = tempMouseAction.multiplierCompensation;
                    break;
                case PropertyKeyStrings.ACCELERATION_MULTIPLIER:
                    accelerationMultiplier = tempMouseAction.accelerationMultiplier;
                    break;
                case PropertyKeyStrings.VERTICAL_ACCELERATION_MULTIPLIER:
                    verticalAccelerationMultiplier = tempMouseAction.verticalAccelerationMultiplier;
                    break;
                case PropertyKeyStrings.VERTICAL_ACCELERATION_SCALE_MODE:
                    verticalAccelerationScaleMode = tempMouseAction.verticalAccelerationScaleMode;
                    break;
                default:
                    break;
            }
        }

        private void CopyDirButton(int slot, StickMouse sourceAction)
        {
            AxisDirButton sourceBtn = sourceAction.dirButtons[slot];
            dirButtons[slot] = sourceBtn != null ?
                (AxisDirButton)sourceBtn.DuplicateAction() : null;
        }
    }
}

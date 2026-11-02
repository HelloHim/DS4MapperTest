// The virtual stick output of JoyShockMapper: JoyShock::processGyroStick at
// https://github.com/Electronicks/JoyShockMapper (MIT licence), commit
// bb69784488937e0a5e21988b966eccd9f04d504e, JoyShockMapper/src/JoyShock.cpp lines 1512 to 1599, and the
// order main.cpp gives it (lines 856 to 1115): each physical stick in a LEFT_STICK or RIGHT_STICK mode, then
// the gyro alone for a virtual stick no physical stick wrote.
using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace DS4MapperTest.MapperUtil
{
    // JoyShockMapper's settings of one virtual stick: LEFT_/RIGHT_STICK_UNDEADZONE_INNER, _OUTER, _UNPOWER,
    // _VIRTUAL_SCALE. All four belong to the output stick, whichever source drives it.
    public sealed class JsmVirtualStickShaping
    {
        public const double UndeadzoneInnerDefault = 0.0;
        public const double UndeadzoneOuterDefault = 0.0;
        public const double UnpowerDefault = 0.0;
        public const double VirtualScaleDefault = 1.0;

        public double UndeadzoneInner { get; set; } = UndeadzoneInnerDefault;
        public double UndeadzoneOuter { get; set; } = UndeadzoneOuterDefault;
        public double Unpower { get; set; } = UnpowerDefault;
        public double VirtualScale { get; set; } = VirtualScaleDefault;

        public bool ShouldSerializeUndeadzoneInner() => UndeadzoneInner != UndeadzoneInnerDefault;
        public bool ShouldSerializeUndeadzoneOuter() => UndeadzoneOuter != UndeadzoneOuterDefault;
        public bool ShouldSerializeUnpower() => Unpower != UnpowerDefault;
        public bool ShouldSerializeVirtualScale() => VirtualScale != VirtualScaleDefault;

        [JsonIgnore]
        public bool IsDefault => !ShouldSerializeUndeadzoneInner() && !ShouldSerializeUndeadzoneOuter() &&
            !ShouldSerializeUnpower() && !ShouldSerializeVirtualScale();

        public JsmVirtualStickShaping Clone() => (JsmVirtualStickShaping)MemberwiseClone();
    }

    // The profile's JoyShockMapper virtual stick settings (OutputGamepadSettings.VirtualSticks).
    public sealed class JsmVirtualStickSettings
    {
        public const double CalibrationDefault = 360.0;

        // VIRTUAL_STICK_CALIBRATION: the game's turn speed, in degrees a second, at full stick.
        public double Calibration { get; set; } = CalibrationDefault;
        public JsmVirtualStickShaping Left { get; set; } = new JsmVirtualStickShaping();
        public JsmVirtualStickShaping Right { get; set; } = new JsmVirtualStickShaping();

        public bool ShouldSerializeCalibration() => Calibration != CalibrationDefault;
        public bool ShouldSerializeLeft() => Left != null && !Left.IsDefault;
        public bool ShouldSerializeRight() => Right != null && !Right.IsDefault;

        [JsonIgnore]
        public bool IsDefault => !ShouldSerializeCalibration() && !ShouldSerializeLeft() && !ShouldSerializeRight();

        public JsmVirtualStickShaping For(StickActionCodes stick)
        {
            return stick == StickActionCodes.LS ? (Left ?? new JsmVirtualStickShaping()) : (Right ?? new JsmVirtualStickShaping());
        }
    }


    // Collects, for one mapper poll, what drives each virtual stick in JoyShockMapper's way, and writes the
    // sticks once at the end of the poll:
    //  - a physical stick in a LEFT_STICK or RIGHT_STICK mode contributes what JoyShockMapper hands
    //    processGyroStick: the stick's processed vector of the previous poll (stick.lastX and lastY, put through
    //    the dead zones in place, JoyShock.cpp 1056-1059) and the processed length of this poll (1176);
    //  - the gyro (GYRO_OUTPUT) and the flick stick (FLICK_STICK_OUTPUT) contribute velocities in degrees a
    //    second, in mouse space (x right, y down), added together as JoyShockMapper adds the flick's camSpeedX
    //    to gyroXVelocity (1018-1020);
    //  - the two kinds are added as turn speeds (the stick's through VIRTUAL_STICK_CALIBRATION and
    //    VIRTUAL_SCALE), never by overwriting one with the other;
    //  - two physical sticks on one virtual stick: as in JoyShockMapper, the right stick is processed last and
    //    its result (with the velocities) is what the virtual stick shows.
    // Settings that leave no live range (UNDEADZONE_INNER + _OUTER >= 1, or VIRTUAL_STICK_CALIBRATION <= 0)
    // keep the virtual stick where it was, as JoyShockMapper does (it returns before setStick, 1538-1543).
    // A virtual stick that had a contribution last poll and has none now is centred once, so a source that
    // stops (a mode change, a layer change, the gyro switched to another stick) never leaves it deflected.
    public sealed class JsmVirtualStickMixer
    {
        private struct Slot
        {
            public bool HasStick;
            public double StickX, StickY, StickLength;
            public double VelocityX, VelocityY;
        }

        private readonly Dictionary<StickActionCodes, Slot> slots = new Dictionary<StickActionCodes, Slot>();
        private readonly Dictionary<StickActionCodes, (double X, double Y)> written = new Dictionary<StickActionCodes, (double, double)>();
        private readonly List<StickActionCodes> scratch = new List<StickActionCodes>();

        public static bool IsVirtualStick(StickActionCodes stick) => stick == StickActionCodes.LS || stick == StickActionCodes.RS;

        // 'previousX'/'previousY': the stick's processed vector of the last poll (stick space, y up);
        // 'length': the processed length of this poll.
        public void AddStick(StickActionCodes target, double previousX, double previousY, double length)
        {
            if (!IsVirtualStick(target)) return;
            slots.TryGetValue(target, out Slot slot);
            slot.HasStick = true;
            slot.StickX = previousX;
            slot.StickY = previousY;
            slot.StickLength = length;
            slots[target] = slot;
        }

        // A velocity in degrees a second (mouse space): the gyro's, a flick stick's. Several add up.
        public void AddVelocity(StickActionCodes target, double velocityX, double velocityY)
        {
            if (!IsVirtualStick(target)) return;
            slots.TryGetValue(target, out Slot slot);
            slot.VelocityX += velocityX;
            slot.VelocityY += velocityY;
            slots[target] = slot;
        }

        public void AddGyro(StickActionCodes target, double velocityX, double velocityY) => AddVelocity(target, velocityX, velocityY);

        public bool HasContributions => slots.Count > 0 || written.Count > 0;

        // Works out every virtual stick of this poll and hands each to 'write' (stick space, x right, y up).
        public void Flush(JsmVirtualStickSettings settings, Action<StickActionCodes, double, double> write)
        {
            settings = settings ?? new JsmVirtualStickSettings();
            foreach (KeyValuePair<StickActionCodes, Slot> pair in slots)
            {
                Slot slot = pair.Value;
                (double X, double Y) output;
                if (Compute(settings.For(pair.Key), settings.Calibration,
                    slot.HasStick ? slot.StickX : 0.0, slot.HasStick ? slot.StickY : 0.0, slot.HasStick ? slot.StickLength : 0.0,
                    slot.VelocityX, slot.VelocityY, out double x, out double y))
                {
                    output = (x, y);
                }
                else
                {
                    output = written.TryGetValue(pair.Key, out (double X, double Y) last) ? last : (0.0, 0.0);
                }

                write(pair.Key, output.X, output.Y);
                written[pair.Key] = output;
            }

            scratch.Clear();
            foreach (StickActionCodes stick in written.Keys)
            {
                if (!slots.ContainsKey(stick)) scratch.Add(stick);
            }

            foreach (StickActionCodes stick in scratch)
            {
                write(stick, 0.0, 0.0);
                written.Remove(stick);
            }

            slots.Clear();
        }

        // Forgets this poll's contributions and what was written (after a profile or controller change, whose
        // own release has already centred the virtual pad).
        public void Reset()
        {
            slots.Clear();
            written.Clear();
        }

        // processGyroStick (JoyShock.cpp 1512-1599): 'stickX'/'stickY' the stick vector it is given (the previous
        // poll's processed stick, stick space, y up), 'stickLength' this poll's processed length; 'velocityX'/'Y'
        // the gyro and flick velocity in mouse space (y down). The result is in stick space. False when the
        // settings leave no live range: JoyShockMapper then writes nothing, so the stick keeps its last value.
        // JoyShockMapper works in single precision; this works in double.
        public static bool Compute(JsmVirtualStickShaping shaping, double calibration,
            double stickX, double stickY, double stickLength, double velocityX, double velocityY,
            out double outX, out double outY)
        {
            outX = outY = 0.0;
            double inner = shaping.UndeadzoneInner;
            double outer = shaping.UndeadzoneOuter;
            double unpower = shaping.Unpower;
            double scale = shaping.VirtualScale;
            double live = 1.0 - outer - inner;
            if (live <= 0.0 || calibration <= 0.0) return false;
            if (unpower == 0.0) unpower = 1.0;

            double velocity = stickLength > 0.0
                ? Math.Pow(Math.Clamp((stickLength - inner) / live, 0.0, 1.0), unpower) * calibration * scale
                : 0.0;
            double expectedX = 0.0, expectedY = 0.0;
            if (velocity > 0.0)
            {
                // The previous poll's vector over this poll's length, as JoyShockMapper divides them.
                expectedX = stickX / stickLength * velocity;
                expectedY = -stickY / stickLength * velocity;
            }

            expectedX += velocityX;
            expectedY += velocityY;

            double target = Math.Sqrt(expectedX * expectedX + expectedY * expectedY);
            double strength = target >= calibration ? 1.0 : target / calibration;
            strength = Math.Pow(strength, 1.0 / unpower);
            double gyroStickX = 0.0, gyroStickY = 0.0;
            if (strength > 0.01)
            {
                strength = inner + strength * live;
                gyroStickX = expectedX / target * strength;
                gyroStickY = expectedY / target * strength;
            }

            if (stickLength <= inner && strength == 0.0)
            {
                // JoyShockMapper's "hack to help with finding deadzones more quickly": a still stick sits on the
                // edge of the game's dead zone, to the right.
                outX = inner;
                outY = 0.0;
                return true;
            }

            outX = gyroStickX;
            outY = -gyroStickY;
            return true;
        }
    }
}

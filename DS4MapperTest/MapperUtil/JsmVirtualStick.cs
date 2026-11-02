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
    //  - a physical stick contributes its processed vector (after its own dead zones), in stick space (x right,
    //    y up, length up to 1);
    //  - the gyro contributes a velocity in degrees a second times its sensitivity, in mouse space (x right,
    //    y down), as JoyShockMapper's gyroXVelocity and gyroYVelocity;
    //  - the two are added as turn speeds (the stick's through VIRTUAL_STICK_CALIBRATION and VIRTUAL_SCALE),
    //    never by overwriting one with the other;
    //  - two physical sticks on one virtual stick: as in JoyShockMapper, the right stick is processed last and
    //    its result (with the gyro) is what the virtual stick shows.
    // A virtual stick that had a contribution last poll and has none now is centred once, so a source that
    // stops (a mode change, a layer change, the gyro switched to another stick) never leaves it deflected.
    public sealed class JsmVirtualStickMixer
    {
        private struct Slot
        {
            public bool HasStick;
            public double StickX, StickY;
            public bool HasGyro;
            public double GyroX, GyroY;
        }

        private readonly Dictionary<StickActionCodes, Slot> slots = new Dictionary<StickActionCodes, Slot>();
        private readonly HashSet<StickActionCodes> written = new HashSet<StickActionCodes>();
        private readonly List<StickActionCodes> scratch = new List<StickActionCodes>();

        public static bool IsVirtualStick(StickActionCodes stick) => stick == StickActionCodes.LS || stick == StickActionCodes.RS;

        public void AddStick(StickActionCodes target, double x, double y)
        {
            if (!IsVirtualStick(target)) return;
            slots.TryGetValue(target, out Slot slot);
            slot.HasStick = true;
            slot.StickX = x;
            slot.StickY = y;
            slots[target] = slot;
        }

        public void AddGyro(StickActionCodes target, double velocityX, double velocityY)
        {
            if (!IsVirtualStick(target)) return;
            slots.TryGetValue(target, out Slot slot);
            slot.HasGyro = true;
            slot.GyroX = velocityX;
            slot.GyroY = velocityY;
            slots[target] = slot;
        }

        public bool HasContributions => slots.Count > 0 || written.Count > 0;

        // Works out every virtual stick of this poll and hands each to 'write' (stick space, x right, y up).
        public void Flush(JsmVirtualStickSettings settings, Action<StickActionCodes, double, double> write)
        {
            settings = settings ?? new JsmVirtualStickSettings();
            foreach (KeyValuePair<StickActionCodes, Slot> pair in slots)
            {
                Slot slot = pair.Value;
                double stickLength = slot.HasStick ? Math.Sqrt(slot.StickX * slot.StickX + slot.StickY * slot.StickY) : 0.0;
                Compute(settings.For(pair.Key), settings.Calibration,
                    slot.HasStick ? slot.StickX : 0.0, slot.HasStick ? slot.StickY : 0.0, stickLength,
                    slot.HasGyro ? slot.GyroX : 0.0, slot.HasGyro ? slot.GyroY : 0.0,
                    out double x, out double y);
                write(pair.Key, x, y);
            }

            scratch.Clear();
            foreach (StickActionCodes stick in written)
            {
                if (!slots.ContainsKey(stick)) scratch.Add(stick);
            }

            foreach (StickActionCodes stick in scratch)
            {
                write(stick, 0.0, 0.0);
                written.Remove(stick);
            }

            foreach (StickActionCodes stick in slots.Keys)
            {
                written.Add(stick);
            }

            slots.Clear();
        }

        // Forgets this poll's contributions and which sticks were written (after a profile or controller
        // change, whose own release has already centred the virtual pad).
        public void Reset()
        {
            slots.Clear();
            written.Clear();
        }

        // processGyroStick: 'stickX'/'stickY' the processed physical stick in stick space (y up), 'stickLength'
        // its length; 'gyroX'/'gyroY' the gyro velocity in mouse space (y down). The result is in stick space.
        // JoyShockMapper works in single precision; this works in double.
        public static void Compute(JsmVirtualStickShaping shaping, double calibration,
            double stickX, double stickY, double stickLength, double gyroX, double gyroY,
            out double outX, out double outY)
        {
            outX = outY = 0.0;
            double inner = shaping.UndeadzoneInner;
            double outer = shaping.UndeadzoneOuter;
            double unpower = shaping.Unpower;
            double scale = shaping.VirtualScale;
            double live = 1.0 - outer - inner;

            // "can't do anything with that": JoyShockMapper leaves the virtual stick as it was; it is centred here
            // instead, so a bad setting cannot leave it held.
            if (live <= 0.0 || calibration <= 0.0) return;
            if (unpower == 0.0) unpower = 1.0;

            double velocity = Math.Pow(Math.Clamp((stickLength - inner) / live, 0.0, 1.0), unpower) * calibration * scale;
            double expectedX = 0.0, expectedY = 0.0;
            if (velocity > 0.0)
            {
                expectedX = stickX / stickLength * velocity;
                expectedY = -stickY / stickLength * velocity;
            }

            expectedX += gyroX;
            expectedY += gyroY;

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
                return;
            }

            outX = gyroStickX;
            outY = -gyroStickY;
        }
    }
}

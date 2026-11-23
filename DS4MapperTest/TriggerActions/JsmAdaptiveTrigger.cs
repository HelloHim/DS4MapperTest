using System;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.TriggerActions
{
    // JoyShockMapper's AdaptiveTriggerMode (JslWrapper.h): the DualSense effect codes, ON being JoyShockMapper's own
    // dynamic resistance that follows the trigger mode.
    public enum AdaptiveTriggerMode : byte
    {
        On = 0x00,
        Off = 0x05,
        ResistanceRaw = 0x01,
        Segment = 0x02,
        Resistance = 0x21,
        Bow = 0x22,
        Galloping = 0x23,
        SemiAutomatic = 0x25,
        Automatic = 0x26,
        Machine = 0x27,
    }

    // JoyShockMapper's AdaptiveTriggerSetting: LEFT_TRIGGER_EFFECT and RIGHT_TRIGGER_EFFECT, and the dynamic effect.
    public struct AdaptiveTriggerSetting : IEquatable<AdaptiveTriggerSetting>
    {
        public AdaptiveTriggerMode Mode;
        public ushort Start;
        public ushort End;
        public ushort Force;
        public ushort Frequency;
        public ushort ForceExtra;
        public ushort FrequencyExtra;

        public bool Equals(AdaptiveTriggerSetting other) => Mode == other.Mode && Start == other.Start && End == other.End &&
            Force == other.Force && Frequency == other.Frequency && ForceExtra == other.ForceExtra && FrequencyExtra == other.FrequencyExtra;

        public override bool Equals(object obj) => obj is AdaptiveTriggerSetting other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Mode, Start, End, Force, Frequency, ForceExtra, FrequencyExtra);

        // The JoyShockMapper text names (operators.cpp, magic_enum) and the numbers each mode reads, in order.
        private static readonly (AdaptiveTriggerMode Mode, string Name, int Count)[] Names =
        {
            (AdaptiveTriggerMode.On, "ON", 0), (AdaptiveTriggerMode.Off, "OFF", 0), (AdaptiveTriggerMode.ResistanceRaw, "RESISTANCE_RAW", 0),
            (AdaptiveTriggerMode.Segment, "SEGMENT", 3), (AdaptiveTriggerMode.Resistance, "RESISTANCE", 2), (AdaptiveTriggerMode.Bow, "BOW", 4),
            (AdaptiveTriggerMode.Galloping, "GALLOPING", 5), (AdaptiveTriggerMode.SemiAutomatic, "SEMI_AUTOMATIC", 3),
            (AdaptiveTriggerMode.Automatic, "AUTOMATIC", 3), (AdaptiveTriggerMode.Machine, "MACHINE", 6),
        };

        // operator>> for AdaptiveTriggerSetting: the mode name, then the numbers it reads. False for a name JoyShockMapper
        // does not know or numbers it cannot read.
        public static bool TryParse(string text, out AdaptiveTriggerSetting setting)
        {
            setting = default;
            string[] parts = (text ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return false;
            (AdaptiveTriggerMode mode, string name, int count) = Names.FirstOrDefault(entry => entry.Name == parts[0]);
            if (name == null || parts.Length != count + 1) return false;
            ushort[] values = new ushort[count];
            for (int i = 0; i < count; i++)
            {
                if (!ushort.TryParse(parts[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out values[i])) return false;
            }

            setting.Mode = mode;
            switch (mode)
            {
                case AdaptiveTriggerMode.Segment:
                case AdaptiveTriggerMode.SemiAutomatic:
                    setting.Start = values[0]; setting.End = values[1]; setting.Force = values[2];
                    break;
                case AdaptiveTriggerMode.Resistance:
                    setting.Start = values[0]; setting.Force = values[1];
                    break;
                case AdaptiveTriggerMode.Bow:
                    setting.Start = values[0]; setting.End = values[1]; setting.Force = values[2]; setting.ForceExtra = values[3];
                    break;
                case AdaptiveTriggerMode.Galloping:
                    setting.Start = values[0]; setting.End = values[1]; setting.Force = values[2]; setting.ForceExtra = values[3]; setting.Frequency = values[4];
                    break;
                case AdaptiveTriggerMode.Automatic:
                    setting.Start = values[0]; setting.Force = values[1]; setting.Frequency = values[2];
                    break;
                case AdaptiveTriggerMode.Machine:
                    setting.Start = values[0]; setting.End = values[1]; setting.Force = values[2]; setting.ForceExtra = values[3];
                    setting.Frequency = values[4]; setting.FrequencyExtra = values[5];
                    break;
            }

            return true;
        }

        // operator<<: the mode name and its numbers.
        public string Format()
        {
            AdaptiveTriggerMode mode = Mode;
            string name = Names.First(entry => entry.Mode == mode).Name;
            switch (Mode)
            {
                case AdaptiveTriggerMode.Segment:
                case AdaptiveTriggerMode.SemiAutomatic: return Join(name, Start, End, Force);
                case AdaptiveTriggerMode.Resistance: return Join(name, Start, Force);
                case AdaptiveTriggerMode.Bow: return Join(name, Start, End, Force, ForceExtra);
                case AdaptiveTriggerMode.Galloping: return Join(name, Start, End, Force, ForceExtra, Frequency);
                case AdaptiveTriggerMode.Automatic: return Join(name, Start, Force, Frequency);
                case AdaptiveTriggerMode.Machine: return Join(name, Start, End, Force, ForceExtra, Frequency, FrequencyExtra);
                default: return name;
            }
        }

        private static string Join(string name, params ushort[] values) =>
            name + " " + string.Join(" ", values.Select(value => value.ToString(CultureInfo.InvariantCulture)));
    }

    // The 11 bytes of a DualSense trigger effect: SDLWrapper's LoadTriggerEffect (JSM_custom_curve 0ace2da, SDLWrapper.cpp
    // 237-274) with Nielk1's TriggerEffectGenerator (MIT licence, TriggerEffectGenerator.cpp). The fields are truncated to a
    // byte where JoyShockMapper writes a uint16_t into a uint8_t.
    public static class DualSenseTriggerEffect
    {
        public const int Length = 11;

        public static byte[] Load(in AdaptiveTriggerSetting effect)
        {
            byte[] data = new byte[Length];
            data[0] = (byte)effect.Mode;
            switch (effect.Mode)
            {
                case AdaptiveTriggerMode.ResistanceRaw:
                    SimpleFeedback(data, effect.Start, effect.Force);
                    break;
                case AdaptiveTriggerMode.Segment:
                    data[1] = (byte)effect.Start;
                    data[2] = (byte)effect.End;
                    data[3] = (byte)effect.Force;
                    break;
                case AdaptiveTriggerMode.Resistance:
                    Feedback(data, effect.Start, effect.Force);
                    break;
                case AdaptiveTriggerMode.Bow:
                    Bow(data, effect.Start, effect.End, effect.Force, effect.ForceExtra);
                    break;
                case AdaptiveTriggerMode.Galloping:
                    Galloping(data, effect.Start, effect.End, effect.Force, effect.ForceExtra, effect.Frequency);
                    break;
                case AdaptiveTriggerMode.SemiAutomatic:
                    SimpleWeapon(data, effect.Start, effect.End, effect.Force);
                    break;
                case AdaptiveTriggerMode.Automatic:
                    SimpleVibration(data, effect.Start, effect.Force, effect.Frequency);
                    break;
                case AdaptiveTriggerMode.Machine:
                    Machine(data, effect.Start, effect.End, effect.Force, effect.ForceExtra, effect.Frequency, effect.FrequencyExtra);
                    break;
                default:
                    data[0] = 0x05;
                    break;
            }

            return data;
        }

        private static bool Off(byte[] data)
        {
            Array.Clear(data);
            data[0] = 0x05;
            return true;
        }

        // The generator leaves the array as it was when a parameter is out of range (it returns false).
        private static bool Feedback(byte[] data, ushort position, ushort strength)
        {
            if (position > 9 || strength > 8) return false;
            if (strength == 0) return Off(data);
            byte forceValue = (byte)((strength - 1) & 0x07);
            uint forceZones = 0;
            ushort activeZones = 0;
            for (int i = position; i < 10; i++)
            {
                forceZones |= (uint)(forceValue << (3 * i));
                activeZones |= (ushort)(1 << i);
            }

            Array.Clear(data);
            data[0] = 0x21;
            data[1] = (byte)(activeZones & 0xff);
            data[2] = (byte)((activeZones >> 8) & 0xff);
            data[3] = (byte)(forceZones & 0xff);
            data[4] = (byte)((forceZones >> 8) & 0xff);
            data[5] = (byte)((forceZones >> 16) & 0xff);
            data[6] = (byte)((forceZones >> 24) & 0xff);
            return true;
        }

        private static bool Bow(byte[] data, ushort startPosition, ushort endPosition, ushort strength, ushort snapForce)
        {
            if (startPosition > 8 || endPosition > 8 || startPosition >= endPosition || strength > 8 || snapForce > 8) return false;
            if (!(endPosition > 0 && strength > 0 && snapForce > 0)) return Off(data);
            ushort zones = (ushort)((1 << startPosition) | (1 << endPosition));
            uint forcePair = (uint)((((strength - 1) & 0x07) << 0) | (((snapForce - 1) & 0x07) << 3));
            Array.Clear(data);
            data[0] = 0x22;
            data[1] = (byte)(zones & 0xff);
            data[2] = (byte)((zones >> 8) & 0xff);
            data[3] = (byte)(forcePair & 0xff);
            data[4] = (byte)((forcePair >> 8) & 0xff);
            return true;
        }

        private static bool Galloping(byte[] data, ushort startPosition, ushort endPosition, ushort firstFoot, ushort secondFoot, ushort frequency)
        {
            if (startPosition > 8 || endPosition > 9 || startPosition >= endPosition || secondFoot > 7 || firstFoot > 6 || firstFoot >= secondFoot) return false;
            if (frequency == 0) return Off(data);
            ushort zones = (ushort)((1 << startPosition) | (1 << endPosition));
            uint timeAndRatio = (uint)(((secondFoot & 0x07) << 0) | ((firstFoot & 0x07) << 3));
            Array.Clear(data);
            data[0] = 0x23;
            data[1] = (byte)(zones & 0xff);
            data[2] = (byte)((zones >> 8) & 0xff);
            data[3] = (byte)(timeAndRatio & 0xff);
            data[4] = (byte)frequency;
            return true;
        }

        private static bool Machine(byte[] data, ushort startPosition, ushort endPosition, ushort amplitudeA, ushort amplitudeB, ushort frequency, ushort period)
        {
            if (startPosition > 8 || endPosition > 9 || endPosition <= startPosition || amplitudeA > 7 || amplitudeB > 7) return false;
            if (frequency == 0) return Off(data);
            ushort zones = (ushort)((1 << startPosition) | (1 << endPosition));
            uint strengthPair = (uint)(((amplitudeA & 0x07) << 0) | ((amplitudeB & 0x07) << 3));
            Array.Clear(data);
            data[0] = 0x27;
            data[1] = (byte)(zones & 0xff);
            data[2] = (byte)((zones >> 8) & 0xff);
            data[3] = (byte)(strengthPair & 0xff);
            data[4] = (byte)frequency;
            data[5] = (byte)period;
            return true;
        }

        private static void SimpleFeedback(byte[] data, ushort position, ushort strength)
        {
            Array.Clear(data);
            data[0] = 0x01;
            data[1] = (byte)position;
            data[2] = (byte)strength;
        }

        private static void SimpleWeapon(byte[] data, ushort startPosition, ushort endPosition, ushort strength)
        {
            Array.Clear(data);
            data[0] = 0x02;
            data[1] = (byte)startPosition;
            data[2] = (byte)endPosition;
            data[3] = (byte)strength;
        }

        private static void SimpleVibration(byte[] data, ushort position, ushort amplitude, ushort frequency)
        {
            if (frequency > 0 && amplitude > 0)
            {
                Array.Clear(data);
                data[0] = 0x06;
                data[1] = (byte)frequency;
                data[2] = (byte)amplitude;
                data[3] = (byte)position;
                return;
            }

            Off(data);
        }
    }
}

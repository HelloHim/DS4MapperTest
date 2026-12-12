using System;
using System.Globalization;

namespace DS4MapperTest.Universal
{
    // LMINI and RMINI, JSM-CC's mini shoulder buttons. JSM-CC knows the controller (SDLWrapper.cpp, from the vendor, the product and, for a
    // Flydigi, the last byte of the GUID) and reads them from a different SDL button on each: Misc 2 and Misc 3 on the GameSir G7 Pro 8K
    // (over USB) and the Flydigi Apex 5, Misc 4 and Misc 5 on the Flydigi Vader 5 Pro, and Left and Right Paddle 1 on the 8BitDo Pro 3 and
    // Ultimate 2. The mapper presses the Left Mini and Right Mini virtual buttons from those inputs, so LMINI and RMINI work as in JSM-CC.
    public static class JsmMiniButtons
    {
        private const ushort Vendor8BitDo = 0x2dc8;
        private const ushort VendorFlydigiV1 = 0x04b4;
        private const ushort VendorFlydigiV2 = 0x37d7;
        private const ushort VendorGameSir = 0x3537;
        private const ushort Product8BitDoPro3 = 0x6009;
        private const ushort Product8BitDoUltimate2 = 0x6012;
        private const ushort ProductFlydigiV1Gamepad = 0x2412;
        private const ushort ProductFlydigiV2Apex = 0x2501;
        private const ushort ProductFlydigiV2Vader = 0x2401;
        private const ushort ProductGameSirG7Pro8K = 0x10B8;
        private const byte FlydigiApex5 = 4;
        private const byte FlydigiVader5Pro = 21;
        private const byte HardwareBusUsb = 0x03;

        // The inputs the controller's mini buttons arrive on; false for a controller that has none.
        public static bool TryGetSources(UniversalDeviceIdentity identity, out UniversalInputId left, out UniversalInputId right)
        {
            left = right = default;
            if (identity?.VendorId == null || identity.ProductId == null) return false;
            ushort vendor = identity.VendorId.Value, product = identity.ProductId.Value;
            switch (vendor)
            {
                case Vendor8BitDo when product == Product8BitDoPro3 || product == Product8BitDoUltimate2:
                    left = UniversalInputId.LeftRearPrimary;
                    right = UniversalInputId.RightRearPrimary;
                    return true;
                case VendorGameSir when product == ProductGameSirG7Pro8K && (!TryGuidByte(identity.Guid, 0, out byte bus) || bus == HardwareBusUsb):
                    // Over Bluetooth JSM-CC has no extended features.
                    left = UniversalInputId.MiscButton2;
                    right = UniversalInputId.MiscButton3;
                    return true;
                case VendorFlydigiV1 when product == ProductFlydigiV1Gamepad:
                case VendorFlydigiV2 when product == ProductFlydigiV2Apex || product == ProductFlydigiV2Vader:
                    if (!TryGuidByte(identity.Guid, 15, out byte model)) return false;
                    if (model == FlydigiApex5)
                    {
                        left = UniversalInputId.MiscButton2;
                        right = UniversalInputId.MiscButton3;
                        return true;
                    }

                    if (model == FlydigiVader5Pro)
                    {
                        left = UniversalInputId.MiscButton4;
                        right = UniversalInputId.MiscButton5;
                        return true;
                    }

                    return false;
                default:
                    return false;
            }
        }

        // A byte of an SDL GUID written as 32 hex digits.
        private static bool TryGuidByte(string guid, int index, out byte value)
        {
            value = 0;
            if (string.IsNullOrEmpty(guid) || guid.Length != 32) return false;
            return byte.TryParse(guid.AsSpan(index * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }
    }
}

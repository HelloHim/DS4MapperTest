// JoyShockMapper's os_mouse_speed (COUNTER_OS_MOUSE_SPEED and IGNORE_OS_MOUSE_SPEED), ported from
// https://github.com/Electronicks/JoyShockMapper (MIT licence, Copyright 2018-2021 Julian "Jibb" Smart;
// Copyright 2021- Nicolas Lessard): JoyShockMapper/src/win32/InputHelpers.cpp getMouseSpeed, and main.cpp
// do_COUNTER_OS_MOUSE_SPEED, which divides the mouse calibration by the factor.
using System;
using System.Runtime.InteropServices;

namespace DS4MapperTest.MapperUtil
{
    public static class OsMouseSpeed
    {
        // Windows' pointer speed setting (1 to 20) as the multiplier it applies. The 0th element is unused.
        // Windows' mouse speed settings translate non-linearly to speed.
        private static readonly double[] WindowsSensitivityMappings =
        {
            0.0,
            1.0 / 32.0, 1.0 / 16.0, 1.0 / 8.0, 2.0 / 8.0, 3.0 / 8.0, 4.0 / 8.0, 5.0 / 8.0, 6.0 / 8.0, 7.0 / 8.0,
            1.0, 1.25, 1.5, 1.75, 2.0, 2.25, 2.5, 2.75, 3.0, 3.25, 3.5,
        };

        private const uint SPI_GETMOUSESPEED = 0x0070;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SystemParametersInfo(uint action, uint param, out int value, uint winIni);

        // The multiplier for a Windows pointer speed setting; 1 for a setting outside 1 to 20.
        public static double FromWindowsSetting(int setting)
        {
            return setting >= 1 && setting <= 20 ? WindowsSensitivityMappings[setting] : 1.0;
        }

        // getMouseSpeed: the user's mouse sensitivity multiplier, 1 when it cannot be read.
        public static double ReadFromSystem()
        {
            try
            {
                if (SystemParametersInfo(SPI_GETMOUSESPEED, 0, out int result, 0))
                {
                    return FromWindowsSetting(result);
                }
            }
            catch (Exception exception) when (exception is DllNotFoundException || exception is EntryPointNotFoundException)
            {
            }

            return 1.0;
        }

        // Where the mapper reads the setting from. Tests replace it to stand in for the OS.
        public static Func<double> Provider { get; set; } = ReadFromSystem;
    }
}

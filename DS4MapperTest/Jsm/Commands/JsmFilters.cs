using DS4MapperTest.Jsm.Document;
using System;

namespace DS4MapperTest.Jsm.Commands
{
    // The VIRTUAL_CONTROLLER setting, which several JSM filters look at.
    public enum JsmVirtualController
    {
        NONE,
        XBOX,
        DS4,
    }

    // JoyShockMapper's StickMode, in its declaration order (JoyShockMapper.h).
    public enum JsmStickMode
    {
        NO_MOUSE,
        AIM,
        FLICK,
        FLICK_ONLY,
        ROTATE_ONLY,
        MOUSE_RING,
        MOUSE_AREA,
        OUTER_RING,
        INNER_RING,
        SCROLL_WHEEL,
        HYBRID_AIM,

        // The following need a virtual controller (JoyShockMapper keeps them contiguous).
        LEFT_STICK,
        RIGHT_STICK,
        LEFT_ANGLE_TO_X,
        LEFT_ANGLE_TO_Y,
        RIGHT_ANGLE_TO_X,
        RIGHT_ANGLE_TO_Y,
        LEFT_STEER_X,
        RIGHT_STEER_X,
        LEFT_WIND_X,
        RIGHT_WIND_X,
        INVALID,
    }

    // JoyShockMapper's TriggerMode. PS_L2 and PS_R2 are the same values as X_LT and X_RT.
    public enum JsmTriggerMode
    {
        NO_FULL,
        NO_SKIP,
        MAY_SKIP,
        MUST_SKIP,
        MAY_SKIP_R,
        MUST_SKIP_R,
        NO_SKIP_EXCLUSIVE,
        X_LT,
        X_RT,
        INVALID,
    }

    public enum JsmGyroOutput
    {
        MOUSE,
        LEFT_STICK,
        RIGHT_STICK,
        PS_MOTION,
        INVALID,
    }

    // The result of a JSM filter: the accepted value, or "rejected, keep the
    // current value" (Accepted false, Value is then the current value), plus
    // the diagnostic JSM_PLAN.md 6.3 names for it. JoyShockMapper prints its
    // warning only for some rejections and clamps silently; this port reports
    // every change.
    public readonly struct JsmFilterResult<T>
    {
        // False when JSM keeps the current value.
        public bool Accepted { get; }

        // The value to use: the next value (possibly clamped) or the current one.
        public T Value { get; }

        // JSM0203, JSM0204, JSM0202 or JSM0408; null when nothing is worth reporting.
        public string Code { get; }

        // Text for the diagnostic detail, in JoyShockMapper's words where it has them.
        public string Message { get; }

        // True when the value was changed to a limit but still accepted.
        public bool Clamped { get; }

        internal JsmFilterResult(bool accepted, T value, string code, string message, bool clamped)
        {
            Accepted = accepted;
            Value = value;
            Code = code;
            Message = message;
            Clamped = clamped;
        }
    }

    // Ports of the filters in JoyShockMapper's main.cpp. Each is a pure
    // function (JSM_PLAN.md 6.3): given the current and the next value it says
    // what the setting becomes. The names match the JoyShockMapper functions.
    public static class JsmFilters
    {
        // filterFloat: excludes infinite, NaN and subnormal values (fpclassify
        // must be FP_NORMAL or FP_ZERO), keeping the current value otherwise.
        public static JsmFilterResult<float> FilterFloat(float current, float next)
        {
            if (IsNormalOrZero(next))
            {
                return Accept(next);
            }

            return Reject(current, JsmDiagnosticCodes.NotFinite, "The number is infinite, not a number or subnormal.");
        }

        // filterFloatPair: both values must pass filterFloat.
        public static JsmFilterResult<JsmFloatPair> FilterFloatPair(JsmFloatPair current, JsmFloatPair next)
        {
            if (IsNormalOrZero(next.X) && IsNormalOrZero(next.Y))
            {
                return Accept(next);
            }

            return Reject(current, JsmDiagnosticCodes.NotFinite, "A value is infinite, not a number or subnormal.");
        }

        // filterPositive: max(0, next). JoyShockMapper clamps silently.
        public static JsmFilterResult<float> FilterPositive(float current, float next)
        {
            return Clamped(next, CppMax(0f, next), "must not be negative");
        }

        // filterClamp01: max(0, min(1, next)).
        public static JsmFilterResult<float> FilterClamp01(float current, float next)
        {
            return Clamped(next, CppMax(0f, CppMin(1f, next)), "must be between 0 and 1");
        }

        // filterClampByte: max(0, min(255, next)), used by the adaptive trigger offsets and ranges.
        public static JsmFilterResult<int> FilterClampByte(int current, int next)
        {
            int clamped = Math.Max(0, Math.Min(0xff, next));
            if (clamped == next)
            {
                return Accept(next);
            }

            return new JsmFilterResult<int>(true, clamped, JsmDiagnosticCodes.OutOfRange, "The value must be between 0 and 255.", true);
        }

        // filterSign: only -1, 0 and 1 are accepted.
        public static JsmFilterResult<float> FilterSign(float current, float next)
        {
            if (next == -1f || next == 0f || next == 1f)
            {
                return Accept(next);
            }

            return Reject(current, JsmDiagnosticCodes.NotAllowedValue, "The value must be -1, 0 or 1.");
        }

        // filterSignPair: both axis modes must be valid (STANDARD or INVERTED).
        public static JsmFilterResult<T> FilterSignPair<T>(T current, T next, bool firstValid, bool secondValid)
        {
            if (firstValid && secondValid)
            {
                return Accept(next);
            }

            return Reject(current, JsmDiagnosticCodes.NotAllowedValue, "Valid values are STANDARD or 1, and INVERTED or -1.");
        }

        // filterHoldPressDelay: HOLD_PRESS_TIME must be greater than SIM_PRESS_WINDOW.
        public static JsmFilterResult<float> FilterHoldPressDelay(float current, float next, float simPressWindow)
        {
            if (next <= simPressWindow)
            {
                return Reject(current, JsmDiagnosticCodes.OutOfRange,
                    "HOLD_PRESS_TIME can only be set to a value higher than SIM_PRESS_WINDOW which is " +
                    simPressWindow.ToString(System.Globalization.CultureInfo.InvariantCulture) + "ms.");
            }

            return Accept(next);
        }

        // filterTickTime: max(1, min(100, round(next))), rounding half away from zero.
        public static JsmFilterResult<float> FilterTickTime(float current, float next)
        {
            float rounded = (float)Math.Round(next, MidpointRounding.AwayFromZero);
            float clamped = Math.Max(1f, Math.Min(100f, rounded));
            if (clamped == next)
            {
                return Accept(next);
            }

            return new JsmFilterResult<float>(true, clamped, JsmDiagnosticCodes.OutOfRange,
                "TICK_TIME is rounded and limited to 1 to 100 ms.", true);
        }

        // filterInvalidValue<E, invalid>: an unparsable enum keeps the current value.
        public static JsmFilterResult<T> FilterInvalidValue<T>(T current, T next, T invalid)
        {
            if (!System.Collections.Generic.EqualityComparer<T>.Default.Equals(next, invalid))
            {
                return Accept(next);
            }

            return Reject(current, JsmDiagnosticCodes.NotAllowedValue, "The value is not one of the allowed values.");
        }

        // filterMapping: a binding that uses a virtual controller button (X_* or PS_*)
        // is rejected while VIRTUAL_CONTROLLER is NONE; an invalid mapping keeps the
        // current one. JoyShockMapper also rejects it when a connected controller has no
        // virtual device; that is runtime state, not part of this port.
        public static JsmFilterResult<T> FilterMapping<T>(T current, T next, bool nextUsesVirtualControllerButton,
            bool nextIsValid, JsmVirtualController virtualController)
        {
            if (nextUsesVirtualControllerButton && virtualController == JsmVirtualController.NONE)
            {
                return Reject(current, JsmDiagnosticCodes.NeedsVirtualController,
                    "Before using this mapping, you need to set VIRTUAL_CONTROLLER.");
            }

            return nextIsValid ? Accept(next) : new JsmFilterResult<T>(false, current, null, null, false);
        }

        // filterTriggerMode: X_LT and X_RT (PS_L2 and PS_R2) need a virtual controller.
        public static JsmFilterResult<JsmTriggerMode> FilterTriggerMode(JsmTriggerMode current, JsmTriggerMode next,
            JsmVirtualController virtualController)
        {
            if ((next == JsmTriggerMode.X_LT || next == JsmTriggerMode.X_RT) && virtualController == JsmVirtualController.NONE)
            {
                return Reject(current, JsmDiagnosticCodes.NeedsVirtualController,
                    "Before using this trigger mode, you need to set VIRTUAL_CONTROLLER.");
            }

            return FilterInvalidValue(current, next, JsmTriggerMode.INVALID);
        }

        // filterTouchpadDualStageMode: no analog (virtual controller) modes, and no invalid value.
        public static JsmFilterResult<JsmTriggerMode> FilterTouchpadDualStageMode(JsmTriggerMode current, JsmTriggerMode next)
        {
            if (next == JsmTriggerMode.X_LT || next == JsmTriggerMode.X_RT || next == JsmTriggerMode.INVALID)
            {
                return Reject(current, JsmDiagnosticCodes.NotAllowedValue,
                    "TOUCHPAD_DUAL_STAGE_MODE doesn't support vigem analog modes.");
            }

            return Accept(next);
        }

        // filterMotionStickMode: the modes from LEFT_STICK to RIGHT_WIND_X need a virtual controller.
        public static JsmFilterResult<JsmStickMode> FilterMotionStickMode(JsmStickMode current, JsmStickMode next,
            JsmVirtualController virtualController)
        {
            if (next >= JsmStickMode.LEFT_STICK && next <= JsmStickMode.RIGHT_WIND_X &&
                virtualController == JsmVirtualController.NONE)
            {
                return Reject(current, JsmDiagnosticCodes.NeedsVirtualController,
                    "Before using this stick mode, you need to set VIRTUAL_CONTROLLER.");
            }

            return FilterInvalidValue(current, next, JsmStickMode.INVALID);
        }

        // filterStickMode: as filterMotionStickMode, and the STEER_X modes belong to MOTION_STICK_MODE only.
        public static JsmFilterResult<JsmStickMode> FilterStickMode(JsmStickMode current, JsmStickMode next,
            JsmVirtualController virtualController)
        {
            if (next == JsmStickMode.LEFT_STEER_X || next == JsmStickMode.RIGHT_STEER_X)
            {
                return Reject(current, JsmDiagnosticCodes.NeedsVirtualController,
                    "This mode is only available for MOTION_STICK_MODE.");
            }

            return FilterMotionStickMode(current, next, virtualController);
        }

        // filterGyroOutput: PS_MOTION needs VIRTUAL_CONTROLLER = DS4 and the stick outputs need any virtual controller.
        public static JsmFilterResult<JsmGyroOutput> FilterGyroOutput(JsmGyroOutput current, JsmGyroOutput next,
            JsmVirtualController virtualController)
        {
            if (next == JsmGyroOutput.PS_MOTION && virtualController != JsmVirtualController.DS4)
            {
                return Reject(current, JsmDiagnosticCodes.NeedsVirtualController,
                    "Before using gyro mode PS_MOTION, you need to set VIRTUAL_CONTROLLER = DS4.");
            }

            if ((next == JsmGyroOutput.LEFT_STICK || next == JsmGyroOutput.RIGHT_STICK) &&
                virtualController == JsmVirtualController.NONE)
            {
                return Reject(current, JsmDiagnosticCodes.NeedsVirtualController,
                    "Before using this gyro mode, you need to set VIRTUAL_CONTROLLER.");
            }

            return FilterInvalidValue(current, next, JsmGyroOutput.INVALID);
        }

        // ---- Helpers --------------------------------------------------------

        // fpclassify(x) == FP_NORMAL || FP_ZERO
        private static bool IsNormalOrZero(float value)
        {
            return value == 0f || float.IsNormal(value);
        }

        private static JsmFilterResult<T> Accept<T>(T value)
        {
            return new JsmFilterResult<T>(true, value, null, null, false);
        }

        private static JsmFilterResult<T> Reject<T>(T current, string code, string message)
        {
            return new JsmFilterResult<T>(false, current, code, message, false);
        }

        private static JsmFilterResult<float> Clamped(float next, float result, string rule)
        {
            // float comparison is exact here: the result is next itself or a limit.
            if (result.Equals(next))
            {
                return Accept(next);
            }

            return new JsmFilterResult<float>(true, result, JsmDiagnosticCodes.OutOfRange, "The value " + rule + ".", true);
        }

        // std::max(a, b) and std::min(a, b) as C++ defines them, which matters for NaN.
        private static float CppMax(float a, float b)
        {
            return a < b ? b : a;
        }

        private static float CppMin(float a, float b)
        {
            return b < a ? b : a;
        }
    }

    // A pair of floats for FloatXY values (JoyShockMapper's FloatXY).
    public readonly struct JsmFloatPair
    {
        public float X { get; }
        public float Y { get; }

        public JsmFloatPair(float x, float y)
        {
            X = x;
            Y = y;
        }
    }
}

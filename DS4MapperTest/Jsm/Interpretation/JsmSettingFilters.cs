using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Parsing;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Interpretation
{
    // The filter JoyShockMapper attaches to each setting variable (the setFilter calls in main.cpp), applied
    // to a parsed value. A filter that rejects keeps the current value of that variable.
    internal static class JsmSettingFilters
    {
        private static readonly HashSet<string> finiteFloats = new HashSet<string>(StringComparer.Ordinal)
        {
            "MIN_GYRO_THRESHOLD", "MAX_GYRO_THRESHOLD", "STICK_POWER", "REAL_WORLD_CALIBRATION", "VIRTUAL_STICK_CALIBRATION",
            "TRIGGER_THRESHOLD", "FLICK_TIME_EXPONENT", "LEFT_STICK_UNPOWER", "RIGHT_STICK_UNPOWER",
            "LEFT_STICK_VIRTUAL_SCALE", "RIGHT_STICK_VIRTUAL_SCALE", "RETURN_DEADZONE_ANGLE_CUTOFF",
        };

        private static readonly HashSet<string> finitePairs = new HashSet<string>(StringComparer.Ordinal)
        {
            "MIN_GYRO_SENS", "MAX_GYRO_SENS", "STICK_SENS", "SCROLL_SENS", "TOUCHPAD_SENS", "MOUSELIKE_FACTOR",
        };

        private static readonly HashSet<string> positives = new HashSet<string>(StringComparer.Ordinal)
        {
            "GYRO_SMOOTH_THRESHOLD", "GYRO_CUTOFF_SPEED", "GYRO_CUTOFF_RECOVERY", "STICK_ACCELERATION_RATE",
            // JSM-CC: filterPositive.
            "ACCEL_NATURAL_VHALF", "ACCEL_POWER_VREF", "ACCEL_POWER_EXPONENT", "ACCEL_SIGMOID_MID", "ACCEL_SIGMOID_WIDTH",
            "ACCEL_JUMP_TAU", "ONE_EURO_MIN_CUTOFF", "ONE_EURO_SPEED_COEFF", "DECEL_BRAKE_THRESHOLD",
            "FLICK_DEADZONE_ANGLE", "MOTION_DEADZONE_INNER", "MOTION_DEADZONE_OUTER", "ANGLE_TO_AXIS_DEADZONE_INNER",
            "ANGLE_TO_AXIS_DEADZONE_OUTER", "LEAN_THRESHOLD", "TRACKBALL_DECAY", "SCREEN_RESOLUTION_X", "SCREEN_RESOLUTION_Y",
            "TRIGGER_SKIP_DELAY", "TURBO_PERIOD", "SIM_PRESS_WINDOW", "DBL_PRESS_WINDOW", "TOUCH_DEADZONE_INNER",
            "WIND_STICK_RANGE", "WIND_STICK_POWER", "UNWIND_RATE",
        };

        private static readonly HashSet<string> clamp01s = new HashSet<string>(StringComparer.Ordinal)
        {
            "LEFT_STICK_DEADZONE_INNER", "LEFT_STICK_DEADZONE_OUTER", "RIGHT_STICK_DEADZONE_INNER", "RIGHT_STICK_DEADZONE_OUTER",
            "FLICK_SNAP_STRENGTH", "LEFT_STICK_UNDEADZONE_INNER", "LEFT_STICK_UNDEADZONE_OUTER",
            "RIGHT_STICK_UNDEADZONE_INNER", "RIGHT_STICK_UNDEADZONE_OUTER",
        };

        private static readonly HashSet<string> clampBytes = new HashSet<string>(StringComparer.Ordinal)
        {
            "LEFT_TRIGGER_OFFSET", "RIGHT_TRIGGER_OFFSET", "LEFT_TRIGGER_RANGE", "RIGHT_TRIGGER_RANGE",
        };

        public static JsmFilterResult<JsmValue> Apply(string key, JsmValue current, JsmValue next, JsmScriptState state)
        {
            if (finiteFloats.Contains(key)) return OnFloat(current, next, JsmFilters.FilterFloat);
            if (finitePairs.Contains(key)) return OnPair(current, next, JsmFilters.FilterFloatPair);
            if (positives.Contains(key)) return OnFloat(current, next, JsmFilters.FilterPositive);
            if (clamp01s.Contains(key)) return OnFloat(current, next, JsmFilters.FilterClamp01);
            if (clampBytes.Contains(key))
            {
                JsmFilterResult<int> bytes = JsmFilters.FilterClampByte(current == null ? 0 : (int)current.X, (int)next.X);
                return Wrap(bytes, current, next, value => JsmValue.FromFloat(next.Text, value));
            }

            switch (key)
            {
                case "IN_GAME_SENS": return OnFloat(current, next, (c, n) => FloorAt(n, 0.0001f));
                case "FLICK_TIME": return OnFloat(current, next, (c, n) => FloorAt(n, 0.0001f));
                case "GYRO_SMOOTH_TIME": return OnFloat(current, next, (c, n) => FloorAt(n, 0.0001f));
                case "STICK_ACCELERATION_CAP": return OnFloat(current, next, (c, n) => FloorAt(n, 1f));
                case "TICK_TIME": return OnFloat(current, next, JsmFilters.FilterTickTime);
                case "RETURN_DEADZONE_ANGLE": return OnFloat(current, next, (c, n) => Clamp(n, 0f, 90f));
                // JSM-CC: clamps its setting filters apply.
                case "ROLL_CONTRIBUTION": return OnFloat(current, next, (c, n) => Clamp(n, -100f, 100f));
                case "GYRO_ANGLE_SNAP": return OnFloat(current, next, (c, n) => Clamp(n, 0f, 45f));
                case "DECEL_BRAKE_STRENGTH": return OnFloat(current, next, (c, n) => Clamp(n, 0f, 1f));
                case "TOUCH_STICK_RADIUS": return OnFloat(current, next, (c, n) => JsmFilters.FilterPositive(c, (float)Math.Floor(n)));
                case "HOLD_PRESS_TIME":
                    return OnFloat(current, next, (c, n) => JsmFilters.FilterHoldPressDelay(c, n, SimPressWindow(state)));
                case "MOUSE_RING_RADIUS":
                    // n <= SCREEN_RESOLUTION_Y ? floor(n) : current
                    return OnFloat(current, next, (c, n) => n <= ScreenResolutionY(state)
                        ? Accepted((float)Math.Floor(n))
                        : new JsmFilterResult<float>(false, c, JsmDiagnosticCodes.OutOfRange,
                            "MOUSE_RING_RADIUS can only be set to a value up to SCREEN_RESOLUTION_Y.", false));
                case "GRID_SIZE": return GridSize(current, next);
                case "LEFT_STICK_MODE":
                case "RIGHT_STICK_MODE":
                    return OnMode(current, next, (c, n) => JsmFilters.FilterStickMode(c, n, state.VirtualController), JsmStickMode.INVALID);
                case "MOTION_STICK_MODE":
                    return OnMode(current, next, (c, n) => JsmFilters.FilterMotionStickMode(c, n, state.VirtualController), JsmStickMode.INVALID);
                case "ZL_MODE":
                case "ZR_MODE":
                    return OnMode(current, next, (c, n) => JsmFilters.FilterTriggerMode(c, n, state.VirtualController), JsmTriggerMode.INVALID);
                case "TOUCHPAD_DUAL_STAGE_MODE":
                    return OnMode(current, next, (c, n) => JsmFilters.FilterTouchpadDualStageMode(c, n), JsmTriggerMode.INVALID);
                case "GYRO_OUTPUT":
                    return OnMode(current, next, (c, n) => JsmFilters.FilterGyroOutput(c, n, state.VirtualController), JsmGyroOutput.INVALID);
                default:
                    // Enum settings only reject unparsable values, which TryParse has already done.
                    return new JsmFilterResult<JsmValue>(true, next, null, null, false);
            }
        }

        // ---- helpers --------------------------------------------------------------

        private static float SimPressWindow(JsmScriptState state)
        {
            JsmValue value = state.Settings.Get("SIM_PRESS_WINDOW");
            return value == null ? 50f : (float)value.X;
        }

        private static float ScreenResolutionY(JsmScriptState state)
        {
            JsmValue value = state.Settings.Get("SCREEN_RESOLUTION_Y");
            return value == null ? 1080f : (float)value.X;
        }

        private static JsmFilterResult<float> Accepted(float value)
        {
            return new JsmFilterResult<float>(true, value, null, null, false);
        }

        // fmaxf(floor, next): a NaN gives the floor.
        private static JsmFilterResult<float> FloorAt(float next, float floor)
        {
            float result = float.IsNaN(next) || next < floor ? floor : next;
            return result == next
                ? Accepted(next)
                : new JsmFilterResult<float>(true, result, JsmDiagnosticCodes.OutOfRange, "The value is raised to " +
                    floor.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".", true);
        }

        // std::clamp(n, low, high)
        private static JsmFilterResult<float> Clamp(float next, float low, float high)
        {
            float result = next < low ? low : next > high ? high : next;
            return result == next
                ? Accepted(next)
                : new JsmFilterResult<float>(true, result, JsmDiagnosticCodes.OutOfRange,
                    "The value is limited to " + low.ToString(System.Globalization.CultureInfo.InvariantCulture) + " to " +
                    high.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".", true);
        }

        private static JsmFilterResult<JsmValue> OnFloat(JsmValue current, JsmValue next, Func<float, float, JsmFilterResult<float>> filter)
        {
            JsmFilterResult<float> result = filter(current == null ? 0f : (float)current.X, (float)next.X);
            return Wrap(result, current, next, value => JsmValue.FromFloat(next.Text, value));
        }

        private static JsmFilterResult<JsmValue> OnPair(JsmValue current, JsmValue next,
            Func<JsmFloatPair, JsmFloatPair, JsmFilterResult<JsmFloatPair>> filter)
        {
            JsmFloatPair currentPair = current == null ? new JsmFloatPair(0, 0) : new JsmFloatPair((float)current.X, (float)current.Y);
            JsmFilterResult<JsmFloatPair> result = filter(currentPair, new JsmFloatPair((float)next.X, (float)next.Y));
            return Wrap(result, current, next, value => JsmValue.FromFloatXY(next.Text, value.X, value.Y));
        }

        private static JsmFilterResult<JsmValue> GridSize(JsmValue current, JsmValue next)
        {
            float x = (float)Math.Floor(next.X);
            float y = (float)Math.Floor(next.Y);
            if (x * y >= 1 && x * y <= 25)
            {
                return new JsmFilterResult<JsmValue>(true, JsmValue.FromFloatXY(next.Text, x, y), null, null, false);
            }

            return new JsmFilterResult<JsmValue>(false, current, JsmDiagnosticCodes.OutOfRange,
                "GRID_SIZE needs a product of columns and rows between 1 and 25.", false);
        }

        private static JsmFilterResult<JsmValue> OnMode<T>(JsmValue current, JsmValue next,
            Func<T, T, JsmFilterResult<T>> filter, T invalid)
            where T : struct
        {
            if (!Enum.TryParse(next.Name, out T nextMode))
            {
                nextMode = invalid;
            }

            T currentMode = invalid;
            if (current != null && Enum.TryParse(current.Name, out T parsed))
            {
                currentMode = parsed;
            }

            JsmFilterResult<T> result = filter(currentMode, nextMode);
            return Wrap(result, current, next, value => JsmValue.FromName(next.Kind, next.Text, value.ToString()));
        }

        // Turns a typed filter result into one on JsmValue, rebuilding the value from what the filter returned.
        private static JsmFilterResult<JsmValue> Wrap<T>(JsmFilterResult<T> result, JsmValue current, JsmValue next, Func<T, JsmValue> rebuild)
        {
            JsmValue value = result.Accepted ? rebuild(result.Value) : current;
            return new JsmFilterResult<JsmValue>(result.Accepted, value, result.Code, result.Message, result.Clamped);
        }
    }
}

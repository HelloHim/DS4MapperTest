using DS4MapperTest.ActionUtil;
using DS4MapperTest.MapperUtil;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // Whether two models are the same for the generator's self check and the
    // Split/Join laws (JSM_PLAN.md 8.3 step 4): a JSON compare after a
    // normalisation that removes only differences the app cannot observe.
    //
    // What it ignores, exactly:
    //  1. The order of keys in an object. Array order always counts (func order,
    //     output order).
    //  2. "Id" of an action payload (an object with "ActionMode"): ids are
    //     renumbered by the classic editor save and never identify anything.
    //  3. How a number is written: 90, 90.0 and 9E1 are equal (the serializer
    //     writes doubles back with ".0").
    //  4. Func "Settings" keys at the value the loader assumes when the key is
    //     missing, so an explicit default equals an omitted one. The defaults
    //     are read from fresh func objects (JsmFuncRoles), per func type:
    //       NormalPress  Toggle false, TurboEnabled false, TurboDurationMs 0,
    //                    Interruptable true, FireDelayMs 0
    //       HoldPress    HoldTime 450, Toggle false, TurboEnabled false,
    //                    TurboDurationMs 0, Interruptable true
    //       DoublePress  DurationMs 150, Toggle false, Interruptable true,
    //                    FirstPressLimitMs 0
    //       StartPress   DurationMs 30, Toggle false
    //       Release      DelayDuration 100, Toggle false, MaxHoldTimeEnabled false,
    //                    MaxHoldTimeMs 250
    //       SimultaneousPress  SimultaneousPressTimeMs 50, Interruptable true,
    //                    Trigger Empty
    //       ChordedPress Trigger Empty
    //       Analog       MinOutput 0.2, MaxOutput 1.0, OutputAxis Empty
    //     A "Settings" object left empty is removed.
    //  5. "ShouldSerializeFireDelayMs" in NormalPress settings: the serializer
    //     writes this property by mistake (it is a property, not a method) and
    //     the loader ignores it.
    //  6. The spelling of a JoypadActionCodes value: a func "Trigger" or "OutputAxis" and a
    //     GamepadControl "PadOutput" compare by enum value ("BtnEast" is
    //     "X360_B"; the serializer writes the latter).
    //  7. A ButtonAction payload with no funcs equals a ButtonNoAction payload:
    //     both bind nothing (Join writes the second, JSM_PLAN.md 8.6(c)).
    //  8. In a GyroMouseAction payload's Settings, a key the JSM projections own
    //     that is missing equals that key at the value the loader then uses
    //     (GyroMouseParams' defaults; for an axis without HorizontalControl or
    //     VerticalControl, the legacy UseForXAxis/InvertX/InvertY reading), and
    //     the gyro trigger compares by code ("Empty" is "AlwaysOn"). The app's
    //     serializer leaves most of these keys out until they are changed
    //     (GyroMouseSettings.ShouldSerialize*), while a merge writes them out.
    //     JsmGyroProjection.NormaliseSettings is the rule.
    // Everything else counts: key spellings, names, unknown keys, legacy keys
    // (an Interruptable false on a HoldPress changes behaviour), output codes as
    // written ("Enter" and "Return" differ in the file, though both load as VK_RETURN).
    public static class JsmModelEquivalence
    {
        private static readonly Dictionary<string, Dictionary<string, JToken>> settingDefaults =
            new Dictionary<string, Dictionary<string, JToken>>(StringComparer.Ordinal)
            {
                ["NormalPress"] = new Dictionary<string, JToken>
                {
                    ["Toggle"] = false, ["TurboEnabled"] = false, ["TurboDurationMs"] = JsmFuncRoles.TurboDurationDefault,
                    ["Interruptable"] = JsmFuncRoles.InterruptableDefault, ["FireDelayMs"] = JsmFuncRoles.FireDelayDefault,
                },
                ["HoldPress"] = new Dictionary<string, JToken>
                {
                    ["HoldTime"] = JsmFuncRoles.HoldTimeDefault, ["Toggle"] = false, ["TurboEnabled"] = false,
                    ["TurboDurationMs"] = JsmFuncRoles.TurboDurationDefault, ["Interruptable"] = true,
                },
                ["DoublePress"] = new Dictionary<string, JToken>
                {
                    ["DurationMs"] = JsmFuncRoles.DoubleDurationDefault, ["Toggle"] = false, ["Interruptable"] = true,
                    ["FirstPressLimitMs"] = JsmFuncRoles.FirstPressLimitDefault,
                },
                ["StartPress"] = new Dictionary<string, JToken>
                {
                    ["DurationMs"] = JsmFuncRoles.StartDurationDefault, ["Toggle"] = false,
                },
                ["Release"] = new Dictionary<string, JToken>
                {
                    ["DelayDuration"] = JsmFuncRoles.ReleaseDelayDefault, ["Toggle"] = false,
                    ["MaxHoldTimeEnabled"] = false, ["MaxHoldTimeMs"] = JsmFuncRoles.MaxHoldTimeDefault,
                },
                ["SimultaneousPress"] = new Dictionary<string, JToken>
                {
                    ["SimultaneousPressTimeMs"] = JsmFuncRoles.SimWindowDefault, ["Interruptable"] = true,
                    ["Trigger"] = ((uint)JoypadActionCodes.Empty).ToString(CultureInfo.InvariantCulture),
                },
                ["ChordedPress"] = new Dictionary<string, JToken>
                {
                    ["Trigger"] = ((uint)JoypadActionCodes.Empty).ToString(CultureInfo.InvariantCulture),
                },
                ["Analog"] = new Dictionary<string, JToken>
                {
                    ["MinOutput"] = AnalogFunc.DEFAULT_MIN_OUTPUT, ["MaxOutput"] = AnalogFunc.DEFAULT_MAX_OUTPUT,
                    ["OutputAxis"] = ((uint)JoypadActionCodes.Empty).ToString(CultureInfo.InvariantCulture),
                },
            };

        public static bool AreEquivalent(JToken a, JToken b)
        {
            return JToken.DeepEquals(Normalize(a), Normalize(b));
        }

        // The JSON path of the first difference after normalisation, or null.
        public static string FirstDifference(JToken a, JToken b)
        {
            return Difference(Normalize(a), Normalize(b), "$");
        }

        public static JToken Normalize(JToken token)
        {
            return Normalize(token, false);
        }

        // For "nothing was lost" checks (a save adds keys at their defaults, for
        // example a TriggerButtonAction's DeadZone): the path of the first part
        // of 'expected' that 'actual' does not have or has with another value,
        // after normalisation. Null when 'actual' keeps all of 'expected'. Array
        // lengths must match; extra keys in objects of 'actual' are allowed.
        public static string FirstLoss(JToken actual, JToken expected)
        {
            return Loss(Normalize(actual), Normalize(expected), "$");
        }

        private static string Loss(JToken actual, JToken expected, string path)
        {
            if (expected is JObject wanted)
            {
                if (!(actual is JObject have)) return path + " (not an object)";
                foreach (JProperty property in wanted.Properties())
                {
                    if (have[property.Name] == null) return path + "." + property.Name + " (lost)";
                    string inner = Loss(have[property.Name], property.Value, path + "." + property.Name);
                    if (inner != null) return inner;
                }

                return null;
            }

            if (expected is JArray wantedItems)
            {
                if (!(actual is JArray haveItems) || haveItems.Count != wantedItems.Count) return path + " (array differs)";
                for (int i = 0; i < wantedItems.Count; i++)
                {
                    string inner = Loss(haveItems[i], wantedItems[i], path + "[" + i + "]");
                    if (inner != null) return inner;
                }

                return null;
            }

            return JToken.DeepEquals(actual, expected) ? null : path + " (" + expected + " became " + actual + ")";
        }

        private static JToken Normalize(JToken token, bool isFunc)
        {
            switch (token)
            {
                case null:
                    return JValue.CreateNull();
                case JObject obj:
                    return NormalizeObject(obj, isFunc);
                case JArray array:
                    return new JArray(array.Select(item => Normalize(item, false)));
                case JValue value when value.Type == JTokenType.Integer || value.Type == JTokenType.Float:
                    return new JValue(Convert.ToDouble(value.Value, CultureInfo.InvariantCulture));
                default:
                    return token.DeepClone();
            }
        }

        private static JObject NormalizeObject(JObject source, bool isFunc)
        {
            JObject obj = (JObject)source.DeepClone();
            if (obj["ActionMode"] != null)
            {
                obj.Remove("Id");
                if (obj["ActionMode"]?.ToString() == "ButtonAction" &&
                    (obj["Functions"] == null || obj["Functions"] is JArray empty && empty.Count == 0))
                {
                    obj["ActionMode"] = "ButtonNoAction";
                    obj.Remove("Functions");
                }

                if (obj["ActionMode"]?.ToString() == "GyroMouseAction" && obj["Settings"] is JObject gyroSettings)
                {
                    JsmGyroProjection.NormaliseSettings(gyroSettings);
                }
            }

            if (isFunc)
            {
                NormalizeFuncSettings(obj);
            }

            if (obj["Type"]?.ToString() == "GamepadControl" && obj["PadOutput"] != null &&
                Enum.TryParse(obj["PadOutput"].ToString(), out JoypadActionCodes pad))
            {
                obj["PadOutput"] = ((uint)pad).ToString(CultureInfo.InvariantCulture);
            }

            JObject sorted = new JObject();
            foreach (JProperty property in obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                bool children = property.Name == "Functions" && property.Value is JArray;
                JToken value = children
                    ? new JArray(((JArray)property.Value).Select(func => Normalize(func, func is JObject)))
                    : Normalize(property.Value, false);
                sorted.Add(property.Name, value);
            }

            return sorted;
        }

        private static void NormalizeFuncSettings(JObject func)
        {
            if (!(func["Settings"] is JObject settings))
            {
                return;
            }

            string type = func["Type"]?.ToString() ?? string.Empty;
            foreach (string codeKey in new[] { "Trigger", "OutputAxis" })
            {
                if (settings[codeKey] != null && Enum.TryParse(settings[codeKey].ToString(), out JoypadActionCodes code))
                {
                    settings[codeKey] = ((uint)code).ToString(CultureInfo.InvariantCulture);
                }
            }

            if (type == "NormalPress")
            {
                settings.Remove("ShouldSerializeFireDelayMs");
            }

            if (settingDefaults.TryGetValue(type, out Dictionary<string, JToken> defaults))
            {
                foreach (KeyValuePair<string, JToken> pair in defaults)
                {
                    if (settings[pair.Key] != null && SameScalar(settings[pair.Key], pair.Value))
                    {
                        settings.Remove(pair.Key);
                    }
                }
            }

            if (settings.Count == 0)
            {
                func.Remove("Settings");
            }
        }

        private static bool SameScalar(JToken a, JToken b)
        {
            if (a.Type == JTokenType.Boolean || b.Type == JTokenType.Boolean)
            {
                return bool.TryParse(a.ToString(), out bool x) && bool.TryParse(b.ToString(), out bool y) && x == y;
            }

            if (double.TryParse(a.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double p) &&
                double.TryParse(b.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double q))
            {
                return p == q;
            }

            return a.ToString() == b.ToString();
        }

        private static string Difference(JToken a, JToken b, string path)
        {
            if (a.Type != b.Type)
            {
                return path + " (" + a.Type + " vs " + b.Type + ")";
            }

            if (a is JObject x && b is JObject y)
            {
                foreach (string name in x.Properties().Select(p => p.Name).Union(y.Properties().Select(p => p.Name)))
                {
                    if (x[name] == null || y[name] == null) return path + "." + name + " (missing on one side)";
                    string inner = Difference(x[name], y[name], path + "." + name);
                    if (inner != null) return inner;
                }

                return null;
            }

            if (a is JArray m && b is JArray n)
            {
                if (m.Count != n.Count) return path + " (" + m.Count + " vs " + n.Count + " items)";
                for (int i = 0; i < m.Count; i++)
                {
                    string inner = Difference(m[i], n[i], path + "[" + i + "]");
                    if (inner != null) return inner;
                }

                return null;
            }

            return JToken.DeepEquals(a, b) ? null : path + " (" + a + " vs " + b + ")";
        }
    }
}

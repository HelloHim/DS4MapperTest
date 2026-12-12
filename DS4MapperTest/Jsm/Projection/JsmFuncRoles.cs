using DS4MapperTest.ActionUtil;
using DS4MapperTest.MapperUtil;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // The func kinds a JSM binding can be made of. Order is
    // the canonical order of a slot's items.
    public enum JsmFuncKind
    {
        Press,        // NormalPress                         K or K\
        Start,        // StartPress                          !K\
        ReleaseOnly,  // StartPress with ReleaseOnly           -K (JSM release: a key up only, and the key's toggles cleared)
        Tap,          // Release with MaxHoldTimeEnabled     K'
        Hold,         // HoldPress                           K_ (K+ with turbo)
        Release,      // Release without max hold            !K/ or ^K/
        Double,       // DoublePress                         N,N = K
        Simultaneous, // SimultaneousPress                   A+B = K
    }

    // The role of a func: its kind plus, for SimultaneousPress, the partner
    // button. A binding has at most one func per
    // role; Split and Join match funcs by role, never by position.
    public readonly struct JsmFuncRole : IEquatable<JsmFuncRole>, IComparable<JsmFuncRole>
    {
        public JsmFuncKind Kind { get; }

        // JoypadActionCodes value of the partner for Simultaneous, 0 otherwise.
        public uint Trigger { get; }

        public JsmFuncRole(JsmFuncKind kind, uint trigger = 0)
        {
            Kind = kind;
            Trigger = kind == JsmFuncKind.Simultaneous ? trigger : 0;
        }

        // The serialized "Type" of the func.
        public string FuncType => JsmFuncRoles.FuncTypeOf(Kind);

        public bool Equals(JsmFuncRole other) => Kind == other.Kind && Trigger == other.Trigger;
        public override bool Equals(object obj) => obj is JsmFuncRole other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Kind, Trigger);

        public int CompareTo(JsmFuncRole other)
        {
            int byKind = Kind.CompareTo(other.Kind);
            return byKind != 0 ? byKind : Trigger.CompareTo(other.Trigger);
        }

        public override string ToString()
        {
            return Kind == JsmFuncKind.Simultaneous ? "Simultaneous(" + (JoypadActionCodes)Trigger + ")" : Kind.ToString();
        }
    }

    public static class JsmFuncRoles
    {
        public const string NormalPress = "NormalPress";
        public const string StartPress = "StartPress";
        public const string ReleaseOnlyType = "ReleaseOnly";
        public const string ReleaseType = "Release";
        public const string HoldPress = "HoldPress";
        public const string DoublePress = "DoublePress";
        public const string SimultaneousPress = "SimultaneousPress";

        // Settings keys the JSM value owns, per kind. Every
        // other key of a func is residue: Interruptable (the regular press's and
        // the legacy one on activators), FireDelayMs, unknown keys and MaxHoldTimeMs
        // on a release press, where it does nothing. Two keys are kept with the
        // residue but written by the value when it uses them (JsmSlotItem.PeriodMs
        // and LimitMs): a hold's TurboDurationMs while turbo is on (TURBO_PERIOD;
        // the UI's period survives while turbo is off) and a double press's
        // FirstPressLimitMs (HOLD_PRESS_TIME).
        private static readonly Dictionary<JsmFuncKind, string[]> ownedKeys = new Dictionary<JsmFuncKind, string[]>
        {
            [JsmFuncKind.Press] = new[] { "Toggle", "TurboEnabled" },
            [JsmFuncKind.Start] = new[] { "DurationMs", "Toggle", "TurboEnabled" },
            [JsmFuncKind.ReleaseOnly] = Array.Empty<string>(),
            [JsmFuncKind.Tap] = new[] { "MaxHoldTimeEnabled", "MaxHoldTimeMs", "DelayDuration", "Toggle" },
            [JsmFuncKind.Hold] = new[] { "HoldTime", "Toggle", "TurboEnabled", "InstantTap" },
            [JsmFuncKind.Release] = new[] { "MaxHoldTimeEnabled", "DelayDuration", "Toggle" },
            [JsmFuncKind.Double] = new[] { "DurationMs", "Toggle" },
            [JsmFuncKind.Simultaneous] = new[] { "Trigger", "SimultaneousPressTimeMs" },
        };

        // What the loader uses when a key is absent: the defaults of freshly
        // made funcs, read from the real classes so they cannot drift.
        public static readonly int HoldTimeDefault = new HoldPressFunc().DurationMs;
        public static readonly int StartDurationDefault = new StartPressFunc().DurationMs;
        public static readonly int DoubleDurationDefault = new DoublePressFunc().DurationMs;
        public static readonly int FirstPressLimitDefault = new DoublePressFunc().FirstPressLimitMs;
        public static readonly int ReleaseDelayDefault = new ReleaseFunc().DelayDurationMs;
        public static readonly int MaxHoldTimeDefault = new ReleaseFunc().MaxHoldTimeMs;
        public static readonly int SimWindowDefault = new SimultaneousPressFunc().SimultaneousPressTimeMs;
        public static readonly int TurboDurationDefault = new NormalPressFunc().TurboDurationMs;
        public static readonly int StartTurboDurationDefault = new StartPressFunc().TurboDurationMs;
        public static readonly int FireDelayDefault = new NormalPressFunc().FireDelayMs;
        public static readonly bool InterruptableDefault = new NormalPressFunc().Interruptable;

        public static IReadOnlyList<string> OwnedKeys(JsmFuncKind kind)
        {
            return ownedKeys[kind];
        }

        public static string FuncTypeOf(JsmFuncKind kind)
        {
            switch (kind)
            {
                case JsmFuncKind.Press: return NormalPress;
                case JsmFuncKind.Start: return StartPress;
                case JsmFuncKind.ReleaseOnly: return ReleaseOnlyType;
                case JsmFuncKind.Tap: return ReleaseType;
                case JsmFuncKind.Hold: return HoldPress;
                case JsmFuncKind.Release: return ReleaseType;
                case JsmFuncKind.Double: return DoublePress;
                default: return SimultaneousPress;
            }
        }

        // The role of a func, or null for a func JSM has no item for (Analog,
        // Distance, ChordedPress, and any type the loader does not know).
        public static JsmFuncRole? Classify(JObject func)
        {
            switch (func?["Type"]?.ToString())
            {
                case NormalPress:
                    return new JsmFuncRole(JsmFuncKind.Press);
                case StartPress:
                    return new JsmFuncRole(JsmFuncKind.Start);
                case ReleaseOnlyType:
                    return new JsmFuncRole(JsmFuncKind.ReleaseOnly);
                case HoldPress:
                    return new JsmFuncRole(JsmFuncKind.Hold);
                case DoublePress:
                    return new JsmFuncRole(JsmFuncKind.Double);
                case ReleaseType:
                    return new JsmFuncRole(ReadBool(func, "MaxHoldTimeEnabled", false) ? JsmFuncKind.Tap : JsmFuncKind.Release);
                case SimultaneousPress:
                    return new JsmFuncRole(JsmFuncKind.Simultaneous, ReadTrigger(func));
                default:
                    return null;
            }
        }

        public static IEnumerable<JObject> Funcs(JObject slot)
        {
            return slot?["Functions"] is JArray funcs ? funcs.OfType<JObject>() : Enumerable.Empty<JObject>();
        }

        // The func of a role: the first one, as Split reads it.
        public static JObject Find(JObject slot, JsmFuncRole role)
        {
            return Funcs(slot).FirstOrDefault(func => Classify(func) is JsmFuncRole found && found.Equals(role));
        }

        // The funcs that are residue as a whole: kinds without a role, and a
        // second func of a role that already has one.
        public static IReadOnlyList<JObject> ResidueFuncs(JObject slot)
        {
            HashSet<JsmFuncRole> seen = new HashSet<JsmFuncRole>();
            List<JObject> residue = new List<JObject>();
            foreach (JObject func in Funcs(slot))
            {
                JsmFuncRole? role = Classify(func);
                if (role == null || !seen.Add(role.Value))
                {
                    residue.Add(func);
                }
            }

            return residue;
        }

        // A value from the func's Settings, read the way Newtonsoft populates
        // the serializer's settings object (missing key = the class default).
        public static bool ReadBool(JObject func, string key, bool fallback)
        {
            JToken token = func?["Settings"]?[key];
            if (token == null || token.Type == JTokenType.Null) return fallback;
            if (token.Type == JTokenType.Boolean) return (bool)token;
            return bool.TryParse(token.ToString(), out bool value) ? value : fallback;
        }

        public static int ReadInt(JObject func, string key, int fallback)
        {
            JToken token = func?["Settings"]?[key];
            if (token == null || token.Type == JTokenType.Null) return fallback;
            if (token.Type == JTokenType.Integer) return (int)(long)token;
            if (token.Type == JTokenType.Float) return (int)Math.Round((double)token, MidpointRounding.AwayFromZero);
            return int.TryParse(token.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : fallback;
        }

        // SimultaneousPress and ChordedPress "Trigger": a JoypadActionCodes name
        // (StringEnumConverter) or number. Missing = Empty (0).
        public static uint ReadTrigger(JObject func)
        {
            JToken token = func?["Settings"]?["Trigger"];
            if (token == null) return 0;
            return Enum.TryParse(token.ToString(), out JoypadActionCodes code) ? (uint)code : 0;
        }

        // The regular press's Interruptable as the runtime ends up with it,
        // including ButtonAction.MigrateLegacyInterruptable: when every Hold,
        // Double and Simultaneous press of a binding still carries the old
        // Interruptable = false, the regular press does not wait.
        public static bool EffectiveInterruptable(JObject slot)
        {
            JObject press = Find(slot, new JsmFuncRole(JsmFuncKind.Press));
            bool interruptable = ReadBool(press, "Interruptable", InterruptableDefault);
            int activators = 0;
            int legacyOff = 0;
            foreach (JObject func in Funcs(slot))
            {
                string type = func["Type"]?.ToString();
                if (type != HoldPress && type != DoublePress && type != SimultaneousPress) continue;
                activators++;
                if (!ReadBool(func, "Interruptable", true)) legacyOff++;
            }

            return legacyOff > 0 && legacyOff == activators ? false : interruptable;
        }
    }
}

using DS4MapperTest.Jsm.Commands;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Interpretation
{
    // The keys settings are stored under. A key is the name of a JoyShockMapper variable, which is not
    // always the name of the command: GYRO_SENS and the two STICK_DEADZONE commands write two variables,
    // and GYRO_ON and GYRO_OFF share one.
    public static class JsmSettingKeys
    {
        // The variable GYRO_ON and GYRO_OFF both write (JoyShockMapper keeps it under GYRO_ON).
        public const string GyroButton = "GYRO_BUTTON";

        public static IReadOnlyList<string> KeysWrittenBy(string commandName)
        {
            switch (commandName)
            {
                case "GYRO_SENS": return new[] { "MIN_GYRO_SENS", "MAX_GYRO_SENS" };
                case "STICK_DEADZONE_INNER": return new[] { "LEFT_STICK_DEADZONE_INNER", "RIGHT_STICK_DEADZONE_INNER" };
                case "STICK_DEADZONE_OUTER": return new[] { "LEFT_STICK_DEADZONE_OUTER", "RIGHT_STICK_DEADZONE_OUTER" };
                case "GYRO_ON":
                case "GYRO_OFF": return new[] { GyroButton };
                default: return new[] { commandName };
            }
        }

        // True when the command only forwards to other variables and is not a variable itself.
        public static bool IsAlias(string commandName)
        {
            return commandName == "GYRO_SENS" || commandName == "STICK_DEADZONE_INNER" ||
                commandName == "STICK_DEADZONE_OUTER" || commandName == "GYRO_ON" || commandName == "GYRO_OFF";
        }
    }

    // Setting values the script set explicitly (JSM_PLAN.md 7.2): key, then chord context, then value.
    // Chord context JsmButton.NONE is the base value. A setting the script never wrote is not stored;
    // Get falls back to the JSM default.
    public sealed class JsmSettingStore
    {
        private readonly SortedDictionary<string, SortedDictionary<JsmButton, JsmValue>> values =
            new SortedDictionary<string, SortedDictionary<JsmButton, JsmValue>>(StringComparer.Ordinal);

        private readonly JsmDefaults defaults;

        internal JsmSettingStore(JsmDefaults defaults)
        {
            this.defaults = defaults;
        }

        // Keys with at least one explicit value, alphabetically.
        public IEnumerable<string> Keys => values.Keys;

        // The value written for exactly this context, if any.
        public bool TryGetExplicit(string key, JsmButton chord, out JsmValue value)
        {
            if (key != null && values.TryGetValue(key, out SortedDictionary<JsmButton, JsmValue> contexts) &&
                contexts.TryGetValue(chord, out value))
            {
                return true;
            }

            value = null;
            return false;
        }

        // The base value: what the script set, else the JSM default (null when the variable has none).
        public JsmValue Get(string key)
        {
            if (TryGetExplicit(key, JsmButton.NONE, out JsmValue value))
            {
                return value;
            }

            return defaults.TryGet(key, out JsmValue defaultValue) ? defaultValue : null;
        }

        // The value while 'chord' is held: the chord's value, else the base value.
        public JsmValue Get(string key, JsmButton chord)
        {
            return chord != JsmButton.NONE && TryGetExplicit(key, chord, out JsmValue value) ? value : Get(key);
        }

        // The chord contexts of a key, in JsmButton order.
        public IReadOnlyList<JsmButton> ChordsOf(string key)
        {
            if (key != null && values.TryGetValue(key, out SortedDictionary<JsmButton, JsmValue> contexts))
            {
                return contexts.Keys.Where(button => button != JsmButton.NONE).ToList();
            }

            return Array.Empty<JsmButton>();
        }

        public bool HasChord(string key, JsmButton chord)
        {
            return TryGetExplicit(key, chord, out _);
        }

        public int Count => values.Values.Sum(contexts => contexts.Count);

        internal void Set(string key, JsmButton chord, JsmValue value)
        {
            if (!values.TryGetValue(key, out SortedDictionary<JsmButton, JsmValue> contexts))
            {
                contexts = new SortedDictionary<JsmButton, JsmValue>();
                values.Add(key, contexts);
            }

            contexts[chord] = value;
        }

        internal bool Remove(string key, JsmButton chord)
        {
            if (values.TryGetValue(key, out SortedDictionary<JsmButton, JsmValue> contexts) && contexts.Remove(chord))
            {
                if (contexts.Count == 0)
                {
                    values.Remove(key);
                }

                return true;
            }

            return false;
        }

        internal void Clear()
        {
            values.Clear();
        }
    }
}

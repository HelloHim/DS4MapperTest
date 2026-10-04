using DS4MapperTest.Jsm.Commands;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace DS4MapperTest.Jsm.Interpretation
{
    // JoyShockMapper's default value of every setting variable, built once per command table from the
    // DefaultText of its commands (parsed with the command's own TryParse). The interpreter starts every
    // run from these, so a script never depends on what an earlier run left behind.
    public sealed class JsmDefaults
    {
        private static readonly ConditionalWeakTable<JsmCommandTable, JsmDefaults> cache =
            new ConditionalWeakTable<JsmCommandTable, JsmDefaults>();

        private readonly Dictionary<string, JsmValue> values = new Dictionary<string, JsmValue>(StringComparer.Ordinal);

        public static JsmDefaults For(JsmCommandTable table)
        {
            return cache.GetValue(table ?? JsmCommandTable.Default, Build);
        }

        public bool TryGet(string key, out JsmValue value)
        {
            if (key != null && values.TryGetValue(key, out value))
            {
                return true;
            }

            value = null;
            return false;
        }

        public IEnumerable<string> Keys => values.Keys;

        private static JsmDefaults Build(JsmCommandTable table)
        {
            JsmDefaults defaults = new JsmDefaults();
            foreach (JsmCommand command in table.All)
            {
                JsmCommandInfo info = command.Info;
                if (info.Kind != JsmCommandKind.Setting || info.DefaultText.Length == 0 || JsmSettingKeys.IsAlias(info.Name))
                {
                    continue;
                }

                if (command.TryParse(info.DefaultText, new JsmParseContext(), out JsmValue value) && value != null)
                {
                    defaults.values[info.Name] = JsmSettingNormaliser.Normalise(info.Name, value);
                }
            }

            // GYRO_ON and GYRO_OFF share a variable. It starts as "no button": GyroSettings() in JoyShockMapper.
            if (table.TryGet("GYRO_OFF", out JsmCommand gyroOff) &&
                gyroOff.TryParse("NONE", new JsmParseContext(), out JsmValue none) && none != null)
            {
                defaults.values[JsmSettingKeys.GyroButton] = none;
            }

            return defaults;
        }
    }

    // Writes equal values in one spelling, so comparing them and printing them is stable.
    internal static class JsmSettingNormaliser
    {
        public static JsmValue Normalise(string key, JsmValue value)
        {
            if (value == null)
            {
                return null;
            }

            if (value.Kind == Parsing.JsmValueKind.Enum && (value.Name == "1" || value.Name == "-1") &&
                (key == "GYRO_AXIS_X" || key == "GYRO_AXIS_Y" || key == "STICK_AXIS_X" || key == "STICK_AXIS_Y"))
            {
                return JsmValue.FromName(Parsing.JsmValueKind.Enum, value.Text, value.Name == "1" ? "STANDARD" : "INVERTED");
            }

            if (value.Kind == Parsing.JsmValueKind.TriggerMode && (value.Name == "PS_L2" || value.Name == "PS_R2"))
            {
                // PS_L2 and PS_R2 are the same enum values as X_LT and X_RT.
                return JsmValue.FromName(Parsing.JsmValueKind.TriggerMode, value.Text, value.Name == "PS_L2" ? "X_LT" : "X_RT");
            }

            return value;
        }
    }
}

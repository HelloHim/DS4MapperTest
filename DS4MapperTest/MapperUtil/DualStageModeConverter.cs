using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using static DS4MapperTest.TriggerActions.TriggerDualStageAction;

namespace DS4MapperTest.MapperUtil
{
    // Saved profiles used the old five mode names. The runtime has only the six
    // current modes; the removed HairTrigger mode loads sensibly as NoSkip.
    public sealed class DualStageModeConverter : StringEnumConverter
    {
        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.String)
            {
                switch ((string)reader.Value)
                {
                    case "Threshold": return DualStageMode.NoSkip;
                    case "ExclusiveButtons": return DualStageMode.NoSkipExclusive;
                    case "HipFire": return DualStageMode.MaySkip;
                    case "HipFireExclusiveButtons": return DualStageMode.MustSkip;
                    case "HairTrigger": return DualStageMode.NoSkip;
                }
            }

            return base.ReadJson(reader, objectType, existingValue, serializer);
        }
    }
    // Keep whole delays in the existing JSON form, while retaining fractional
    // milliseconds when supplied by text or a saved profile.
    public sealed class TriggerSkipDelayConverter : JsonConverter<double>
    {
        public override double ReadJson(JsonReader reader, Type objectType, double existingValue,
            bool hasExistingValue, JsonSerializer serializer)
        {
            return Convert.ToDouble(reader.Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        public override void WriteJson(JsonWriter writer, double value, JsonSerializer serializer)
        {
            if (value >= long.MinValue && value < long.MaxValue && value == Math.Truncate(value))
            {
                writer.WriteValue((long)value);
            }
            else
            {
                writer.WriteValue(value);
            }
        }
    }
}
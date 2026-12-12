using DS4MapperTest;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // Runs one legacy action payload through the app's real persistence path:
    // a one layer legacy profile is populated with ProfileSerializer (the code
    // Mapper.LoadProfileFromJson runs) and serialized back with the same
    // serializer, as a classic editor save does.
    internal static class JsmSerializerRoundTrip
    {
        public static Profile Load(JObject payload)
        {
            ProfileSerializer.EventInputMapper = new SendInputMapping();
            Profile profile = new Profile();
            profile.ActionSets.Clear();
            ProfileSerializer serializer = new ProfileSerializer(profile);
            JObject json = JsmSpikeRig.BuildProfileJson(new[] { ((string)null, payload) });
            JsonConvert.PopulateObject(json.ToString(Formatting.None), serializer);
            serializer.PopulateProfile();
            return profile;
        }

        public static MapAction LoadAction(JObject payload)
        {
            return Load(payload).ActionSets[0].ActionLayers[0].LayerActions.Single();
        }

        // The payload as the real serializer writes it after loading it. The id
        // is the one BuildProfileJson gave it (0); callers compare without ids.
        public static JObject RoundTrip(JObject payload)
        {
            Profile profile = Load(payload);
            JObject saved = JObject.Parse(JsonConvert.SerializeObject(new ProfileSerializer(profile), Formatting.None));
            return (JObject)saved["ActionSets"][0]["ActionLayers"][0]["MappedActions"][0];
        }
    }
}

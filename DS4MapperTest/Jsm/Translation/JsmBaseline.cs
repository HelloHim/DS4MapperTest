using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;

namespace DS4MapperTest.Jsm.Translation
{
    // The starting model of a brand new profile made from JSM text (JSM_PLAN.md 8.8). Step 5b
    // only needs what the button merge writes into: one action set with one layer and no
    // actions or bindings. The virtual controller is off, as JoyShockMapper's default
    // VIRTUAL_CONTROLLER = NONE. Calibration and the gyro baseline come with Step 6.
    public static class JsmBaseline
    {
        public static UniversalProfile CreateProfile(string name)
        {
            UniversalProfile profile = new UniversalProfile
            {
                DisplayName = string.IsNullOrWhiteSpace(name) ? "JSM profile" : name,
                ProfileSettings = new JObject
                {
                    ["OutputGamepadSettings"] = new JObject { ["Enabled"] = false },
                },
            };

            UniversalProfileActionSet set = new UniversalProfileActionSet { Index = 0, Name = "Set 1" };
            set.Layers.Add(new UniversalProfileActionLayer { Index = 0, Name = "Default" });
            profile.ActionSets.Add(set);
            return profile;
        }
    }
}

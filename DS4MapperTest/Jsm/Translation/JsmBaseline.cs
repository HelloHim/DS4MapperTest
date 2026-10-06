using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;

namespace DS4MapperTest.Jsm.Translation
{
    // The starting model of a brand new profile made from JSM text (JSM_PLAN.md 8.8).
    // It starts at JSM's profile-wide defaults. Gyro action defaults are written only
    // when the merge has to create a GyroMouseAction.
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
                    ["CalibRwc"] = 40.0,
                    ["CalibInGameSens"] = 1.0,
                    ["CalibCounts"] = 14400.0,
                    ["CalibMode"] = "RwcMode",
                    ["CalibPreset"] = "Custom",
                },
            };

            UniversalProfileActionSet set = new UniversalProfileActionSet { Index = 0, Name = "Set 1" };
            set.Layers.Add(new UniversalProfileActionLayer { Index = 0, Name = "Default" });
            profile.ActionSets.Add(set);
            return profile;
        }
    }
}

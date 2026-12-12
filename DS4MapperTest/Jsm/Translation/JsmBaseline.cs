using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;

namespace DS4MapperTest.Jsm.Translation
{
    // The starting model of a brand new profile made from JSM text.
    // It starts at JSM's profile-wide defaults. Gyro action defaults are written only
    // when the merge has to create a GyroMouseAction. Stick actions: CreateNewTextProfile.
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
                    // JoyShockMapper's ADAPTIVE_TRIGGER default (a profile of the app's own has them off).
                    ["AdaptiveTrigger"] = "On",
                },
            };

            UniversalProfileActionSet set = new UniversalProfileActionSet { Index = 0, Name = "Set 1" };
            set.Layers.Add(new UniversalProfileActionLayer { Index = 0, Name = "Default" });
            profile.ActionSets.Add(set);
            return profile;
        }

        // A brand new profile made from JSM text: CreateProfile, and both sticks as JoyShockMapper's
        // default NO_MOUSE stick (a directional pad with JoyShockMapper's dead zone and nothing bound).
        // CreateProfile itself stays without stick actions: it is also the merge base the tests use for "a
        // profile with nothing in it".
        public static UniversalProfile CreateNewTextProfile(string name)
        {
            UniversalProfile profile = CreateProfile(name);
            Projection.JsmStickProjection.AddBaselineSticks(profile);
            Projection.JsmTriggerProjection.AddBaselineTriggers(profile);
            return profile;
        }
    }
}

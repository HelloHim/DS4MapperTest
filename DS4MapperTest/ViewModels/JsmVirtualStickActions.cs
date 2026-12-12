using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.StickActions;
using DS4MapperTest.Universal.Mapping;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Text;

namespace DS4MapperTest.ViewModels
{
    // The stick action behind a mouse mode of the motion stick or the touch stick (MOTION_STICK_MODE, TOUCH_STICK_MODE = AIM, FLICK and so
    // on). The mode is a profile setting, the action holds the speed and the other settings; the text merge keeps the two together
    // for a profile written as JoyShockMapper text, and this does the same when the mode is chosen in the editor.
    public static class JsmVirtualStickActions
    {
        public const string MotionBindingId = "MotionStick";
        public const string TouchBindingId = "TouchStick";

        // AimStick -> AIM, FlickOnly -> FLICK_ONLY.
        internal static string TextOf(string modeName)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < modeName.Length; i++)
            {
                if (i > 0 && char.IsUpper(modeName[i])) text.Append('_');
                text.Append(char.ToUpperInvariant(modeName[i]));
            }

            return text.ToString();
        }

        // Makes the base layer's action of the stick the one the mode needs: a new one when the type differs, none when the mode is not a
        // mouse mode. Returns whether the profile changed.
        public static bool Sync(Profile profile, string bindingId, string modeName)
        {
            if (profile == null || profile.ActionSets.Count == 0) return false;
            ActionLayer layer = profile.ActionSets[0].DefaultActionLayer;
            if (layer == null) return false;
            layer.stickActionDict.TryGetValue(bindingId, out StickMapAction existing);
            string mode = TextOf(modeName);
            if (!JsmStickProjection.VirtualMouseModes.Contains(mode))
            {
                if (existing == null || existing is StickNoAction) return false;
                StickNoAction none = new StickNoAction { Id = layer.FindNextAvailableId() };
                Place(layer, bindingId, existing, none);
                return true;
            }

            JObject payload = JsmStickProjection.VirtualBaselinePayload(mode);
            string type = payload["ActionMode"].ToString();
            if (existing != null && existing.ActionTypeName == type)
            {
                // The same type: only the flick sub mode follows the mode.
                if (existing is StickFlickStick flick && payload["Settings"]?["SubMode"] != null)
                {
                    StickActions.FlickStickSubMode subMode = (StickActions.FlickStickSubMode)payload["Settings"]["SubMode"].Value<int>();
                    if (flick.SubMode == subMode) return false;
                    flick.SubMode = subMode;
                    return true;
                }

                return false;
            }

            MapActionSerializer serializer = JsonConvert.DeserializeObject<MapActionSerializer>(payload.ToString());
            serializer.PopulateMap();
            if (!(serializer.MapAction is StickMapAction created)) return false;
            created.Id = layer.FindNextAvailableId();
            Place(layer, bindingId, existing, created);
            return true;
        }

        private static void Place(ActionLayer layer, string bindingId, StickMapAction existing, StickMapAction action)
        {
            action.MappingId = bindingId;
            if (UniversalLegacyBindingMap.CreateStickDefinitions().TryGetValue(bindingId, out StickDefinition definition))
            {
                action.StickDefinition = definition;
            }

            if (existing != null) layer.ReplaceStickAction(existing, action);
            else layer.AddStickAction(action);
        }
    }
}

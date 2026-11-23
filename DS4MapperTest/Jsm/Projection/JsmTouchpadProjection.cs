using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // TOUCHPAD_MODE. PS_TOUCHPAD is the app's Touchpad Passthrough action (TouchPassthruAction) on the primary touchpad
    // (set 0, layer 0), which sends the touch contacts to the virtual controller's touchpad (MapperUtil.VirtualTouchPassthrough).
    // GRID_AND_STICK, JoyShockMapper's default, and MOUSE are a touchpad with no action of the app's own (Touchpad No Action or
    // nothing bound), which the mapper runs as JoyShockMapper does (TouchpadActions.JsmTouchpad); MOUSE is also
    // ProfileSettings.TouchpadMode = "Mouse".
    internal static class JsmTouchpadProjection
    {
        internal const string Command = "TOUCHPAD_MODE";
        internal const string PassthruType = "TouchPassthruAction";
        internal const string NoActionType = "TouchNoAction";
        internal const string PsTouchpad = "PS_TOUCHPAD";
        internal const string Mouse = "MOUSE";
        internal const string ModeKey = "TouchpadMode";

        internal static readonly string[] ImplementedCommands = { Command };

        private const int BaseSet = 0;
        private const int BaseLayer = 0;
        private static readonly UniversalInputId Input = UniversalInputId.PrimaryTouchSurface;

        internal static IEnumerable<JsmProjectionEntry> Entries()
        {
            yield return new JsmProjectionEntry(Command, "Touchpad mode", "set 0, layer 0: " + Input + " action type",
                JsmProjectionSection.Output, new[] { new JsmEntryKey(Command) },
                (model, context) => JsmProjectionRead.From(Read(model)), Region);
        }

        internal static string TypeOf(UniversalProfile model)
        {
            JObject action = Action(model);
            return action == null ? null : ModeOf(action);
        }

        internal static JsmSettingRead Read(UniversalProfile model)
        {
            JObject action = Action(model);
            string type = action == null ? null : ModeOf(action);
            if (type == null || type == NoActionType)
            {
                return MouseOn(model) ? JsmSettingRead.Exact(new JsmSettingLine(Command, Mouse)) : JsmSettingRead.Default;
            }

            if (type == PassthruType)
            {
                return HasName(action)
                    ? JsmSettingRead.UiOnly("the touchpad passthrough has a name, which the text cannot keep", false)
                    : JsmSettingRead.Exact(new JsmSettingLine(Command, PsTouchpad));
            }

            return JsmSettingRead.UiOnly("the touchpad holds a " + type + "; only TOUCHPAD_MODE = PS_TOUCHPAD is supported in the text so far", true);
        }

        private static JToken Region(UniversalProfile model)
        {
            return new JObject { ["Type"] = TypeOf(model) ?? NoActionType, [ModeKey] = model.ProfileSettings?[ModeKey]?.DeepClone() };
        }

        public static void Merge(UniversalProfile model, JsmScriptState state, JsmMergeReport report, List<JsmDiagnostic> diagnostics)
        {
            bool hasLine = state.Origins.TryGetSetting(Command, JsmButton.NONE, out JsmOrigin origin);
            string mode = state.Settings.Get(Command)?.Name ?? "GRID_AND_STICK";
            JsmSettingRead before = Read(model);
            string type = TypeOf(model);

            if (!hasLine)
            {
                // The line is gone: an exact passthrough goes back to JoyShockMapper's default.
                if (before.Kind == JsmReadKind.Exact && (SetType(model, NoActionType) | SetMouse(model, false)))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Reset, Command, Input.ToString(),
                        "its line is gone: back to JoyShockMapper's default (TOUCHPAD_MODE = GRID_AND_STICK); the touchpad passthrough or touchpad mouse is off"));
                }

                return;
            }

            if (mode == PsTouchpad)
            {
                SetMouse(model, false);
                if (type == PassthruType) return;
                if (type != null && type != NoActionType)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.ReplacedUiOnly, "Touchpad", Input.ToString(),
                        "The touchpad is set up as " + type + " with settings JoyShockMapper cannot describe. Changing it to the touchpad passthrough " +
                        "(TOUCHPAD_MODE = PS_TOUCHPAD) replaces those settings.", 0, origin.Line));
                }

                SetType(model, PassthruType);
                report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, Command, Input.ToString(),
                    "the touchpad passes its touch contacts to the virtual controller", 0, origin.Line));
                return;
            }

            if (mode == Mouse)
            {
                if (type != null && type != NoActionType && type != PassthruType)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.ReplacedUiOnly, "Touchpad", Input.ToString(),
                        "The touchpad is set up as " + type + " with settings JoyShockMapper cannot describe. Changing it to JoyShockMapper's " +
                        "touchpad mouse (TOUCHPAD_MODE = MOUSE) replaces those settings.", 0, origin.Line));
                }

                bool changed = SetType(model, NoActionType) | SetMouse(model, true);
                if (changed)
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, Command, Input.ToString(),
                        "MOUSE: the touchpad moves the mouse (TOUCHPAD_SENS)", 0, origin.Line));
                }

                return;
            }

            if (mode == "GRID_AND_STICK")
            {
                bool mouseWasOn = SetMouse(model, false);
                // The default: an exact passthrough is turned off; anything the app set up otherwise stays.
                if (before.Kind == JsmReadKind.Exact && (SetType(model, NoActionType) | mouseWasOn))
                {
                    report.Add(new JsmMergeEntry(JsmMergeEntryKind.Changed, Command, Input.ToString(),
                        "GRID_AND_STICK: the touchpad runs JoyShockMapper's grid and touch stick", 0, origin.Line));
                }
                else if (type != null && type != NoActionType && type != PassthruType)
                {
                    diagnostics.Add(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Inert, origin.Span,
                        Command + " has no effect while the touchpad holds a " + type + ".").WithLine(origin.Line).WithFile(origin.File));
                }

                return;
            }

            report.Add(new JsmMergeEntry(JsmMergeEntryKind.NotMerged, Command, Input.ToString(),
                mode + ": this touchpad mode is not supported in the app yet, so this line has no effect.", 0, origin.Line));
            diagnostics.Add(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.Pending, origin.Span,
                Command + ": This touchpad mode is not supported in the app yet, so this line has no effect.").WithLine(origin.Line).WithFile(origin.File));
        }

        private static bool MouseOn(UniversalProfile model)
        {
            JToken token = model.ProfileSettings?[ModeKey];
            return token != null && token.Type == JTokenType.String && string.Equals(token.Value<string>(), "Mouse", System.StringComparison.OrdinalIgnoreCase);
        }

        // ProfileSettings.TouchpadMode: "Mouse" for MOUSE; GRID_AND_STICK, the default, is not stored. True when it changed.
        private static bool SetMouse(UniversalProfile model, bool on)
        {
            if (MouseOn(model) == on && (on || model.ProfileSettings?[ModeKey] == null)) return false;
            if (on)
            {
                model.ProfileSettings ??= new JObject();
                model.ProfileSettings[ModeKey] = "Mouse";
            }
            else
            {
                model.ProfileSettings.Remove(ModeKey);
            }

            return true;
        }

        // Binds a fresh action of the type (no settings: the passthrough and no-action have none). True when
        // the model changed.
        private static bool SetType(UniversalProfile model, string type)
        {
            UniversalProfileActionLayer layer = BaseLayerOf(model, create: true);
            UniversalProfileBinding binding = Binding(model);
            JObject existing = binding == null ? null : layer.Actions.FirstOrDefault(action => ActionId(action) == binding.Action);
            if (existing != null && ModeOf(existing) == type) return false;
            if (existing == null && binding == null && type == NoActionType) return false;

            bool shared = existing != null && model.Bindings.Any(other => other != binding && other.ActionSet == BaseSet &&
                other.ActionLayer == BaseLayer && other.Action == ActionId(existing));
            if (existing != null && !shared)
            {
                existing["type"] = type;
                existing["payload"] = new JObject { ["Id"] = ActionId(existing), ["ActionMode"] = type };
                return true;
            }

            int id = layer.Actions.Count == 0 ? 0 : layer.Actions.Max(ActionId) + 1;
            layer.Actions.Add(new JObject
            {
                ["id"] = id,
                ["type"] = type,
                ["payload"] = new JObject { ["Id"] = id, ["ActionMode"] = type },
            });
            if (binding != null)
            {
                binding.Action = id;
            }
            else
            {
                model.Bindings.Add(new UniversalProfileBinding
                {
                    ActionSet = BaseSet,
                    ActionLayer = BaseLayer,
                    Input = Input,
                    ValueKind = UniversalInputCatalog.GetMetadata(Input).ValueKind,
                    Action = id,
                    LegacyInput = UniversalLegacyBindingMap.TryGetBinding(Input, out UniversalRuntimeBinding runtime) ? runtime.LegacyBindingId : string.Empty,
                });
            }

            return true;
        }

        private static JObject Action(UniversalProfile model)
        {
            UniversalProfileActionLayer layer = BaseLayerOf(model, create: false);
            UniversalProfileBinding binding = Binding(model);
            return layer == null || binding == null ? null : layer.Actions.FirstOrDefault(action => ActionId(action) == binding.Action);
        }

        private static UniversalProfileBinding Binding(UniversalProfile model)
        {
            return model?.Bindings?.FirstOrDefault(binding => binding.ActionSet == BaseSet && binding.ActionLayer == BaseLayer && binding.Input == Input);
        }

        private static UniversalProfileActionLayer BaseLayerOf(UniversalProfile model, bool create)
        {
            if (model == null) return null;
            UniversalProfileActionSet set = model.ActionSets.FirstOrDefault(item => item.Index == BaseSet);
            if (set == null)
            {
                if (!create) return null;
                set = new UniversalProfileActionSet { Index = BaseSet, Name = "Set 1" };
                model.ActionSets.Insert(0, set);
            }

            UniversalProfileActionLayer layer = set.Layers.FirstOrDefault(item => item.Index == BaseLayer);
            if (layer == null)
            {
                if (!create) return null;
                layer = new UniversalProfileActionLayer { Index = BaseLayer, Name = "Default" };
                set.Layers.Insert(0, layer);
            }

            return layer;
        }

        private static bool HasName(JObject action)
        {
            string name = (action["payload"] as JObject)?["Name"]?.ToString();
            return !string.IsNullOrEmpty(name);
        }

        private static int ActionId(JObject action) => (action["id"] ?? action["Id"])?.Value<int?>() ?? -1;

        private static string ModeOf(JObject action) =>
            (action["payload"] as JObject)?["ActionMode"]?.ToString() ?? action["type"]?.ToString() ?? string.Empty;
    }
}

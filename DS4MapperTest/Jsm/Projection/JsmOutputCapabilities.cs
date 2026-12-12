using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Projection
{
    // What the profile's virtual controller can receive, checked against the lines that send to it (JSM0414).
    // The bindings are logical (X_B is the east face button on every controller type, Circle on a DualShock 4 or
    // DualSense Edge, A on a Switch Pro Controller 2), so only outputs a controller type has no control for at
    // all are reported: the touchpad (touch contacts and the touchpad click) on Xbox 360 and Switch Pro
    // Controller 2, and the motion sensors on Xbox 360. The type checked is the one the profile outputs as after
    // the merge, which can be one chosen in the UI over the text's VIRTUAL_CONTROLLER (JSM0413).
    internal static class JsmOutputCapabilities
    {
        internal static bool HasTouchpad(string type) => type == "DualShock4" || type == "DualSense" || type == "DualSenseEdge";
        internal static bool HasMotion(string type) => type == "DualShock4" || type == "DualSense" || type == "DualSenseEdge" || type == "SwitchPro2";

        // The output type when the output is on, else null.
        internal static string OutputType(UniversalProfile model)
        {
            if (!(model?.ProfileSettings?["OutputGamepadSettings"] is JObject output)) return null;
            if (output["Enabled"]?.Type == JTokenType.Boolean && !output.Value<bool>("Enabled")) return null;
            return output["OutputGamepad"]?.Type == JTokenType.String ? output.Value<string>("OutputGamepad") : "Xbox360";
        }

        public static void Report(UniversalProfile model, JsmScriptState state, List<JsmDiagnostic> diagnostics)
        {
            string type = OutputType(model);
            if (type == null) return;
            string title = JsmProfileSettingsProjection.OutputTypeTitle(type);

            if (!HasTouchpad(type) && state.Origins.TryGetSetting(JsmTouchpadProjection.Command, JsmButton.NONE, out JsmOrigin touch) &&
                state.Settings.Get(JsmTouchpadProjection.Command)?.Name == JsmTouchpadProjection.PsTouchpad)
            {
                Add(diagnostics, touch, "The virtual " + title + " has no touchpad, so the touch contacts reach nothing. " +
                    "A DualShock 4 or DualSense Edge virtual controller has one.");
            }

            if (!HasMotion(type) && state.Origins.TryGetSetting("GYRO_OUTPUT", JsmButton.NONE, out JsmOrigin motion) &&
                state.Settings.Get("GYRO_OUTPUT")?.Name == "PS_MOTION")
            {
                Add(diagnostics, motion, "The virtual " + title + " has no motion sensors, so the passed-through motion reaches nothing.");
            }

            if (!HasTouchpad(type))
            {
                foreach (KeyValuePair<JsmButton, JsmButtonBindings> pair in state.Buttons.OrderBy(pair => pair.Key))
                {
                    if (Uses(pair.Value.Base, "PS_PAD_CLICK") && state.Origins.TryGetButton(pair.Key, JsmChordKind.None, JsmButton.NONE, out JsmOrigin origin))
                    {
                        Add(diagnostics, origin, "The virtual " + title + " has no touchpad, so PS_PAD_CLICK presses nothing.");
                    }
                }
            }
        }

        private static bool Uses(JsmBindingValue value, string key)
        {
            return value != null && value.Items.Any(item => string.Equals(item.Key, key, StringComparison.Ordinal));
        }

        private static void Add(List<JsmDiagnostic> diagnostics, JsmOrigin origin, string message)
        {
            diagnostics.Add(JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.OutputCapability, origin.Span, message)
                .WithLine(origin.Line).WithFile(origin.File));
        }
    }
}

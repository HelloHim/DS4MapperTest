using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // Shared by the Step 7 tests: the round trip check (JSM_PLAN.md 12.4, "Generation") and the
    // seeded random profiles it runs over.
    internal static class JsmExportTestKit
    {
        public const int GeneratedSeed = 20261007;

        // What checking one generated text found; Problem is null when it round trips.
        public sealed class RoundTrip
        {
            public string Text { get; set; }
            public JsmGenerationReport Report { get; set; }
            public UniversalProfile Merged { get; set; }
            public string Problem { get; set; }
        }

        // Generates, then checks independently of the self check: the report succeeded and demoted
        // nothing; the text parses and runs with no Error or Warning diagnostic and no Error line;
        // merging it back onto the same profile gives an equivalent model.
        public static RoundTrip Check(UniversalProfile profile)
        {
            string before = JsmMergeTestKit.Json(profile).ToString(Newtonsoft.Json.Formatting.None);
            (string text, JsmGenerationReport report) = JsmExporter.Generate(profile);
            RoundTrip result = new RoundTrip { Text = text, Report = report };
            if (JsmMergeTestKit.Json(profile).ToString(Newtonsoft.Json.Formatting.None) != before)
            {
                result.Problem = "generation changed the profile";
                return result;
            }

            if (!report.Succeeded)
            {
                result.Problem = "generation failed: " + string.Join("; ", report.Failures.Select(failure => failure.Message));
                return result;
            }

            if (report.Demoted.Count > 0)
            {
                result.Problem = "the self check demoted: " + string.Join("; ", report.Demoted);
                return result;
            }

            JsmDocument document = JsmDocument.Parse(text, JsmCommandTable.Default);
            JsmInterpretResult run = JsmInterpreter.Run(document, null, null);
            List<string> flagged = document.Lines.SelectMany(line => line.Diagnostics).Concat(run.Diagnostics)
                .Where(diagnostic => diagnostic.Severity == JsmSeverity.Error || diagnostic.Severity == JsmSeverity.Warning)
                .Select(diagnostic => diagnostic.Code + " line " + diagnostic.Line + " " + diagnostic.Message)
                .ToList();
            if (run.HasErrors || flagged.Count > 0)
            {
                result.Problem = "the text is flagged: " + string.Join("; ", flagged);
                return result;
            }

            // Generated text has no chord lines yet (Step 11b): the profile's chord layers are kept, as the

            // generator's own self check does; for a profile without chord layers this is the plain merge.

            JsmMergeResult merged = JsmMergeCompiler.Merge(profile, run.State, keepModelChords: true);
            if (!merged.Succeeded)
            {
                result.Problem = "the text does not merge: " + string.Join("; ", merged.Diagnostics.Select(d => d.Message));
                return result;
            }

            result.Merged = merged.Model;
            JObject after = JsmMergeTestKit.Json(merged.Model);
            JObject original = JsmMergeTestKit.Json(profile);
            string loss = JsmModelEquivalence.FirstLoss(after, original);
            string difference = JsmModelEquivalence.FirstDifference(after, original);
            if (loss != null || difference != null)
            {
                result.Problem = "merging the text back changes the profile: FirstLoss " + (loss ?? "none") +
                    ", FirstDifference " + (difference ?? "none");
            }

            return result;
        }

        // ---- editing the base layer ----------------------------------------------------------------

        public static UniversalProfileActionLayer BaseLayer(UniversalProfile profile)
        {
            UniversalProfileActionSet set = profile.ActionSets.FirstOrDefault(found => found.Index == 0);
            if (set == null)
            {
                set = new UniversalProfileActionSet { Index = 0, Name = "Set 1" };
                profile.ActionSets.Insert(0, set);
            }

            UniversalProfileActionLayer layer = set.Layers.FirstOrDefault(found => found.Index == 0);
            if (layer == null)
            {
                layer = new UniversalProfileActionLayer { Index = 0, Name = "Default" };
                set.Layers.Insert(0, layer);
            }

            return layer;
        }

        // Binds 'payload' to 'input' in the base layer: the input's own action is replaced in place,
        // otherwise a new action is added. An action shared with another input is never edited.
        public static void SetPayload(UniversalProfile profile, UniversalInputId input, JObject payload)
        {
            UniversalProfileActionLayer layer = BaseLayer(profile);
            UniversalProfileBinding binding = profile.Bindings.FirstOrDefault(b => b.ActionSet == 0 && b.ActionLayer == 0 && b.Input == input);
            string mode = payload["ActionMode"]?.ToString() ?? "ButtonAction";
            bool shared = binding != null && profile.Bindings.Any(b => b.ActionSet == 0 && b.ActionLayer == 0 && b.Input != input && b.Action == binding.Action);
            JObject action = binding == null || shared ? null : layer.Actions.FirstOrDefault(a => (int?)a["id"] == binding.Action);
            if (action != null)
            {
                payload["Id"] = binding.Action;
                action["type"] = mode;
                action["payload"] = payload;
                return;
            }

            int id = layer.Actions.Count == 0 ? 0 : layer.Actions.Max(a => (int?)a["id"] ?? 0) + 1;
            payload["Id"] = id;
            layer.Actions.Add(new JObject { ["id"] = id, ["type"] = mode, ["payload"] = payload });
            if (binding != null)
            {
                binding.Action = id;
                return;
            }

            profile.Bindings.Add(new UniversalProfileBinding
            {
                ActionSet = 0,
                ActionLayer = 0,
                Input = input,
                ValueKind = UniversalInputCatalog.GetMetadata(input).ValueKind,
                Action = id,
                LegacyInput = DS4MapperTest.Universal.Mapping.UniversalLegacyBindingMap.TryGetBinding(input, out var runtime) ? runtime.LegacyBindingId : string.Empty,
            });
        }

        // ---- seeded random profiles -----------------------------------------------------------------

        private static T Pick<T>(Random random, params T[] items) => items[random.Next(items.Length)];

        // Numbers the generator meets: exact JSM numbers and ones that are not (more precision than a
        // float, above the app's limit, negative).
        private static readonly double[] sensitivities = { 0.0, 0.5, 1.0, 1.3, 2.0, 4.0, 0.6, 16.0, 45.4545, 99.9, 100.0, 1e-7, 0.123456789012, 150.0, -1.0 };
        private static readonly double[] thresholds = { 0.0, 0.0, 5.0, 10.0, 50.0, 0.1, 33.33333333333 };
        private static readonly string[] curves = { "None", "None", "Linear", "Linear", "Cubic", "Quadratic", "Power", "Natural" };
        private static readonly string[] spaces = { "LocalSpace", "LocalSpace", "PlayerTurn", "PlayerLean", "WorldTurn", "WorldLean" };
        private static readonly string[] sources = { "Yaw", "Pitch", "Roll", "None", "YawPlusRoll" };
        private static readonly JToken[] triggers =
        {
            "AlwaysOn", "AlwaysOn", "Empty", "BtnSouth", "AxisRTrigger", "BtnLShoulder", "BtnThumbR", "BtnCapture", "RTFullPull",
            "X360_A", "BtnLSideL", new JArray(), new JArray("BtnSouth"), new JArray("BtnSouth", "BtnEast"),
        };

        // A GyroMouseAction the way the app saves one: the four axis keys always, the rest only
        // sometimes (the serializer leaves out what was never changed), owned values both exact and
        // not, and UI only settings at random.
        public static JObject GyroPayload(Random random)
        {
            JObject settings = new JObject();
            void Maybe(string key, JToken value)
            {
                if (random.Next(3) != 0) settings[key] = value;
            }

            settings["Sensitivity"] = Pick(random, sensitivities);
            settings["VerticalSensitivity"] = Pick(random, sensitivities);
            Maybe("AccelCurve", Pick(random, curves));
            double min = Pick(random, sensitivities);
            Maybe("MinAccelXSens", min);
            Maybe("MinAccelYSens", random.Next(2) == 0 ? min : Pick(random, sensitivities));
            Maybe("MaxAccelXSens", Pick(random, sensitivities));
            Maybe("MaxAccelYSens", Pick(random, sensitivities));
            double low = Pick(random, thresholds);
            Maybe("MinGyroThreshold", low);
            Maybe("MaxGyroThreshold", low + Pick(random, thresholds));
            Maybe("GyroSpace", Pick(random, spaces));
            if (random.Next(8) == 0)
            {
                // Saved before the axis sources existed.
                Maybe("UseForXAxis", Pick(random, "Yaw", "Roll"));
                Maybe("InvertX", random.Next(3) == 0);
                Maybe("InvertY", random.Next(3) == 0);
            }
            else
            {
                settings["HorizontalControl"] = random.Next(3) == 0 ? Pick(random, sources) : "Yaw";
                settings["VerticalControl"] = random.Next(3) == 0 ? Pick(random, sources) : "Pitch";
                bool invertX = random.Next(4) == 0;
                bool invertY = random.Next(4) == 0;
                settings["HorizontalInvert"] = invertX;
                settings["VerticalInvert"] = invertY;
                Maybe("GyroSpaceInvertX", random.Next(5) == 0 ? !invertX : invertX);
                Maybe("GyroSpaceInvertY", random.Next(5) == 0 ? !invertY : invertY);
            }

            settings["TriggerButtons"] = Pick(random, triggers).DeepClone();
            settings["TriggerActivates"] = random.Next(4) != 0;
            settings["EvalCond"] = random.Next(5) == 0 ? "And" : "Or";
            Maybe("Toggle", random.Next(5) == 0);
            Maybe("ActivationHoldMs", random.Next(5) == 0 ? 120 : 0);

            // UI only settings (residue).
            Maybe("DeadZone", Pick(random, 0.0, 0.2, 0.5));
            Maybe("VerticalDeadZone", Pick(random, 0.0, 0.1));
            Maybe("JitterCompensation", random.Next(2) == 0);
            Maybe("SmoothingEnabled", random.Next(3) == 0);
            Maybe("MinThreshold", Pick(random, 1.0, 0.0, 0.5));
            Maybe("GyroAngleSnapDegrees", Pick(random, 0.0, 5.0));
            Maybe("GyroSmoothAngleSnap", random.Next(4) == 0);
            Maybe("MultiplierCompensation", random.Next(4) == 0);
            Maybe("AccelerationMultiplier", Pick(random, 1.0, 1.5));
            Maybe("VerticalAccelerationScaleMode", random.Next(2) == 0);
            Maybe("InvertGyroEnabled", random.Next(5) == 0);
            Maybe("TriggerSensitivityModifierEnabled", random.Next(5) == 0);
            Maybe("ButtonSensitivityOverrideEnabled", random.Next(5) == 0);
            Maybe("UseMouseOffset", random.Next(4) == 0);
            return new JObject { ["Id"] = 0, ["ActionMode"] = "GyroMouseAction", ["Name"] = "Gyro", ["Settings"] = settings };
        }

        private static readonly double[] calibrations = { 40.0, 14.2857, 45.4545, 5.3333, 151.5152, 0.1, 123.456789012 };
        private static readonly double[] inGameSensitivities = { 1.0, 1.0, 0.5, 2.0, 0.54, 0.333333333333 };

        // A profile with random content in everything the generator reads: a template (or the JSM
        // baseline) with a random script merged in, residue-heavy button payloads from the slot
        // generator, a random GyroMouseAction, calibration, virtual controller and light bar.
        public static UniversalProfile RandomProfile(Random random, IReadOnlyList<(string Name, UniversalProfile Profile)> templates,
            IReadOnlyList<JsmSlotCorpus.Slot> slots)
        {
            int pick = random.Next(templates.Count + 1);
            UniversalProfile profile = pick == templates.Count ? JsmMergeTestKit.Baseline() : templates[pick].Profile.Clone();
            profile.DisplayName = "random #" + random.Next(1000);

            if (random.Next(2) == 0)
            {
                JsmMergeResult merged = JsmMergeCompiler.Merge(profile, JsmMergeTestKit.State(JsmMergeFuzzTests.Script(random)));
                if (merged.Succeeded) profile = merged.Model;
            }

            List<JsmButtonTarget> buttons = JsmButtonMap.Targets.Where(target => target.Kind == JsmSlotKind.Button && target.Inputs.Count == 1).ToList();
            int residue = random.Next(6);
            for (int i = 0; i < residue; i++)
            {
                JObject payload = (JObject)Pick(random, slots.Where(slot => slot.IsPayload && (string)slot.Json["ActionMode"] != "TriggerButtonAction").ToArray()).Json.DeepClone();
                SetPayload(profile, Pick(random, buttons.ToArray()).Inputs[0], payload);
            }

            if (random.Next(10) < 6)
            {
                SetPayload(profile, UniversalInputId.Gyroscope, GyroPayload(random));
            }

            JObject settings = profile.ProfileSettings ?? (profile.ProfileSettings = new JObject());
            if (random.Next(2) == 0)
            {
                double rwc = Pick(random, calibrations);
                double inGameSens = Pick(random, inGameSensitivities);
                settings["CalibRwc"] = rwc;
                settings["CalibInGameSens"] = inGameSens;
                settings["CalibCounts"] = random.Next(5) == 0 ? 30303.0303 : rwc * 360.0 / inGameSens;
                switch (random.Next(3))
                {
                    case 0: settings.Remove("CalibMode"); break;
                    case 1: settings["CalibMode"] = "RwcMode"; break;
                    default: settings["CalibMode"] = "CountsMode"; break;
                }

                settings["CalibPreset"] = Pick(random, "Custom", "VALORANT", "Apex / CS2 / Doom", "COD / OW2", "Destiny 2");
            }

            switch (random.Next(6))
            {
                case 0: settings.Remove("OutputGamepadSettings"); break;
                case 1: settings["OutputGamepadSettings"] = new JObject { ["Enabled"] = false }; break;
                case 2: settings["OutputGamepadSettings"] = new JObject { ["Enabled"] = true, ["OutputGamepad"] = "Xbox360", ["ForceFeedbackEnabled"] = true }; break;
                case 3: settings["OutputGamepadSettings"] = new JObject { ["Enabled"] = true, ["OutputGamepad"] = "DualShock4" }; break;
                case 4: settings["OutputGamepadSettings"] = new JObject { ["Enabled"] = true, ["OutputGamepad"] = "DualSense" }; break;
                default: break;
            }

            switch (random.Next(5))
            {
                case 0: settings.Remove("LightbarSettings"); break;
                case 1: settings["LightbarSettings"] = new JObject { ["Mode"] = "SolidColor", ["SolidColor"] = new JObject { ["red"] = random.Next(256), ["green"] = random.Next(256), ["blue"] = random.Next(256) } }; break;
                case 2: settings["LightbarSettings"] = new JObject { ["Mode"] = "SolidColor", ["SolidColor"] = new JObject { ["red"] = 255, ["green"] = 255, ["blue"] = 255 } }; break;
                case 3: settings["LightbarSettings"] = new JObject { ["Mode"] = "Rainbow", ["RainbowSecondsCycle"] = 5 }; break;
                default: break;
            }

            return profile;
        }
    }
}

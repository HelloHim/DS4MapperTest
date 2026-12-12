using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmTriggerProjectionLawTests
    {
        public TestContext TestContext { get; set; }
        private const int Seed = 20261025;
        private static readonly double[] Thresholds = { 0, 0.01, 0.02, 0.1, 0.25, 0.5, 1, 0.123456789 };
        private static readonly double[] Delays = { 0, 50, 150, 225.5, 300, 0.123456789 };

        private static void Check(UniversalProfile model, string label)
        {
            string unchanged = JsmMergeTestKit.Json(model).ToString();
            JsmExportTestKit.RoundTrip trip = JsmExportTestKit.Check(model);
            Assert.IsNull(trip.Problem, label + ": " + trip.Problem + "\n" + trip.Text);
            Assert.AreEqual(unchanged, JsmMergeTestKit.Json(model).ToString(), "read mutated " + label);
            var run = JsmInterpreter.Run(JsmDocument.Parse(trip.Text, JsmCommandTable.Default), null, null);
            Assert.AreEqual(0, run.Diagnostics.Count, label + ": " + string.Join("; ", run.Diagnostics.Select(d => d.Message)));
            JsmMergeResult second = JsmMergeCompiler.Merge(trip.Merged, run.State);
            Assert.IsTrue(second.Succeeded, label);
            Assert.IsNull(JsmModelEquivalence.FirstDifference(JsmMergeTestKit.Json(trip.Merged), JsmMergeTestKit.Json(second.Model)), "idempotence " + label);
            Assert.IsTrue(UniversalProfileValidator.Validate(second.Model).IsValid, label);
        }

        [TestMethod]
        public void AllTemplateTriggerActions_ReadWriteWithoutChangingAnyResidue()
        {
            int count = 0;
            foreach (string file in TemplateProfileRoundTripTests.TemplateFiles())
            {
                JObject template = JObject.Parse(File.ReadAllText(file));
                foreach (JObject payload in template.SelectTokens("ActionSets[*].ActionLayers[*].MappedActions[*]").OfType<JObject>()
                    .Where(action => ((string)action["ActionMode"] ?? string.Empty).StartsWith("Trigger")))
                {
                    UniversalProfile model = JsmTriggerProjectionTests.With();
                    model.ProfileSettings["OutputGamepadSettings"] = new JObject { ["Enabled"] = true, ["OutputGamepad"] = "Xbox360" };
                    JsmTriggerProjection.SetAction(model, JsmTrigger.Left, (JObject)payload.DeepClone());
                    Check(model, Path.GetRelativePath(JsmSlotCorpus.TemplateFolder, file) + " action " + payload["Id"]);
                    count++;
                }
            }
            Assert.AreEqual(61, count);
            TestContext.WriteLine("All 61 trigger actions in the 34 templates checked; no template action skipped.");
        }

        [TestMethod]
        public void FiveThousandSeededTriggerPayloads_RoundTrip_KeepResidue_AndAreIdempotent()
        {
            Random random = new Random(Seed);
            for (int index = 0; index < 5000; index++)
            {
                UniversalProfile model = RandomModel(random, index);
                Check(model, "seed " + Seed + " case " + index);
            }
            TestContext.WriteLine("5,000 trigger profiles: generation/read-back, unchanged residue, idempotence and validation passed. Seed " + Seed + ".");
        }

        private static UniversalProfile RandomModel(Random random, int index)
        {
            string left = JsmTriggerProjection.Modes[random.Next(JsmTriggerProjection.Modes.Length)];
            string right = JsmTriggerProjection.Modes[random.Next(JsmTriggerProjection.Modes.Length)];
            UniversalProfile model = JsmTriggerProjectionTests.With(left, right);
            foreach (JsmTrigger side in JsmTriggerProjection.Triggers)
            {
                JObject payload = JsmTriggerProjectionTests.Payload(model, side);
                JObject settings = (JObject)payload["Settings"];
                string mode = side == JsmTrigger.Left ? left : right;
                payload["Name"] = "trigger " + index + " " + side;
                if (JsmTriggerProjection.Uses(mode, "TRIGGER_THRESHOLD"))
                {
                    settings["DeadZone"] = Thresholds[random.Next(Thresholds.Length)];
                    settings["HairTrigger"] = random.Next(4) == 0;
                }
                if (JsmTriggerProjection.HasFull(mode))
                {
                    settings["HipFireDelay"] = Delays[random.Next(Delays.Length)];
                    if (random.Next(8) == 0) settings["ForceHipFireDelay"] = true;
                    if (random.Next(8) == 0) settings["MaxZone"] = 0.8;
                    if (random.Next(8) == 0) settings["SoftPullHapticsIntensity"] = "Light";
                }
                if (mode.StartsWith("X_") && random.Next(4) == 0) settings["AntiDeadZone"] = 0.2;
                if (random.Next(16) == 0)
                {
                    payload["ActionMode"] = "TriggerMouseAction";
                    settings.RemoveAll();
                    settings["MouseSpeed"] = 42;
                    JsmTriggerProjection.Action(model, side)["type"] = "TriggerMouseAction";
                }
                if (random.Next(20) == 0) settings["ExtraSetting"] = index;
                if (random.Next(10) == 0 && payload["ActionMode"]?.ToString() == "TriggerButtonAction")
                {
                    payload["Functions"] = JArray.Parse("[{\"Type\":\"NormalPress\",\"Settings\":{\"FireDelayMs\":73,\"Interruptable\":false},\"OutputActions\":[{\"Type\":\"Keyboard\",\"Code\":\"A\"}]}]");
                }
            }
            UniversalProfileActionLayer residue = new UniversalProfileActionLayer { Index = 1, Name = "untouched " + index };
            residue.Actions.Add(new JObject { ["id"] = 0, ["type"] = "TriggerNoAction", ["payload"] = new JObject { ["Id"] = 0, ["ActionMode"] = "TriggerNoAction", ["Name"] = "other layer" } });
            model.ActionSets[0].Layers.Add(residue);
            return model;
        }

        [TestMethod]
        public void TwoThousandSeededScriptsAndProfiles_NeverThrow_AndAlwaysValidate()
        {
            Random random = new Random(Seed + 1);
            string[] numbers = { "0", "0.01", "0.02", "0.1", "0.5", "-1", "-7", "1.5", "150", "225.5", "1e39", "nope" };
            string[] commands = { "ZL_MODE", "ZR_MODE", "TRIGGER_THRESHOLD", "TRIGGER_SKIP_DELAY", "ZL", "ZR", "ZLF", "ZRF" };
            for (int index = 0; index < 2000; index++)
            {
                UniversalProfile model = RandomModel(random, index);
                List<string> lines = new List<string> { "VIRTUAL_CONTROLLER = XBOX" };
                for (int line = 0; line < random.Next(1, 20); line++)
                {
                    string command = commands[random.Next(commands.Length)];
                    string value = command.EndsWith("MODE") ? JsmTriggerProjection.Modes[random.Next(JsmTriggerProjection.Modes.Length)] :
                        command.StartsWith("TRIGGER_") ? numbers[random.Next(numbers.Length)] : random.Next(2) == 0 ? "A" : "B C";
                    lines.Add((random.Next(10) == 0 ? "L," : "") + command + " = " + value);
                }
                var run = JsmInterpreter.Run(JsmDocument.Parse(string.Join("\n", lines), JsmCommandTable.Default), null, null);
                JsmMergeResult result = JsmMergeCompiler.Merge(model, run.State);
                Assert.IsTrue(result.Succeeded, "seed " + (Seed + 1) + " case " + index + ": " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
                Assert.IsTrue(UniversalProfileValidator.Validate(result.Model).IsValid, "case " + index);
            }
            TestContext.WriteLine("2,000 trigger scripts/profiles merged without exceptions and validated. Seed " + (Seed + 1) + ".");
        }
    }
}
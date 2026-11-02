using DS4MapperTest;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System.Globalization;
using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    internal static class JsmMergeTestKit
    {
        public static JsmScriptState State(string text, JsmInMemoryIncludeResolver resolver = null)
        {
            return JsmInterpreter.Run(JsmDocument.Parse(text, JsmCommandTable.Default), resolver, null).State;
        }

        public static JsmMergeResult Merge(UniversalProfile model, string text)
        {
            JsmMergeResult result = JsmMergeCompiler.Merge(model, State(text));
            Assert.IsTrue(result.Succeeded, string.Join("; ", result.Diagnostics.Select(d => d.Code + " " + d.Message)));
            return result;
        }

        public static UniversalProfile Baseline() => JsmBaseline.CreateProfile("test");

        // ---- gyro through the real UniversalMapper ----------------------------------------------

        // An output handler that adds up the relative mouse counts it is sent.
        internal sealed class CountingOutput : VirtualKBMBase
        {
            public int X { get; private set; }
            public int Y { get; private set; }
            public override bool Connect() => true;
            public override bool Disconnect() => true;
            public override void MoveRelativeMouse(int x, int y) { X += x; Y += y; }
            public override void MoveAbsoluteMouse(double x, double y) { }
            public override void PerformMouseWheelEvent(int vertical, int horizontal) { }
            public override void PerformMouseButtonEvent(uint mouseButton) { }
            public override void PerformMouseButtonPress(uint mouseButton) { }
            public override void PerformMouseButtonRelease(uint mouseButton) { }
            public override void PerformKeyPress(uint key) { }
            public override void PerformKeyPressAlt(uint key) { }
            public override void PerformKeyRelease(uint key) { }
            public override void PerformKeyReleaseAlt(uint key) { }
            public override string GetDisplayName() => "counting";
            public override string GetIdentifier() => "counting";
            public override string GetFullDisplayName() => "counting";
        }

        // The mapper's GyroCalibration starts a 5 second wall-clock calibration window when it is
        // built, and every gyro sample inside it is averaged into the offset; a test streaming
        // motion straight away would calibrate its own motion away. This ends that window with no
        // samples, so the offset is zero, as for a pad that was held still while it connected.
        public static void EndStartupGyroCalibration(DS4MapperTest.Universal.Mapping.UniversalMapper mapper)
        {
            DS4MapperTest.Common.GyroCalibration calibration = (DS4MapperTest.Common.GyroCalibration)typeof(DS4MapperTest.Universal.Mapping.UniversalMapper)
                .GetField("gyroCalibration", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(mapper);
            calibration.ResetContinuousCalibration();
            calibration.PauseContinuousCalibration();
        }

        public static JObject Json(UniversalProfile profile)
        {
            return JObject.Parse(UniversalProfileSerializer.Serialize(profile));
        }

        // The base layer action an input is bound to, by its payload.
        public static JObject PayloadOf(UniversalProfile profile, DS4MapperTest.Universal.UniversalInputId input)
        {
            UniversalProfileBinding binding = profile.Bindings.SingleOrDefault(b => b.ActionSet == 0 && b.ActionLayer == 0 && b.Input == input);
            if (binding == null) return null;
            return (JObject)profile.ActionSets.Single(s => s.Index == 0).Layers.Single(l => l.Index == 0).Actions
                .Single(a => (int)a["id"] == binding.Action)["payload"];
        }

        public static JArray FuncsOf(UniversalProfile profile, DS4MapperTest.Universal.UniversalInputId input)
        {
            return PayloadOf(profile, input)?["Functions"] as JArray;
        }

        // ---- the shipped templates as UniversalProfiles ---------------------------------------

        private static readonly Dictionary<string, InputDeviceType> Families = new Dictionary<string, InputDeviceType>(StringComparer.Ordinal)
        {
            ["DualSense"] = InputDeviceType.DualSense,
            ["DualShock4"] = InputDeviceType.DS4,
            ["EightBitDoUlt2Wireless"] = InputDeviceType.EightBitDoUltimate2Wireless,
            ["JoyCon"] = InputDeviceType.JoyCon,
            ["SteamController"] = InputDeviceType.SteamController,
            ["SteamControllerTriton"] = InputDeviceType.SteamControllerTriton,
            ["SwitchPro"] = InputDeviceType.SwitchPro,
        };

        private static List<(string Name, UniversalProfile Profile)> templates;
        private static readonly List<string> notMigrated = new List<string>();

        // Templates the app's legacy migration rejects, with its reasons.
        public static IReadOnlyList<string> NotMigrated
        {
            get
            {
                Templates().ToList();
                return notMigrated;
            }
        }

        // Every template migrated the way the app migrates legacy profiles (a preview: nothing
        // is written). Clones are returned, so a test cannot disturb another.
        public static IEnumerable<(string Name, UniversalProfile Profile)> Templates()
        {
            if (templates == null)
            {
                List<(string, UniversalProfile)> list = new List<(string, UniversalProfile)>();
                string scratch = Path.Combine(Path.GetTempPath(), "jsm-templates-" + Guid.NewGuid().ToString("N"));
                LegacyProfileMigrator migrator = new LegacyProfileMigrator(new UniversalProfileStore(scratch));
                foreach (string file in Directory.GetFiles(JsmSlotCorpus.TemplateFolder, "*.json", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
                {
                    string relative = Path.GetRelativePath(JsmSlotCorpus.TemplateFolder, file).Replace('\\', '/');
                    InputDeviceType family = Families[relative.Substring(0, relative.IndexOf('/'))];
                    ProfileMigrationReport report = migrator.Preview(new LegacyProfileMigrationSource(family, relative, File.ReadAllText(file)));
                    if (report.Profile == null)
                    {
                        // The app itself cannot migrate this template (see NotMigrated).
                        notMigrated.Add(relative + ": " + report.Status + " " + string.Join("; ", report.Issues.Select(issue => issue.Location + " " + issue.Message)));
                        continue;
                    }

                    list.Add((relative, report.Profile));
                }

                templates = list;
            }

            return templates.Select(item => (item.Name, item.Profile.Clone()));
        }

        // The lines of every profile setting and gyro projection that reads Exact, as the generator
        // writes them. Since 8.6(c) a projection that reads Exact and has no line is reset, so a
        // script that must change nothing says these too.
        public static string ExactSettingLines(UniversalProfile profile, bool includeVirtualController = true)
        {
            StringBuilder text = new StringBuilder();
            IEnumerable<JsmSettingRead> reads = JsmProfileSettingsProjection.Read(profile)
                .Where(read => includeVirtualController || read.Projection != JsmProfileSettingsProjection.VirtualControllerProjection)
                .Select(read => read.Read)
                .Concat(JsmGyroProjection.Read(profile).Reads.Select(read => read.Read));
            foreach (JsmSettingRead read in reads.Where(read => read.Kind == JsmReadKind.Exact))
            {
                foreach (JsmSettingLine line in read.Lines)
                {
                    text.Append(line.Command).Append(" = ").Append(line.Value).Append('\n');
                }
            }

            // The sticks the text can describe say their modes and settings, as the generator writes them.
            foreach (JsmProjectionEntry entry in JsmProjectionRegistry.Default.Entries.Where(entry => entry.Section == JsmProjectionSection.Sticks || entry.Section == JsmProjectionSection.Triggers ||
                entry.Name == JsmTouchpadProjection.Command))
            {
                JsmProjectionRead read = JsmProjectionRegistry.SafeRead(entry, profile, new JsmProjectionContext(profile));
                if (read.Kind != JsmReadKind.Exact) continue;
                foreach (JsmSettingLine line in read.Lines)
                {
                    text.Append(line.Command).Append(" = ").Append(line.Value).Append('\n');
                }
            }

            return text.ToString();
        }

        // A JSM script that says what the model's buttons say: the timing consensus, then one
        // line per button that reads Exact ("N = ..." and "N,N = ..."). Default and UiOnly
        // buttons get no line.
        public static string ScriptFromModel(UniversalProfile profile, out int exact, out int uiOnly, out int defaults)
        {
            JsmTimingSettings timing = JsmMergeCompiler.Consensus(profile);
            StringBuilder text = new StringBuilder();

            JObject output = profile.ProfileSettings["OutputGamepadSettings"] as JObject;
            if (output != null && (output.Value<bool?>("Enabled") ?? true))
            {
                string outputType = output.Value<string>("OutputGamepad") ?? "Xbox360";
                if (outputType == "Xbox360") text.Append("VIRTUAL_CONTROLLER = XBOX").Append('\n');
                if (outputType == "DualShock4") text.Append("VIRTUAL_CONTROLLER = DS4").Append('\n');
            }
            text.Append(ExactSettingLines(profile, includeVirtualController: false));
            text.Append("SIM_PRESS_WINDOW = ").Append(timing.SimPressWindowMs.ToString(CultureInfo.InvariantCulture)).Append('\n');
            text.Append("HOLD_PRESS_TIME = ").Append(timing.HoldPressTimeMs.ToString(CultureInfo.InvariantCulture)).Append('\n');
            text.Append("TURBO_PERIOD = ").Append(timing.TurboPeriodMs.ToString(CultureInfo.InvariantCulture)).Append('\n');
            text.Append("DBL_PRESS_WINDOW = ").Append(timing.DblPressWindowMs.ToString(CultureInfo.InvariantCulture)).Append('\n');
            exact = uiOnly = defaults = 0;
            foreach (JsmButtonTarget target in JsmButtonMap.Targets)
            {
                JsmButtonRead read = JsmMergeCompiler.Read(profile, target.Button, timing);
                switch (read.Kind)
                {
                    case JsmReadKind.Exact:
                        exact++;
                        if (read.BaseText != null) text.Append(target.Name).Append(" = ").Append(read.BaseText).Append('\n');
                        if (read.DoubleText != null) text.Append(target.Name).Append(',').Append(target.Name).Append(" = ").Append(read.DoubleText).Append('\n');
                        break;
                    case JsmReadKind.UiOnly:
                        uiOnly++;
                        break;
                    default:
                        defaults++;
                        break;
                }
            }

            return text.ToString();
        }
    }
}

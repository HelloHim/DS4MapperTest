using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // The button slots the Split/Join laws run over: every slot found in
    // template_profiles/, and seeded generated payloads.
    internal static class JsmSlotCorpus
    {
        public const int GeneratorSeed = 20261006;
        public const int GeneratedCount = 5000;

        public sealed class Slot
        {
            public string Source { get; }
            public JObject Json { get; }

            // A ButtonAction, ButtonNoAction or TriggerButtonAction payload: it can
            // go through the serializer on its own (a direction binding cannot).
            public bool IsPayload => Json["ActionMode"] != null;

            // Built only from what the real serializer is known to keep (see
            // JsmSpikeTests.Spike2_SerializerLosses for what it does not).
            public bool SerializerSafe { get; }

            public Slot(string source, JObject json, bool serializerSafe)
            {
                Source = source;
                Json = json;
                SerializerSafe = serializerSafe;
            }

            public override string ToString() => Source;
        }

        public static string TemplateFolder
        {
            get
            {
                DirectoryInfo directory = new DirectoryInfo(AppContext.BaseDirectory);
                while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "template_profiles")))
                {
                    directory = directory.Parent;
                }

                if (directory == null) throw new DirectoryNotFoundException("template_profiles not found above " + AppContext.BaseDirectory);
                return Path.Combine(directory.FullName, "template_profiles");
            }
        }

        // Every object with a Functions array, and every ButtonNoAction payload,
        // in every template profile.
        public static List<Slot> TemplateSlots()
        {
            List<Slot> slots = new List<Slot>();
            foreach (string file in Directory.GetFiles(TemplateFolder, "*.json", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                JObject profile = JObject.Parse(File.ReadAllText(file));
                string name = Path.GetRelativePath(TemplateFolder, file);
                foreach (JObject obj in profile.Descendants().OfType<JObject>())
                {
                    string mode = obj["ActionMode"]?.ToString();
                    if (obj["Functions"] is JArray || mode == "ButtonNoAction")
                    {
                        slots.Add(new Slot(name + " " + obj.Path, (JObject)obj.DeepClone(), true));
                    }
                }
            }

            return slots;
        }

        public static IEnumerable<JObject> TemplateButtonPayloads()
        {
            return TemplateSlots().Select(slot => slot.Json).Where(json => json["ActionMode"]?.ToString() == "ButtonAction");
        }

        public static List<Slot> Generated(int count = GeneratedCount, int seed = GeneratorSeed)
        {
            Random random = new Random(seed);
            List<Slot> slots = new List<Slot>(count);
            for (int i = 0; i < count; i++)
            {
                bool safe = random.Next(3) == 0;
                slots.Add(new Slot("generated #" + i + (safe ? " (safe)" : string.Empty), Payload(random, safe), safe));
            }

            return slots;
        }

        // ---- the generator --------------------------------------------------

        private static readonly int[] OddTimes = { 0, 1, 25, 30, 39, 40, 41, 50, 80, 100, 149, 150, 151, 200, 250, 450, 1000 };
        private static readonly string[] Triggers = { "BtnSouth", "BtnEast", "X360_B", "BtnLShoulder", "BtnRShoulder", "AxisLTrigger", "BtnLSideL", "Empty", "5" };

        private static T Pick<T>(Random random, params T[] items) => items[random.Next(items.Length)];

        private static int Time(Random random, bool safe)
        {
            int time = Pick(random, OddTimes);
            return safe && (time == 0 || time == 30) ? 150 : time;
        }

        private static JObject Payload(Random random, bool safe)
        {
            int shape = random.Next(20);
            JObject slot;
            if (shape == 0)
            {
                slot = new JObject { ["Id"] = random.Next(100), ["ActionMode"] = "ButtonNoAction" };
                if (random.Next(2) == 0) slot["Name"] = "no action";
                if (!safe && random.Next(2) == 0) slot["Unknown"] = new JObject { ["kept"] = true };
                return slot;
            }

            if (shape == 1 && !safe)
            {
                slot = new JObject { ["Name"] = "Up", ["Functions"] = Funcs(random, safe) };
                return slot;
            }

            if (shape == 2)
            {
                slot = new JObject
                {
                    ["Id"] = random.Next(100),
                    ["ActionMode"] = "TriggerButtonAction",
                    ["Functions"] = Funcs(random, safe),
                    ["Settings"] = new JObject { ["DeadZone"] = 0.25 },
                };
                return slot;
            }

            slot = new JObject { ["Id"] = random.Next(100) };
            if (random.Next(3) == 0) slot["Name"] = "binding " + random.Next(10);
            slot["ActionMode"] = "ButtonAction";
            slot["Functions"] = Funcs(random, safe);
            if (!safe && random.Next(4) == 0) slot["Extra"] = "kept";
            return slot;
        }

        private static JArray Funcs(Random random, bool safe)
        {
            JArray funcs = new JArray();
            int count = random.Next(6);
            for (int i = 0; i < count; i++)
            {
                funcs.Add(Func(random, safe));
            }

            return funcs;
        }

        private static JObject Func(Random random, bool safe)
        {
            string[] kinds = safe
                ? new[] { "NormalPress", "NormalPress", "HoldPress", "HoldPress", "Tap", "Tap", "Release", "StartPress", "DoublePress", "SimultaneousPress", "ChordedPress", "Distance" }
                : new[] { "NormalPress", "NormalPress", "HoldPress", "HoldPress", "Tap", "Tap", "Release", "StartPress", "DoublePress", "SimultaneousPress", "ChordedPress", "Distance", "Analog", "FooPress" };
            string kind = Pick(random, kinds);
            JObject settings = new JObject();
            void Maybe(string key, JToken value)
            {
                if (random.Next(2) == 0) settings[key] = value;
            }

            switch (kind)
            {
                case "NormalPress":
                    Maybe("Toggle", random.Next(4) == 0);
                    Maybe("TurboEnabled", random.Next(4) == 0);
                    Maybe("TurboDurationMs", Time(random, safe));
                    Maybe("Interruptable", random.Next(2) == 0);
                    Maybe("FireDelayMs", random.Next(3) == 0 ? 0 : Time(random, safe));
                    break;
                case "HoldPress":
                    Maybe("HoldTime", Time(random, safe));
                    Maybe("Toggle", random.Next(4) == 0);
                    Maybe("TurboEnabled", random.Next(4) == 0);
                    Maybe("TurboDurationMs", Time(random, safe));
                    if (!safe) Maybe("Interruptable", random.Next(2) == 0);
                    break;
                case "Tap":
                    kind = "Release";
                    settings["MaxHoldTimeEnabled"] = true;
                    Maybe("MaxHoldTimeMs", Time(random, safe));
                    Maybe("DelayDuration", Time(random, safe));
                    Maybe("Toggle", random.Next(4) == 0);
                    break;
                case "Release":
                    Maybe("MaxHoldTimeEnabled", false);
                    Maybe("MaxHoldTimeMs", Time(random, safe));
                    Maybe("DelayDuration", Time(random, safe));
                    Maybe("Toggle", random.Next(4) == 0);
                    break;
                case "StartPress":
                    Maybe("DurationMs", Time(random, safe));
                    Maybe("Toggle", random.Next(4) == 0);
                    break;
                case "DoublePress":
                    Maybe("DurationMs", Time(random, safe));
                    Maybe("Toggle", random.Next(4) == 0);
                    if (!safe) Maybe("Interruptable", random.Next(2) == 0);
                    break;
                case "SimultaneousPress":
                    settings["Trigger"] = Pick(random, Triggers);
                    Maybe("SimultaneousPressTimeMs", Time(random, safe));
                    if (!safe) Maybe("Interruptable", random.Next(2) == 0);
                    break;
                case "ChordedPress":
                    settings["Trigger"] = Pick(random, Triggers);
                    break;
                case "Distance":
                    Maybe("Distance", 0.5);
                    break;
                case "Analog":
                    Maybe("MinOutput", 0.2);
                    Maybe("MaxOutput", 0.8);
                    break;
            }

            if (!safe && random.Next(5) == 0) settings["UnknownSetting"] = random.Next(10);

            JObject func = new JObject { ["Type"] = kind, ["OutputActions"] = Outputs(random, safe) };
            if (settings.Count > 0 || random.Next(8) == 0) func["Settings"] = settings;
            if (!safe && random.Next(8) == 0) func["Note"] = "kept";
            return func;
        }

        private static JArray Outputs(Random random, bool safe)
        {
            JArray outputs = new JArray();
            int count = random.Next(5);
            for (int i = 0; i < count; i++)
            {
                outputs.Add(Output(random, safe));
            }

            return outputs;
        }

        private static JObject Output(Random random, bool safe)
        {
            switch (random.Next(safe ? 12 : 13))
            {
                case 0:
                case 1:
                case 2:
                    return new JObject
                    {
                        ["Type"] = "Keyboard",
                        ["Code"] = Pick(random, "A", "Space", "Enter", "Return", "Escape", "Esc", "LeftShift", "LeftAlt", "N1",
                            "Semicolon", "Equal", "PrintScreen", "Pause", "186", "187", "0x41", "Numpad1", "124", "Minus", "F12"),
                    };
                case 3:
                    return new JObject { ["Type"] = "MouseButton", ["Code"] = Pick(random, "LeftButton", "RightButton", "Left", "XButton1", "XButton2", "3") };
                case 4:
                {
                    JObject wheel = new JObject { ["Type"] = "MouseWheel", ["Code"] = Pick(random, "WheelUp", "WheelDown", "WheelLeft") };
                    if (random.Next(3) == 0) wheel["Settings"] = new JObject { ["TickTime"] = 50 };
                    return wheel;
                }

                case 5:
                {
                    JObject pad = new JObject { ["Type"] = "GamepadControl", ["PadOutput"] = Pick(random, "X360_A", "X360_DPAD_UP", "X360_LT", "DS4_TOUCH_CLICK", "X360_LX_NEG") };
                    if (random.Next(4) == 0) pad["Settings"] = new JObject { ["Negative"] = true };
                    return pad;
                }

                case 6:
                    return new JObject { ["Type"] = "Wait", ["Period"] = Pick(random, 20, 100) };
                case 7:
                {
                    JObject camera = new JObject { ["Type"] = "CameraTurn", ["Angle"] = 90.0, ["Duration"] = 50.0 };
                    if (!safe && random.Next(2) == 0) camera["Counts360"] = 1000.0;
                    return camera;
                }

                case 8:
                    return new JObject { ["Type"] = "SwitchSet", ["Set"] = 1 };
                case 9:
                    return new JObject { ["Type"] = "HoldActionLayer", ["Layer"] = 2 };
                case 10:
                    return new JObject { ["Type"] = "RelativeMouse", ["Dir"] = "MouseUp" };
                case 11:
                    return new JObject { ["Type"] = "Empty" };
                default:
                    return new JObject { ["Type"] = "Teleport", ["Where"] = "moon" };
            }
        }
    }
}

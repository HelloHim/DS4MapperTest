using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using DS4MapperTest;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.MapperUtil;
using DS4MapperUnitTests.Jsm;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests
{
    // Every settings key of every func kind, found by reflection over the
    // func serializers (so a key added later is covered without touching the
    // tests), and every setting of every output type. Each case is a payload
    // with one key set to one value; ActionFuncPersistenceTests and
    // ActionFuncCopyTests check that the loaded func or output keeps it.
    internal static class ActionFuncSettingsCases
    {
        public sealed class Case
        {
            public string Label { get; }
            public JObject Payload { get; }

            public Case(string label, JObject payload)
            {
                Label = label;
                Payload = payload;
            }

            public override string ToString() => Label;
        }

        private static readonly int[] IntValues = { 0, 1, 30, 40, 50, 100, 150, 250, 450, 1000 };
        private static readonly double[] DoubleValues = { 0.0, 0.2, 0.5, 0.8, 1.0 };
        private static readonly string[] CodeValues = { "Empty", "BtnEast", "BtnLShoulder", "Axis1", "Axis6" };

        // (func Type, settings key, settings property type) for every func serializer.
        public static IEnumerable<(string Type, string Key, Type ValueType)> FuncSettingsKeys()
        {
            foreach (Type serializer in typeof(ActionFuncSerializer).Assembly.GetTypes()
                .Where(type => type.IsSubclassOf(typeof(ActionFuncSerializer)) && !type.IsAbstract)
                .OrderBy(type => type.Name, StringComparer.Ordinal))
            {
                string funcType = ((ActionFuncSerializer)Activator.CreateInstance(serializer)).Type;
                PropertyInfo settings = serializer.GetProperty("Settings");
                if (settings == null) continue;
                foreach (PropertyInfo property in settings.PropertyType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(property => property.CanWrite && property.GetSetMethod() != null)
                    .OrderBy(property => property.Name, StringComparer.Ordinal))
                {
                    string key = property.GetCustomAttribute<Newtonsoft.Json.JsonPropertyAttribute>()?.PropertyName ?? property.Name;
                    yield return (funcType, key, property.PropertyType);
                }
            }
        }

        public static IEnumerable<JToken> ValuesFor(Type valueType)
        {
            if (valueType == typeof(int)) return IntValues.Select(value => (JToken)value);
            if (valueType == typeof(bool)) return new JToken[] { true, false };
            if (valueType == typeof(double)) return DoubleValues.Select(value => (JToken)value);
            if (valueType == typeof(string)) return new JToken[] { "named", string.Empty };
            if (valueType == typeof(JoypadActionCodes)) return CodeValues.Select(value => (JToken)value);
            throw new InvalidOperationException("No test values for settings of type " + valueType);
        }

        public static IEnumerable<Case> FuncCases()
        {
            foreach ((string type, string key, Type valueType) in FuncSettingsKeys())
            {
                foreach (JToken value in ValuesFor(valueType))
                {
                    yield return new Case(type + "." + key + "=" + value.ToString(Newtonsoft.Json.Formatting.None), Payload(new JObject
                    {
                        ["Type"] = type,
                        ["OutputActions"] = new JArray { new JObject { ["Type"] = "Keyboard", ["Code"] = "A" } },
                        ["Settings"] = new JObject { [key] = value.DeepClone() },
                    }));
                }
            }
        }

        // Every setting each output type reads (OutputActionDataTypeConverter.ReadJson).
        public static IEnumerable<Case> OutputCases()
        {
            JObject[] outputs =
            {
                JObject.Parse("{\"Type\":\"Keyboard\",\"Code\":\"Semicolon\"}"),
                JObject.Parse("{\"Type\":\"Keyboard\",\"Code\":\"186\"}"),
                JObject.Parse("{\"Type\":\"MouseButton\",\"Code\":\"XButton2\"}"),
                JObject.Parse("{\"Type\":\"MouseWheel\",\"Code\":\"WheelDown\"}"),
                JObject.Parse("{\"Type\":\"MouseWheel\",\"Code\":\"WheelUp\",\"Settings\":{\"TickTime\":75}}"),
                JObject.Parse("{\"Type\":\"GamepadControl\",\"PadOutput\":\"X360_LT\"}"),
                JObject.Parse("{\"Type\":\"GamepadControl\",\"PadOutput\":\"X360_LX_NEG\",\"Settings\":{\"Negative\":true}}"),
                JObject.Parse("{\"Type\":\"RelativeMouse\",\"Dir\":\"MouseLeft\"}"),
                JObject.Parse("{\"Type\":\"RelativeMouse\",\"Dir\":\"MouseDown\",\"Settings\":{\"MouseXSpeed\":12,\"MouseYSpeed\":34}}"),
                JObject.Parse("{\"Type\":\"SwitchSet\",\"Set\":2,\"Settings\":{\"ChangeCondition\":\"Released\"}}"),
                JObject.Parse("{\"Type\":\"SwitchActionLayer\",\"Layer\":3}"),
                JObject.Parse("{\"Type\":\"SwitchActionLayer\",\"Layer\":3,\"Settings\":{\"ChangeCondition\":\"Released\"}}"),
                JObject.Parse("{\"Type\":\"ApplyActionLayer\",\"Layer\":3,\"Settings\":{\"ChangeCondition\":\"Pressed\"}}"),
                JObject.Parse("{\"Type\":\"RemoveActionLayer\",\"Layer\":3,\"Settings\":{\"ChangeCondition\":\"Released\"}}"),
                JObject.Parse("{\"Type\":\"HoldActionLayer\",\"Layer\":4}"),
                JObject.Parse("{\"Type\":\"Wait\",\"Period\":120}"),
                JObject.Parse("{\"Type\":\"CycleStep\",\"Cycle\":\"c1\",\"Op\":\"MoveToStep\",\"Step\":3}"),
                JObject.Parse("{\"Type\":\"CycleStep\",\"Cycle\":\"c1\",\"Op\":\"Forward\"}"),
                JObject.Parse("{\"Type\":\"CameraTurn\",\"Angle\":-90.0,\"Duration\":60.0}"),
                JObject.Parse("{\"Type\":\"CameraTurn\",\"Angle\":90.0,\"Duration\":50.0,\"Counts360\":3456.5}"),
                JObject.Parse("{\"Type\":\"RecalibrateGyro\"}"),
                JObject.Parse("{\"Type\":\"Empty\"}"),
            };

            foreach (JObject output in outputs)
            {
                yield return new Case(output.ToString(Newtonsoft.Json.Formatting.None), Payload(new JObject
                {
                    ["Type"] = "NormalPress",
                    ["OutputActions"] = new JArray { output },
                }));
            }
        }

        private static JObject Payload(JObject func)
        {
            return new JObject { ["Id"] = 0, ["ActionMode"] = "ButtonAction", ["Functions"] = new JArray { func } };
        }

        public static ActionFunc LoadFunc(JObject payload)
        {
            return ((ButtonAction)JsmSerializerRoundTrip.LoadAction(payload)).ActionFuncs.Single();
        }

        // Loads the payload in a one layer profile, saves the whole profile and
        // loads that save: the path a profile takes through a classic editor save
        // and the next start. Profile wide values (the calibration a CameraTurn
        // takes its Counts360 from) travel at the profile root, so a payload on
        // its own is not enough.
        public static ActionFunc SaveAndReloadFunc(JObject payload)
        {
            Profile profile = JsmSerializerRoundTrip.Load(payload);
            string saved = Newtonsoft.Json.JsonConvert.SerializeObject(new ProfileSerializer(profile));
            Profile reloaded = new Profile();
            reloaded.ActionSets.Clear();
            ProfileSerializer serializer = new ProfileSerializer(reloaded);
            Newtonsoft.Json.JsonConvert.PopulateObject(saved, serializer);
            serializer.PopulateProfile();
            return ((ButtonAction)reloaded.ActionSets[0].ActionLayers[0].LayerActions.Single()).ActionFuncs.Single();
        }

        // Every value field of a func, its base class and its outputs, by name.
        // Timers and runtime collections are left out; a freshly loaded func has
        // its runtime flags at their initial values, so comparing them is safe.
        public static SortedDictionary<string, string> Describe(ActionFunc func)
        {
            SortedDictionary<string, string> values = new SortedDictionary<string, string>(StringComparer.Ordinal);
            AddFields(values, func.GetType().Name, func);
            for (int i = 0; i < func.OutputActions.Count; i++)
            {
                AddFields(values, "output[" + i + "]", func.OutputActions[i]);
            }

            values["outputCount"] = func.OutputActions.Count.ToString(CultureInfo.InvariantCulture);
            return values;
        }

        private static void AddFields(SortedDictionary<string, string> values, string prefix, object target)
        {
            for (Type type = target.GetType(); type != null && type != typeof(object); type = type.BaseType)
            {
                foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    object value = field.GetValue(target);
                    string name = prefix + "." + type.Name + "." + field.Name;
                    if (value is Stopwatch || value is Delegate || field.Name.Contains("Enumerator", StringComparison.Ordinal) ||
                        field.Name == "outputActions")
                    {
                        continue;
                    }

                    Type fieldType = field.FieldType;
                    if (fieldType.IsPrimitive || fieldType.IsEnum || fieldType == typeof(string) || fieldType == typeof(decimal))
                    {
                        values[name] = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null";
                    }
                    else if (value != null && fieldType.IsValueType)
                    {
                        AddFields(values, name, value);
                    }
                    else if (value is OutputActionDataBindSettings || value is JoypadActionCodeMapping || value is OutputActionData)
                    {
                        AddFields(values, name, value);
                    }
                }
            }
        }

        public static string Differences(SortedDictionary<string, string> expected, SortedDictionary<string, string> actual)
        {
            List<string> differences = new List<string>();
            foreach (string key in expected.Keys.Union(actual.Keys))
            {
                expected.TryGetValue(key, out string a);
                actual.TryGetValue(key, out string b);
                if (a != b) differences.Add(key + ": " + (a ?? "missing") + " became " + (b ?? "missing"));
            }

            return differences.Count == 0 ? null : string.Join(", ", differences);
        }
    }
}

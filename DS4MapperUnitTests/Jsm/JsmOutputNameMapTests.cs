using DS4MapperTest;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.Jsm.Parsing;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmOutputNameMapTests
    {
        // Every code the map writes exists in the app's enums, and the app's
        // real loader turns the written fragment into exactly that output. A
        // renamed enum member or a loader alias that changes breaks this test,
        // not a user's config.
        [TestMethod]
        public void EveryEntry_LoadsThroughTheRealSerializer_AsItsCode()
        {
            foreach (JsmOutputName entry in JsmOutputNameMap.Entries)
            {
                switch (entry.Kind)
                {
                    case JsmOutputKind.Keyboard:
                        Assert.IsTrue(Enum.IsDefined(typeof(VirtualKeys), (ushort)entry.Code), entry.Name);
                        break;
                    case JsmOutputKind.MouseButton:
                        Assert.IsTrue(Enum.IsDefined(typeof(OutputActionDataSerializer.MouseButtonOutputAliases), (int)entry.Code), entry.Name);
                        break;
                    case JsmOutputKind.MouseWheel:
                        Assert.IsTrue(Enum.IsDefined(typeof(OutputActionDataSerializer.MouseWheelAliases), entry.Code), entry.Name);
                        break;
                    case JsmOutputKind.GyroControl:
                        Assert.IsTrue(Enum.IsDefined(typeof(OutputActionData.GyroControlCode), (int)entry.Code), entry.Name);
                        break;
                    default:
                        Assert.IsTrue(Enum.IsDefined(typeof(JoypadActionCodes), entry.Code), entry.Name);
                        break;
                }

                OutputActionData loaded = LoadOutput(entry.CreateFragment());
                switch (entry.Kind)
                {
                    case JsmOutputKind.Keyboard:
                        Assert.AreEqual(OutputActionData.ActionType.Keyboard, loaded.OutputType, entry.Name);
                        Assert.AreEqual((int)entry.Code, loaded.OutputCode, entry.Name + " written as " + entry.CodeText);
                        break;
                    case JsmOutputKind.MouseButton:
                        Assert.AreEqual(OutputActionData.ActionType.MouseButton, loaded.OutputType, entry.Name);
                        Assert.AreEqual((int)entry.Code, loaded.OutputCode, entry.Name);
                        break;
                    case JsmOutputKind.MouseWheel:
                        Assert.AreEqual(OutputActionData.ActionType.MouseWheel, loaded.OutputType, entry.Name);
                        Assert.AreEqual((int)entry.Code, loaded.OutputCode, entry.Name);
                        break;
                    case JsmOutputKind.GyroControl:
                        Assert.AreEqual(OutputActionData.ActionType.GyroControl, loaded.OutputType, entry.Name);
                        Assert.AreEqual((int)entry.Code, loaded.OutputCode, entry.Name);
                        break;
                    default:
                        Assert.AreEqual(OutputActionData.ActionType.GamepadControl, loaded.OutputType, entry.Name);
                        Assert.AreEqual(entry.Code, (uint)loaded.JoypadCode, entry.Name);
                        break;
                }

                Assert.AreEqual(JsmOutputNameMap.NameForKey(JsmOutputNameMap.KeyOf(entry.Kind, entry.Code)),
                    JsmOutputNameMap.Identify(entry.CreateFragment()).JsmName, entry.Name + " reads back as its preferred name");
            }
        }

        private static OutputActionData LoadOutput(JObject fragment)
        {
            JObject payload = new JObject
            {
                ["Id"] = 0,
                ["ActionMode"] = "ButtonAction",
                ["Functions"] = new JArray { new JObject { ["Type"] = "NormalPress", ["OutputActions"] = new JArray { fragment } } },
            };
            ButtonAction action = (ButtonAction)JsmSerializerRoundTrip.LoadAction(payload);
            return action.ActionFuncs.Single().OutputActions.Single();
        }

        // Official JSM names only, and all of them that have an app output.
        [TestMethod]
        public void Names_AreExactlyTheJsmKeysWithAnAppOutput()
        {
            foreach (string name in JsmOutputNameMap.Names)
            {
                JsmKeyKind kind = JsmKeyNames.Classify(name);
                bool gyroControl = kind == JsmKeyKind.GyroAction && name.StartsWith("GYRO_", StringComparison.Ordinal);
                Assert.IsTrue(kind == JsmKeyKind.Key || kind == JsmKeyKind.Gamepad || gyroControl, name + " is " + kind);
            }

            List<string> missing = JsmKeyNames.AllKeyNames
                .Where(name => JsmKeyNames.Classify(name) == JsmKeyKind.Key || JsmKeyNames.Classify(name) == JsmKeyKind.Gamepad)
                .Where(name => !JsmOutputNameMap.TryGet(name, out _))
                .ToList();
            List<string> punctuation = ("0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ" + JsmKeyNames.PunctuationKeys)
                .Select(c => c.ToString()).Where(name => !JsmOutputNameMap.TryGet(name, out _)).ToList();
            CollectionAssert.AreEquivalent(new[] { "F25", "F26", "F27", "F28", "F29", "KO" }, missing,
                "only F25 to F29 (no VirtualKeys member) and the undocumented KO have no app output");
            Assert.AreEqual(0, punctuation.Count, string.Join(" ", punctuation));
            CollectionAssert.AreEqual(new[] { "F25", "F26", "F27", "F28", "F29" }, JsmOutputNameMap.NotWritable.ToArray());
            foreach (string name in JsmOutputNameMap.NotWritable)
            {
                Assert.IsFalse(JsmOutputNameMap.TryCreateFragment(name, out _));
            }

            foreach (string name in new[] { "NONE", "CALIBRATE", "R0F0F", "SMALL_RUMBLE" })
            {
                Assert.IsFalse(JsmOutputNameMap.TryCreateFragment(name, out _), name);
            }
        }

        [TestMethod]
        public void Fragments_UseTheAppsNameWhenItLoadsRight_AndTheKeyNumberOtherwise()
        {
            Assert.AreEqual("{\"Type\":\"Keyboard\",\"Code\":\"LeftShift\"}", Fragment("LSHIFT"));
            Assert.AreEqual("{\"Type\":\"Keyboard\",\"Code\":\"Enter\"}", Fragment("ENTER"));
            Assert.AreEqual("{\"Type\":\"Keyboard\",\"Code\":\"N1\"}", Fragment("1"));
            Assert.AreEqual("{\"Type\":\"Keyboard\",\"Code\":\"Numpad1\"}", Fragment("N1"));
            Assert.AreEqual("{\"Type\":\"Keyboard\",\"Code\":\"Semicolon\"}", Fragment(";"));
            Assert.AreEqual("{\"Type\":\"Keyboard\",\"Code\":\"Equal\"}", Fragment("+"));
            Assert.AreEqual("{\"Type\":\"Keyboard\",\"Code\":\"PrintScreen\"}", Fragment("SCREENSHOT"));
            Assert.AreEqual("{\"Type\":\"Keyboard\",\"Code\":\"17\"}", Fragment("CONTROL"), "a key without an app name is written as its number");
            Assert.AreEqual("{\"Type\":\"Keyboard\",\"Code\":\"124\"}", Fragment("F13"));
            Assert.AreEqual("{\"Type\":\"MouseButton\",\"Code\":\"XButton1\"}", Fragment("BMOUSE"));
            Assert.AreEqual("{\"Type\":\"MouseWheel\",\"Code\":\"WheelUp\"}", Fragment("SCROLLUP"));
            Assert.AreEqual("{\"Type\":\"GamepadControl\",\"PadOutput\":\"X360_A\"}", Fragment("X_A"));
            Assert.AreEqual("{\"Type\":\"GamepadControl\",\"PadOutput\":\"X360_A\"}", Fragment("PS_CROSS"));
            Assert.AreEqual("{\"Type\":\"GamepadControl\",\"PadOutput\":\"DS4_TOUCH_CLICK\"}", Fragment("PS_PAD_CLICK"));
        }

        private static string Fragment(string name)
        {
            Assert.IsTrue(JsmOutputNameMap.TryCreateFragment(name, out JObject fragment), name);
            return fragment.ToString(Newtonsoft.Json.Formatting.None);
        }

        [TestMethod]
        public void Reading_FollowsTheLoader_NotTheSpelling()
        {
            Assert.AreEqual("ENTER", Read("Keyboard", "Enter"));
            Assert.AreEqual("ENTER", Read("Keyboard", "Return"));
            Assert.AreEqual("ESC", Read("Keyboard", "Esc"));
            Assert.AreEqual("A", Read("Keyboard", "0x41"));
            Assert.AreEqual(";", Read("Keyboard", "186"));
            Assert.AreEqual("SUBTRACT", Read("Keyboard", "109"), "SUBSTRACT is the second name of the same key");
            Assert.AreEqual(";", Read("Keyboard", "Semicolon"));
            Assert.AreEqual(";", Read("Keyboard", "Semicolor"));
            Assert.AreEqual("+", Read("Keyboard", "Equal"));
            Assert.AreEqual("SCREENSHOT", Read("Keyboard", "PrintScreen"));
            Assert.AreEqual("N1", Read("Keyboard", "Numpad1"));
            Assert.IsNull(Read("Keyboard", "OEM1"), "loads as no key");
            Assert.IsNull(Read("Keyboard", "Pause"), "JSM has no PAUSE");
            Assert.AreEqual("LMOUSE", Read("MouseButton", "Left"));
            Assert.AreEqual("X_A", Read("GamepadControl", "BtnSouth"));
            Assert.AreEqual(0u, JsmOutputNameMap.Identify(JObject.Parse("{\"Type\":\"Keyboard\",\"Code\":\"OEM2\"}")).Code);
            Assert.AreNotEqual(JsmOutputNameMap.Identify(JObject.Parse("{\"Type\":\"Keyboard\",\"Code\":\"OEM2\"}")).Key,
                JsmOutputNameMap.Identify(JObject.Parse("{\"Type\":\"Keyboard\",\"Code\":\"OEM1\"}")).Key,
                "two names the loader drops are not one output");
            Assert.IsNull(JsmOutputNameMap.Identify(JObject.Parse("{\"Type\":\"Wait\",\"Period\":5}")).Kind);
            Assert.IsTrue(JsmOutputNameMap.Identify(JObject.Parse("{\"Type\":\"Empty\"}")).IsEmpty);
        }

        private static string Read(string type, string code)
        {
            JObject fragment = type == "GamepadControl"
                ? new JObject { ["Type"] = type, ["PadOutput"] = code }
                : new JObject { ["Type"] = type, ["Code"] = code };
            return JsmOutputNameMap.Identify(fragment).JsmName;
        }
    }
}

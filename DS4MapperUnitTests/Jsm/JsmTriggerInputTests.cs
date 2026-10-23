using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmMergeTestKit;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmTriggerInputTests
    {
        public TestContext TestContext { get; set; }

        internal static ControllerCapabilities Capabilities(bool click)
        {
            return new ControllerCapabilities(ControllerDisplayInfo.Unknown(), UniversalInputCatalog.All
                .Where(input => click || input.Id != UniversalInputId.LeftTriggerFullPull && input.Id != UniversalInputId.RightTriggerFullPull)
                .Select(input => new ControllerInputDescriptor(input.Id, input.ValueKind)));
        }

        internal static void Put(UniversalProfile model, UniversalInputId input, JObject payload)
        {
            if ((string)payload["ActionMode"] == "TriggerButtonAction" && payload["Functions"] == null)
            {
                payload["Functions"] = new JArray();
            }

            UniversalProfileActionLayer layer = model.ActionSets.Single(s => s.Index == 0).Layers.Single(l => l.Index == 0);
            UniversalProfileBinding binding = model.Bindings.SingleOrDefault(b => b.ActionSet == 0 && b.ActionLayer == 0 && b.Input == input);
            if (binding != null)
            {
                JObject action = layer.Actions.Single(a => (int)a["id"] == binding.Action);
                payload["Id"] = binding.Action;
                action["type"] = payload["ActionMode"];
                action["payload"] = payload;
            }
            else
            {
                int id = layer.Actions.Select(a => (int)a["id"]).DefaultIfEmpty(-1).Max() + 1;
                payload["Id"] = id;
                layer.Actions.Add(new JObject { ["id"] = id, ["type"] = payload["ActionMode"], ["payload"] = payload });
                model.Bindings.Add(new UniversalProfileBinding
                {
                    ActionSet = 0, ActionLayer = 0, Input = input,
                    ValueKind = UniversalInputCatalog.GetMetadata(input).ValueKind, Action = id,
                });
            }
        }

        internal static JArray Key(string key)
        {
            return JArray.Parse("[{ 'Type': 'NormalPress', 'OutputActions': [{ 'Type': 'Keyboard', 'Code': '" + key + "' }] }]");
        }

        [TestMethod]
        [DataRow(false, false)]
        [DataRow(false, true)]
        [DataRow(true, false)]
        [DataRow(true, true)]
        public void FullPull_DualStageUsesMaximumOrRealClick(bool right, bool click)
        {
            UniversalInputId axis = right ? UniversalInputId.RightTrigger : UniversalInputId.LeftTrigger;
            UniversalInputId full = right ? UniversalInputId.RightTriggerFullPull : UniversalInputId.LeftTriggerFullPull;
            UniversalProfile model = Baseline();
            Put(model, axis, new JObject
            {
                ["ActionMode"] = "TriggerDualStageAction",
                ["Settings"] = new JObject { ["DualStageMode"] = "Threshold", ["DeadZone"] = 0.5, ["MaxZone"] = 0.8 },
                ["SoftPull"] = new JObject { ["Functions"] = Key("Q") },
                ["FullPull"] = new JObject { ["Functions"] = Key("F") },
            });
            JsmRig rig = JsmRig.FromModel(model, Capabilities(click));
            rig.Tick().SetTrigger(axis, 254 / 255.0).Tick(2);
            Assert.IsTrue(rig.IsDown("Q"));
            Assert.IsFalse(rig.IsDown("F"), "The soft max zone must not count as a full pull.");
            rig.SetTrigger(axis, 1).Tick(2);
            Assert.AreEqual(!click, rig.IsDown("F"), "Only pads without a click derive full pull from raw 255.");
            rig.SetTrigger(axis, 254 / 255.0).Tick(2);
            Assert.IsFalse(rig.IsDown("F"));
            if (click)
            {
                rig.Press(full).Tick(2);
                Assert.IsTrue(rig.IsDown("F"), "A real click works below raw 255.");
                rig.Release(full).Tick(2);
                Assert.IsFalse(rig.IsDown("F"));
            }
            rig.SetTrigger(axis, 0).Tick(2);
            Assert.IsFalse(rig.IsDown("Q"));
            TestContext.WriteLine(rig.Describe());
        }

        [TestMethod]
        [DataRow(false, false)]
        [DataRow(false, true)]
        [DataRow(true, false)]
        [DataRow(true, true)]
        public void FullPull_ButtonAndChordUseMaximumOrRealClick(bool right, bool click)
        {
            UniversalInputId axis = right ? UniversalInputId.RightTrigger : UniversalInputId.LeftTrigger;
            UniversalInputId full = right ? UniversalInputId.RightTriggerFullPull : UniversalInputId.LeftTriggerFullPull;
            JoypadActionCodes code = right ? JoypadActionCodes.RTFullPull : JoypadActionCodes.LTFullPull;
            UniversalProfile model = Baseline();
            Put(model, full, new JObject { ["ActionMode"] = "ButtonAction", ["Functions"] = Key("F") });
            JObject chord = (JObject)Key("C")[0];
            chord["Type"] = "ChordedPress";
            chord["Settings"] = new JObject { ["Trigger"] = code.ToString() };
            Put(model, UniversalInputId.FaceButtonEast, new JObject { ["ActionMode"] = "ButtonAction", ["Functions"] = new JArray(chord) });
            JsmRig rig = JsmRig.FromModel(model, Capabilities(click));
            Assert.IsTrue(rig.Mapper.ActionTriggerItems.Any(item => item.Code == code), "Full pull is available in the activation picker.");
            Assert.IsTrue(rig.Mapper.CompiledProfile.ActiveBindingIds.ContainsKey(full), "The separate full-pull button is compiled.");
            rig.Tick().SetTrigger(axis, 254 / 255.0).Tick();
            Assert.IsFalse(rig.Mapper.IsButtonActive(code));
            rig.SetTrigger(axis, 1).Tick().Press(UniversalInputId.FaceButtonEast).Tick();
            Assert.AreEqual(!click, rig.IsDown("F"));
            Assert.AreEqual(!click, rig.IsDown("C"));
            Assert.AreEqual(!click, rig.Mapper.IsButtonActive(code));
            rig.Release(UniversalInputId.FaceButtonEast).SetTrigger(axis, 254 / 255.0).Tick();
            Assert.IsFalse(rig.IsDown("F"));
            Assert.IsFalse(rig.IsDown("C"));
            if (click)
            {
                rig.Press(full).Tick().Press(UniversalInputId.FaceButtonEast).Tick();
                Assert.IsTrue(rig.IsDown("F"));
                Assert.IsTrue(rig.IsDown("C"));
                rig.Release(full).Release(UniversalInputId.FaceButtonEast).Tick();
                Assert.IsFalse(rig.IsDown("F"));
                Assert.IsFalse(rig.IsDown("C"));
            }
            TestContext.WriteLine(rig.Describe());
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void PlainButton_KeepsItsThreshold(bool click)
        {
            UniversalProfile model = Baseline();
            Put(model, UniversalInputId.LeftTrigger, new JObject
            {
                ["ActionMode"] = "TriggerButtonAction", ["Settings"] = new JObject { ["DeadZone"] = 0.5 }, ["Functions"] = Key("Q"),
            });
            JsmRig rig = JsmRig.FromModel(model, Capabilities(click));
            rig.Tick().SetTrigger(UniversalInputId.LeftTrigger, 127 / 255.0).Tick();
            Assert.IsFalse(rig.IsDown("Q"));
            rig.SetTrigger(UniversalInputId.LeftTrigger, 128 / 255.0).Tick();
            Assert.IsTrue(rig.IsDown("Q"));
            rig.SetTrigger(UniversalInputId.LeftTrigger, 1).Tick();
            Assert.IsTrue(rig.IsDown("Q"));
            rig.SetTrigger(UniversalInputId.LeftTrigger, 0).Tick();
            Assert.AreEqual("Q down@2, Q up@4", rig.Describe());
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void SoftPull_ChordRespectsThresholdInTheSamePoll(bool triggerTarget)
        {
            UniversalProfile model = Baseline();
            Put(model, UniversalInputId.RightTrigger, new JObject
            {
                ["ActionMode"] = "TriggerButtonAction", ["Settings"] = new JObject { ["DeadZone"] = 0.5 },
            });
            JObject chord = (JObject)Key("C")[0];
            chord["Type"] = "ChordedPress";
            chord["Settings"] = new JObject { ["Trigger"] = "AxisRTrigger" };
            Put(model, triggerTarget ? UniversalInputId.LeftTrigger : UniversalInputId.FaceButtonEast, new JObject
            {
                ["ActionMode"] = triggerTarget ? "TriggerButtonAction" : "ButtonAction", ["Functions"] = new JArray(chord),
            });
            JsmRig rig = JsmRig.FromModel(model, Capabilities(false));
            rig.Tick().SetTrigger(UniversalInputId.RightTrigger, 127 / 255.0);
            if (triggerTarget) rig.SetTrigger(UniversalInputId.LeftTrigger, 1);
            else rig.Press(UniversalInputId.FaceButtonEast);
            rig.Tick();
            Assert.IsFalse(rig.IsDown("C"), "A resting or partly pulled trigger below its threshold cannot claim a chord.");
            if (triggerTarget) rig.SetTrigger(UniversalInputId.LeftTrigger, 0);
            else rig.Release(UniversalInputId.FaceButtonEast);
            rig.Tick();
            rig.SetTrigger(UniversalInputId.RightTrigger, 128 / 255.0);
            if (triggerTarget) rig.SetTrigger(UniversalInputId.LeftTrigger, 1);
            else rig.Press(UniversalInputId.FaceButtonEast);
            rig.Tick();
            Assert.IsTrue(rig.IsDown("C"), "The trigger's new press state is visible in this poll.");
            if (triggerTarget) rig.SetTrigger(UniversalInputId.LeftTrigger, 0);
            else rig.Release(UniversalInputId.FaceButtonEast);
            rig.Tick();
            Assert.AreEqual("C down@3, C up@4", rig.Describe());
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void SoftPull_GyroActivationAndSensitivityOverrideRespectThreshold(bool sensitivityOverride)
        {
            // A digital shoulder is an independent control for the gyro's activation
            // and override paths, including their fractional mouse-count carry.
            List<int> Counts(string activation)
            {
                UniversalProfile model = Merge(Baseline(), sensitivityOverride
                    ? "GYRO_SENS = 1\n" + activation + ",GYRO_SENS = 2"
                    : "GYRO_SENS = 1\nGYRO_ON = " + activation).Model;
                Put(model, UniversalInputId.LeftTrigger, new JObject
                {
                    ["ActionMode"] = "TriggerButtonAction", ["Settings"] = new JObject { ["DeadZone"] = 0.5 },
                });
                JsmRig rig = JsmRig.FromModel(model, Capabilities(false)).SetGyro(Math.PI / 2, 0, 0);
                rig.Tick(200);
                List<int> counts = new List<int>();
                foreach (int raw in new[] { 127, 128, 0 })
                {
                    rig.SetTrigger(UniversalInputId.LeftTrigger, raw / 255.0);
                    if (raw > 127) rig.Press(UniversalInputId.LeftShoulder);
                    else rig.Release(UniversalInputId.LeftShoulder);
                    for (int poll = 0; poll < 100; poll++)
                    {
                        int before = rig.MouseX;
                        rig.Tick();
                        counts.Add(rig.MouseX - before);
                    }
                }

                return counts;
            }

            List<int> control = Counts("L");
            Assert.IsTrue(control.Skip(100).Take(100).Sum() > control.Take(100).Sum());
            CollectionAssert.AreEqual(control, Counts("ZL"), "Every poll below, above and back below the threshold");
        }

        [TestMethod]
        [DataRow("TriggerTranslateAction")]
        [DataRow("TriggerMouseAction")]
        [DataRow("TriggerNoAction")]
        public void OtherModes_KeepPhysicalActivation(string actionMode)
        {
            UniversalProfile model = Baseline();
            Put(model, UniversalInputId.LeftTrigger, new JObject
            {
                ["ActionMode"] = actionMode, ["Settings"] = new JObject { ["DeadZone"] = 0.5 },
            });
            JsmRig rig = JsmRig.FromModel(model, Capabilities(false));
            rig.Tick().SetTrigger(UniversalInputId.LeftTrigger, 1 / 255.0).Tick();
            Assert.IsTrue(rig.Mapper.IsButtonActive(JoypadActionCodes.AxisLTrigger));
            Assert.IsFalse(rig.Mapper.IsButtonActive(JoypadActionCodes.LTFullPull));
            rig.SetTrigger(UniversalInputId.LeftTrigger, 1).Tick();
            Assert.IsTrue(rig.Mapper.IsButtonActive(JoypadActionCodes.LTFullPull));
            rig.SetTrigger(UniversalInputId.LeftTrigger, 0).Tick();
            Assert.IsFalse(rig.Mapper.IsButtonActive(JoypadActionCodes.AxisLTrigger));
            Assert.IsFalse(rig.Mapper.IsButtonActive(JoypadActionCodes.LTFullPull));
        }

        [TestMethod]
        public void ButtonHasNoFullStageAndDualStageActivationFollowsItsMode()
        {
            UniversalProfile model = Baseline();
            Put(model, UniversalInputId.LeftTrigger, new JObject { ["ActionMode"] = "TriggerButtonAction" });
            Put(model, UniversalInputId.RightTrigger, new JObject
            {
                ["ActionMode"] = "TriggerDualStageAction", ["Settings"] = new JObject { ["DualStageMode"] = "ExclusiveButtons", ["DeadZone"] = 0.5 },
            });
            JsmRig rig = JsmRig.FromModel(model, Capabilities(false));
            rig.Tick().SetTrigger(UniversalInputId.LeftTrigger, 1).SetTrigger(UniversalInputId.RightTrigger, 0.75).Tick(2);
            Assert.IsTrue(rig.Mapper.IsButtonActive(JoypadActionCodes.AxisLTrigger));
            Assert.IsFalse(rig.Mapper.IsButtonActive(JoypadActionCodes.LTFullPull));
            Assert.IsTrue(rig.Mapper.IsButtonActive(JoypadActionCodes.AxisRTrigger));
            Assert.IsFalse(rig.Mapper.IsButtonActive(JoypadActionCodes.RTFullPull));
            rig.SetTrigger(UniversalInputId.RightTrigger, 1).Tick(2);
            Assert.IsFalse(rig.Mapper.IsButtonActive(JoypadActionCodes.AxisRTrigger), "The full stage replaces the soft stage.");
            Assert.IsTrue(rig.Mapper.IsButtonActive(JoypadActionCodes.RTFullPull));
            rig.Mapper.Stop(true);
            Assert.IsFalse(rig.Mapper.IsButtonActive(JoypadActionCodes.AxisLTrigger));
            Assert.IsFalse(rig.Mapper.IsButtonActive(JoypadActionCodes.AxisRTrigger));
            Assert.IsFalse(rig.Mapper.IsButtonActive(JoypadActionCodes.RTFullPull));
        }

        [TestMethod]
        public void Templates_SaveIdenticallyWithAndWithoutClickCapabilities()
        {
            foreach ((string name, UniversalProfile profile) in Templates())
            {
                string before = UniversalProfileSerializer.Serialize(profile);
                foreach (bool click in new[] { false, true })
                {
                    JsmRig rig = JsmRig.FromModel(profile, Capabilities(click));
                    Assert.AreEqual(before, UniversalProfileSerializer.Serialize(rig.Mapper.CompiledProfile.SourceProfile), name);
                    Assert.AreEqual(before, UniversalProfileSerializer.Serialize(profile), name);
                }
            }
            Assert.AreEqual(26, Templates().Count());
            Assert.AreEqual(8, NotMigrated.Count);
        }
    }
}

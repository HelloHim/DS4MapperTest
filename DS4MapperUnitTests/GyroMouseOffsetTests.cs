using System.Reflection;
using DS4MapperTest;
using DS4MapperTest.GyroActions;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.SteamControllerLibrary;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using DS4MapperUnitTests.Jsm;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests
{
    // The constant gyro mouse offset (GyroSensDefinition.mouseOffset, 0.3 counts added to any non
    // zero motion) is a plain UI setting, off unless a profile stores "UseMouseOffset": true.
    // JSM text never reads or writes it.
    [TestClass]
    public class GyroMouseOffsetTests
    {
        private const double FRAME_TIME = 0.004;
        private const double YAW_DPS = 20.0;

        // --- Serializer ------------------------------------------------------------------

        private static GyroMouseSerializer DeserializeGyroMouse(string settingsJson)
        {
            string json = @"{
              ""Id"": 0,
              ""ActionMode"": ""GyroMouseAction"",
              ""Settings"": " + settingsJson + @"
            }";

            GyroMouseSerializer serializer = new();
            JsonConvert.PopulateObject(json, serializer);
            serializer.PopulateMap();
            return serializer;
        }

        private static string SerializeSettings(GyroMouse action)
        {
            return JsonConvert.SerializeObject(new GyroMouseSerializer.GyroMouseSettings(action));
        }

        [TestMethod]
        public void NewActionHasTheOffsetOff()
        {
            Assert.IsFalse(new GyroMouse().mouseParams.useMouseOffset);
            Assert.AreEqual(GyroMouseParams.USE_MOUSE_OFFSET_DEFAULT, new GyroMouse().mouseParams.useMouseOffset);
        }

        [TestMethod]
        [DataRow(@"{ ""Sensitivity"": 5.0 }")]
        [DataRow(@"{ ""UseMouseOffset"": false }")]
        public void AbsentOrFalseLoadsOff_AndIsNotWritten(string settings)
        {
            GyroMouse action = (GyroMouse)DeserializeGyroMouse(settings).MapAction;

            Assert.IsFalse(action.mouseParams.useMouseOffset);
            Assert.IsFalse(SerializeSettings(action).Contains("UseMouseOffset"));
        }

        [TestMethod]
        public void TrueIsWrittenAndLoadsBackOn()
        {
            GyroMouse action = (GyroMouse)DeserializeGyroMouse(@"{ ""UseMouseOffset"": true }").MapAction;
            Assert.IsTrue(action.mouseParams.useMouseOffset);
            Assert.IsTrue(action.ChangedProperties.Contains(GyroMouse.PropertyKeyStrings.USE_MOUSE_OFFSET));

            string json = SerializeSettings(action);
            StringAssert.Contains(json, "\"UseMouseOffset\":true");
            Assert.IsTrue(((GyroMouse)DeserializeGyroMouse(json).MapAction).mouseParams.useMouseOffset);
        }

        // A layer can turn the offset off under a parent that has it on; that false is kept.
        [TestMethod]
        public void LayeredActionKeepsAnExplicitOffUnderAParentWithItOn()
        {
            GyroMouse parent = new();
            parent.mouseParams.useMouseOffset = true;
            parent.ChangedProperties.Add(GyroMouse.PropertyKeyStrings.USE_MOUSE_OFFSET);

            GyroMouse child = new();
            child.SoftCopyFromParent(parent);
            Assert.IsTrue(child.mouseParams.useMouseOffset, "inherits the parent's value");

            child.mouseParams.useMouseOffset = false;
            child.ChangedProperties.Add(GyroMouse.PropertyKeyStrings.USE_MOUSE_OFFSET);
            StringAssert.Contains(SerializeSettings(child), "\"UseMouseOffset\":false");
        }

        [TestMethod]
        public void UseMouseOffsetIsAnInheritableProperty()
        {
            GyroMouse parent = new();
            parent.mouseParams.useMouseOffset = true;

            GyroMouse changedChild = new();
            changedChild.ChangedProperties.Add(GyroMouse.PropertyKeyStrings.USE_MOUSE_OFFSET);
            changedChild.SoftCopyFromParent(parent);

            Assert.IsFalse(changedChild.mouseParams.useMouseOffset, "a child that set its own value keeps it");
        }

        // --- Output --------------------------------------------------------------------------

        private static double RunFrame(GyroMouse action)
        {
            TestMapper mapper = new();
            SteamControllerState state = new() { timeElapsed = FRAME_TIME };
            typeof(TestMapper).GetField("currentMapperState", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(mapper, state);

            GyroEventFrame frame = new()
            {
                AngGyroYaw = YAW_DPS,
                timeElapsed = FRAME_TIME,
            };
            action.Prepare(mapper, ref frame);

            return (double)typeof(GyroMouse).GetField("xMotion", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(action);
        }

        // The app's real definition (mouseOffset 0.3), as the mapper assigns it.
        private static GyroMouse ActionWithAppDefinition(bool useMouseOffset)
        {
            GyroMouse action = new();
            action.GyroSensDefinition = new GyroSensDefinition(UniversalLegacyBindingMap.CreateGyroDefinitions()["Gyroscope"]);
            action.mouseParams.useMouseOffset = useMouseOffset;
            return action;
        }

        // 20 deg/s for 4 ms with the app defaults (sensitivity 4, dead zone 0.2, RWC 45.4545,
        // in-game sens 0.54): 84.175 * 4 * (19.8 * 0.004) = 26.66664 counts.
        [TestMethod]
        public void OffsetOn_EqualsTheOldBehaviourExactly()
        {
            Assert.AreEqual(0.3, UniversalLegacyBindingMap.CreateGyroDefinitions()["Gyroscope"].mouseOffset);
            Assert.AreEqual(26.66664 + 0.3, RunFrame(ActionWithAppDefinition(true)), 1e-9);
        }

        [TestMethod]
        public void OffsetOff_HasNoConstantTerm()
        {
            Assert.AreEqual(26.66664, RunFrame(ActionWithAppDefinition(false)), 1e-9);

            GyroMouse still = ActionWithAppDefinition(false);
            TestMapper mapper = new();
            typeof(TestMapper).GetField("currentMapperState", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(mapper, new SteamControllerState { timeElapsed = FRAME_TIME });
            GyroEventFrame frame = new() { AngGyroYaw = 0.0, timeElapsed = FRAME_TIME };
            still.Prepare(mapper, ref frame);
            Assert.AreEqual(0.0, (double)typeof(GyroMouse).GetField("xMotion", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(still));
        }

        [TestMethod]
        public void TheOffsetIsTheOnlyDifference()
        {
            Assert.AreEqual(0.3, RunFrame(ActionWithAppDefinition(true)) - RunFrame(ActionWithAppDefinition(false)), 1e-9);
        }

        // --- Classic editor save -------------------------------------------------------------

        private static UniversalMapper MapperFor(UniversalProfile profile)
        {
            ControllerCapabilities allInputsSupported = new ControllerCapabilities(
                ControllerDisplayInfo.Unknown(),
                UniversalInputCatalog.All.Select(metadata =>
                    new ControllerInputDescriptor(metadata.Id, metadata.ValueKind, isSupported: true)));
            UniversalDeviceIdentity deviceIdentity = new UniversalDeviceIdentity("offline-offset-test", Guid.NewGuid().ToString("N"));
            UniversalControllerIdentity identity = new UniversalControllerIdentity(
                Guid.NewGuid(), "offline-offset-test", deviceIdentity.BackendSessionId, deviceIdentity, DateTimeOffset.UtcNow);
            UniversalController controller = new UniversalController(
                identity, allInputsSupported, UniversalControllerStateSnapshot.Disconnected());
            return new UniversalMapper(controller, profile.Clone());
        }

        private static GyroMouse LiveGyroMouse(UniversalMapper mapper)
        {
            return mapper.ActionProfile.ActionSets[0].DefaultActionLayer.normalActionDict.Values.OfType<GyroMouse>().Single();
        }

        private static JObject SavedGyroSettings(UniversalProfile saved)
        {
            return (JObject)saved.ActionSets[0].Layers[0].Actions
                .Single(item => item.Value<string>("type") == "GyroMouseAction")["payload"]["Settings"];
        }

        // The gyro view model needs a running WPF dispatcher, so the edit is made the way its
        // UseMouseOffset setter makes it (value plus ChangedProperties), then saved through the
        // classic editor's projector and loaded into a new mapper.
        [TestMethod]
        public void ClassicEditorSave_KeepsTheSettingThroughSaveAndReload()
        {
            ProfileSerializer.EventInputMapper = new SendInputMapping();
            UniversalProfile source = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "GYRO_SENS = 1").Model;
            UniversalMapper mapper = MapperFor(source);
            try
            {
                GyroMouse live = LiveGyroMouse(mapper);
                Assert.IsFalse(live.mouseParams.useMouseOffset, "a profile without the key runs without the offset");
                Assert.AreEqual(0.3, live.GyroSensDefinition.mouseOffset, "the mapper still supplies the amount");

                live.mouseParams.useMouseOffset = true;
                live.ChangedProperties.Add(GyroMouse.PropertyKeyStrings.USE_MOUSE_OFFSET);
                UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(mapper, mapper.ActionProfile, source);

                Assert.AreEqual(true, SavedGyroSettings(saved).Value<bool>("UseMouseOffset"));
                UniversalMapper reloaded = MapperFor(saved);
                try
                {
                    Assert.IsTrue(LiveGyroMouse(reloaded).mouseParams.useMouseOffset);
                }
                finally
                {
                    reloaded.Stop(finalSync: false);
                }
            }
            finally
            {
                mapper.Stop(finalSync: false);
            }
        }

        [TestMethod]
        public void ClassicEditorSave_WithoutTheSettingWritesNoKey()
        {
            ProfileSerializer.EventInputMapper = new SendInputMapping();
            UniversalProfile source = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "GYRO_SENS = 1").Model;
            UniversalMapper mapper = MapperFor(source);
            try
            {
                UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(mapper, mapper.ActionProfile, source);
                Assert.IsNull(SavedGyroSettings(saved)["UseMouseOffset"]);
            }
            finally
            {
                mapper.Stop(finalSync: false);
            }
        }

        // --- JSM never sees it ---------------------------------------------------------------

        private static UniversalProfile WithGyroOffset(bool? useMouseOffset)
        {
            UniversalProfile profile = JsmMergeTestKit.Baseline();
            JObject settings = new JObject { ["DeadZone"] = 0.2, ["Sensitivity"] = 4.0 };
            if (useMouseOffset.HasValue) settings["UseMouseOffset"] = useMouseOffset.Value;
            JObject payload = new JObject { ["Id"] = 7, ["ActionMode"] = "GyroMouseAction", ["Settings"] = settings };
            profile.ActionSets[0].Layers[0].Actions.Add(new JObject { ["id"] = 7, ["type"] = "GyroMouseAction", ["payload"] = payload });
            profile.Bindings.Add(new UniversalProfileBinding { ActionSet = 0, ActionLayer = 0, Input = UniversalInputId.Gyroscope, ValueKind = UniversalInputValueKind.Gyroscope, Action = 7, LegacyInput = "Gyroscope" });
            return profile;
        }

        private const string EveryGyroLine =
            "GYRO_SENS = 2 1\nMIN_GYRO_SENS = 1\nMAX_GYRO_SENS = 3\nMIN_GYRO_THRESHOLD = 5\nMAX_GYRO_THRESHOLD = 50\n" +
            "GYRO_SPACE = PLAYER_TURN\nMOUSE_X_FROM_GYRO_AXIS = Z\nMOUSE_Y_FROM_GYRO_AXIS = NONE\nGYRO_AXIS_X = INVERTED\n" +
            "GYRO_AXIS_Y = -1\nGYRO_ON = ZR\nREAL_WORLD_CALIBRATION = 5.3333\nIN_GAME_SENS = 1";

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        [DataRow(null)]
        public void MergingTextNeverChangesTheSetting(bool? stored)
        {
            UniversalProfile merged = JsmMergeTestKit.Merge(WithGyroOffset(stored), EveryGyroLine).Model;
            JToken value = JsmMergeTestKit.PayloadOf(merged, UniversalInputId.Gyroscope)["Settings"]["UseMouseOffset"];

            if (stored.HasValue)
            {
                Assert.AreEqual(stored.Value, value.Value<bool>());
            }
            else
            {
                Assert.IsNull(value, "the text does not add the key");
            }

            UniversalProfile again = JsmMergeTestKit.Merge(merged, EveryGyroLine + "\nGYRO_SENS = 0").Model;
            Assert.IsTrue(JToken.DeepEquals(value,
                JsmMergeTestKit.PayloadOf(again, UniversalInputId.Gyroscope)["Settings"]["UseMouseOffset"]));
        }

        [TestMethod]
        public void TheJsmBaselineDoesNotWriteIt()
        {
            Assert.IsNull(JsmGyroProjection.CreateBaselineGyroPayload()["Settings"]["UseMouseOffset"]);
            UniversalProfile created = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), EveryGyroLine).Model;
            Assert.IsNull(JsmMergeTestKit.PayloadOf(created, UniversalInputId.Gyroscope)["Settings"]["UseMouseOffset"]);
        }

        [TestMethod]
        public void NoJsmCommandOrDiagnosticIsAboutIt()
        {
            Assert.IsFalse(JsmCommandTable.Default.All.Any(command =>
                command.Info.Name.Contains("MOUSE_OFFSET") ||
                (command.Info.Help ?? string.Empty).Contains("UseMouseOffset")));
            JsmMergeResult result = JsmMergeTestKit.Merge(WithGyroOffset(true), EveryGyroLine);
            Assert.IsFalse(result.Report.Render().Contains("Offset", StringComparison.OrdinalIgnoreCase), result.Report.Render());
            Assert.IsFalse(result.Diagnostics.Any(d => (d.Message ?? string.Empty).Contains("offset", StringComparison.OrdinalIgnoreCase)));
        }

        // --- Templates -------------------------------------------------------------------------

        // No template stores the key, so every template keeps saving without it (and runs with
        // the offset off).
        [TestMethod]
        public void EveryTemplate_StoresNoKeyAndSavesWithoutIt()
        {
            foreach (string file in TemplateProfileRoundTripTests.TemplateFiles())
            {
                string text = File.ReadAllText(file);
                Assert.IsFalse(text.Contains("UseMouseOffset"), file);
                Assert.IsFalse(TemplateProfileRoundTripTests.Save(text).ToString(Formatting.None).Contains("UseMouseOffset"), file);
            }
        }
    }
}

using DS4MapperTest;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.StickActions;
using DS4MapperTest.StickModifiers;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Editor;
using DS4MapperTest.Universal.Mapping;
using DS4MapperTest.Universal.Profiles;
using DS4MapperTest.ViewModels.StickActionPropViewModels;
using DS4MapperUnitTests.Jsm;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests
{
    // The "Circular dead zone" setting of the Aim (StickMouseAction) and directional pad
    // (StickPadAction) sticks: off unless a profile stores "CircularDeadZone": true, and then the
    // dead zone and the max zone are applied to the stick's distance from the centre with the
    // direction kept (JoyShockMapper's processDeadZones, JSM_PLAN.md G19).
    [TestClass]
    public class StickCircularDeadZoneTests
    {
        // --- The dead zone itself ------------------------------------------------------------

        private static (double X, double Y) Calc(StickDeadZone deadZone, double x, double y)
        {
            // The actions pass the axis end on the side the stick is on (negative below the centre).
            deadZone.CalcOutValues(UniversalLegacyBindingMap.ScaleStickAxis(x), UniversalLegacyBindingMap.ScaleStickAxis(y),
                x < 0 ? -30000 : 30000, y < 0 ? -30000 : 30000, out double outX, out double outY);
            return (outX, outY);
        }

        private static StickDefinition Definition() =>
            new StickDefinition(new StickDefinition.StickAxisData(), new StickDefinition.StickAxisData(), StickActionCodes.Empty);

        private static StickDeadZone Circular(double deadZone = 0.15, double maxZone = 0.9)
        {
            return new StickDeadZone(deadZone, maxZone, 0.0) { CircularDeadZone = true };
        }

        [TestMethod]
        public void NewDeadZonesAndActionsHaveItOff()
        {
            Assert.IsFalse(new StickDeadZone(0.1, 1.0, 0.0).CircularDeadZone);
            Assert.IsFalse(new StickMouse().DeadMod.CircularDeadZone);
            Assert.IsFalse(new StickPadAction().DeadMod.CircularDeadZone);
        }

        // Off: the original per axis shape (values pinned by JsmStickSpikeTests.SpikeB).
        [TestMethod]
        public void Off_KeepsTheOriginalShape()
        {
            StickDeadZone off = new StickDeadZone(0.15, 0.9, 0.0);
            (double x, double y) = Calc(off, Math.Sqrt(0.5), Math.Sqrt(0.5));
            Assert.AreEqual(1.0706, Math.Sqrt(x * x + y * y), 1e-3);
            (x, y) = Calc(off, 1.0, 1.0);
            Assert.AreEqual(Math.Sqrt(2.0), Math.Sqrt(x * x + y * y), 1e-9);
        }

        [TestMethod]
        public void On_ScalesTheDistanceAndKeepsTheDirection()
        {
            StickDeadZone on = Circular();

            // Inside the dead zone: nothing, and not in the safe zone.
            Assert.AreEqual((0.0, 0.0), Calc(on, 0.1, 0.1));
            Assert.IsFalse(on.inSafeZone);

            // Half deflection on the diagonal: (0.5 - 0.15) / (0.9 - 0.15) = 0.4667, at 45 degrees.
            (double x, double y) = Calc(on, 0.5 * Math.Sqrt(0.5), 0.5 * Math.Sqrt(0.5));
            Assert.IsTrue(on.inSafeZone);
            Assert.AreEqual(0.35 / 0.75, Math.Sqrt(x * x + y * y), 1e-4);
            Assert.AreEqual(45.0, Math.Atan2(y, x) * 180.0 / Math.PI, 1e-2);

            // Full deflection on the diagonal and a square gate corner: length 1.
            (x, y) = Calc(on, Math.Sqrt(0.5), Math.Sqrt(0.5));
            Assert.AreEqual(1.0, Math.Sqrt(x * x + y * y), 1e-9);
            (x, y) = Calc(on, 1.0, 1.0);
            Assert.AreEqual(1.0, Math.Sqrt(x * x + y * y), 1e-9);

            // 30 degrees at half deflection stays at 30 degrees; negative directions keep their sign.
            (x, y) = Calc(on, -0.5 * Math.Cos(Math.PI / 6), -0.5 * Math.Sin(Math.PI / 6));
            Assert.AreEqual(-150.0, Math.Atan2(y, x) * 180.0 / Math.PI, 1e-2);

            // On an axis it is the same ramp as before.
            StickDeadZone off = new StickDeadZone(0.15, 0.9, 0.0);
            foreach (double v in new[] { 0.16, 0.3, 0.5, 0.75, 0.89, 0.95, 1.0 })
            {
                Assert.AreEqual(Calc(off, v, 0).X, Calc(on, v, 0).X, 1e-9, "x " + v);
                Assert.AreEqual(Calc(off, 0, -v).Y, Calc(on, 0, -v).Y, 1e-9, "y " + v);
            }
        }

        [TestMethod]
        public void On_IgnoresTheSplitAxisDeadZones()
        {
            StickDeadZone on = Circular();
            on.SeparateAxisDeadZones = true;
            on.DeadZoneX = 0.5;
            on.DeadZoneY = 0.05;
            Assert.AreEqual(Calc(Circular(), 0.3, 0.2), Calc(on, 0.3, 0.2));
        }

        [TestMethod]
        public void TheCopyConstructorCopiesIt()
        {
            Assert.IsTrue(new StickDeadZone(Circular()).CircularDeadZone);
            Assert.IsFalse(new StickDeadZone(new StickDeadZone(0.1, 1.0, 0.0)).CircularDeadZone);
        }

        // --- Serializer --------------------------------------------------------------------

        private static StickMouse LoadMouse(string settingsJson)
        {
            StickMouseSerializer serializer = new StickMouseSerializer();
            JsonConvert.PopulateObject(@"{ ""Id"": 0, ""ActionMode"": ""StickMouseAction"", ""Settings"": " + settingsJson + " }", serializer);
            serializer.PopulateMap();
            return (StickMouse)serializer.MapAction;
        }

        private static StickPadAction LoadPad(string settingsJson)
        {
            StickPadActionSerializer serializer = new StickPadActionSerializer();
            JsonConvert.PopulateObject(@"{ ""Id"": 0, ""ActionMode"": ""StickPadAction"", ""Bindings"": {}, ""Settings"": " + settingsJson + " }", serializer);
            serializer.PopulateMap();
            return (StickPadAction)serializer.MapAction;
        }

        private static string MouseSettings(StickMouse action) =>
            JsonConvert.SerializeObject(new StickMouseSerializer.StickMouseSettings(action));

        private static string PadSettings(StickPadAction action) =>
            JsonConvert.SerializeObject(new StickPadActionSerializer.StickPadActionSettings(action));

        [TestMethod]
        [DataRow(@"{ ""DeadZone"": 0.2 }")]
        [DataRow(@"{ ""CircularDeadZone"": false }")]
        public void AbsentOrFalseLoadsOff_AndIsNotWritten(string settings)
        {
            StickMouse mouse = LoadMouse(settings);
            Assert.IsFalse(mouse.DeadMod.CircularDeadZone);
            Assert.IsFalse(MouseSettings(mouse).Contains("CircularDeadZone"));

            StickPadAction pad = LoadPad(settings);
            Assert.IsFalse(pad.DeadMod.CircularDeadZone);
            Assert.IsFalse(PadSettings(pad).Contains("CircularDeadZone"));
        }

        [TestMethod]
        public void TrueIsWrittenAndLoadsBackOn()
        {
            StickMouse mouse = LoadMouse(@"{ ""CircularDeadZone"": true }");
            Assert.IsTrue(mouse.DeadMod.CircularDeadZone);
            Assert.IsTrue(mouse.ChangedProperties.Contains(StickMouse.PropertyKeyStrings.CIRCULAR_DEAD_ZONE));
            string json = MouseSettings(mouse);
            StringAssert.Contains(json, "\"CircularDeadZone\":true");
            Assert.IsTrue(LoadMouse(json).DeadMod.CircularDeadZone);

            StickPadAction pad = LoadPad(@"{ ""CircularDeadZone"": true }");
            Assert.IsTrue(pad.DeadMod.CircularDeadZone);
            Assert.IsTrue(pad.ChangedProperties.Contains(StickPadAction.PropertyKeyStrings.CIRCULAR_DEAD_ZONE));
            json = PadSettings(pad);
            StringAssert.Contains(json, "\"CircularDeadZone\":true");
            Assert.IsTrue(LoadPad(json).DeadMod.CircularDeadZone);
        }

        // --- Layers and copies -------------------------------------------------------------

        [TestMethod]
        public void LayeredActionsInheritIt_AndKeepAnExplicitOff()
        {
            StickMouse parentMouse = new StickMouse(Definition());
            parentMouse.DeadMod.CircularDeadZone = true;
            StickMouse childMouse = new StickMouse(Definition());
            childMouse.SoftCopyFromParent(parentMouse);
            Assert.IsTrue(childMouse.DeadMod.CircularDeadZone, "inherits the parent's value");

            childMouse.DeadMod.CircularDeadZone = false;
            childMouse.ChangedProperties.Add(StickMouse.PropertyKeyStrings.CIRCULAR_DEAD_ZONE);
            StringAssert.Contains(MouseSettings(childMouse), "\"CircularDeadZone\":false");

            StickMouse ownMouse = new StickMouse(Definition());
            ownMouse.ChangedProperties.Add(StickMouse.PropertyKeyStrings.CIRCULAR_DEAD_ZONE);
            ownMouse.SoftCopyFromParent(parentMouse);
            Assert.IsFalse(ownMouse.DeadMod.CircularDeadZone, "a child that set its own value keeps it");

            StickPadAction parentPad = new StickPadAction();
            parentPad.DeadMod.CircularDeadZone = true;
            StickPadAction childPad = new StickPadAction();
            childPad.SoftCopyFromParent(parentPad);
            Assert.IsTrue(childPad.DeadMod.CircularDeadZone);

            childPad.DeadMod.CircularDeadZone = false;
            childPad.ChangedProperties.Add(StickPadAction.PropertyKeyStrings.CIRCULAR_DEAD_ZONE);
            StringAssert.Contains(PadSettings(childPad), "\"CircularDeadZone\":false");
        }

        [TestMethod]
        public void DuplicatesCarryIt()
        {
            StickMouse mouse = new StickMouse(Definition());
            mouse.DeadMod.CircularDeadZone = true;
            Assert.IsTrue(((StickMouse)mouse.DuplicateAction()).DeadMod.CircularDeadZone);
            Assert.IsTrue(new StickMouse(mouse).DeadMod.CircularDeadZone);

            StickPadAction pad = new StickPadAction();
            pad.DeadMod.CircularDeadZone = true;
            Assert.IsTrue(((StickPadAction)pad.DuplicateAction()).DeadMod.CircularDeadZone);
        }

        // --- Classic editor save -----------------------------------------------------------

        private static UniversalMapper MapperFor(UniversalProfile profile)
        {
            ProfileSerializer.EventInputMapper = new SendInputMapping();
            UniversalController controller = new UniversalController(
                new UniversalControllerIdentity(Guid.NewGuid(), UniversalControllerBackendIds.Sdl3, "circular dead zone",
                    new UniversalDeviceIdentity(UniversalControllerBackendIds.Sdl3, "circular dead zone"), DateTimeOffset.UnixEpoch),
                JsmRig.Capabilities(),
                UniversalControllerStateSnapshot.Disconnected());
            return new UniversalMapper(controller, profile.Clone());
        }

        private static StickMapAction LiveStick(UniversalMapper mapper, string stick) =>
            mapper.ActionProfile.ActionSets[0].DefaultActionLayer.stickActionDict[stick];

        private static JObject SavedSettings(UniversalProfile saved, UniversalInputId stick) =>
            (JObject)JsmMergeTestKit.PayloadOf(saved, stick)["Settings"];

        // The checkbox of each stick panel, through its view model.
        [TestMethod]
        public void ClassicEditorSave_KeepsItThroughSaveAndReload()
        {
            UniversalProfile source = JsmStickKit.ProfileWithRightStick(40, 1, JsmStickKit.AimPayload(360, 360, 0.15, 0.1));
            source = JsmStickKit.WithAction(source, UniversalInputId.LeftStick,
                new JObject { ["ActionMode"] = "StickPadAction", ["Bindings"] = new JObject(), ["Settings"] = new JObject { ["DeadZone"] = 0.15 } });
            UniversalMapper mapper = MapperFor(source);
            try
            {
                StickMouse mouse = (StickMouse)LiveStick(mapper, "RightStick");
                StickPadAction pad = (StickPadAction)LiveStick(mapper, "LeftStick");
                Assert.IsFalse(mouse.DeadMod.CircularDeadZone);
                Assert.IsFalse(pad.DeadMod.CircularDeadZone);

                UniversalProfile untouched = UniversalClassicProfileProjector.BuildUpdatedProfile(mapper, mapper.ActionProfile, source);
                Assert.IsNull(SavedSettings(untouched, UniversalInputId.RightStick)["CircularDeadZone"]);
                Assert.IsNull(SavedSettings(untouched, UniversalInputId.LeftStick)["CircularDeadZone"]);

                // What the editor sets when it opens set 0, layer 0.
                mapper.EditActionSet = mapper.ActionProfile.ActionSets[0];
                mapper.EditLayer = mapper.ActionProfile.ActionSets[0].DefaultActionLayer;
                new StickMousePropViewModel(mapper, mouse).CircularDeadZone = true;
                new StickPadActionPropViewModel(mapper, pad).CircularDeadZone = true;
                Assert.IsTrue(mouse.ChangedProperties.Contains(StickMouse.PropertyKeyStrings.CIRCULAR_DEAD_ZONE));
                Assert.IsTrue(pad.ChangedProperties.Contains(StickPadAction.PropertyKeyStrings.CIRCULAR_DEAD_ZONE));
                UniversalProfile saved = UniversalClassicProfileProjector.BuildUpdatedProfile(mapper, mapper.ActionProfile, source);
                Assert.AreEqual(true, SavedSettings(saved, UniversalInputId.RightStick).Value<bool>("CircularDeadZone"));
                Assert.AreEqual(true, SavedSettings(saved, UniversalInputId.LeftStick).Value<bool>("CircularDeadZone"));

                UniversalMapper reloaded = MapperFor(saved);
                try
                {
                    Assert.IsTrue(((StickMouse)LiveStick(reloaded, "RightStick")).DeadMod.CircularDeadZone);
                    Assert.IsTrue(((StickPadAction)LiveStick(reloaded, "LeftStick")).DeadMod.CircularDeadZone);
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

        // --- Shipped templates -------------------------------------------------------------

        // No template stores the key, so every template saves without it and every stick keeps
        // the original dead zone shape.
        [TestMethod]
        public void EveryTemplate_LoadsAndSavesWithItOff()
        {
            int sticks = 0;
            foreach (string file in TemplateProfileRoundTripTests.TemplateFiles())
            {
                string text = File.ReadAllText(file);
                Assert.IsFalse(text.Contains("CircularDeadZone"), file);
                JObject saved = TemplateProfileRoundTripTests.Save(text);
                Assert.IsFalse(saved.ToString(Formatting.None).Contains("CircularDeadZone"), file);

                foreach (JObject action in saved.Descendants().OfType<JObject>()
                    .Where(o => (string)o["ActionMode"] == "StickMouseAction" || (string)o["ActionMode"] == "StickPadAction"))
                {
                    sticks++;
                    Assert.IsNull(action["Settings"]?["CircularDeadZone"], file);
                }
            }

            Assert.IsTrue(sticks > 0, "templates hold Aim or pad sticks");
        }
    }
}

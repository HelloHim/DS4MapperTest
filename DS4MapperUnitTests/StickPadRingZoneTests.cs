using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using DS4MapperTest;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.StickActions;

namespace DS4MapperUnitTests
{
    [TestClass]
    public class StickPadRingZoneTests
    {
        private const int FULL = 30000;
        private const double DEAD_ZONE = 0.30;

        // The ring zone is measured after the dead zone: 0 at the dead zone edge, 1 at full
        // tilt. With a 0.30 dead zone and a stick pushed to raw fraction f, that is
        // (f - 0.30) / 0.70, so these raw pushes land at roughly:
        //   0.20 -> inside the dead zone     0.50 -> 0.29     0.80 -> 0.71
        //   0.90 -> 0.86                     1.00 -> 1.00

        // --- Zone rule -----------------------------------------------------------------

        [TestMethod]
        public void OutsideTheRealDeadZone_FiresFromTheZoneOutwards()
        {
            Assert.IsFalse(StickPadAction.RingZone.IsActive(false, 0.7, true, 0.69));
            Assert.IsTrue(StickPadAction.RingZone.IsActive(false, 0.7, true, 0.70));
            Assert.IsTrue(StickPadAction.RingZone.IsActive(false, 0.7, true, 1.0));
        }

        [TestMethod]
        public void Inverted_FiresBetweenTheDeadZoneAndTheZone()
        {
            Assert.IsTrue(StickPadAction.RingZone.IsActive(true, 0.7, true, 0.01));
            Assert.IsTrue(StickPadAction.RingZone.IsActive(true, 0.7, true, 0.69));
            Assert.IsFalse(StickPadAction.RingZone.IsActive(true, 0.7, true, 0.70));
            Assert.IsFalse(StickPadAction.RingZone.IsActive(true, 0.7, true, 1.0));
        }

        [TestMethod]
        public void InsideTheRealDeadZone_NothingFiresWhateverTheZoneValue()
        {
            foreach (bool invert in new[] { false, true })
            {
                foreach (double zone in new[] { 0.0, 0.1, 0.3, 0.7, 1.0 })
                {
                    foreach (double magnitude in new[] { 0.0, 0.05, 0.5, 1.0 })
                    {
                        Assert.IsFalse(
                            StickPadAction.RingZone.IsActive(invert, zone, false, magnitude),
                            $"invert={invert} zone={zone} magnitude={magnitude}");
                    }
                }
            }
        }

        // --- Running action ----------------------------------------------------------------

        private static StickPadAction CreateAction()
        {
            StickDefinition.StickAxisData axis = new()
            {
                min = -FULL,
                max = FULL,
                mid = 0,
                hard_max = 32767,
                hard_min = -32767,
            };
            StickPadAction action = new(new StickDefinition(axis, axis, StickActionCodes.LS));
            action.DeadMod.DeadZone = DEAD_ZONE;
            return action;
        }

        private static OutputActionData BindRing(AxisDirButton button, int code)
        {
            OutputActionData output = new(OutputActionData.ActionType.Keyboard, code);
            button.ActionFuncs.Add(new NormalPressFunc(output));
            return output;
        }

        private static void Push(StickPadAction action, TestMapper mapper, double fraction)
        {
            action.Prepare(mapper, (int)(FULL * fraction), 0);
            action.Event(mapper);
        }

        [TestMethod]
        public void OuterRing_HeldWhilePushedBeyondTheZoneAndReleasedWhenBackedOff()
        {
            StickPadAction action = CreateAction();
            OutputActionData output = BindRing(action.OuterRingButton, 0x58);
            TestMapper mapper = new();

            Push(action, mapper, 0.5);
            Assert.IsFalse(output.activatedEvent, "Not far enough yet.");

            Push(action, mapper, 0.9);
            Assert.IsTrue(output.activatedEvent, "Beyond the zone the key is held.");
            Push(action, mapper, 1.0);
            Assert.IsTrue(output.activatedEvent, "And stays held at full tilt.");

            Push(action, mapper, 0.5);
            Assert.IsFalse(output.activatedEvent, "Released once back inside the zone.");
        }

        [TestMethod]
        public void InvertedOuterRing_HeldOnlyBetweenTheDeadZoneAndTheZone()
        {
            StickPadAction action = CreateAction();
            action.OuterRingInvert = true;
            OutputActionData output = BindRing(action.OuterRingButton, 0x58);
            TestMapper mapper = new();

            Push(action, mapper, 0.2);
            Assert.IsFalse(output.activatedEvent, "Inside the real dead zone nothing fires.");

            Push(action, mapper, 0.5);
            Assert.IsTrue(output.activatedEvent, "Between the dead zone and the zone it fires.");

            Push(action, mapper, 0.9);
            Assert.IsFalse(output.activatedEvent, "Beyond the zone an inverted ring stops.");

            Push(action, mapper, 0.2);
            Assert.IsFalse(output.activatedEvent);
        }

        [TestMethod]
        public void ZoneOfZero_StillNeverFiresInsideTheRealDeadZone()
        {
            StickPadAction action = CreateAction();
            action.OuterRingDeadZone = 0.0;
            OutputActionData output = BindRing(action.OuterRingButton, 0x58);
            TestMapper mapper = new();

            Push(action, mapper, 0.2);
            Assert.IsFalse(output.activatedEvent, "0.2 is inside the 0.30 real dead zone.");

            Push(action, mapper, 0.4);
            Assert.IsTrue(output.activatedEvent, "Once out of the dead zone it is past a zone of 0.");
        }

        [TestMethod]
        public void InvertedZoneOfZero_NeverFires()
        {
            StickPadAction action = CreateAction();
            action.OuterRingDeadZone = 0.0;
            action.OuterRingInvert = true;
            OutputActionData output = BindRing(action.OuterRingButton, 0x58);
            TestMapper mapper = new();

            foreach (double fraction in new[] { 0.1, 0.25, 0.4, 0.9, 1.0 })
            {
                Push(action, mapper, fraction);
                Assert.IsFalse(output.activatedEvent, $"fraction {fraction}");
            }
        }

        [TestMethod]
        public void InnerRing_DefaultsToHeldOnALightPushLikeJoyShockMapper()
        {
            StickPadAction action = CreateAction();
            OutputActionData output = BindRing(action.InnerRingButton, 0x41);
            TestMapper mapper = new();

            Push(action, mapper, 0.2);
            Assert.IsFalse(output.activatedEvent, "Inside the dead zone.");

            Push(action, mapper, 0.5);
            Assert.IsTrue(output.activatedEvent, "Out of the dead zone but short of the zone.");

            Push(action, mapper, 0.9);
            Assert.IsFalse(output.activatedEvent, "Past the zone.");
        }

        [TestMethod]
        public void InnerAndOuterRingsAreIndependentZones()
        {
            StickPadAction action = CreateAction();
            action.InnerRingInvert = false;
            action.InnerRingDeadZone = 0.5;
            action.OuterRingDeadZone = 0.9;
            OutputActionData inner = BindRing(action.InnerRingButton, 0x41);
            OutputActionData outer = BindRing(action.OuterRingButton, 0x42);
            TestMapper mapper = new();

            Push(action, mapper, 0.5);
            Assert.IsFalse(inner.activatedEvent);
            Assert.IsFalse(outer.activatedEvent);

            Push(action, mapper, 0.8);
            Assert.IsTrue(inner.activatedEvent, "Past the inner zone only.");
            Assert.IsFalse(outer.activatedEvent);

            Push(action, mapper, 1.0);
            Assert.IsTrue(inner.activatedEvent, "Past both zones.");
            Assert.IsTrue(outer.activatedEvent);
        }

        [TestMethod]
        public void UnboundRing_DoesNothing()
        {
            StickPadAction action = CreateAction();
            TestMapper mapper = new();

            Push(action, mapper, 1.0);
            Push(action, mapper, 0.5);

            Assert.AreEqual(0, action.OuterRingButton.ActionFuncs.Count);
        }

        [TestMethod]
        public void ZoneValuesAreClampedToTheStickRange()
        {
            StickPadAction action = CreateAction();
            action.OuterRingDeadZone = 5.0;
            action.InnerRingDeadZone = -1.0;

            Assert.AreEqual(1.0, action.OuterRingDeadZone);
            Assert.AreEqual(0.0, action.InnerRingDeadZone);
        }

        [TestMethod]
        public void DefaultsMatchJoyShockMapper()
        {
            StickPadAction action = new();

            // JoyShockMapper: ring radius 0.7, OUTER (beyond) is the default mode, and INNER
            // (inside) is the other, so the inner ring starts out inverted.
            Assert.AreEqual(0.7, action.OuterRingDeadZone);
            Assert.AreEqual(0.7, action.InnerRingDeadZone);
            Assert.IsFalse(action.OuterRingInvert);
            Assert.IsTrue(action.InnerRingInvert);
        }

        // --- Layer inheritance and profiles --------------------------------------------------------

        [TestMethod]
        public void LayeredActionInheritsRingSettingsUntilItChangesThem()
        {
            StickPadAction parent = new();
            parent.OuterRingDeadZone = 0.8;
            parent.OuterRingInvert = true;
            parent.InnerRingDeadZone = 0.4;
            parent.InnerRingInvert = false;

            StickPadAction child = new();
            child.SoftCopyFromParent(parent);

            Assert.AreEqual(0.8, child.OuterRingDeadZone);
            Assert.IsTrue(child.OuterRingInvert);
            Assert.AreEqual(0.4, child.InnerRingDeadZone);
            Assert.IsFalse(child.InnerRingInvert);

            parent.OuterRingDeadZone = 0.6;
            parent.RaiseNotifyPropertyChange(null, StickPadAction.PropertyKeyStrings.OUTER_RING_DEAD_ZONE);
            Assert.AreEqual(0.6, child.OuterRingDeadZone);

            child.OuterRingDeadZone = 0.95;
            child.ChangedProperties.Add(StickPadAction.PropertyKeyStrings.OUTER_RING_DEAD_ZONE);
            parent.OuterRingDeadZone = 0.2;
            parent.RaiseNotifyPropertyChange(null, StickPadAction.PropertyKeyStrings.OUTER_RING_DEAD_ZONE);
            Assert.AreEqual(0.95, child.OuterRingDeadZone);
        }

        [TestMethod]
        public void UntouchedActionWritesNoRingSettingsToTheProfile()
        {
            string json = JsonConvert.SerializeObject(new StickPadActionSerializer(null, new StickPadAction()));

            Assert.IsFalse(json.Contains("Ring"));
        }

        [TestMethod]
        public void RingSettingsAndBindingsRoundTripThroughJson()
        {
            StickPadAction action = new();
            action.Id = 3;
            action.OuterRingDeadZone = 0.85;
            action.OuterRingInvert = true;
            action.InnerRingDeadZone = 0.45;
            action.InnerRingInvert = false;
            foreach (string key in new[]
            {
                StickPadAction.PropertyKeyStrings.OUTER_RING_DEAD_ZONE,
                StickPadAction.PropertyKeyStrings.OUTER_RING_INVERT,
                StickPadAction.PropertyKeyStrings.INNER_RING_DEAD_ZONE,
                StickPadAction.PropertyKeyStrings.INNER_RING_INVERT,
                StickPadAction.PropertyKeyStrings.OUTER_RING_BUTTON,
                StickPadAction.PropertyKeyStrings.INNER_RING_BUTTON,
            })
            {
                action.ChangedProperties.Add(key);
            }

            BindRing(action.OuterRingButton, 0x58);
            BindRing(action.InnerRingButton, 0x41);

            string json = JsonConvert.SerializeObject(new StickPadActionSerializer(null, action));
            JObject parsed = JObject.Parse(json);
            Assert.AreEqual(0.85, parsed["Settings"]?["OuterRingDeadZone"]?.Value<double>());
            Assert.IsNotNull(parsed["OuterRingBinding"]);
            Assert.IsNotNull(parsed["InnerRingBinding"]);

            ProfileSerializer.EventInputMapper = new SendInputMapping();
            StickPadActionSerializer restored = new();
            JsonConvert.PopulateObject(json, restored);
            restored.PopulateMap();

            StickPadAction loaded = (StickPadAction)restored.MapAction;
            Assert.AreEqual(0.85, loaded.OuterRingDeadZone);
            Assert.IsTrue(loaded.OuterRingInvert);
            Assert.AreEqual(0.45, loaded.InnerRingDeadZone);
            Assert.IsFalse(loaded.InnerRingInvert);
            Assert.AreEqual(0x58, loaded.OuterRingButton.ActionFuncs[0].OutputActions[0].OutputCode);
            Assert.AreEqual(0x41, loaded.InnerRingButton.ActionFuncs[0].OutputActions[0].OutputCode);
        }
    }
}

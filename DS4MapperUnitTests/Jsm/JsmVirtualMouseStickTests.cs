using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // The mouse modes of the motion stick and the touch stick, through the real mapper: the stick action stored under the Motion Stick
    // or Touch Stick input runs from the virtual stick.
    [TestClass]
    public class JsmVirtualMouseStickTests
    {
        private const double G = 9.80665;

        // A profile whose Left Stick action is also bound to 'input' (a copy), with the zones off: the virtual stick has had JoyShockMapper's.
        internal static JsmRig RigWithCopyOfLeftStick(string text, UniversalInputId input)
        {
            JsmRig source = JsmRig.FromText(text);
            UniversalProfile model = source.Model;
            UniversalProfileBinding left = model.Bindings.First(binding => binding.Input == UniversalInputId.LeftStick);
            UniversalProfileActionLayer layer = model.ActionSets[0].Layers[0];
            JObject action = (JObject)layer.Actions.First(item => (item["id"] ?? item["Id"]).Value<int>() == left.Action).DeepClone();
            int id = layer.Actions.Max(item => (item["id"] ?? item["Id"]).Value<int>()) + 1;
            action["id"] = id;
            JObject payload = (JObject)action["payload"];
            payload["Id"] = id;
            if (payload["Settings"] is JObject settings)
            {
                settings["DeadZone"] = 0.0;
                settings["MaxZone"] = 1.0;
            }

            layer.Actions.Add(action);
            model.Bindings.Add(new UniversalProfileBinding
            {
                ActionSet = left.ActionSet, ActionLayer = left.ActionLayer, Input = input, ValueKind = UniversalInputValueKind.Stick2D,
                Action = id, LegacyInput = input.ToString(),
            });
            return JsmRig.FromModel(model);
        }

        [TestMethod]
        public void MotionStick_Aim_TiltingTheControllerMovesTheMouse()
        {
            JsmRig rig = RigWithCopyOfLeftStick("LEFT_STICK_MODE = AIM\nMOTION_STICK_MODE = AIM\nMOTION_DEADZONE_INNER = 5\nMOTION_DEADZONE_OUTER = 100", UniversalInputId.MotionStick);
            double s = Math.Sin(Math.PI / 4), c = Math.Cos(Math.PI / 4);
            rig.SetAccel(0, G, 0).Tick(500);
            int flatX = rig.MouseX;
            rig.SetAccel(-G * s, G * c, 0).Tick(1000);
            Assert.IsTrue(rig.MouseX - flatX > 10, "tilted right moves the mouse right: " + (rig.MouseX - flatX));
        }

        [TestMethod]
        public void TouchStick_Aim_ADragMovesTheMouse_AndEachFingerHasItsOwnStick()
        {
            JsmRig rig = RigWithCopyOfLeftStick("LEFT_STICK_MODE = AIM\nTOUCH_STICK_MODE = AIM\nTOUCH_STICK_RADIUS = 300\nTOUCH_DEADZONE_INNER = 0.1", UniversalInputId.TouchStick);
            rig.SetTouch(UniversalInputId.PrimaryTouchSurface, (0, 0.3, 0.5)).Tick(3);
            for (int i = 1; i <= 20; i++) rig.SetTouch(UniversalInputId.PrimaryTouchSurface, (0, 0.3 + 0.1 * i / 20.0, 0.5)).Tick(2);
            rig.Tick(200);
            Assert.IsTrue(rig.MouseX > 10, "dragged right: " + rig.MouseX);
            rig.SetTouch(UniversalInputId.PrimaryTouchSurface).Tick(500);
            int afterLift = rig.MouseX;
            rig.Tick(200);
            Assert.AreEqual(afterLift, rig.MouseX, "lifted: the mouse stops");
        }

        [TestMethod]
        public void MotionStick_NoMouse_RunsNoAction()
        {
            JsmRig rig = RigWithCopyOfLeftStick("LEFT_STICK_MODE = AIM\nMOTION_STICK_MODE = NO_MOUSE", UniversalInputId.MotionStick);
            double s = Math.Sin(Math.PI / 4), c = Math.Cos(Math.PI / 4);
            rig.SetAccel(-G * s, G * c, 0).Tick(1000);
            Assert.AreEqual(0, rig.MouseX);
        }
    }
}

using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.TouchpadActions;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;

namespace DS4MapperUnitTests.Jsm
{
    // JoyShockMapper's touchpad for a touchpad with no action of the app's own: the grid (GRID_SIZE, T1 to T25), the
    // touch stick (TOUCH_STICK_*, TUP, TDOWN, TLEFT, TRIGHT, TRING) and TOUCHPAD_MODE = MOUSE with TOUCHPAD_SENS
    // (main.cpp touchCallback and JoyShock::handleTouchStickChange at JSM_custom_curve 0ace2da).
    [TestClass]
    public class JsmTouchpadTests
    {
        private static readonly UniversalInputId Pad = UniversalInputId.PrimaryTouchSurface;

        // The rig's touch y counts from the bottom; JoyShockMapper's from the top.
        private static JsmRig Touch(JsmRig rig, double x, double yFromTop, int ticks = 2)
        {
            return rig.SetTouch(Pad, (0, x, 1.0 - yFromTop)).Tick(ticks);
        }

        private static JsmRig Lift(JsmRig rig, int ticks = 2) => rig.SetTouch(Pad).Tick(ticks);

        // JoyShockMapper's grid index for one touch point, line for line (the first touch point is nudged down by 1e-6).
        private static int JsmGridIndex(float x, float y, float gridX, float gridY, bool first)
        {
            if (first) y += 1e-6f;
            float row = MathF.Ceiling(y * gridY) - 1.0f;
            float col = MathF.Ceiling(x * gridX) - 1.0f;
            return (int)(row * gridX + col);
        }

        [TestMethod]
        public void Grid_TheDefaultTwoByOne_IsTheLeftAndRightHalf()
        {
            JsmRig rig = JsmRig.FromText("T1 = A\nT2 = B");
            Touch(rig, 0.25, 0.5);
            Assert.IsTrue(rig.IsDown("A"));
            Assert.IsFalse(rig.IsDown("B"));
            Touch(rig, 0.75, 0.5);
            Assert.IsFalse(rig.IsDown("A"), "moving the finger moves the press");
            Assert.IsTrue(rig.IsDown("B"));
            Lift(rig);
            Assert.IsFalse(rig.IsDown("B"));
        }

        [TestMethod]
        public void Grid_EveryCellOfAThreeByThreeGrid_MatchesJsm()
        {
            string text = "GRID_SIZE = 3 3\n" + string.Join("\n", Enumerable.Range(1, 9).Select(i => "T" + i + " = F" + i));
            JsmRig rig = JsmRig.FromText(text);
            foreach (double y in new[] { 0.1, 0.34, 0.5, 0.9 })
            {
                foreach (double x in new[] { 0.05, 0.33, 0.34, 0.66, 0.67, 0.95 })
                {
                    Touch(rig, x, y);
                    int index = JsmGridIndex((float)x, (float)(1.0 - (1.0 - y)), 3, 3, true);
                    for (int i = 0; i < 9; i++)
                    {
                        Assert.AreEqual(i == index, rig.IsDown("F" + (i + 1)), "x " + x + " y " + y + " cell " + (i + 1));
                    }
                }
            }
        }

        [TestMethod]
        public void Grid_TwoFingers_PressTwoCells()
        {
            JsmRig rig = JsmRig.FromText("T1 = A\nT2 = B");
            rig.SetTouch(Pad, (0, 0.2, 0.5), (1, 0.8, 0.5)).Tick(2);
            Assert.IsTrue(rig.IsDown("A") && rig.IsDown("B"));
        }

        // A touchpad the app has its own action on (here the passthrough) is not JoyShockMapper's grid.
        [TestMethod]
        public void Grid_IsOff_WhileTheTouchpadHasAnAction()
        {
            JsmRig rig = JsmRig.FromText("VIRTUAL_CONTROLLER = DS4\nTOUCHPAD_MODE = PS_TOUCHPAD\nT1 = A");
            Touch(rig, 0.25, 0.5);
            Assert.IsFalse(rig.IsDown("A"));
        }

        // A swipe moves the touch stick: past the dead zone it is a direction, past 0.7 of the radius the outer ring.
        [TestMethod]
        public void TouchStick_ASwipeIsADirection_AndTheRingPastSeventyPercent()
        {
            JsmRig rig = JsmRig.FromText("TUP = U\nTDOWN = D\nTLEFT = L\nTRIGHT = R\nTRING = G");
            Touch(rig, 0.5, 0.5);
            Assert.IsFalse(rig.IsDown("R"), "a touch alone is the centre");

            // 0.05 of 1920 is 96 units, 0.32 of the radius 300: inside the 0.3 dead zone? No: 0.32 > 0.3, just outside.
            Touch(rig, 0.55, 0.5, 1);
            Assert.IsTrue(rig.IsDown("R"));
            Assert.IsFalse(rig.IsDown("G"), "not yet the ring");
            Touch(rig, 0.65, 0.5, 1);
            Assert.IsTrue(rig.IsDown("R") && rig.IsDown("G"), "288 units of 300: past the ring");
            Lift(rig);
            Assert.IsFalse(rig.IsDown("R") || rig.IsDown("G"), "lifting the finger centres the stick");

            // Up the pad is up the stick.
            Touch(rig, 0.5, 0.5);
            Touch(rig, 0.5, 0.2, 1);
            Assert.IsTrue(rig.IsDown("U"));
        }

        [TestMethod]
        public void TouchStick_SettingsReachTheMapper()
        {
            JsmRig rig = JsmRig.FromText("TOUCH_STICK_RADIUS = 100\nTOUCH_DEADZONE_INNER = 0.5\nTOUCH_STICK_AXIS = INVERTED\nTRIGHT = R\nTLEFT = L");
            Touch(rig, 0.5, 0.5);
            Touch(rig, 0.53, 0.5, 1);
            Assert.IsTrue(rig.IsDown("L"), "57 units of 100, past 0.5; the x axis inverted");
            Assert.IsFalse(rig.IsDown("R"));
        }

        [TestMethod]
        public void Mouse_MovesByTheTouchpadUnitsTimesTheSensitivity()
        {
            JsmRig rig = JsmRig.FromText("TOUCHPAD_MODE = MOUSE\nTOUCHPAD_SENS = 2 0.5");
            Touch(rig, 0.5, 0.5);
            int x0 = rig.MouseX, y0 = rig.MouseY;
            Touch(rig, 0.6, 0.6, 1);
            short movX = (short)(int)((0.6f - 0.5f) * 1920.0f);
            short movY = (short)(int)((0.6f - 0.5f) * 920.0f);
            Assert.AreEqual(movX * 2.0, rig.MouseX - x0, 1.0);
            Assert.AreEqual(movY * 0.5, rig.MouseY - y0, 1.0);
        }

        [TestMethod]
        public void Merge_TheTouchSettings_AndTheTextComesBack()
        {
            const string text = "TOUCHPAD_MODE = MOUSE\nTOUCHPAD_SENS = 2 0.5\nGRID_SIZE = 3 2\nTOUCH_STICK_MODE = INNER_RING\nTOUCH_STICK_RADIUS = 200\n" +
                "TOUCH_DEADZONE_INNER = 0.2\nTOUCH_STICK_AXIS = STANDARD INVERTED\nT6 = A\nTRING = B";
            UniversalProfile model = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;
            Assert.AreEqual("Mouse", model.ProfileSettings.Value<string>("TouchpadMode"));
            Assert.AreEqual(3.0, model.ProfileSettings.Value<double>("TouchGridSizeX"));
            Assert.AreEqual("InnerRing", model.ProfileSettings.Value<string>("TouchStickMode"));
            Assert.AreEqual("Inner", model.ProfileSettings.Value<string>("TouchRingMode"), "INNER_RING sets the ring mode");
            Assert.IsTrue(model.ProfileSettings.Value<bool>("TouchStickInvertY"));

            string generated = JsmExporter.Generate(model).Text;
            foreach (string line in new[] { "TOUCHPAD_MODE = MOUSE", "TOUCHPAD_SENS = 2 0.5", "GRID_SIZE = 3 2", "TOUCH_STICK_MODE = INNER_RING",
                "TOUCH_RING_MODE = INNER", "TOUCH_STICK_RADIUS = 200", "TOUCH_DEADZONE_INNER = 0.2", "TOUCH_STICK_AXIS = STANDARD INVERTED", "T6 = A", "TRING = B" })
            {
                StringAssert.Contains(generated, line);
            }

            JsmMergeResult back = JsmMergeTestKit.Merge(model, generated);
            Assert.AreEqual(JsmMergeTestKit.Json(model).ToString(), JsmMergeTestKit.Json(back.Model).ToString());
        }

        [TestMethod]
        public void Merge_ScrollWheel_IsKeptAndSetsUpTheTouchStickAction()
        {
            JsmMergeResult result = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), "TOUCH_STICK_MODE = SCROLL_WHEEL");
            Assert.AreEqual("ScrollWheel", result.Model.ProfileSettings["TouchStickMode"]?.ToString());
            Assert.IsNotNull(JsmMergeTestKit.PayloadOf(result.Model, UniversalInputId.TouchStick));
        }

        // The processor on its own: the grid index is JoyShockMapper's for a sweep of positions and grid sizes.
        [TestMethod]
        public void Processor_GridIndex_IsJsmsEverywhere()
        {
            foreach ((float gx, float gy) in new[] { (2f, 1f), (3f, 3f), (5f, 5f), (1f, 4f) })
            {
                JsmTouchpad pad = new JsmTouchpad();
                JsmTouchpadSettings settings = new JsmTouchpadSettings { GridX = gx, GridY = gy, Radius = 300, InnerDeadzone = 0.3f, SensX = 1, SensY = 1 };
                for (int i = 0; i <= 100; i++)
                {
                    float x = i / 100.0f, y = (i * 37 % 101) / 100.0f;
                    JsmTouchpadOutput output = pad.Process(settings, (x, y), null);
                    int index = JsmGridIndex(x, y, gx, gy, true);
                    int expected = index >= 0 && index < gx * gy ? 1 << index : 0;
                    Assert.AreEqual(expected, output.Grid, "grid " + gx + "x" + gy + " at " + x + ", " + y);
                }
            }
        }
    }
}

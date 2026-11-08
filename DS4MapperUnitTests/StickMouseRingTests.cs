using DS4MapperTest.StickActions;
using DS4MapperUnitTests.Jsm;

namespace DS4MapperUnitTests
{
    [TestClass]
    public class StickMouseRingTests
    {
        [TestMethod]
        public void UsesExpectedDefaults()
        {
            StickMouseRing action = new StickMouseRing();

            // JoyShockMapper's SCREEN_RESOLUTION_X/Y and MOUSE_RING_RADIUS defaults; the app's own dead zone.
            Assert.AreEqual(1920.0, action.ScreenResolutionX);
            Assert.AreEqual(1080.0, action.ScreenResolutionY);
            Assert.AreEqual(128.0, action.RadiusPixels);
            Assert.AreEqual(0.10, action.DeadMod.DeadZone, 1e-9);
            Assert.AreEqual(1.0, action.DeadMod.MaxZone, 1e-9);
        }

        [TestMethod]
        public void RejectsSizesJoyShockMapperWouldNot()
        {
            StickMouseRing action = new StickMouseRing();

            action.ScreenResolutionX = 0.0;
            action.ScreenResolutionY = -10.0;
            Assert.AreEqual(1920.0, action.ScreenResolutionX, "a screen size must be positive; the old value is kept");
            Assert.AreEqual(1080.0, action.ScreenResolutionY);

            action.RadiusPixels = -0.5;
            Assert.AreEqual(0.0, action.RadiusPixels);
        }

        [TestMethod]
        public void CenteredStickProducesNoOutput()
        {
            TestMapper mapper = new TestMapper();
            StickMouseRing action = new StickMouseRing(mapper.KnownStickDefinitions["Stick"]);

            action.Prepare(mapper, 0, 0);
            action.Event(mapper);

            Assert.IsFalse(mapper.AbsMouseSync);
            Assert.IsFalse(mapper.RelativeMouseLocked);
        }

        [TestMethod]
        public void FullDeflectionRightPlacesCursorOnRingToTheRight()
        {
            using (JsmStickModeRig.OneMonitor())
            {
                TestMapper mapper = new TestMapper();
                StickMouseRing action = new StickMouseRing(mapper.KnownStickDefinitions["Stick"]);

                action.Prepare(mapper, 30000, 0);
                action.Event(mapper);

                Assert.IsTrue(mapper.AbsMouseSync);
                Assert.IsTrue(mapper.RelativeMouseLocked, "the ring locks the gyro and aim mouse for the poll");
                Assert.AreEqual((960.5 + 128.0) / 1920.0, mapper.AbsMouseX, 1e-9);
                Assert.AreEqual(540.5 / 1080.0, mapper.AbsMouseY, 1e-9);
            }
        }

        [TestMethod]
        public void ReleasingStickLeavesCursorInPlace()
        {
            using (JsmStickModeRig.OneMonitor())
            {
                TestMapper mapper = new TestMapper();
                StickMouseRing action = new StickMouseRing(mapper.KnownStickDefinitions["Stick"]);

                action.Prepare(mapper, 30000, 0);
                action.Event(mapper);
                double placedX = mapper.AbsMouseX;
                double placedY = mapper.AbsMouseY;

                // Stick returns to centre (inside deadzone): JSM leaves the cursor
                // where it was rather than resetting it.
                action.Prepare(mapper, 0, 0);
                action.Event(mapper);

                Assert.AreEqual(placedX, mapper.AbsMouseX, 1e-9);
                Assert.AreEqual(placedY, mapper.AbsMouseY, 1e-9);
            }
        }
    }
}

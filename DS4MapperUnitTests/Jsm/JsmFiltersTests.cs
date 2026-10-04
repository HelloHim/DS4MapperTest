using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;

namespace DS4MapperUnitTests.Jsm
{
    // Each test names the JoyShockMapper function (main.cpp) the filter ports.
    [TestClass]
    public class JsmFiltersTests
    {
        // ---- filterFloat / filterFloatPair ----------------------------------------

        [TestMethod]
        public void FilterFloat_AcceptsNormalAndZero()
        {
            foreach (float value in new[] { 0f, -0f, 1.5f, -2e30f, float.MaxValue, float.Epsilon * 0 + 1.17549435E-38f })
            {
                JsmFilterResult<float> result = JsmFilters.FilterFloat(7f, value);
                Assert.IsTrue(result.Accepted, value.ToString());
                Assert.AreEqual(value, result.Value);
                Assert.IsNull(result.Code);
            }
        }

        [TestMethod]
        public void FilterFloat_RejectsInfinityNaNAndSubnormal_KeepingTheCurrentValue()
        {
            foreach (float value in new[] { float.PositiveInfinity, float.NegativeInfinity, float.NaN, float.Epsilon, 1e-40f })
            {
                JsmFilterResult<float> result = JsmFilters.FilterFloat(7f, value);
                Assert.IsFalse(result.Accepted, value.ToString());
                Assert.AreEqual(7f, result.Value, "keeps the current value");
                Assert.AreEqual(JsmDiagnosticCodes.NotFinite, result.Code);
                Assert.IsFalse(string.IsNullOrEmpty(result.Message));
            }
        }

        [TestMethod]
        public void FilterFloatPair_NeedsBothValuesToPass()
        {
            JsmFloatPair current = new JsmFloatPair(1, 2);

            JsmFilterResult<JsmFloatPair> good = JsmFilters.FilterFloatPair(current, new JsmFloatPair(3, 0));
            Assert.IsTrue(good.Accepted);
            Assert.AreEqual(3f, good.Value.X);

            foreach (JsmFloatPair bad in new[] { new JsmFloatPair(float.NaN, 1), new JsmFloatPair(1, float.PositiveInfinity), new JsmFloatPair(1, 1e-40f) })
            {
                JsmFilterResult<JsmFloatPair> result = JsmFilters.FilterFloatPair(current, bad);
                Assert.IsFalse(result.Accepted);
                Assert.AreEqual(1f, result.Value.X);
                Assert.AreEqual(2f, result.Value.Y);
                Assert.AreEqual(JsmDiagnosticCodes.NotFinite, result.Code);
            }
        }

        // ---- filterPositive / filterClamp01 / filterClampByte ----------------------

        [TestMethod]
        public void FilterPositive_ClampsNegativeToZero()
        {
            JsmFilterResult<float> negative = JsmFilters.FilterPositive(5f, -3f);
            Assert.IsTrue(negative.Accepted);
            Assert.IsTrue(negative.Clamped);
            Assert.AreEqual(0f, negative.Value);
            Assert.AreEqual(JsmDiagnosticCodes.OutOfRange, negative.Code);

            JsmFilterResult<float> fine = JsmFilters.FilterPositive(5f, 3f);
            Assert.AreEqual(3f, fine.Value);
            Assert.IsFalse(fine.Clamped);
            Assert.IsNull(fine.Code);
            Assert.AreEqual(0f, JsmFilters.FilterPositive(5f, 0f).Value);
        }

        [TestMethod]
        public void FilterPositive_FollowsCppMaxForNaN()
        {
            // std::max(0.0f, NaN) is 0.0f because the comparison is false.
            Assert.AreEqual(0f, JsmFilters.FilterPositive(5f, float.NaN).Value);
        }

        [TestMethod]
        public void FilterClamp01_ClampsBothEnds()
        {
            Assert.AreEqual(0f, JsmFilters.FilterClamp01(0.5f, -0.1f).Value);
            Assert.AreEqual(1f, JsmFilters.FilterClamp01(0.5f, 1.5f).Value);
            Assert.AreEqual(0.25f, JsmFilters.FilterClamp01(0.5f, 0.25f).Value);
            Assert.IsTrue(JsmFilters.FilterClamp01(0.5f, 2f).Clamped);
            Assert.AreEqual(JsmDiagnosticCodes.OutOfRange, JsmFilters.FilterClamp01(0.5f, 2f).Code);
            Assert.IsNull(JsmFilters.FilterClamp01(0.5f, 1f).Code);
            Assert.AreEqual(1f, JsmFilters.FilterClamp01(0.5f, float.NaN).Value, "std::min(1, NaN) is 1");
            Assert.AreEqual(1f, JsmFilters.FilterClamp01(0.5f, float.PositiveInfinity).Value);
        }

        [TestMethod]
        public void FilterClampByte_ClampsTo0To255()
        {
            Assert.AreEqual(0, JsmFilters.FilterClampByte(25, -5).Value);
            Assert.AreEqual(255, JsmFilters.FilterClampByte(25, 300).Value);
            Assert.AreEqual(100, JsmFilters.FilterClampByte(25, 100).Value);
            Assert.AreEqual(JsmDiagnosticCodes.OutOfRange, JsmFilters.FilterClampByte(25, 300).Code);
        }

        // ---- filterSign / filterSignPair --------------------------------------------

        [TestMethod]
        public void FilterSign_AcceptsOnlyMinusOneZeroOne()
        {
            Assert.AreEqual(-1f, JsmFilters.FilterSign(1f, -1f).Value);
            Assert.AreEqual(0f, JsmFilters.FilterSign(1f, 0f).Value);
            JsmFilterResult<float> bad = JsmFilters.FilterSign(1f, 0.5f);
            Assert.IsFalse(bad.Accepted);
            Assert.AreEqual(1f, bad.Value);
            Assert.AreEqual(JsmDiagnosticCodes.NotAllowedValue, bad.Code);
        }

        [TestMethod]
        public void FilterSignPair_NeedsBothAxesValid()
        {
            Assert.IsTrue(JsmFilters.FilterSignPair("old", "new", true, true).Accepted);
            JsmFilterResult<string> bad = JsmFilters.FilterSignPair("old", "new", true, false);
            Assert.IsFalse(bad.Accepted);
            Assert.AreEqual("old", bad.Value);
            Assert.AreEqual(JsmDiagnosticCodes.NotAllowedValue, bad.Code);
        }

        // ---- filterHoldPressDelay -----------------------------------------------------

        [TestMethod]
        public void FilterHoldPressDelay_MustExceedSimPressWindow()
        {
            JsmFilterResult<float> ok = JsmFilters.FilterHoldPressDelay(150f, 60f, 50f);
            Assert.IsTrue(ok.Accepted);
            Assert.AreEqual(60f, ok.Value);

            JsmFilterResult<float> equal = JsmFilters.FilterHoldPressDelay(150f, 50f, 50f);
            Assert.IsFalse(equal.Accepted, "next <= SIM_PRESS_WINDOW is rejected");
            Assert.AreEqual(150f, equal.Value);
            Assert.AreEqual(JsmDiagnosticCodes.OutOfRange, equal.Code);
            StringAssert.Contains(equal.Message, "SIM_PRESS_WINDOW which is 50ms");

            Assert.IsFalse(JsmFilters.FilterHoldPressDelay(150f, 10f, 50f).Accepted);
            Assert.IsTrue(JsmFilters.FilterHoldPressDelay(150f, 50.5f, 50f).Accepted);
        }

        // ---- filterTickTime -------------------------------------------------------------

        [TestMethod]
        public void FilterTickTime_RoundsAndClampsTo1To100()
        {
            Assert.AreEqual(3f, JsmFilters.FilterTickTime(3f, 3f).Value);
            Assert.IsNull(JsmFilters.FilterTickTime(3f, 3f).Code);
            Assert.AreEqual(3f, JsmFilters.FilterTickTime(1f, 2.5f).Value, "round half away from zero");
            Assert.AreEqual(1f, JsmFilters.FilterTickTime(3f, 0f).Value);
            Assert.AreEqual(1f, JsmFilters.FilterTickTime(3f, -4f).Value);
            Assert.AreEqual(100f, JsmFilters.FilterTickTime(3f, 500f).Value);
            Assert.AreEqual(2f, JsmFilters.FilterTickTime(3f, 1.5f).Value);
            Assert.IsTrue(JsmFilters.FilterTickTime(3f, 2.4f).Clamped);
            Assert.AreEqual(JsmDiagnosticCodes.OutOfRange, JsmFilters.FilterTickTime(3f, 500f).Code);
        }

        // ---- filterInvalidValue ----------------------------------------------------------

        [TestMethod]
        public void FilterInvalidValue_KeepsTheCurrentValueWhenInvalid()
        {
            Assert.AreEqual(JsmStickMode.AIM, JsmFilters.FilterInvalidValue(JsmStickMode.FLICK, JsmStickMode.AIM, JsmStickMode.INVALID).Value);
            JsmFilterResult<JsmStickMode> bad = JsmFilters.FilterInvalidValue(JsmStickMode.FLICK, JsmStickMode.INVALID, JsmStickMode.INVALID);
            Assert.IsFalse(bad.Accepted);
            Assert.AreEqual(JsmStickMode.FLICK, bad.Value);
            Assert.AreEqual(JsmDiagnosticCodes.NotAllowedValue, bad.Code);
        }

        // ---- filterMapping -----------------------------------------------------------------

        [TestMethod]
        public void FilterMapping_VirtualPadButtonsNeedAVirtualController()
        {
            JsmFilterResult<string> rejected = JsmFilters.FilterMapping("old", "X_A", true, true, JsmVirtualController.NONE);
            Assert.IsFalse(rejected.Accepted);
            Assert.AreEqual("old", rejected.Value);
            Assert.AreEqual(JsmDiagnosticCodes.NeedsVirtualController, rejected.Code);
            StringAssert.Contains(rejected.Message, "VIRTUAL_CONTROLLER");

            Assert.IsTrue(JsmFilters.FilterMapping("old", "X_A", true, true, JsmVirtualController.XBOX).Accepted);
            Assert.IsTrue(JsmFilters.FilterMapping("old", "X_A", true, true, JsmVirtualController.DS4).Accepted);
            Assert.IsTrue(JsmFilters.FilterMapping("old", "E", false, true, JsmVirtualController.NONE).Accepted);
        }

        [TestMethod]
        public void FilterMapping_AnInvalidMappingKeepsTheCurrentOne()
        {
            JsmFilterResult<string> result = JsmFilters.FilterMapping("old", "bad", false, false, JsmVirtualController.XBOX);

            Assert.IsFalse(result.Accepted);
            Assert.AreEqual("old", result.Value);
        }

        // ---- the mode filters -----------------------------------------------------------------

        [TestMethod]
        public void FilterTriggerMode_AnalogModesNeedAVirtualController()
        {
            Assert.IsFalse(JsmFilters.FilterTriggerMode(JsmTriggerMode.NO_FULL, JsmTriggerMode.X_LT, JsmVirtualController.NONE).Accepted);
            Assert.IsFalse(JsmFilters.FilterTriggerMode(JsmTriggerMode.NO_FULL, JsmTriggerMode.X_RT, JsmVirtualController.NONE).Accepted);
            Assert.AreEqual(JsmDiagnosticCodes.NeedsVirtualController,
                JsmFilters.FilterTriggerMode(JsmTriggerMode.NO_FULL, JsmTriggerMode.X_LT, JsmVirtualController.NONE).Code);
            Assert.AreEqual(JsmTriggerMode.X_LT, JsmFilters.FilterTriggerMode(JsmTriggerMode.NO_FULL, JsmTriggerMode.X_LT, JsmVirtualController.XBOX).Value);
            Assert.AreEqual(JsmTriggerMode.MAY_SKIP, JsmFilters.FilterTriggerMode(JsmTriggerMode.NO_FULL, JsmTriggerMode.MAY_SKIP, JsmVirtualController.NONE).Value);
            JsmFilterResult<JsmTriggerMode> invalid = JsmFilters.FilterTriggerMode(JsmTriggerMode.NO_SKIP, JsmTriggerMode.INVALID, JsmVirtualController.XBOX);
            Assert.IsFalse(invalid.Accepted);
            Assert.AreEqual(JsmTriggerMode.NO_SKIP, invalid.Value);
        }

        [TestMethod]
        public void FilterTouchpadDualStageMode_RefusesAnalogAndInvalid()
        {
            Assert.IsTrue(JsmFilters.FilterTouchpadDualStageMode(JsmTriggerMode.NO_SKIP, JsmTriggerMode.MUST_SKIP).Accepted);
            foreach (JsmTriggerMode mode in new[] { JsmTriggerMode.X_LT, JsmTriggerMode.X_RT, JsmTriggerMode.INVALID })
            {
                JsmFilterResult<JsmTriggerMode> result = JsmFilters.FilterTouchpadDualStageMode(JsmTriggerMode.NO_SKIP, mode);
                Assert.IsFalse(result.Accepted, mode.ToString());
                Assert.AreEqual(JsmTriggerMode.NO_SKIP, result.Value);
            }
        }

        [TestMethod]
        public void FilterMotionStickMode_VirtualControllerModesNeedAVirtualController()
        {
            foreach (JsmStickMode mode in new[] { JsmStickMode.LEFT_STICK, JsmStickMode.RIGHT_STICK, JsmStickMode.LEFT_ANGLE_TO_X, JsmStickMode.LEFT_STEER_X, JsmStickMode.RIGHT_WIND_X })
            {
                JsmFilterResult<JsmStickMode> rejected = JsmFilters.FilterMotionStickMode(JsmStickMode.NO_MOUSE, mode, JsmVirtualController.NONE);
                Assert.IsFalse(rejected.Accepted, mode.ToString());
                Assert.AreEqual(JsmDiagnosticCodes.NeedsVirtualController, rejected.Code);
                Assert.IsTrue(JsmFilters.FilterMotionStickMode(JsmStickMode.NO_MOUSE, mode, JsmVirtualController.DS4).Accepted, mode.ToString());
            }

            foreach (JsmStickMode mode in new[] { JsmStickMode.AIM, JsmStickMode.HYBRID_AIM, JsmStickMode.SCROLL_WHEEL })
            {
                Assert.IsTrue(JsmFilters.FilterMotionStickMode(JsmStickMode.NO_MOUSE, mode, JsmVirtualController.NONE).Accepted, mode.ToString());
            }

            Assert.IsFalse(JsmFilters.FilterMotionStickMode(JsmStickMode.AIM, JsmStickMode.INVALID, JsmVirtualController.XBOX).Accepted);
        }

        [TestMethod]
        public void FilterStickMode_SteerIsForTheMotionStickOnly()
        {
            JsmFilterResult<JsmStickMode> steer = JsmFilters.FilterStickMode(JsmStickMode.AIM, JsmStickMode.LEFT_STEER_X, JsmVirtualController.XBOX);
            Assert.IsFalse(steer.Accepted);
            Assert.AreEqual(JsmStickMode.AIM, steer.Value);
            Assert.IsFalse(JsmFilters.FilterStickMode(JsmStickMode.AIM, JsmStickMode.RIGHT_STEER_X, JsmVirtualController.XBOX).Accepted);

            Assert.IsTrue(JsmFilters.FilterStickMode(JsmStickMode.AIM, JsmStickMode.LEFT_WIND_X, JsmVirtualController.XBOX).Accepted);
            Assert.IsFalse(JsmFilters.FilterStickMode(JsmStickMode.AIM, JsmStickMode.LEFT_STICK, JsmVirtualController.NONE).Accepted);
            Assert.IsTrue(JsmFilters.FilterStickMode(JsmStickMode.AIM, JsmStickMode.FLICK, JsmVirtualController.NONE).Accepted);
        }

        [TestMethod]
        public void FilterGyroOutput_NeedsTheMatchingVirtualController()
        {
            Assert.IsFalse(JsmFilters.FilterGyroOutput(JsmGyroOutput.MOUSE, JsmGyroOutput.PS_MOTION, JsmVirtualController.XBOX).Accepted);
            Assert.IsFalse(JsmFilters.FilterGyroOutput(JsmGyroOutput.MOUSE, JsmGyroOutput.PS_MOTION, JsmVirtualController.NONE).Accepted);
            Assert.IsTrue(JsmFilters.FilterGyroOutput(JsmGyroOutput.MOUSE, JsmGyroOutput.PS_MOTION, JsmVirtualController.DS4).Accepted);

            Assert.IsFalse(JsmFilters.FilterGyroOutput(JsmGyroOutput.MOUSE, JsmGyroOutput.LEFT_STICK, JsmVirtualController.NONE).Accepted);
            Assert.IsTrue(JsmFilters.FilterGyroOutput(JsmGyroOutput.MOUSE, JsmGyroOutput.RIGHT_STICK, JsmVirtualController.XBOX).Accepted);
            Assert.IsTrue(JsmFilters.FilterGyroOutput(JsmGyroOutput.LEFT_STICK, JsmGyroOutput.MOUSE, JsmVirtualController.NONE).Accepted);
            Assert.AreEqual(JsmGyroOutput.LEFT_STICK,
                JsmFilters.FilterGyroOutput(JsmGyroOutput.LEFT_STICK, JsmGyroOutput.INVALID, JsmVirtualController.XBOX).Value);
            Assert.AreEqual(JsmDiagnosticCodes.NeedsVirtualController,
                JsmFilters.FilterGyroOutput(JsmGyroOutput.MOUSE, JsmGyroOutput.PS_MOTION, JsmVirtualController.XBOX).Code);
        }

        // ---- order dependence --------------------------------------------------------------

        [TestMethod]
        public void VirtualControllerOrder_SetItFirst()
        {
            // "set VIRTUAL_CONTROLLER before using X_A": the same binding is rejected, then accepted.
            Assert.IsFalse(JsmFilters.FilterMapping("", "X_A", true, true, JsmVirtualController.NONE).Accepted);
            Assert.IsTrue(JsmFilters.FilterMapping("", "X_A", true, true, JsmVirtualController.XBOX).Accepted);
        }
    }
}

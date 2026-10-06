using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Mapping;
using System.Reflection;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmButtonMapTests
    {
        [TestMethod]
        public void EveryTargetInput_IsInTheCatalog_AndEveryButtonIsMappedOnce()
        {
            foreach (JsmButtonTarget target in JsmButtonMap.Targets)
            {
                Assert.IsTrue(target.Inputs.Count > 0, target.Name);
                foreach (UniversalInputId input in target.Inputs)
                {
                    Assert.IsNotNull(UniversalInputCatalog.GetMetadata(input), target.Name + " " + input);
                }

                Assert.IsTrue(JsmButtonMap.TryGet(target.Button, out JsmButtonTarget same) && same == target);
                Assert.IsNull(JsmButtonMap.Unmapped(target.Button));
                Assert.AreEqual(target.Kind == JsmSlotKind.DPadDirection || target.Kind == JsmSlotKind.StickDirection, target.Direction != null, target.Name);
            }

            Assert.AreEqual(JsmButtonMap.Targets.Count, JsmButtonMap.Targets.Select(t => t.Button).Distinct().Count());
            Assert.AreEqual(34, JsmButtonMap.Targets.Count);
        }

        // The slot kinds of JSM_PLAN.md 2.3, one row per button.
        [TestMethod]
        public void TheTable_MatchesThePlan()
        {
            string Row(JsmButton button)
            {
                JsmButtonMap.TryGet(button, out JsmButtonTarget t);
                return t.Kind + " " + string.Join("+", t.Inputs) + (t.Direction == null ? "" : " " + t.Direction) +
                    (t.ActivationCode == null ? "" : " " + (int)t.ActivationCode.Value);
            }

            Assert.AreEqual("Button FaceButtonSouth " + (int)JoypadActionCodes.BtnSouth, Row(JsmButton.S));
            Assert.AreEqual("Button View " + (int)JoypadActionCodes.BtnSelect, Row(JsmButton.MINUS));
            Assert.AreEqual("Button Menu " + (int)JoypadActionCodes.BtnStart, Row(JsmButton.PLUS));
            Assert.AreEqual("Button System " + (int)JoypadActionCodes.BtnMode, Row(JsmButton.HOME));
            Assert.AreEqual("Button Capture+PrimaryTouchSurfaceClick " + (int)JoypadActionCodes.BtnCapture, Row(JsmButton.CAPTURE));
            Assert.AreEqual("Button Mute", Row(JsmButton.MIC));
            Assert.AreEqual("Button PrimaryTouchContact", Row(JsmButton.TOUCH));
            Assert.AreEqual("Button LeftSidePrimary " + (int)JoypadActionCodes.BtnLSideL, Row(JsmButton.LSL));
            Assert.AreEqual("DPadDirection DPadUp Up", Row(JsmButton.UP));
            Assert.AreEqual("TriggerSoftPull LeftTrigger " + (int)JoypadActionCodes.AxisLTrigger, Row(JsmButton.ZL));
            Assert.AreEqual("TriggerFullPull RightTrigger+RightTriggerFullPull " + (int)JoypadActionCodes.RTFullPull, Row(JsmButton.ZRF));
            Assert.AreEqual("StickDirection LeftStick Left", Row(JsmButton.LLEFT));
            Assert.AreEqual("StickDirection RightStick Down", Row(JsmButton.RDOWN));
        }

        // A button can be a simultaneous press partner only when UniversalMapper watches it: the
        // activation code must be one of its candidates, for one of the button's inputs; a button
        // with no code must have no candidate input.
        [TestMethod]
        public void ActivationCodes_AgreeWithTheMapperCandidates()
        {
            FieldInfo field = typeof(UniversalMapper).GetField("ActivationCandidates", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(field, "UniversalMapper.ActivationCandidates moved");
            (JoypadActionCodes Code, UniversalInputId Input)[] candidates = ((JoypadActionCodes, UniversalInputId)[])field.GetValue(null);
            Dictionary<JoypadActionCodes, UniversalInputId> byCode = candidates.ToDictionary(c => c.Code, c => c.Input);
            HashSet<UniversalInputId> watched = new HashSet<UniversalInputId>(candidates.Select(c => c.Input));

            foreach (JsmButtonTarget target in JsmButtonMap.Targets)
            {
                if (target.ActivationCode is JoypadActionCodes code)
                {
                    Assert.IsTrue(byCode.TryGetValue(code, out UniversalInputId input), target.Name + ": " + code);
                    CollectionAssert.Contains(target.Inputs.ToList(), input, target.Name);
                }
                else
                {
                    Assert.IsFalse(target.Inputs.Any(watched.Contains), target.Name + " has a candidate input but no code");
                }
            }
        }

        [TestMethod]
        public void SlAndSr_StandForBothSides()
        {
            CollectionAssert.AreEqual(new[] { JsmButton.LSL, JsmButton.RSL }, JsmButtonMap.ForName("SL").Select(t => t.Button).ToArray());
            CollectionAssert.AreEqual(new[] { JsmButton.LSR, JsmButton.RSR }, JsmButtonMap.ForName("SR").Select(t => t.Button).ToArray());
            Assert.AreEqual(JsmButton.ZLF, JsmButtonMap.ForName("ZLF").Single().Button);
            Assert.AreEqual(0, JsmButtonMap.ForName("NOT_A_BUTTON").Count);
            Assert.AreEqual(0, JsmButtonMap.ForName("T1").Count);
        }

        [TestMethod]
        public void UnmappedButtons_SayWhy()
        {
            StringAssert.Contains(JsmButtonMap.Unmapped(JsmButton.LRING), "Step 12");
            StringAssert.Contains(JsmButtonMap.Unmapped(JsmButton.MUP), "Step 14");
            StringAssert.Contains(JsmButtonMap.Unmapped(JsmButton.LEAN_LEFT), "Step 14");
            StringAssert.Contains(JsmButtonMap.Unmapped(JsmButton.T1), "Step 15");
            StringAssert.Contains(JsmButtonMap.Unmapped(JsmButton.TUP), "not supported");
            foreach (JsmButton button in Enum.GetValues<JsmButton>().Where(b => b != JsmButton.NONE))
            {
                Assert.AreEqual(JsmButtonMap.TryGet(button, out _), JsmButtonMap.Unmapped(button) == null, button.ToString());
            }
        }

        // The side buttons have no legacy binding, so the runtime cannot deliver them (the walking
        // test lists them as not drivable). Every other button input can be delivered.
        [TestMethod]
        public void OnlyTheSideButtons_LackARuntimeBinding()
        {
            string[] missing = JsmButtonMap.Targets.SelectMany(t => t.Inputs).Distinct()
                .Where(input => !JsmButtonMap.HasRuntimeBinding(input)).Select(input => input.ToString()).OrderBy(s => s, StringComparer.Ordinal).ToArray();
            CollectionAssert.AreEqual(new[] { "LeftSidePrimary", "LeftSideSecondary", "RightSidePrimary", "RightSideSecondary" }, missing);
        }
    }
}

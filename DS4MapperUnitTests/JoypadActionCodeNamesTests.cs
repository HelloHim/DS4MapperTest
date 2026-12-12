using DS4MapperTest;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.MapperUtil;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using System;
using System.Linq;

namespace DS4MapperUnitTests
{
    // Saved profiles name JoypadActionCodes values, and most values have several names. The
    // name written must not change when codes are added to the enum.
    [TestClass]
    public class JoypadActionCodeNamesTests
    {
        [TestMethod]
        public void EveryCode_HasAPinnedName_ThatLoadsBackAsTheSameCode()
        {
            foreach (JoypadActionCodes code in Enum.GetValues<JoypadActionCodes>().Distinct())
            {
                Assert.IsTrue(JoypadActionCodeNames.All.TryGetValue(code, out string name),
                    "no pinned name for " + (uint)code + "; add it to JoypadActionCodeNames");
                Assert.AreEqual(code, Enum.Parse<JoypadActionCodes>(name), name);
            }
        }

        [TestMethod]
        public void ExistingCodes_KeepTheNamesSavedBeforeTheMiscButtons()
        {
            Assert.AreEqual("X360_LB", JoypadActionCodeNames.Name(JoypadActionCodes.BtnLShoulder));
            Assert.AreEqual("X360_B", JoypadActionCodeNames.Name(JoypadActionCodes.BtnEast));
            Assert.AreEqual("Btn25", JoypadActionCodeNames.Name(JoypadActionCodes.RTFullPull));
            Assert.AreEqual("AxisRTrigger", JoypadActionCodeNames.Name(JoypadActionCodes.AxisRTrigger));
            Assert.AreEqual("Btn37", JoypadActionCodeNames.Name(JoypadActionCodes.RSTouch));
            Assert.AreEqual("MiscButton1", JoypadActionCodeNames.Name(JoypadActionCodes.MiscButton1));
        }

        [TestMethod]
        public void Serializers_WriteThePinnedNames()
        {
            ChordedPressFunc func = new ChordedPressFunc { TriggerButton = JoypadActionCodes.MiscButton3, Name = "n" };
            StringAssert.Contains(JsonConvert.SerializeObject(new ChordedPressFuncSerializer(func)), "\"Trigger\":\"MiscButton3\"");

            func.TriggerButton = JoypadActionCodes.BtnLShoulder;
            StringAssert.Contains(JsonConvert.SerializeObject(new ChordedPressFuncSerializer(func)), "\"Trigger\":\"X360_LB\"");

            TriggerButtonsConverter converter = new TriggerButtonsConverter();
            JoypadActionCodes[] buttons = { JoypadActionCodes.MiscButton16, JoypadActionCodes.RTFullPull };
            string json = JsonConvert.SerializeObject(buttons, converter);
            Assert.AreEqual("[\"MiscButton16\",\"Btn25\"]", json);
            CollectionAssert.AreEqual(buttons, JsonConvert.DeserializeObject<JoypadActionCodes[]>(json, converter));
        }
    }
}

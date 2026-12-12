using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.MapperUtil;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;

namespace DS4MapperUnitTests.Jsm
{
    // COUNTER_OS_MOUSE_SPEED and IGNORE_OS_MOUSE_SPEED: the text to model merge, model to text, the line patcher, and the
    // table of Windows pointer speeds. The mouse counts are compared with JoyShockMapper's in JsmGyroParityTests.
    [TestClass]
    public class JsmOsMouseSpeedTests
    {
        private static bool Counters(UniversalProfile model)
        {
            return model.ProfileSettings?["CounterOsMouseSpeed"]?.Type == JTokenType.Boolean &&
                model.ProfileSettings.Value<bool>("CounterOsMouseSpeed");
        }

        private static UniversalProfile FromText(string text)
        {
            return JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;
        }

        [TestMethod]
        public void Merge_CounterTurnsItOn_AndIgnoreOrResetTurnsItOff()
        {
            Assert.IsFalse(Counters(JsmMergeTestKit.Baseline()), "off by default, like IGNORE_OS_MOUSE_SPEED");
            Assert.IsTrue(Counters(FromText("COUNTER_OS_MOUSE_SPEED")));
            Assert.IsFalse(Counters(FromText("COUNTER_OS_MOUSE_SPEED\nIGNORE_OS_MOUSE_SPEED")));
            Assert.IsFalse(Counters(FromText("COUNTER_OS_MOUSE_SPEED\nRESET_MAPPINGS")), "do_RESET_MAPPINGS sets os_mouse_speed to 1");
            Assert.IsTrue(Counters(FromText("COUNTER_OS_MOUSE_SPEED\nIGNORE_OS_MOUSE_SPEED\nCOUNTER_OS_MOUSE_SPEED")));
        }

        [TestMethod]
        public void Merge_ALineThatIsGone_PutsTheProfileBackToIgnoring()
        {
            UniversalProfile on = FromText("COUNTER_OS_MOUSE_SPEED");
            JsmMergeResult result = JsmMergeTestKit.Merge(on, "GYRO_SENS = 2");
            Assert.IsFalse(Counters(result.Model));
            Assert.IsTrue(result.Report.Entries.Any(entry => entry.Kind == JsmMergeEntryKind.Reset), "the report says it went back");
        }

        [TestMethod]
        public void Generate_WritesTheMacro_AndTheTextMergesBack()
        {
            UniversalProfile on = FromText("COUNTER_OS_MOUSE_SPEED");
            string text = JsmExporter.Generate(on).Text;
            StringAssert.Contains(text, "COUNTER_OS_MOUSE_SPEED");
            Assert.IsFalse(text.Contains("COUNTER_OS_MOUSE_SPEED ="), "a macro has no value");
            Assert.IsTrue(Counters(FromText(text)));

            string off = JsmExporter.Generate(JsmMergeTestKit.Baseline()).Text;
            Assert.IsFalse(off.Contains("OS_MOUSE_SPEED"), "nothing is written for the default");
        }

        // A bare macro name is a query to the line parser; the patcher still finds, writes and removes it.
        [TestMethod]
        public void Patch_AddsTheLine_AndRemovesItAgain()
        {
            const string text = "GYRO_SENS = 2\r\n";
            UniversalProfile off = FromText(text);
            UniversalProfile on = off.Clone();
            on.ProfileSettings["CounterOsMouseSpeed"] = true;

            string added = JsmLinePatcherTests.Patch(text, off, on).Document.Text;
            StringAssert.Contains(added, "COUNTER_OS_MOUSE_SPEED");
            StringAssert.Contains(added, "GYRO_SENS = 2");

            string removed = JsmLinePatcherTests.Patch(added, on, off).Document.Text;
            Assert.AreEqual(text.TrimEnd(), removed.TrimEnd(), "the line is removed again (the blank line before it may stay)");
        }

        [TestMethod]
        public void Patch_ACommentedLine_SaysIgnoreWhenTheProfileTurnsItOff()
        {
            const string text = "COUNTER_OS_MOUSE_SPEED # my pointer speed\r\n";
            UniversalProfile on = FromText(text);
            UniversalProfile off = on.Clone();
            off.ProfileSettings.Remove("CounterOsMouseSpeed");
            string patched = JsmLinePatcherTests.Patch(text, on, off).Document.Text;
            Assert.AreEqual("IGNORE_OS_MOUSE_SPEED # my pointer speed\r\n", patched);
        }

        // The table in JoyShockMapper's InputHelpers.cpp: Windows' pointer speed 1 to 20, 10 being the default of 1.
        [TestMethod]
        [DataRow(1, 1.0 / 32.0)]
        [DataRow(2, 1.0 / 16.0)]
        [DataRow(3, 1.0 / 8.0)]
        [DataRow(9, 7.0 / 8.0)]
        [DataRow(10, 1.0)]
        [DataRow(11, 1.25)]
        [DataRow(14, 2.0)]
        [DataRow(20, 3.5)]
        [DataRow(0, 1.0)]
        [DataRow(21, 1.0)]
        [DataRow(-1, 1.0)]
        public void WindowsPointerSpeed_MapsLikeJsm(int setting, double expected)
        {
            Assert.AreEqual(expected, OsMouseSpeed.FromWindowsSetting(setting), 1e-12);
        }
    }
}

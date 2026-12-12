using DS4MapperTest;
using DS4MapperTest.ViewModels;

namespace DS4MapperUnitTests
{
    // The card of profile wide JoyShockMapper settings: every row reads and writes its Profile property.
    [TestClass]
    public class JsmProfileSettingRowTests
    {
        [TestMethod]
        public void EveryRow_ReadsItsProfileProperty_AndWritesItBack()
        {
            Profile profile = new Profile();
            int changes = 0;
            List<JsmProfileSettingRow> rows = JsmProfileSettingRow.All(() => profile, () => changes++);
            Assert.IsTrue(rows.Count > 30);
            foreach (JsmProfileSettingRow row in rows)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(row.Title), row.Command);
                Assert.IsFalse(string.IsNullOrWhiteSpace(row.Help), row.Command);
                int before = changes;
                switch (row.Kind)
                {
                    case JsmProfileSettingRow.RowKind.Number:
                        double original = row.NumberValue;
                        double other = original == row.Maximum ? row.Minimum : row.Maximum;
                        row.NumberValue = other;
                        Assert.AreEqual(other, row.NumberValue, 1e-9, row.Title);
                        row.NumberValue = row.Maximum * 10 + 1;
                        Assert.AreEqual(row.Maximum, row.NumberValue, 1e-9, row.Title + " is clamped");
                        row.NumberValue = original;
                        Assert.AreEqual(original, row.NumberValue, 1e-9, row.Title);
                        break;
                    case JsmProfileSettingRow.RowKind.Toggle:
                        bool flag = row.BoolValue;
                        row.BoolValue = !flag;
                        Assert.AreEqual(!flag, row.BoolValue, row.Title);
                        row.BoolValue = flag;
                        break;
                    default:
                        string choice = row.ChoiceValue;
                        Assert.IsTrue(row.Choices.Count > 1, row.Title);
                        string next = row.Choices.First(name => name != choice);
                        row.ChoiceValue = next;
                        Assert.AreEqual(next, row.ChoiceValue, row.Title);
                        row.ChoiceValue = "NotAValue";
                        Assert.AreEqual(next, row.ChoiceValue, row.Title + " ignores a name it does not know");
                        row.ChoiceValue = choice;
                        break;
                }

                Assert.IsTrue(changes > before, row.Title + " marks the profile edited");
            }
        }

        [TestMethod]
        public void TheRows_CoverTheNewProfileSettings()
        {
            List<JsmProfileSettingRow> rows = JsmProfileSettingRow.All(() => new Profile(), () => { });
            foreach (string command in new[]
            {
                "TOUCHPAD_DUAL_STAGE_MODE", "ANGLE_TO_AXIS_DEADZONE_INNER", "ANGLE_TO_AXIS_DEADZONE_OUTER", "WIND_STICK_RANGE", "WIND_STICK_POWER",
                "UNWIND_RATE", "MOTION_STICK_MODE", "TOUCH_STICK_MODE", "COUNTER_OS_MOUSE_SPEED", "ADAPTIVE_TRIGGER",
            })
            {
                Assert.IsTrue(rows.Any(row => row.Command == command), command);
            }

            JsmProfileSettingRow motion = rows.Single(row => row.Command == "MOTION_STICK_MODE");
            CollectionAssert.Contains(motion.Choices.ToList(), "LeftSteerX");
        }
    }
}

using DS4MapperTest.Jsm.Commands;

namespace DS4MapperUnitTests.Jsm
{
    [TestClass]
    public class JsmCompatibilityDocsTests
    {
        [TestMethod]
        public void Docs_ListsEveryCommandOnce_GroupedByCategory()
        {
            string text = JsmCompatibilityDocs.Generate(JsmCommandTable.Default);

            Assert.IsTrue(text.StartsWith("# JoyShockMapper compatibility\n"));
            Assert.IsTrue(text.EndsWith("|\n"));
            Assert.IsFalse(text.Contains("\r"));
            foreach (JsmCommand command in JsmCommandTable.Default.All)
            {
                string cell = "| `" + command.Info.Name + "` |";
                int first = text.IndexOf(cell, StringComparison.Ordinal);
                Assert.IsTrue(first >= 0, command.Info.Name);
                Assert.AreEqual(-1, text.IndexOf(cell, first + 1, StringComparison.Ordinal), "listed twice: " + command.Info.Name);
            }

            StringAssert.Contains(text, "## Gyro (");
            StringAssert.Contains(text, "## JSM-CC (");
            StringAssert.Contains(text, "| `GYRO_SENS` | Setting | Implemented |  | 0 |  |");
            StringAssert.Contains(text, "| `HOLD_PRESS_TIME` | Setting | Implemented |  | 150 | ms |");
            StringAssert.Contains(text, "| `TRACKBALL_DECAY` | Setting | Pending | Planned |");
            StringAssert.Contains(text, "| **Total** | " + JsmCommandTable.Default.Count + " |");
        }
    }
}

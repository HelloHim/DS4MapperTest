using DS4MapperTest;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DS4MapperUnitTests
{
    [TestClass]
    public class HidHideVisibilityManagerTests
    {
        [TestMethod]
        public void InverseListOffIsNotReportedAsOn()
        {
            Assert.IsFalse(HidHideVisibilityManager.IsInverseListOn("--inv-off\r\n"));
        }

        [TestMethod]
        public void InverseListOnIsReportedAsOn()
        {
            Assert.IsTrue(HidHideVisibilityManager.IsInverseListOn("--inv-on\r\n"));
            Assert.IsTrue(HidHideVisibilityManager.IsInverseListOn("--INV-ON"));
        }

        [TestMethod]
        public void MissingOrUnrecognisedInverseOutputIsTreatedAsOff()
        {
            Assert.IsFalse(HidHideVisibilityManager.IsInverseListOn(null));
            Assert.IsFalse(HidHideVisibilityManager.IsInverseListOn(string.Empty));
            Assert.IsFalse(HidHideVisibilityManager.IsInverseListOn("The command is not recognized."));
        }
    }
}

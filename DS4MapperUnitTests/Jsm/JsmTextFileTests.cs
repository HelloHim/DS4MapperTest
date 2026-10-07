using DS4MapperTest.Jsm.Files;
using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    // JsmTextFile (JSM_PLAN.md 11.1, 11.2): how a .txt file is read and named.
    [TestClass]
    public class JsmTextFileTests
    {
        [TestMethod]
        public void ProfileNameFor_IsTheFileNameWithoutDirectoriesOrTxt()
        {
            Assert.AreEqual("elden ring", JsmTextFile.ProfileNameFor(@"C:\GyroConfigs\games\elden ring.txt"));
            Assert.AreEqual("aim", JsmTextFile.ProfileNameFor("GyroConfigs/aim.TXT"));
            Assert.AreEqual("notes.cfg", JsmTextFile.ProfileNameFor(@"C:\x\notes.cfg"));
            Assert.AreEqual("v1.2", JsmTextFile.ProfileNameFor(@"C:\x\v1.2.txt"));
            Assert.AreEqual(string.Empty, JsmTextFile.ProfileNameFor(null));
            Assert.AreEqual(string.Empty, JsmTextFile.ProfileNameFor(string.Empty));
        }

        [TestMethod]
        public void Decode_EdgeCases()
        {
            Assert.AreEqual(string.Empty, JsmTextFile.Decode(new byte[0], out string none));
            Assert.AreEqual("UTF-8", none);

            Assert.AreEqual(string.Empty, JsmTextFile.Decode(new byte[] { 0xEF, 0xBB, 0xBF }, out string bomOnly));
            Assert.AreEqual("UTF-8 (BOM)", bomOnly);

            // 0xE9 alone is not UTF-8; in Windows-1252 it is e acute.
            Assert.AreEqual("caf\u00E9\r\n", JsmTextFile.Decode(new byte[] { 0x63, 0x61, 0x66, 0xE9, 0x0D, 0x0A }, out string ansi));
            Assert.AreEqual("Windows-1252", ansi);

            // A BOM in the middle is text, not a marker, and is kept.
            byte[] middle = Encoding.UTF8.GetBytes("A\uFEFFB");
            Assert.AreEqual("A\uFEFFB", JsmTextFile.Decode(middle));

            Assert.ThrowsExactly<ArgumentNullException>(() => JsmTextFile.Decode(null));
        }

        [TestMethod]
        public void Encode_IsUtf8WithoutABom_AndKeepsLineEndings()
        {
            const string text = "GYRO_SENS = 2\r\nE = R\nS = X_A\r# caf\u00E9";
            byte[] bytes = JsmTextFile.Encode(text);
            Assert.AreNotEqual(0xEF, bytes[0]);
            CollectionAssert.AreEqual(new UTF8Encoding(false).GetBytes(text), bytes);
            Assert.AreEqual(text, JsmTextFile.Decode(bytes));
            Assert.AreEqual(0, JsmTextFile.Encode(null).Length);
        }
    }
}

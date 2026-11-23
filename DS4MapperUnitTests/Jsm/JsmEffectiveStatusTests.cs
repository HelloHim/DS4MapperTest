using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;

namespace DS4MapperUnitTests.Jsm
{
    // The interpreter result carries the effective status of every line: Error when the line has an Error
    // diagnostic from either pass, otherwise the line's own status. A value is only read in the second pass,
    // so the document alone can call a rejected line Ok; Apply and the generator's self check use this.
    [TestClass]
    public class JsmEffectiveStatusTests
    {
        public TestContext TestContext { get; set; }

        private static JsmInterpretResult Run(string text, JsmInMemoryIncludeResolver resolver = null)
        {
            return JsmInterpreter.Run(JsmDocument.Parse(text, JsmCommandTable.Default), resolver, null);
        }

        [TestMethod]
        [DataRow("GYRO_SPACE = FOO")]
        [DataRow("GYRO_SENS = abc")]
        [DataRow("MIN_GYRO_THRESHOLD = abc")]
        [DataRow("GYRO_ON = NONEX")]
        [DataRow("GYRO_SENS,E = 1")]
        public void ARejectedValueMakesTheLineError(string bad)
        {
            string text = "GYRO_SENS = 2\n" + bad + "\nMIN_GYRO_THRESHOLD = 5";
            JsmDocument document = JsmDocument.Parse(text, JsmCommandTable.Default);
            JsmInterpretResult result = JsmInterpreter.Run(document, null, null);
            TestContext.WriteLine(bad + ": document status " + document.Lines[1].Status + "; " +
                string.Join("; ", document.Lines[1].Diagnostics.Concat(result.Diagnostics.Where(d => d.Line == 2))
                    .Select(d => d.Code + " " + d.Severity + " " + d.Message)));

            Assert.AreEqual(JsmLineStatus.Error, result.StatusOf(2), bad);
            Assert.AreEqual(JsmLineStatus.Ok, result.StatusOf(1));
            Assert.AreEqual(JsmLineStatus.Ok, result.StatusOf(3));
            Assert.IsTrue(result.HasErrors);
        }

        // The second pass is what catches it: the document says Ok.
        [TestMethod]
        public void ADocumentOkLineRejectedByTheInterpreterIsError()
        {
            JsmDocument document = JsmDocument.Parse("GYRO_SPACE = FOO", JsmCommandTable.Default);
            Assert.AreEqual(JsmLineStatus.Ok, document.Lines[0].Status, "the parse pass does not read values");

            Assert.AreEqual(JsmLineStatus.Error, JsmInterpreter.Run(document, null, null).StatusOf(1));
        }

        [TestMethod]
        public void TheStateOfAnErroredLineIsUnchanged()
        {
            JsmInterpretResult result = Run("GYRO_SPACE = WORLD_TURN\nGYRO_SPACE = FOO\nGYRO_ON = ZR\nGYRO_ON = NONEX");

            Assert.AreEqual("WORLD_TURN", result.State.Settings.Get("GYRO_SPACE").Name);
            Assert.AreEqual("ZR", result.State.Settings.Get(JsmSettingKeys.GyroButton).GyroButton.Button);
            Assert.AreEqual(1, result.Origins.TryGetSetting("GYRO_SPACE", JsmButton.NONE, out JsmOrigin space) ? space.Line : 0);
            CollectionAssert.AreEqual(new[] { JsmLineStatus.Ok, JsmLineStatus.Error, JsmLineStatus.Ok, JsmLineStatus.Error },
                result.LineStatuses.Select(entry => entry.Status).ToArray());
        }

        [TestMethod]
        public void ALineInsideAnIncludeCarriesItsOwnStatus()
        {
            JsmInMemoryIncludeResolver resolver = new JsmInMemoryIncludeResolver()
                .Add("inc", "GYRO_SENS = 1\nGYRO_SPACE = FOO");

            JsmInterpretResult result = Run("MIN_GYRO_THRESHOLD = 5\ninc.txt", resolver);

            string file = result.LineStatuses.Single(entry => entry.File != null && entry.Line == 2).File;
            Assert.AreEqual(JsmLineStatus.Error, result.StatusOf(2, file));
            Assert.AreEqual(JsmLineStatus.Ok, result.StatusOf(1, file));
            Assert.AreEqual(JsmLineStatus.Ok, result.StatusOf(1));
            Assert.AreEqual(JsmLineStatus.Ok, result.StatusOf(2), "the include line itself ran");
            Assert.IsTrue(result.HasErrors);
        }

        [TestMethod]
        public void PendingAndOtherStatusesAreKept_AndACleanScriptHasNoErrors()
        {
            JsmInterpretResult result = Run("TRACKBALL_DECAY = 1\nTICK_TIME = 3\n# a comment\nGYRO_SENS = 1");

            Assert.AreEqual(JsmLineStatus.Pending, result.StatusOf(1));
            Assert.AreEqual(JsmLineStatus.Ignored, result.StatusOf(2));
            Assert.AreEqual(JsmLineStatus.Ok, result.StatusOf(4));
            Assert.IsFalse(result.HasErrors);
            Assert.IsFalse(result.TryGetStatus(5, null, out _));
        }

        [TestMethod]
        public void ASyntaxErrorIsStillError()
        {
            JsmInterpretResult result = Run("GYRO_SENS 1 2 =\nFOO_BAR = 1");

            Assert.AreEqual(JsmLineStatus.Error, result.StatusOf(2));
            Assert.IsTrue(result.HasErrors);
        }
    }
}

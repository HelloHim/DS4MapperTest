using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using System.Text;
using static DS4MapperUnitTests.Jsm.JsmInterpreterTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // The interpreter over the real JoyShockMapper configs and README examples.
    [TestClass]
    public class JsmInterpreterCorpusTests
    {
        private const string UpdateVariable = "JSM_UPDATE_GOLDEN";

        private static IEnumerable<JsmCorpusFile> ConfigLikeFiles()
        {
            return JsmCorpus.Configs.Concat(JsmCorpus.Snippets.Where(snippet => JsmCorpus.SnippetClassification[snippet.Name] == "config"));
        }

        private static string GoldenName(JsmCorpusFile file)
        {
            string name = file.Name.Replace('\\', '/');
            name = name.Substring(name.LastIndexOf('/') + 1);
            return name.Substring(0, name.Length - ".txt".Length) + ".state.txt";
        }

        private static string Normalise(string text)
        {
            return text.Replace("\r\n", "\n");
        }

        // ---- Every shipped file and config snippet ------------------------------------------------

        [TestMethod]
        public void EveryShippedConfigAndConfigSnippet_Interprets_WithoutExceptionOrInternalError()
        {
            JsmInMemoryIncludeResolver resolver = CorpusResolver();
            foreach (JsmCorpusFile file in ConfigLikeFiles())
            {
                JsmInterpretResult result = JsmInterpreter.Run(JsmDocument.Parse(file.Text, Table), resolver, null);

                Assert.IsNotNull(result.State, file.Name);
                CollectionAssert.DoesNotContain(Codes(result), JsmDiagnosticCodes.InternalError, file.Name);
            }
        }

        [TestMethod]
        public void Diagnostics_OverTheCorpus_AreExplained()
        {
            JsmInMemoryIncludeResolver resolver = CorpusResolver();
            List<string> unexplained = new List<string>();
            foreach (JsmCorpusFile file in ConfigLikeFiles())
            {
                bool isSnippet = file.Name.StartsWith("readme-snippets/", StringComparison.Ordinal);
                JsmInterpretResult result = JsmInterpreter.Run(JsmDocument.Parse(file.Text, Table), resolver, null);
                foreach (JsmDiagnostic diagnostic in result.Diagnostics.Where(item => item.Severity == JsmSeverity.Error))
                {
                    // README fragments use X_LT, LEFT_STICK, PS_MOTION and so on without the VIRTUAL_CONTROLLER line
                    // that the surrounding text says they need; JoyShockMapper would reject them too.
                    bool fragment = isSnippet && diagnostic.Code == JsmDiagnosticCodes.NeedsVirtualController;

                    // README 8.1 sets TOUCH_STICK_MODE = GRID_AND_STICK, a TOUCHPAD_MODE value (a mistake in the README).
                    bool readmeMistake = file.Name == "readme-snippets/55_s8.1.txt" && diagnostic.Code == JsmDiagnosticCodes.NotAllowedValue;
                    if (!fragment && !readmeMistake)
                    {
                        unexplained.Add(file.Name + ":" + diagnostic.Line + " " + diagnostic.Code + " " + diagnostic.Message);
                    }
                }
            }

            Assert.AreEqual(0, unexplained.Count, string.Join("; ", unexplained));
        }

        [TestMethod]
        public void ShippedConfigs_HaveNoErrors_AndTheOnlyWarningsAreDesktopStickDirections()
        {
            JsmInMemoryIncludeResolver resolver = CorpusResolver();
            foreach (JsmCorpusFile file in JsmCorpus.Configs)
            {
                JsmInterpretResult result = JsmInterpreter.Run(JsmDocument.Parse(file.Text, Table), resolver, null);

                Assert.AreEqual(0, result.Diagnostics.Count(item => item.Severity == JsmSeverity.Error), file.Name);
                foreach (JsmDiagnostic warning in result.Diagnostics.Where(item => item.Severity == JsmSeverity.Warning))
                {
                    // Desktop.txt sets LEFT_STICK_MODE = SCROLL_WHEEL and then binds LLEFT and LRIGHT, which
                    // JoyShockMapper only reads in NO_MOUSE and the ring modes.
                    Assert.AreEqual(JsmDiagnosticCodes.Inert, warning.Code, file.Name + ":" + warning.Line);
                    Assert.AreEqual("GyroConfigs/Desktop.txt", file.Name);
                }
            }
        }


        [TestMethod]
        public void ShippedConfigs_MatchTheirGoldenStateDumps()
        {
            string directory = GoldenDirectory();
            bool update = Environment.GetEnvironmentVariable(UpdateVariable) == "1";
            JsmInMemoryIncludeResolver resolver = CorpusResolver();
            List<string> different = new List<string>();
            foreach (JsmCorpusFile file in JsmCorpus.Configs)
            {
                JsmInterpretResult result = JsmInterpreter.Run(JsmDocument.Parse(file.Text, Table), resolver, null);
                string dump = JsmStateDump.Dump(result);
                string path = Path.Combine(directory, GoldenName(file));
                if (update)
                {
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(path, dump, new UTF8Encoding(false));
                }

                if (!File.Exists(path) || Normalise(File.ReadAllText(path, Encoding.UTF8)) != dump)
                {
                    different.Add(GoldenName(file));
                }
            }

            Assert.AreEqual(0, different.Count, "Golden state dumps differ or are missing: " + string.Join(", ", different) +
                ". Review the change, then regenerate with " + UpdateVariable + "=1 (PowerShell: $env:" + UpdateVariable +
                "='1'; dotnet test DS4MapperUnitTests/DS4MapperUnitTests.csproj -c \"Debug Tests\" -p:Platform=x64 --filter FullyQualifiedName~ShippedConfigs_MatchTheirGoldenStateDumps).");
        }

        [TestMethod]
        public void StateDump_IsStable_AcrossTwoRuns()
        {
            JsmInMemoryIncludeResolver resolver = CorpusResolver();
            foreach (JsmCorpusFile file in JsmCorpus.Configs)
            {
                JsmDocument document = JsmDocument.Parse(file.Text, Table);

                Assert.AreEqual(JsmStateDump.Dump(JsmInterpreter.Run(document, resolver, null)),
                    JsmStateDump.Dump(JsmInterpreter.Run(document, resolver, null)), file.Name);
            }
        }

        [TestMethod]
        public void Desktop_RunsItsIncludes()
        {
            JsmInterpretResult result = Run(JsmCorpus.Get("GyroConfigs/Desktop.txt").Text, CorpusResolver());

            Assert.IsTrue(result.State.Origins.Count > 20, "Desktop.txt and _2Dmouse.txt set many values");
            Assert.IsTrue(result.State.Origins.Entries.Values.Any(origin => origin.File == "_2dmouse"), "values that came from the include");
            Assert.IsTrue(result.State.Origins.Entries.Values.Any(origin => origin.File == null), "values written by the file itself");
        }

        // ---- The README examples, asserted by name -------------------------------------------------

        // README 1.5, Left 4 Dead 2.
        [TestMethod]
        public void ReadmeExample_L4D2_Chords()
        {
            JsmInterpretResult result = Run(JsmCorpus.SnippetInSection("1.5", 0).Text);

            Assert.AreEqual("R E", Binding(result, JsmButton.W));
            Assert.AreEqual("SPACE", Binding(result, JsmButton.S));
            Assert.AreEqual("CONTROL", Binding(result, JsmButton.E));
            Assert.AreEqual("T", Binding(result, JsmButton.N));
            Assert.AreEqual("Q NONE", Binding(result, JsmButton.L));

            Assert.AreEqual("3", Binding(result, JsmButton.W, JsmChordKind.Chord, JsmButton.L), "L,W = 3 is stored under W, keyed by L");
            Assert.AreEqual("4", Binding(result, JsmButton.S, JsmChordKind.Chord, JsmButton.L));
            Assert.AreEqual("5", Binding(result, JsmButton.E, JsmChordKind.Chord, JsmButton.L));
            Assert.AreEqual("F", Binding(result, JsmButton.N, JsmChordKind.Chord, JsmButton.L));
            Assert.IsNull(Binding(result, JsmButton.L, JsmChordKind.Chord, JsmButton.W), "nothing is stored under the chord button");
            CollectionAssert.AreEqual(new string[0], Codes(result));
        }

        // README 7, DOOM (2016): a modeshift on the right stick mode and on GYRO_ON.
        [TestMethod]
        public void ReadmeExample_Doom_ModeshiftsOnSettings()
        {
            JsmInterpretResult result = Run(JsmCorpus.SnippetInSection("7", 1).Text);

            Assert.AreEqual("FLICK", Explicit(result, "RIGHT_STICK_MODE"));
            Assert.AreEqual("MOUSE_AREA", Explicit(result, "RIGHT_STICK_MODE", JsmButton.R));
            Assert.AreEqual("Q", Binding(result, JsmButton.R));

            // GYRO_OFF = R3 is the base value; R,GYRO_ON = NONE\ assigns "no button" to the chord.
            Assert.AreEqual("R3", Explicit(result, JsmSettingKeys.GyroButton));
            Assert.AreEqual("NONE\\", Explicit(result, JsmSettingKeys.GyroButton, JsmButton.R));
            Assert.IsTrue(result.State.Settings.TryGetExplicit(JsmSettingKeys.GyroButton, JsmButton.NONE, out JsmValue baseValue));
            Assert.AreEqual("GYRO_OFF", baseValue.Name);
            Assert.IsTrue(result.State.Settings.TryGetExplicit(JsmSettingKeys.GyroButton, JsmButton.R, out JsmValue chordValue));
            Assert.AreEqual("GYRO_ON", chordValue.Name);
            CollectionAssert.AreEqual(new string[0], Codes(result));
        }

        // README 7, aiming down sights: a chord on a gyro sensitivity.
        [TestMethod]
        public void ReadmeExample_Ads_ChordedGyroSensitivity()
        {
            JsmInterpretResult result = Run(JsmCorpus.SnippetInSection("7", 2).Text);

            Assert.AreEqual("1 0.8", Explicit(result, "MIN_GYRO_SENS"), "GYRO_SENS writes MIN_GYRO_SENS...");
            Assert.AreEqual("1 0.8", Explicit(result, "MAX_GYRO_SENS"), "... and MAX_GYRO_SENS");
            Assert.AreEqual("0.5 0.4", Explicit(result, "MIN_GYRO_SENS", JsmButton.ZLF));
            Assert.AreEqual("0.5 0.4", Explicit(result, "MAX_GYRO_SENS", JsmButton.ZLF));
            Assert.IsNull(Explicit(result, "GYRO_SENS"), "GYRO_SENS is not a variable");

            Assert.AreEqual("NO_SKIP", Explicit(result, "ZL_MODE"));
            Assert.AreEqual("RMOUSE", Binding(result, JsmButton.ZL));
            Assert.AreEqual("NONE", Binding(result, JsmButton.ZLF), "ZLF = NONE is a base binding");
            CollectionAssert.AreEqual(new string[0], Codes(result));
        }

        // README 7, the third example: "NONE" with spaces before the comment is not a removal in JSM.
        [TestMethod]
        public void ReadmeExample_GyroOffStick_NoneWithTrailingSpacesIsNotARemoval()
        {
            JsmInterpretResult result = Run(JsmCorpus.SnippetInSection("7", 3).Text);

            Assert.AreEqual("RIGHT_STICK", Explicit(result, JsmSettingKeys.GyroButton));
            // The last line is "ZLF,GYRO_OFF = NONE      # oops undo". JoyShockMapper compares "NONE      " with "NONE",
            // so the chord is not removed: the value is read as the "no button" assignment, like NONE\.
            Assert.AreEqual("NONE", Explicit(result, JsmSettingKeys.GyroButton, JsmButton.ZLF));
        }
    }
}

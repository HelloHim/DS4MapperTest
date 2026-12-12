using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;

namespace DS4MapperUnitTests.Jsm
{
    internal static class JsmInterpreterTestKit
    {
        public static JsmCommandTable Table => JsmCommandTable.Default;

        public static JsmInterpretResult Run(string text, JsmInMemoryIncludeResolver resolver = null, string onReset = null)
        {
            return JsmInterpreter.Run(JsmDocument.Parse(text, Table), resolver, onReset);
        }

        public static string[] Codes(JsmInterpretResult result)
        {
            return result.Diagnostics.Select(item => item.Code).ToArray();
        }

        public static JsmDiagnostic[] With(JsmInterpretResult result, string code)
        {
            return result.Diagnostics.Where(item => item.Code == code).ToArray();
        }

        // Serves every corpus config by name, as a profile's include library would.
        public static JsmInMemoryIncludeResolver CorpusResolver()
        {
            JsmInMemoryIncludeResolver resolver = new JsmInMemoryIncludeResolver();
            foreach (JsmCorpusFile file in JsmCorpus.Configs)
            {
                resolver.Add(file.Name, file.Text);
            }

            return resolver;
        }

        // The value of a setting while 'chord' is held, formatted; null when the script never set it.
        public static string Explicit(JsmInterpretResult result, string key, JsmButton chord = JsmButton.NONE)
        {
            return result.State.Settings.TryGetExplicit(key, chord, out JsmValue value) ? value.Format() : null;
        }

        public static string Binding(JsmInterpretResult result, JsmButton button, JsmChordKind kind = JsmChordKind.None, JsmButton partner = JsmButton.NONE)
        {
            JsmButtonBindings bindings = result.State.ButtonOrNull(button);
            if (bindings == null) return null;
            if (kind == JsmChordKind.None) return bindings.Base?.Text.Trim();
            return bindings.TableOf(kind).TryGetValue(partner, out DS4MapperTest.Jsm.Parsing.JsmBindingValue value) ? value.Text.Trim() : null;
        }

        public static string GoldenDirectory()
        {
            string directory = AppContext.BaseDirectory;
            while (!string.IsNullOrEmpty(directory))
            {
                if (File.Exists(Path.Combine(directory, "DS4MapperTest.sln")))
                {
                    return Path.Combine(directory, "DS4MapperUnitTests", "JsmCorpus", "golden");
                }

                directory = Path.GetDirectoryName(directory.TrimEnd(Path.DirectorySeparatorChar));
            }

            Assert.Fail("DS4MapperTest.sln was not found above " + AppContext.BaseDirectory);
            return null;
        }
    }
}

using System.Reflection;
using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    internal enum JsmCorpusKind
    {
        // A file from JoyShockMapper's dist folder: a real config script.
        Config,

        // One fenced code block of the JoyShockMapper README.
        Snippet,
    }

    internal sealed class JsmCorpusFile
    {
        // Path inside the corpus with forward slashes, for example
        // "GyroConfigs/Desktop.txt" or "readme-snippets/05_s1.1.txt".
        public string Name { get; }
        public JsmCorpusKind Kind { get; }

        // The exact text of the file. A byte order mark, if there is one, is
        // kept as U+FEFF so nothing is normalised.
        public string Text { get; }

        public JsmCorpusFile(string name, JsmCorpusKind kind, string text)
        {
            Name = name;
            Kind = kind;
            Text = text;
        }

        public override string ToString()
        {
            return Name;
        }
    }

    // Enumerates the embedded JsmCorpus resources (DS4MapperUnitTests.csproj
    // embeds JsmCorpus\**\*.txt with the logical name JsmCorpus/<relative path>).
    internal static class JsmCorpus
    {
        private const string Prefix = "JsmCorpus/";
        private const string SnippetFolder = "readme-snippets/";
        private const string ClassificationName = "readme-snippets.classification.txt";

        private static readonly Lazy<IReadOnlyList<JsmCorpusFile>> all = new Lazy<IReadOnlyList<JsmCorpusFile>>(Load);
        private static readonly Lazy<IReadOnlyDictionary<string, string>> classification =
            new Lazy<IReadOnlyDictionary<string, string>>(LoadClassification);

        public static IReadOnlyList<JsmCorpusFile> All => all.Value;

        public static IEnumerable<JsmCorpusFile> Configs => All.Where(file => file.Kind == JsmCorpusKind.Config);

        public static IEnumerable<JsmCorpusFile> Snippets => All.Where(file => file.Kind == JsmCorpusKind.Snippet);

        public static JsmCorpusFile Get(string name)
        {
            JsmCorpusFile file = All.FirstOrDefault(item => item.Name == name);
            Assert.IsNotNull(file, "Corpus file not found: " + name);
            return file;
        }

        // The text of a README snippet by its section number and position:
        // Snippet("1.2", 0) is the first block under section 1.2.
        public static JsmCorpusFile SnippetInSection(string section, int index)
        {
            JsmCorpusFile[] matches = Snippets
                .Where(file => file.Name.EndsWith("_s" + section + ".txt", StringComparison.Ordinal))
                .OrderBy(file => file.Name, StringComparer.Ordinal)
                .ToArray();
            Assert.IsTrue(index < matches.Length, $"Section {section} has {matches.Length} snippets");
            return matches[index];
        }

        // The names in a frozen command list (jsm-3.6.2-commands.txt, jsm-cc-commands.txt),
        // by group: "setting", "button" or "macro". Comments and blank lines are skipped.
        public static IReadOnlyDictionary<string, IReadOnlyList<string>> FrozenList(string fileName)
        {
            string text = ReadResource(typeof(JsmCorpus).Assembly, Prefix + fileName);
            Dictionary<string, List<string>> groups = new Dictionary<string, List<string>>(StringComparer.Ordinal)
            {
                ["setting"] = new List<string>(),
                ["button"] = new List<string>(),
                ["macro"] = new List<string>(),
            };
            List<string> current = null;
            foreach (string rawLine in text.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (line[0] == '[')
                {
                    string group = line.Trim('[', ']');
                    Assert.IsTrue(groups.TryGetValue(group, out current), "unknown group in " + fileName + ": " + line);
                    continue;
                }

                Assert.IsNotNull(current, "name before a group in " + fileName + ": " + line);
                current.Add(line);
            }

            return groups.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value);
        }

        // "config" or "prose" for every README snippet (readme-snippets.classification.txt).
        public static IReadOnlyDictionary<string, string> SnippetClassification => classification.Value;

        private static IReadOnlyList<JsmCorpusFile> Load()
        {
            Assembly assembly = typeof(JsmCorpus).Assembly;
            List<JsmCorpusFile> files = new List<JsmCorpusFile>();
            foreach (string resource in assembly.GetManifestResourceNames().OrderBy(name => name, StringComparer.Ordinal))
            {
                if (!resource.StartsWith(Prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                string name = resource.Substring(Prefix.Length).Replace('\\', '/');
                if (name == ClassificationName || name.EndsWith(".md", StringComparison.Ordinal) || name.EndsWith("-commands.txt", StringComparison.Ordinal) || name.StartsWith("golden/", StringComparison.Ordinal))
                {
                    continue;
                }

                JsmCorpusKind kind = name.StartsWith(SnippetFolder, StringComparison.Ordinal)
                    ? JsmCorpusKind.Snippet
                    : JsmCorpusKind.Config;
                files.Add(new JsmCorpusFile(name, kind, ReadResource(assembly, resource)));
            }

            return files;
        }

        private static IReadOnlyDictionary<string, string> LoadClassification()
        {
            Assembly assembly = typeof(JsmCorpus).Assembly;
            string text = ReadResource(assembly, Prefix + ClassificationName);
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string rawLine in text.Split('\n'))
            {
                string line = rawLine.Trim();
                int hash = line.IndexOf('#');
                if (hash >= 0) line = line.Substring(0, hash).Trim();
                if (line.Length == 0) continue;

                string[] parts = line.Split('=');
                Assert.AreEqual(2, parts.Length, "bad classification line: " + rawLine);
                result[SnippetFolder + parts[0].Trim()] = parts[1].Trim();
            }

            return result;
        }

        private static string ReadResource(Assembly assembly, string resource)
        {
            using (Stream stream = assembly.GetManifestResourceStream(resource))
            {
                Assert.IsNotNull(stream, "Missing embedded resource " + resource);
                using (MemoryStream buffer = new MemoryStream())
                {
                    stream.CopyTo(buffer);
                    // GetString (unlike StreamReader) keeps a byte order mark as U+FEFF.
                    return new UTF8Encoding(false).GetString(buffer.ToArray());
                }
            }
        }
    }
}

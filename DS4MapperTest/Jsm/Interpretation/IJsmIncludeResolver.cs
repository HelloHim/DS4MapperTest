using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Interpretation
{
    // A file an include line resolved to.
    public sealed class JsmIncludeFile
    {
        // The name the file is known by in diagnostics and origins, without directory or ".txt".
        public string Name { get; }
        public string Text { get; }

        public JsmIncludeFile(string name, string text)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Text = text ?? string.Empty;
        }
    }

    // Finds the file a bare path line ("GyroConfigs/_3Dmouse.txt") names (JSM_PLAN.md 11.3). Files are
    // found by name only: directories and ".txt" are ignored and case does not matter, so a config's
    // includes resolve wherever it was written. Step 17 adds the real resolver.
    public interface IJsmIncludeResolver
    {
        // 'name' is already normalised with JsmIncludeNames.Normalise.
        bool TryResolve(string name, out JsmIncludeFile file);
    }

    public static class JsmIncludeNames
    {
        // "GyroConfigs\_3Dmouse.TXT" -> "_3dmouse"
        public static string Normalise(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            string name = path.Trim().Trim('"');
            int slash = Math.Max(name.LastIndexOf('/'), name.LastIndexOf('\\'));
            if (slash >= 0)
            {
                name = name.Substring(slash + 1);
            }

            if (name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - 4);
            }

            return name.Trim().ToLowerInvariant();
        }
    }

    // A resolver over files held in memory, for tests.
    public sealed class JsmInMemoryIncludeResolver : IJsmIncludeResolver
    {
        private readonly Dictionary<string, JsmIncludeFile> files = new Dictionary<string, JsmIncludeFile>(StringComparer.Ordinal);

        public int ResolveCount { get; private set; }

        // 'path' may be a path or a bare name; only the name counts.
        public JsmInMemoryIncludeResolver Add(string path, string text)
        {
            string name = JsmIncludeNames.Normalise(path);
            files[name] = new JsmIncludeFile(name, text);
            return this;
        }

        public bool TryResolve(string name, out JsmIncludeFile file)
        {
            ResolveCount++;
            return files.TryGetValue(JsmIncludeNames.Normalise(name), out file);
        }
    }
}

using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    // Review candidates outside the repository before updating a pinned file.
    internal static class JsmGoldenPreview
    {
        internal static void Write(string path, string candidate)
        {
            string directory = Environment.GetEnvironmentVariable("JSM_PREVIEW_GOLDEN");
            if (string.IsNullOrEmpty(directory)) return;
            string original = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : string.Empty;
            string normalised = candidate.Replace("\r\n", "\n");
            if (original.Replace("\r\n", "\n") == normalised) return;
            Directory.CreateDirectory(directory);
            if (original.Contains("\r\n")) normalised = normalised.Replace("\n", "\r\n");
            File.WriteAllText(Path.Combine(directory, Path.GetFileName(path)), normalised, new UTF8Encoding(false));
            File.AppendAllText(Path.Combine(directory, "files.tsv"), path + "\t" + Path.GetFileName(path) + "\r\n", new UTF8Encoding(false));
        }
    }
}
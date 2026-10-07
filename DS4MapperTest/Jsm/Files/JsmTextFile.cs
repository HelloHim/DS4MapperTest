using System;
using System.IO;
using System.Text;

namespace DS4MapperTest.Jsm.Files
{
    // How a JSM .txt file becomes editor text and back (JSM_PLAN.md 11.1, 11.2).
    //
    // Reading: a UTF-8 or UTF-16 byte order mark is honoured and dropped; without one the bytes
    // are decoded as strict UTF-8, and when they are not valid UTF-8 as Windows-1252 (what an old
    // config saved by Notepad on a Western Windows is). Nothing else is changed: line endings,
    // trailing spaces, tabs and control characters come through as they are.
    //
    // Writing: UTF-8 without a byte order mark, the text exactly as given.
    public static class JsmTextFile
    {
        private static readonly UTF8Encoding strictUtf8 = new UTF8Encoding(false, true);
        private static readonly UTF8Encoding utf8NoBom = new UTF8Encoding(false, false);

        public static string Decode(byte[] bytes)
        {
            return Decode(bytes, out _);
        }

        // 'encodingName' says what was used: "UTF-8 (BOM)", "UTF-16 LE (BOM)", "UTF-16 BE (BOM)",
        // "UTF-8" or "Windows-1252".
        public static string Decode(byte[] bytes, out string encodingName)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                encodingName = "UTF-8 (BOM)";
                return utf8NoBom.GetString(bytes, 3, bytes.Length - 3);
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                encodingName = "UTF-16 LE (BOM)";
                return new UnicodeEncoding(false, false).GetString(bytes, 2, bytes.Length - 2);
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                encodingName = "UTF-16 BE (BOM)";
                return new UnicodeEncoding(true, false).GetString(bytes, 2, bytes.Length - 2);
            }

            try
            {
                string text = strictUtf8.GetString(bytes);
                encodingName = "UTF-8";
                return text;
            }
            catch (DecoderFallbackException)
            {
                encodingName = "Windows-1252";
                return Windows1252.GetString(bytes);
            }
        }

        // The profile name an imported file suggests (JSM_PLAN.md 11.1): the file name only, with the
        // directories and a ".txt" extension dropped.
        public static string ProfileNameFor(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            string name = Path.GetFileName(path);
            return string.Equals(Path.GetExtension(name), ".txt", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileNameWithoutExtension(name)
                : name;
        }

        public static byte[] Encode(string text)
        {
            return utf8NoBom.GetBytes(text ?? string.Empty);
        }

        // Windows-1252 from the code pages provider, without registering it for the whole process.
        private static Encoding Windows1252 => CodePagesEncodingProvider.Instance.GetEncoding(1252);
    }
}

using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DS4MapperTest.Jsm.Sync
{
    public enum JsmStoredTextStatus
    {
        // No "jsm" key: the profile has never opened the JSM view.
        Absent,

        // A readable "jsm" node with its text.
        Present,

        // A "jsm" node this version cannot read (wrong types, no text, a newer version). It is
        // treated as absent and left untouched until the next explicit Write replaces it.
        Malformed,
    }

    // What a profile stores in ExtensionData["jsm"] (JSM_PLAN.md 8.1), as read. Immutable.
    public sealed class JsmStoredText
    {
        public JsmStoredTextStatus Status { get; }

        // The text exactly as stored (line endings included); null unless Present.
        public string Text { get; }

        // "sha256:<hex>" of the text last generated or applied, or null when none is stored.
        public string AppliedTextHash { get; }

        // The compiler version of that apply, or null when none is stored.
        public int? AppliedCompilerVersion { get; }

        // Why a Malformed node could not be read; null otherwise.
        public string Problem { get; }

        public bool HasText => Status == JsmStoredTextStatus.Present;

        // True when the stored text is not the one last applied (or no applied hash is stored).
        public bool TextDiffersFromApplied => HasText && AppliedTextHash != JsmProfileTextStore.Hash(Text);

        private JsmStoredText(JsmStoredTextStatus status, string text, string appliedTextHash, int? appliedCompilerVersion, string problem)
        {
            Status = status;
            Text = text;
            AppliedTextHash = appliedTextHash;
            AppliedCompilerVersion = appliedCompilerVersion;
            Problem = problem;
        }

        internal static readonly JsmStoredText Absent = new JsmStoredText(JsmStoredTextStatus.Absent, null, null, null, null);

        internal static JsmStoredText Present(string text, string hash, int? compilerVersion)
        {
            return new JsmStoredText(JsmStoredTextStatus.Present, text, hash, compilerVersion, null);
        }

        internal static JsmStoredText Malformed(string problem)
        {
            return new JsmStoredText(JsmStoredTextStatus.Malformed, null, null, null, problem);
        }

        public override string ToString()
        {
            return Status + (Problem != null ? ": " + Problem : string.Empty);
        }
    }

    // Reads and writes UniversalProfile.ExtensionData["jsm"] (JSM_PLAN.md 8.1):
    //
    //   "jsm": {
    //     "version": 1,
    //     "text": "<exactly as typed>",
    //     "applied": { "textHash": "sha256:<hex>", "compilerVersion": 1 },
    //     "chordLayers": [ { "set": 0, "layer": 1, "name": "JSM chord L", "chord": "L" } ],
    //     ... keys this version does not own yet (includes, autoLoad, anything else)
    //   }
    //
    // ExtensionData holds the unknown root fields of a profile file, which the serializer and the
    // store keep and UniversalClassicProfileProjector clones, so the node survives every save.
    // The text is never normalised. Keys inside "jsm" and inside "applied" that this class does not
    // own are passed through untouched. Reading never throws and never changes the profile.
    public static class JsmProfileTextStore
    {
        public const string ExtensionKey = "jsm";

        // The format of the "jsm" node.
        public const int FormatVersion = 1;

        // The version of the text compiler recorded with an apply. A later compiler that merges
        // differently raises it, so a profile applied by an older one can be told apart.
        public const int CompilerVersion = 1;

        private const string HashPrefix = "sha256:";

        // "sha256:" and the lower case hex of the SHA-256 of the text's UTF-8 bytes.
        public static string Hash(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
            return HashPrefix + Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        }

        public static JsmStoredText Read(UniversalProfile profile)
        {
            JToken node = profile?.ExtensionData?[ExtensionKey];
            if (node == null)
            {
                return JsmStoredText.Absent;
            }

            if (!(node is JObject jsm))
            {
                return JsmStoredText.Malformed("\"jsm\" is " + Describe(node) + ", not an object");
            }

            JToken version = jsm["version"];
            if (version != null)
            {
                if (version.Type != JTokenType.Integer)
                {
                    return JsmStoredText.Malformed("\"jsm.version\" is " + Describe(version) + ", not an integer");
                }

                long number = version.Value<long>();
                if (number > FormatVersion)
                {
                    return JsmStoredText.Malformed("\"jsm.version\" " + number + " is newer than this application supports (" + FormatVersion + ")");
                }
            }

            JToken text = jsm["text"];
            if (text == null)
            {
                return JsmStoredText.Malformed("\"jsm\" has no text");
            }

            if (text.Type != JTokenType.String)
            {
                return JsmStoredText.Malformed("\"jsm.text\" is " + Describe(text) + ", not a string");
            }

            string hash = null;
            int? compilerVersion = null;
            JToken applied = jsm["applied"];
            if (applied != null && applied.Type != JTokenType.Null)
            {
                if (!(applied is JObject appliedObject))
                {
                    return JsmStoredText.Malformed("\"jsm.applied\" is " + Describe(applied) + ", not an object");
                }

                JToken textHash = appliedObject["textHash"];
                if (textHash != null && textHash.Type != JTokenType.Null)
                {
                    if (textHash.Type != JTokenType.String)
                    {
                        return JsmStoredText.Malformed("\"jsm.applied.textHash\" is " + Describe(textHash) + ", not a string");
                    }

                    hash = textHash.Value<string>();
                }

                JToken compiler = appliedObject["compilerVersion"];
                if (compiler != null && compiler.Type != JTokenType.Null)
                {
                    if (compiler.Type != JTokenType.Integer)
                    {
                        return JsmStoredText.Malformed("\"jsm.applied.compilerVersion\" is " + Describe(compiler) + ", not an integer");
                    }

                    compilerVersion = (int)Math.Clamp(compiler.Value<long>(), int.MinValue, int.MaxValue);
                }
            }

            return JsmStoredText.Present(text.Value<string>(), hash, compilerVersion);
        }

        private static string Describe(JToken token)
        {
            switch (token.Type)
            {
                case JTokenType.Null: return "null";
                case JTokenType.Integer: return "an integer";
                case JTokenType.Array: return "an array";
                case JTokenType.Object: return "an object";
                case JTokenType.String: return "a string";
                case JTokenType.Float: return "a number";
                case JTokenType.Boolean: return "a boolean";
                default: return "a " + token.Type.ToString().ToLowerInvariant();
            }
        }

        // The "chordLayers" list as stored (JSM_PLAN.md 8.1, 8.6(d)), well formed entries only, in
        // stored order; 'problems' says why each other entry was skipped. Whether an entry still
        // matches a layer of the profile is JsmChordLayerRegistry's business. Never throws.
        public static IReadOnlyList<JsmChordLayerEntry> ReadChordLayers(UniversalProfile profile, out IReadOnlyList<string> problems)
        {
            List<JsmChordLayerEntry> entries = new List<JsmChordLayerEntry>();
            List<string> found = new List<string>();
            problems = found;
            if (!(profile?.ExtensionData?[ExtensionKey] is JObject jsm) || jsm["chordLayers"] == null || jsm["chordLayers"].Type == JTokenType.Null)
            {
                return entries;
            }

            if (!(jsm["chordLayers"] is JArray list))
            {
                found.Add("\"jsm.chordLayers\" is " + Describe(jsm["chordLayers"]) + ", not an array");
                return entries;
            }

            for (int i = 0; i < list.Count; i++)
            {
                string where = "\"jsm.chordLayers[" + i.ToString(CultureInfo.InvariantCulture) + "]\"";
                if (!(list[i] is JObject item))
                {
                    found.Add(where + " is " + Describe(list[i]) + ", not an object");
                    continue;
                }

                JToken set = item["set"];
                JToken layer = item["layer"];
                JToken name = item["name"];
                JToken chord = item["chord"];
                if (set?.Type != JTokenType.Integer || layer?.Type != JTokenType.Integer)
                {
                    found.Add(where + " needs integer \"set\" and \"layer\"");
                    continue;
                }

                if (name?.Type != JTokenType.String || chord?.Type != JTokenType.String)
                {
                    found.Add(where + " needs string \"name\" and \"chord\"");
                    continue;
                }

                long setNumber = set.Value<long>();
                long layerNumber = layer.Value<long>();
                if (setNumber < 0 || setNumber > int.MaxValue || layerNumber < 0 || layerNumber > int.MaxValue)
                {
                    found.Add(where + " has a set or layer out of range");
                    continue;
                }

                if (!JsmButtons.TryParse(chord.Value<string>(), out JsmButton button) || button == JsmButton.NONE)
                {
                    found.Add(where + " names an unknown chord button \"" + chord.Value<string>() + "\"");
                    continue;
                }

                entries.Add(new JsmChordLayerEntry((int)setNumber, (int)layerNumber, name.Value<string>(), button));
            }

            return entries;
        }

        // Stores the chord layer registry. An empty list removes "chordLayers" (and the "jsm" node
        // when nothing else is left in it; nothing is written into a profile that has no "jsm" node);
        // other keys of "jsm" are kept, a "jsm" node that is not an object is replaced only when there
        // is something to store.
        public static void WriteChordLayers(UniversalProfile profile, IEnumerable<JsmChordLayerEntry> entries)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            JArray list = new JArray((entries ?? Array.Empty<JsmChordLayerEntry>()).Select(entry => entry.ToJson()));
            JObject jsm = profile.ExtensionData?[ExtensionKey] as JObject;
            if (list.Count == 0)
            {
                // A node that held nothing but the registry (a merge with no text) goes with it.
                if (jsm != null && jsm.Remove("chordLayers") && jsm.Count == 0)
                {
                    profile.ExtensionData.Remove(ExtensionKey);
                }

                return;
            }

            if (profile.ExtensionData == null)
            {
                profile.ExtensionData = new JObject();
            }

            if (jsm == null)
            {
                jsm = new JObject();
                profile.ExtensionData[ExtensionKey] = jsm;
            }

            jsm["chordLayers"] = list;
        }

        // Writes the text exactly as given and the applied hash (null keeps no hash). Keys of an
        // existing "jsm" object (and of its "applied" object) that this class does not own are
        // kept; a "jsm" node that is not an object is replaced.
        public static void Write(UniversalProfile profile, string text, string appliedTextHash)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (text == null) throw new ArgumentNullException(nameof(text));

            if (profile.ExtensionData == null)
            {
                profile.ExtensionData = new JObject();
            }

            if (!(profile.ExtensionData[ExtensionKey] is JObject jsm))
            {
                jsm = new JObject();
                profile.ExtensionData[ExtensionKey] = jsm;
            }

            jsm["version"] = FormatVersion;
            jsm["text"] = new JValue(text);
            if (!(jsm["applied"] is JObject applied))
            {
                applied = new JObject();
                jsm["applied"] = applied;
            }

            if (appliedTextHash == null)
            {
                applied.Remove("textHash");
                applied.Remove("compilerVersion");
            }
            else
            {
                applied["textHash"] = appliedTextHash;
                applied["compilerVersion"] = CompilerVersion;
            }
        }
    }
}

using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text;

namespace DS4MapperUnitTests.Jsm
{
    // ExtensionData["jsm"] (JSM_PLAN.md 8.1): the text is stored exactly as typed and comes back byte
    // identical through the serializer and the store; keys this version does not own survive; a
    // node it cannot read is reported, never thrown, and left alone until the next explicit write.
    [TestClass]
    public class JsmProfileTextStoreTests
    {
        private const int RandomTexts = 5000;
        private const int Seed = 20261007;

        private static UniversalProfile Profile() => JsmMergeTestKit.Baseline();

        private static UniversalProfile SerializerRoundTrip(UniversalProfile profile)
        {
            return UniversalProfileSerializer.Deserialize(UniversalProfileSerializer.Serialize(profile));
        }

        private static void AssertSameBytes(string expected, string actual, string what)
        {
            Assert.IsNotNull(actual, what);
            CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual), what);
            Assert.AreEqual(expected.Length, actual.Length, what + ": UTF-16 length");
            Assert.IsTrue(string.Equals(expected, actual, StringComparison.Ordinal), what);
        }

        // ---- reading ----------------------------------------------------------------------------

        [TestMethod]
        public void NoJsmKey_IsAbsent_AndReadingChangesNothing()
        {
            UniversalProfile profile = Profile();
            string before = UniversalProfileSerializer.Serialize(profile);
            JsmStoredText stored = JsmProfileTextStore.Read(profile);
            Assert.AreEqual(JsmStoredTextStatus.Absent, stored.Status);
            Assert.IsFalse(stored.HasText);
            Assert.IsNull(stored.Text);
            Assert.IsNull(JsmProfileTextStore.Read(null).Text);
            Assert.AreEqual(before, UniversalProfileSerializer.Serialize(profile));
        }

        [TestMethod]
        public void WriteThenRead_GivesTheTextHashAndCompilerVersion()
        {
            UniversalProfile profile = Profile();
            string hash = JsmProfileTextStore.Hash("E = A\r\n");
            JsmProfileTextStore.Write(profile, "E = B\r\n", hash);
            JsmStoredText stored = JsmProfileTextStore.Read(profile);
            Assert.AreEqual(JsmStoredTextStatus.Present, stored.Status);
            Assert.AreEqual("E = B\r\n", stored.Text);
            Assert.AreEqual(hash, stored.AppliedTextHash);
            Assert.AreEqual(JsmProfileTextStore.CompilerVersion, stored.AppliedCompilerVersion);
            Assert.IsTrue(stored.TextDiffersFromApplied);
            Assert.AreEqual(1, (int)profile.ExtensionData["jsm"]["version"]);

            JsmProfileTextStore.Write(profile, "E = B\r\n", JsmProfileTextStore.Hash("E = B\r\n"));
            Assert.IsFalse(JsmProfileTextStore.Read(profile).TextDiffersFromApplied);

            JsmProfileTextStore.Write(profile, "", null);
            JsmStoredText noHash = JsmProfileTextStore.Read(profile);
            Assert.AreEqual(JsmStoredTextStatus.Present, noHash.Status, "an empty text is still a text");
            Assert.AreEqual(string.Empty, noHash.Text);
            Assert.IsNull(noHash.AppliedTextHash);
            Assert.IsTrue(noHash.TextDiffersFromApplied, "no applied hash: never applied");
        }

        // ---- exact text ----------------------------------------------------------------------------

        private static readonly string[] Awkward =
        {
            "",
            "RESET_MAPPINGS\r\nGYRO_SENS = 2 # aim\r\n",
            "RESET_MAPPINGS\nGYRO_SENS = 2\n",
            "A = B\r\nC = D\nE = F\rG = H\r\n\r\n\n\r",
            "E = A\uFEFF# BOM in the middle\r\n\uFEFF",
            "\uFEFFE = A",
            "E = A   \r\nS = B\t \r\n   ",
            "\0NUL\u0001\u001F\u007F\u2028\u2029\u0085",
            "\"quotes\" and \\backslashes\\ and </script> and \u00E9\u00E8 and \U0001F3AE",
            "line\r\n\r\n\r\n\r\n",
            new string('x', 100000) + "\r\n",
        };

        [TestMethod]
        public void AwkwardTexts_AreByteIdenticalAfterWriteSerializerAndStore()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                UniversalProfileStore store = new UniversalProfileStore(temp.Path);
                for (int i = 0; i < Awkward.Length; i++)
                {
                    UniversalProfile profile = Profile();
                    JsmProfileTextStore.Write(profile, Awkward[i], JsmProfileTextStore.Hash(Awkward[i]));
                    AssertSameBytes(Awkward[i], JsmProfileTextStore.Read(profile).Text, "#" + i + " after write");
                    AssertSameBytes(Awkward[i], JsmProfileTextStore.Read(SerializerRoundTrip(profile)).Text, "#" + i + " after the serializer");

                    store.Save(profile);
                    UniversalProfile loaded = store.LoadFromPath(store.GetProfilePath(profile.ProfileId));
                    JsmStoredText stored = JsmProfileTextStore.Read(loaded);
                    AssertSameBytes(Awkward[i], stored.Text, "#" + i + " after the store");
                    Assert.IsFalse(stored.TextDiffersFromApplied, "#" + i + ": the hash still matches");
                }
            }
        }

        // Random strings of Unicode scalar values (any code point but a lone surrogate, which has no
        // UTF-8 form and so cannot be in a UTF-8 profile file), weighted towards line endings,
        // whitespace, control characters, the BOM, JSON's special characters and astral characters.
        internal static string RandomText(Random random)
        {
            int length = random.Next(4) == 0 ? random.Next(0, 4) : random.Next(0, 400);
            StringBuilder text = new StringBuilder();
            while (text.Length < length)
            {
                switch (random.Next(12))
                {
                    case 0: text.Append("\r\n"); break;
                    case 1: text.Append(random.Next(2) == 0 ? '\n' : '\r'); break;
                    case 2: text.Append(random.Next(2) == 0 ? ' ' : '\t'); break;
                    case 3: text.Append((char)random.Next(0, 0x20)); break;
                    case 4: text.Append(random.Next(3) == 0 ? "FEFF" : random.Next(2) == 0 ? "\"" : "\\"); break;
                    case 5: text.Append(char.ConvertFromUtf32(random.Next(0x10000, 0x110000))); break;
                    case 6:
                        int bmp = random.Next(0x80, 0x10000);
                        text.Append(bmp >= 0xD800 && bmp <= 0xDFFF ? '\u00A0' : (char)bmp);
                        break;
                    case 7: text.Append("# comment"); break;
                    case 8: text.Append(" = "); break;
                    default: text.Append((char)random.Next(0x20, 0x7F)); break;
                }
            }

            return text.ToString();
        }

        [TestMethod]
        public void RandomTexts_AreByteIdenticalAfterWriteStoreAndRead()
        {
            Random random = new Random(Seed);
            using (TempDirectory temp = new TempDirectory())
            {
                UniversalProfileStore store = new UniversalProfileStore(temp.Path);
                UniversalProfile profile = Profile();
                for (int i = 0; i < RandomTexts; i++)
                {
                    string text = RandomText(random);
                    JsmProfileTextStore.Write(profile, text, JsmProfileTextStore.Hash(text));
                    store.Save(profile);
                    UniversalProfile loaded = store.LoadFromPath(store.GetProfilePath(profile.ProfileId));
                    JsmStoredText stored = JsmProfileTextStore.Read(loaded);
                    AssertSameBytes(text, stored.Text, "#" + i);
                    Assert.AreEqual(JsmProfileTextStore.Hash(text), stored.AppliedTextHash, "#" + i);
                }
            }
        }

        // ---- keys this version does not own --------------------------------------------------------

        [TestMethod]
        public void UnknownKeysInsideJsm_SurviveReadWriteAndTheStore()
        {
            UniversalProfile profile = Profile();
            profile.ExtensionData["jsm"] = ParseKeepingStrings(@"{
                ""version"": 1,
                ""text"": ""old"",
                ""includes"": [ { ""name"": ""xbox"", ""text"": ""A = S\r\n"" } ],
                ""chordLayers"": [ { ""set"": 0, ""layer"": 3, ""name"": ""JSM chord L"", ""chord"": ""L"" } ],
                ""autoLoad"": [ ""eldenring.exe"" ],
                ""applied"": { ""textHash"": ""sha256:00"", ""compilerVersion"": 1, ""at"": ""2026-10-07T10:00:00Z"" },
                ""future"": { ""a"": [ 1, 2.5, null, true ] }
            }");
            profile.ExtensionData["neighbour"] = new JObject { ["x"] = 1 };
            JObject expected = (JObject)profile.ExtensionData.DeepClone();

            JsmProfileTextStore.Read(profile);
            Assert.IsTrue(JToken.DeepEquals(expected, profile.ExtensionData), "reading changes nothing");

            JsmProfileTextStore.Write(profile, "new\r\n", JsmProfileTextStore.Hash("new\r\n"));
            expected["jsm"]["text"] = "new\r\n";
            expected["jsm"]["applied"]["textHash"] = JsmProfileTextStore.Hash("new\r\n");

            using (TempDirectory temp = new TempDirectory())
            {
                UniversalProfileStore store = new UniversalProfileStore(temp.Path);
                store.Save(profile);
                UniversalProfile loaded = store.LoadFromPath(store.GetProfilePath(profile.ProfileId));
                Assert.IsTrue(JToken.DeepEquals(expected, loaded.ExtensionData), loaded.ExtensionData.ToString(Formatting.None));
                Assert.AreEqual(JTokenType.String, loaded.ExtensionData["jsm"]["applied"]["at"].Type, "a date-like string stays a string");
            }
        }

        // JObject.Parse would turn a date-like string into a Date; the store never does.
        private static JObject ParseKeepingStrings(string json)
        {
            using (JsonTextReader reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
            {
                return JObject.Load(reader);
            }
        }

        // ---- malformed nodes -----------------------------------------------------------------------

        [TestMethod]
        [DataRow("\"text\"", "a string")]
        [DataRow("5", "an integer")]
        [DataRow("[]", "an array")]
        [DataRow("null", "null")]
        [DataRow("{}", "no text")]
        [DataRow("{\"version\":1}", "no text")]
        [DataRow("{\"text\":5}", "jsm.text")]
        [DataRow("{\"text\":null}", "jsm.text")]
        [DataRow("{\"text\":[\"a\"]}", "jsm.text")]
        [DataRow("{\"version\":\"1\",\"text\":\"E = A\"}", "jsm.version")]
        [DataRow("{\"version\":2,\"text\":\"E = A\"}", "newer")]
        [DataRow("{\"text\":\"E = A\",\"applied\":\"x\"}", "jsm.applied")]
        [DataRow("{\"text\":\"E = A\",\"applied\":{\"textHash\":5}}", "jsm.applied.textHash")]
        [DataRow("{\"text\":\"E = A\",\"applied\":{\"compilerVersion\":\"1\"}}", "jsm.applied.compilerVersion")]
        public void MalformedNode_IsReportedNeverThrown_AndKeptUntilTheNextWrite(string node, string problem)
        {
            UniversalProfile profile = Profile();
            JToken raw = JToken.Parse(node);
            profile.ExtensionData["jsm"] = raw.DeepClone();

            JsmStoredText stored = JsmProfileTextStore.Read(profile);
            Assert.AreEqual(JsmStoredTextStatus.Malformed, stored.Status);
            Assert.IsFalse(stored.HasText);
            Assert.IsNull(stored.Text);
            StringAssert.Contains(stored.Problem, problem);
            Assert.IsTrue(JToken.DeepEquals(raw, profile.ExtensionData["jsm"]), "reading leaves the node alone");

            // Load and save keep it as it is.
            UniversalProfile loaded = SerializerRoundTrip(profile);
            Assert.IsTrue(JToken.DeepEquals(raw, loaded.ExtensionData["jsm"]), loaded.ExtensionData["jsm"]?.ToString(Formatting.None));
            Assert.AreEqual(JsmStoredTextStatus.Malformed, JsmProfileTextStore.Read(loaded).Status);

            // An explicit write replaces what it owns.
            JsmProfileTextStore.Write(loaded, "E = B", JsmProfileTextStore.Hash("E = B"));
            JsmStoredText written = JsmProfileTextStore.Read(loaded);
            Assert.AreEqual(JsmStoredTextStatus.Present, written.Status, written.ToString());
            Assert.AreEqual("E = B", written.Text);
            Assert.IsFalse(written.TextDiffersFromApplied);
        }

        [TestMethod]
        public void MalformedNode_KeepsItsUnknownKeysOnTheNextWrite()
        {
            UniversalProfile profile = Profile();
            profile.ExtensionData["jsm"] = JObject.Parse("{\"text\":5,\"includes\":[{\"name\":\"x\"}],\"applied\":{\"textHash\":5,\"keep\":1}}");
            JsmProfileTextStore.Write(profile, "E = B", null);
            Assert.AreEqual("[{\"name\":\"x\"}]", profile.ExtensionData["jsm"]["includes"].ToString(Formatting.None));
            Assert.AreEqual("{\"keep\":1}", profile.ExtensionData["jsm"]["applied"].ToString(Formatting.None));
        }

        // ---- the hash ----------------------------------------------------------------------------

        [TestMethod]
        public void Hash_IsSha256OfTheUtf8Bytes_AndStable()
        {
            Assert.AreEqual("sha256:e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", JsmProfileTextStore.Hash(""));
            Assert.AreEqual("sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", JsmProfileTextStore.Hash("abc"));
            // U+00E9 is two UTF-8 bytes (C3 A9), not one Latin-1 byte.
            Assert.AreEqual("sha256:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(new byte[] { 0xC3, 0xA9 })).ToLowerInvariant(),
                JsmProfileTextStore.Hash("\u00E9"));
            Assert.AreNotEqual(JsmProfileTextStore.Hash("E = A\r\n"), JsmProfileTextStore.Hash("E = A\n"), "line endings count");
            Assert.AreNotEqual(JsmProfileTextStore.Hash("E = A "), JsmProfileTextStore.Hash("E = A"), "trailing spaces count");

            Random random = new Random(Seed + 1);
            for (int i = 0; i < 200; i++)
            {
                string text = RandomText(random);
                Assert.AreEqual(JsmProfileTextStore.Hash(text), JsmProfileTextStore.Hash(new string(text.ToCharArray())));
                StringAssert.Matches(JsmProfileTextStore.Hash(text), new System.Text.RegularExpressions.Regex("^sha256:[0-9a-f]{64}$"));
            }
        }

        internal sealed class TempDirectory : IDisposable
        {
            public TempDirectory()
            {
                Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DS4MT-jsm-text-tests", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path);
            }

            public string Path { get; }

            public void Dispose()
            {
                string tempRoot = System.IO.Path.GetFullPath(System.IO.Path.GetTempPath());
                string fullPath = System.IO.Path.GetFullPath(Path);
                if (fullPath.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase) && Directory.Exists(fullPath))
                {
                    Directory.Delete(fullPath, recursive: true);
                }
            }
        }
    }
}

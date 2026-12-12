using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmButtonSlotTests;

namespace DS4MapperUnitTests.Jsm
{
    // The JSM text side of toggles, turbo, simultaneous presses and double presses once they
    // behave as JoyShockMapper does: what text creates reads back exactly, so it is generated,
    // round trips, is patched by UI edits and is reset when its line is deleted; app-only settings
    // (Interruptable on, a First Press Limit of 0, a regular press turbo) stay UI only and are
    // never touched by unrelated text.
    [TestClass]
    public class JsmDigitalInputTextTests
    {
        private const UniversalInputId W = UniversalInputId.FaceButtonWest;
        private const UniversalInputId N = UniversalInputId.FaceButtonNorth;
        private const UniversalInputId S = UniversalInputId.FaceButtonSouth;
        private const UniversalInputId L = UniversalInputId.LeftShoulder;
        private const UniversalInputId R = UniversalInputId.RightShoulder;

        private static UniversalProfile FromText(string text) => JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text).Model;

        // Every binding shape the four features can be written in: merged into the baseline, the
        // model generates text that states it, parses cleanly and merges back to the same model.
        [TestMethod]
        public void TextBindings_RoundTrip()
        {
            (string Text, string[] Expect)[] cases =
            {
                (@"W = ^R\", new[] { @"W = ^R" }),
                ("W = ^R_", new[] { "W = ^R_" }),
                (@"ZL = ^RMOUSE\ RMOUSE_", new[] { @"ZL = ^RMOUSE\ RMOUSE" + "\r\n" }),
                ("W = ^R'", new[] { "W = ^R'" }),
                ("W = ^R/", new[] { "W = ^R/" }),
                ("S = SPACE+", new[] { "S = SPACE+" }),
                ("TURBO_PERIOD = 50\nS = SPACE+", new[] { "TURBO_PERIOD = 50", "S = SPACE+" }),
                ("HOLD_PRESS_TIME = 200\nS = R E+", new[] { "HOLD_PRESS_TIME = 200", "S = E+ R'" }),   // the regular press (turbo) is written before the tap now
                ("L+R = Q", new[] { "L+R = Q" }),
                ("L = A\nR = B\nL+R = Q", new[] { "L = A", "R = B", "L+R = Q" }),
                (@"L+R = Q\ E\", new[] { @"L+R = Q\ E\" }),
                ("SIM_PRESS_WINDOW = 70\nL+R = Q", new[] { "SIM_PRESS_WINDOW = 70", "L+R = Q" }),
                ("N,N = X", new[] { "N,N = X" }),
                ("N = R\nN,N = X", new[] { "N = R", "N,N = X" }),
                ("N = R E\nN,N = X", new[] { "N = R E", "N,N = X" }),
                (@"N = ^R\" + "\nN,N = ^X\\", new[] { "N,N = ^X" }),
                ("HOLD_PRESS_TIME = 200\nDBL_PRESS_WINDOW = 120\nN = R\nN,N = X", new[] { "HOLD_PRESS_TIME = 200", "DBL_PRESS_WINDOW = 120", "N,N = X" }),
            };

            foreach ((string text, string[] expect) in cases)
            {
                UniversalProfile model = FromText(text);
                JsmExportTestKit.RoundTrip check = JsmExportTestKit.Check(model);
                Assert.IsNull(check.Problem, text + ": " + check.Problem + "\n" + check.Text);
                foreach (string line in expect)
                {
                    StringAssert.Contains(check.Text, line, text);
                }

                Assert.IsFalse(check.Report.UiOnly.Any(item => item.ToString().Contains("Button")), text + ": " +
                    string.Join("; ", check.Report.UiOnly.Select(item => item.ToString())));
            }
        }

        // Deleting the line of a binding the text made resets it (it used to stay, because it read
        // as UI only): the sticky binding of the audit, for each feature.
        [TestMethod]
        public void DeletedLines_ResetWhatTheTextMade()
        {
            (string Text, UniversalInputId[] Inputs)[] cases =
            {
                ("W = ^R_", new[] { W }),
                (@"W = ^R\", new[] { W }),
                ("S = SPACE+", new[] { S }),
                ("L+R = Q", new[] { L, R }),
                ("N = R\nN,N = X", new[] { N }),
                ("N,N = X", new[] { N }),
            };

            foreach ((string text, UniversalInputId[] inputs) in cases)
            {
                UniversalProfile model = FromText(text);
                foreach (UniversalInputId input in inputs)
                {
                    Assert.IsTrue(JsmMergeTestKit.FuncsOf(model, input)?.Count > 0, text + ": bound");
                }

                JsmMergeResult deleted = JsmMergeTestKit.Merge(model, "# the line is gone");
                foreach (UniversalInputId input in inputs)
                {
                    Assert.IsFalse(JsmMergeTestKit.FuncsOf(deleted.Model, input)?.Count > 0, text + ": " + input + " still bound");
                }
            }

            // Only the simultaneous line is deleted: both buttons keep their own binding and lose
            // their half of the pair.
            UniversalProfile pair = FromText("L = A\nR = B\nL+R = Q");
            UniversalProfile kept = JsmMergeTestKit.Merge(pair, "L = A\nR = B").Model;
            foreach (UniversalInputId input in new[] { L, R })
            {
                JArray funcs = JsmMergeTestKit.FuncsOf(kept, input);
                Assert.AreEqual(1, funcs.Count, input.ToString());
                Assert.AreEqual("NormalPress", (string)funcs[0]["Type"]);
            }
        }

        // A binding made in the app with Interruptable on (the default) next to a double press, a
        // double press with no First Press Limit and a regular press turbo stay UI only: no line is
        // generated for them, the report says why, and text that does not name them leaves them
        // byte for byte alone.
        [TestMethod]
        public void UiOnlySettings_AreKeptAndReported()
        {
            UniversalProfile model = FromText("W = R");
            JObject waiting = P(F("NormalPress", K("R")), F("DoublePress", K("X"), "{\"DurationMs\":150,\"FirstPressLimitMs\":150}"));
            JObject noLimit = P(F("NormalPress", K("R"), "{\"Interruptable\":false}"), F("DoublePress", K("X"), "{\"DurationMs\":150}"));
            JObject pressTurbo = P(F("HoldPress", K("T"), "{\"HoldTime\":150,\"TurboEnabled\":true,\"TurboDurationMs\":80}"));
            JsmExportTestKit.SetPayload(model, N, waiting);
            JsmExportTestKit.SetPayload(model, S, noLimit);
            JsmExportTestKit.SetPayload(model, UniversalInputId.FaceButtonEast, pressTurbo);
            JObject before = JsmMergeTestKit.Json(model);

            (string text, JsmGenerationReport report) = JsmExporter.Generate(model);
            Assert.IsFalse(text.Contains("N = ") || text.Contains("N,N") || text.Contains("S = ") || text.Contains("E = "), text);
            string uiOnly = string.Join("\n", report.UiOnly.Select(item => item.ToString()));
            StringAssert.Contains(uiOnly, "Interruptable is on");
            StringAssert.Contains(uiOnly, "First Press Limit is off");
            StringAssert.Contains(uiOnly, "a hold press with turbo has no JSM form");

            UniversalProfile merged = JsmMergeTestKit.Merge(model, "W = Q").Model;
            foreach (UniversalInputId input in new[] { N, S, UniversalInputId.FaceButtonEast })
            {
                Assert.IsTrue(JToken.DeepEquals(JsmMergeTestKit.PayloadOf(model, input), JsmMergeTestKit.PayloadOf(merged, input)), input.ToString());
            }

            Assert.IsNull(JsmExportTestKit.Check(model).Problem);
            Assert.IsTrue(JToken.DeepEquals(before, JsmMergeTestKit.Json(model)), "generation never changes the profile");
        }

        // A line that names a binding made in the app replaces the value and keeps the app-only
        // settings next to it, as every other binding does; the report says
        // that Interruptable on was kept.
        [TestMethod]
        public void ExplicitLine_KeepsInterruptableAndReportsIt()
        {
            UniversalProfile model = FromText("W = R");
            JsmExportTestKit.SetPayload(model, N, P(F("NormalPress", K("R")), F("DoublePress", K("X"), "{\"DurationMs\":150}")));
            JsmMergeResult merged = JsmMergeTestKit.Merge(model, "N = R\nN,N = Y");
            JArray funcs = JsmMergeTestKit.FuncsOf(merged.Model, N);
            Assert.IsNull(funcs.Single(func => (string)func["Type"] == "NormalPress")["Settings"]?["Interruptable"], "Interruptable on is kept");
            Assert.AreEqual(150, (int)funcs.Single(func => (string)func["Type"] == "DoublePress")["Settings"]["FirstPressLimitMs"],
                "the line writes JSM's first press limit");
            StringAssert.Contains(merged.Report.Render(), "Interruptable is on");
        }

        // UI edits patch only the value of the affected line; comments and other lines stay.
        [TestMethod]
        public void UiEdits_PatchTheLines()
        {
            string text = "# my binds\r\nL+R = Q   # combo\r\nN = R\r\nN,N = X # double\r\nS = SPACE+\r\n";
            UniversalProfile before = FromText(text);
            UniversalProfile after = before.Clone();

            foreach (UniversalInputId input in new[] { L, R })
            {
                JObject payload = (JObject)JsmMergeTestKit.PayloadOf(after, input).DeepClone();
                payload["Functions"][0]["OutputActions"][0]["Code"] = "E";
                JsmExportTestKit.SetPayload(after, input, payload);
            }

            JObject n = (JObject)JsmMergeTestKit.PayloadOf(after, N).DeepClone();
            ((JArray)n["Functions"]).Single(func => (string)func["Type"] == "DoublePress")["OutputActions"][0]["Code"] = "Z";
            JsmExportTestKit.SetPayload(after, N, n);

            JObject s = (JObject)JsmMergeTestKit.PayloadOf(after, S).DeepClone();
            s["Functions"][0]["Settings"]["TurboDurationMs"] = 60;
            JsmExportTestKit.SetPayload(after, S, s);

            JsmPatchSet patch = JsmLinePatcher.Patch(JsmDocument.Parse(text, JsmCommandTable.Default), before, after);
            Assert.IsFalse(patch.Failed, string.Join("; ", patch.Diagnostics.Select(d => d.Message)));
            string patched = patch.Document.Text;
            StringAssert.Contains(patched, "# my binds\r\nL+R = E   # combo\r\nN = R\r\nN,N = Z # double\r\nS = SPACE+\r\n");
            StringAssert.Contains(patched, "TURBO_PERIOD = 60");
            UniversalProfile reapplied = JsmMergeTestKit.Merge(before, patched).Model;
            Assert.IsNull(JsmModelEquivalence.FirstDifference(JsmMergeTestKit.Json(reapplied), JsmMergeTestKit.Json(after)));
        }

        // A pair removed in the text ("= NONE") or in the app (the sync deletes its line, or writes
        // NONE when the line has a comment to keep).
        [TestMethod]
        public void PairRemoval_BothWays()
        {
            UniversalProfile pair = FromText("L = A\nR = B\nL+R = Q");
            UniversalProfile removed = JsmMergeTestKit.Merge(pair, "L = A\nR = B\nL+R = Q\nL+R = NONE").Model;
            foreach (UniversalInputId input in new[] { L, R })
            {
                Assert.IsFalse(JsmMergeTestKit.FuncsOf(removed, input).Any(func => (string)func["Type"] == "SimultaneousPress"), input.ToString());
            }

            foreach (string comment in new[] { string.Empty, " # combo" })
            {
                string text = "L = A\r\nR = B\r\nL+R = Q" + comment + "\r\n";
                UniversalProfile before = FromText(text);
                UniversalProfile after = before.Clone();
                foreach (UniversalInputId input in new[] { L, R })
                {
                    JObject payload = (JObject)JsmMergeTestKit.PayloadOf(after, input).DeepClone();
                    ((JArray)payload["Functions"]).Where(func => (string)func["Type"] == "SimultaneousPress").ToList().ForEach(func => func.Remove());
                    JsmExportTestKit.SetPayload(after, input, payload);
                }

                JsmPatchSet patch = JsmLinePatcher.Patch(JsmDocument.Parse(text, JsmCommandTable.Default), before, after);
                Assert.IsFalse(patch.Failed, string.Join("; ", patch.Diagnostics.Select(d => d.Message)));
                Assert.AreEqual(comment.Length == 0 ? "L = A\r\nR = B\r\n" : "L = A\r\nR = B\r\nL+R = NONE# combo\r\n", patch.Document.Text);
            }
        }

        // What still differs from JoyShockMapper is applied with a note on its line and stays
        // UI only, so it is never generated.
        [TestMethod]
        public void RemainingDifferences_AreNoted()
        {
            foreach (string text in new[] { "N = !R\\\nN,N = X", "N = !R/\nN,N = X", "L = ^A\\\nL+R = Q" })
            {
                JsmMergeResult merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text);
                Assert.IsTrue(merged.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.MergedWithDifference), text);
                Assert.AreNotEqual(JsmReadKind.Exact,
                    JsmMergeCompiler.Read(merged.Model, text.StartsWith("L", StringComparison.Ordinal) ? JsmButton.L : JsmButton.N).Kind, text);
            }

            foreach (string text in new[] { @"W = ^R\", "W = ^R_", "S = SPACE+", "L+R = Q", "N = R\nN,N = X", "N = R E\nN,N = X" })
            {
                JsmMergeResult merged = JsmMergeTestKit.Merge(JsmMergeTestKit.Baseline(), text);
                Assert.IsFalse(merged.Diagnostics.Any(d => d.Code == JsmDiagnosticCodes.MergedWithDifference), text);
            }
        }
    }
}

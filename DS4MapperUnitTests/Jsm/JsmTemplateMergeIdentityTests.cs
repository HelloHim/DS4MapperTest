using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using static DS4MapperUnitTests.Jsm.JsmMergeTestKit;

namespace DS4MapperUnitTests.Jsm
{
    // Read every button slot of every template profile as JSM, write the Exact ones as a
    // script, merge the script back into the same profile: nothing may change.
    [TestClass]
    public class JsmTemplateMergeIdentityTests
    {
        public TestContext TestContext { get; set; }

        [TestMethod]
        public void EveryTemplate_ReadsAndWritesBackUnchanged()
        {
            List<string> failures = new List<string>();
            int totalExact = 0, totalUiOnly = 0, totalDefault = 0, profiles = 0;
            foreach ((string name, UniversalProfile profile) in Templates())
            {
                profiles++;
                string script = ScriptFromModel(profile, out int exact, out int uiOnly, out int defaults);
                totalExact += exact;
                totalUiOnly += uiOnly;
                totalDefault += defaults;

                JsmMergeResult result = JsmMergeCompiler.Merge(profile, State(script));
                if (!result.Succeeded)
                {
                    failures.Add(name + ": " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
                    continue;
                }

                string loss = JsmModelEquivalence.FirstLoss(Json(result.Model), Json(profile)) ??
                    JsmModelEquivalence.FirstDifference(Json(result.Model), Json(profile));
                if (loss != null || !result.Report.NoChanges)
                {
                    failures.Add(name + ": " + (loss ?? "") + " | " + result.Report.Render().Replace("\n", " / "));
                }
            }

            foreach (string skipped in NotMigrated) TestContext.WriteLine("not migrated by the app: " + skipped);
            // 8 of the 34 templates are rejected by the app's own legacy migration (input names of
            // another family, or an empty input name): a pre-existing issue outside JSM, pinned so a
            // change shows up here.
            Assert.AreEqual(8, NotMigrated.Count, string.Join(" || ", NotMigrated));
            Assert.AreEqual(26, profiles, "templates checked");
            TestContext.WriteLine("templates " + profiles + ": button reads Exact " + totalExact + ", UiOnly " + totalUiOnly + ", Default " + totalDefault);
            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures.Take(5)));
        }

        // The script now says what the profile's virtual controller is (XBOX, DS4, or nothing when
        // it is off or a pad JSM cannot name), so the identity is checked for each case separately
        // and each case must be covered by at least one template.
        [TestMethod]
        [DataRow("XBOX")]
        [DataRow("DS4")]
        [DataRow("disabled")]
        [DataRow("other pad")]
        public void EveryTemplate_ReadsAndWritesBackUnchanged_PerVirtualController(string controller)
        {
            List<string> covered = new List<string>();
            List<string> failures = new List<string>();
            foreach ((string name, UniversalProfile profile) in Templates())
            {
                if (VirtualControllerOf(profile) != controller) continue;
                covered.Add(name);

                string script = ScriptFromModel(profile, out _, out _, out _);
                bool saysController = script.Contains("VIRTUAL_CONTROLLER = ");
                Assert.AreEqual(controller == "XBOX" || controller == "DS4", saysController, name + ": " + controller);
                if (saysController) StringAssert.Contains(script, "VIRTUAL_CONTROLLER = " + controller, name);

                JsmMergeResult result = JsmMergeCompiler.Merge(profile, State(script));
                string loss = !result.Succeeded ? string.Join("; ", result.Diagnostics.Select(d => d.Message))
                    : JsmModelEquivalence.FirstLoss(Json(result.Model), Json(profile)) ??
                        JsmModelEquivalence.FirstDifference(Json(result.Model), Json(profile));
                if (loss != null || (result.Succeeded && !result.Report.NoChanges))
                {
                    failures.Add(name + ": " + (loss ?? "") + " | " + result.Report.Render().Replace("\n", " / "));
                }
            }

            TestContext.WriteLine(controller + " (" + covered.Count + "): " + string.Join(", ", covered));
            Assert.IsTrue(covered.Count > 0, "no template has a " + controller + " virtual controller");
            Assert.AreEqual(0, failures.Count, string.Join(" || ", failures.Take(5)));
        }

        private static string VirtualControllerOf(UniversalProfile profile)
        {
            JObject output = profile.ProfileSettings?["OutputGamepadSettings"] as JObject;
            if (output == null || !(output.Value<bool?>("Enabled") ?? true)) return "disabled";
            switch (output.Value<string>("OutputGamepad") ?? "Xbox360")
            {
                case "Xbox360": return "XBOX";
                case "DualShock4": return "DS4";
                default: return "other pad";
            }
        }
    }
}

using DS4MapperTest.Jsm.Projection;
using Newtonsoft.Json.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DS4MapperUnitTests.Jsm
{
    // How the button funcs of template_profiles/ read as JSM: Exact versus
    // UiOnly per role and the most common UiOnly reasons, each layer read
    // against its own timing consensus. Written to the test output only; the
    // numbers are not asserted (they change whenever a template does).
    [TestClass]
    public class JsmTemplateStatisticsTests
    {
        public TestContext TestContext { get; set; }

        [TestMethod]
        public void PrintTemplateStatistics()
        {
            Dictionary<string, (int exact, int uiOnly)> perRole = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
            Dictionary<string, int> reasons = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, int> notes = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, int> rawReasons = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<JsmReadKind, int> slots = new Dictionary<JsmReadKind, int>();
            HashSet<string> consensusValues = new HashSet<string>(StringComparer.Ordinal);

            foreach (IGrouping<string, JsmSlotCorpus.Slot> layer in JsmSlotCorpus.TemplateSlots().GroupBy(LayerOf))
            {
                JsmTimingSettings timing = JsmTimingConsensus.Compute(layer.Select(slot => slot.Json)).Settings;
                consensusValues.Add(timing.ToString());
                foreach (JsmSlotCorpus.Slot slot in layer)
                {
                    JsmButtonSplit split = JsmButtonSlot.Split(slot.Json, timing);
                    slots.TryGetValue(split.Read.Kind, out int count);
                    slots[split.Read.Kind] = count + 1;
                    foreach (JsmFuncRead func in split.Funcs)
                    {
                        string key = func.Role?.Kind.ToString() ?? "residue " + func.FuncType;
                        perRole.TryGetValue(key, out (int exact, int uiOnly) tally);
                        perRole[key] = func.Kind == JsmReadKind.Exact ? (tally.exact + 1, tally.uiOnly) : (tally.exact, tally.uiOnly + 1);
                        if (func.Role.HasValue)
                        {
                            foreach (JsmUiOnlyReason reason in func.Reasons)
                            {
                                Count(reasons, Generalise(reason.Reason));
                                Count(rawReasons, reason.Reason);
                            }
                        }
                    }

                    foreach (JsmUiOnlyReason note in split.ResidueNotes) Count(notes, Generalise(note.Reason));
                    if (split.Read.Kind == JsmReadKind.UiOnly)
                    {
                        foreach (JsmUiOnlyReason reason in split.Read.Reasons.Where(r => r.Subject == "binding")) Count(reasons, Generalise(reason.Reason));
                    }
                }
            }

            StringBuilder report = new StringBuilder();
            report.AppendLine("Template slots by read: " + string.Join(", ", slots.OrderBy(p => p.Key).Select(p => p.Key + " " + p.Value)));
            report.AppendLine("Layer consensus values seen: " + string.Join(" | ", consensusValues));
            report.AppendLine("Funcs per role (Exact / UiOnly):");
            foreach (KeyValuePair<string, (int exact, int uiOnly)> pair in perRole.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                report.AppendLine("  " + pair.Key + ": " + pair.Value.exact + " / " + pair.Value.uiOnly);
            }

            report.AppendLine("Top UiOnly reasons:");
            foreach (KeyValuePair<string, int> pair in reasons.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Take(10))
            {
                report.AppendLine("  " + pair.Value + "  " + pair.Key);
            }

            report.AppendLine("Top UiOnly reasons as written:");
            foreach (KeyValuePair<string, int> pair in rawReasons.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Take(10))
            {
                report.AppendLine("  " + pair.Value + "  " + pair.Key);
            }

            report.AppendLine("Residue notes (UI only content next to exact lines):");
            foreach (KeyValuePair<string, int> pair in notes.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Take(10))
            {
                report.AppendLine("  " + pair.Value + "  " + pair.Key);
            }

            TestContext.WriteLine(report.ToString());
        }

        private static string LayerOf(JsmSlotCorpus.Slot slot)
        {
            Match match = Regex.Match(slot.Source, @"^(.*?ActionSets\[\d+\]\.ActionLayers\[\d+\])");
            return match.Success ? match.Groups[1].Value : slot.Source;
        }

        // "'Pause' has no JSM name" and "'Help' has no JSM name" count as one reason.
        private static string Generalise(string reason)
        {
            return Regex.Replace(Regex.Replace(reason, "'[^']*'", "'...'"), @"\d+", "N");
        }

        private static void Count(Dictionary<string, int> tally, string key)
        {
            tally.TryGetValue(key, out int count);
            tally[key] = count + 1;
        }
    }
}

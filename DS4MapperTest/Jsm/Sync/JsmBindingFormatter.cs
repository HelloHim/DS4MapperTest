using DS4MapperTest.Jsm.Projection;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Sync
{
    // A button slot value as the shortest JSM binding text that reads back as the same binding
    // (JSM_PLAN.md 8.5, "bindings"). JsmButtonSlot.TryFormatBase spells every item explicitly
    // ("R' E_"); JSM's grammar gives the first two items of a binding default events (one item:
    // start press; two items: tap then hold), so an event modifier on either of them can often go
    // ("R E"). Every candidate is checked with the same re-read Split uses (JsmSlotAnalysis.ReadsBackAs),
    // so a shorter spelling is only chosen when JoyShockMapper reads it as exactly the same value.
    public static class JsmBindingFormatter
    {
        private static readonly char[] EventModifiers = { '\\', '/', '\'', '_', '+' };

        // The "N = ..." and "N,N = ..." values (either null when the value has none). False when the
        // value has no spelling that reads back as itself.
        public static bool TryFormat(JsmButtonSlot value, JsmTimingSettings timing, out string baseText, out string doubleText)
        {
            baseText = value.TryFormatBase(out string explicitBase) ? explicitBase : null;
            doubleText = value.TryFormatDoublePress(out string explicitDouble) ? explicitDouble : null;
            if (baseText == null && doubleText == null)
            {
                return false;
            }

            if (!JsmSlotAnalysis.ReadsBackAs(baseText, doubleText, value, timing, out _, out _))
            {
                baseText = doubleText = null;
                return false;
            }

            string fixedDouble = doubleText;
            baseText = Shortest(baseText, candidate => JsmSlotAnalysis.ReadsBackAs(candidate, fixedDouble, value, timing, out _, out _));
            string fixedBase = baseText;
            doubleText = Shortest(doubleText, candidate => JsmSlotAnalysis.ReadsBackAs(fixedBase, candidate, value, timing, out _, out _));
            return true;
        }

        // The shortest of the explicit text and the spellings without the event modifier of the
        // first, the second, or both items; the first one in that order on a tie.
        private static string Shortest(string text, System.Func<string, bool> readsBack)
        {
            if (text == null)
            {
                return null;
            }

            string[] items = text.Split(' ');
            List<string> candidates = new List<string> { text };
            int optional = System.Math.Min(2, items.Length);
            for (int mask = 1; mask < (1 << optional); mask++)
            {
                string[] trimmed = (string[])items.Clone();
                bool any = false;
                for (int i = 0; i < optional; i++)
                {
                    if ((mask & (1 << i)) != 0 && trimmed[i].Length > 1 && EventModifiers.Contains(trimmed[i][trimmed[i].Length - 1]))
                    {
                        trimmed[i] = trimmed[i].Substring(0, trimmed[i].Length - 1);
                        any = true;
                    }
                }

                if (any)
                {
                    candidates.Add(string.Join(" ", trimmed));
                }
            }

            return candidates
                .Distinct()
                .Where(candidate => candidate == text || readsBack(candidate))
                .OrderBy(candidate => candidate.Length)
                .First();
        }
    }
}

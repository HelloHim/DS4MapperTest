using DS4MapperTest.Jsm.Document;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DS4MapperTest.Jsm.Sync
{
    // One thing in the profile that the generated text does not say (JSM_PLAN.md 3.2, 8.3 step 5).
    public sealed class JsmUiOnlyItem
    {
        // What it is: "Gyro dead zone", "Button E", "GYRO_SENS".
        public string Feature { get; }

        // Where it lives in the model: "Gyroscope (set 1, layer 1) DeadZone", "ProfileSettings.CalibMode".
        public string Location { get; }

        public string Reason { get; }

        // True when running the generated text in real JoyShockMapper would feel different because of it.
        public bool AffectsFeelInJsm { get; }

        // For NotExportedYet: the implementation step whose projection will write it; 0 otherwise.
        public int Step { get; }

        public JsmUiOnlyItem(string feature, string location, string reason, bool affectsFeelInJsm, int step = 0)
        {
            Feature = feature ?? string.Empty;
            Location = location ?? string.Empty;
            Reason = reason ?? string.Empty;
            AffectsFeelInJsm = affectsFeelInJsm;
            Step = step;
        }

        public override string ToString()
        {
            StringBuilder text = new StringBuilder();
            text.Append(Feature);
            if (Location.Length > 0) text.Append(" [").Append(Location).Append(']');
            if (Reason.Length > 0) text.Append(": ").Append(Reason);
            if (Step > 0) text.Append(" (Step ").Append(Step.ToString(CultureInfo.InvariantCulture)).Append(')');
            if (AffectsFeelInJsm) text.Append(" {affects feel in JSM}");
            return text.ToString();
        }
    }

    // What generating JSM text from a profile wrote and what it left in the UI (JSM_PLAN.md 8.3).
    // It describes the model, not the text: generating again from the same model gives the same
    // report. Lists keep the order the generator found them in, which is fixed.
    public sealed class JsmGenerationReport
    {
        // The setting and binding lines written (not the header, RESET_MAPPINGS or blank lines).
        public int LinesWritten { get; }

        // Everything JSM cannot say exactly, and the UI only content kept next to written lines.
        public IReadOnlyList<JsmUiOnlyItem> UiOnly { get; }

        // Lines the self check removed (8.3 step 4). Empty in normal operation.
        public IReadOnlyList<JsmUiOnlyItem> Demoted { get; }

        // Model content whose projection arrives in a later step (stick modes, trigger modes, chords...).
        public IReadOnlyList<JsmUiOnlyItem> NotExportedYet { get; }

        // JSM0700 when the generator could not produce text that round trips; then the text is empty.
        public IReadOnlyList<JsmDiagnostic> Failures { get; }

        // How many self check passes ran (1 when nothing was demoted).
        public int SelfCheckPasses { get; }

        public bool Succeeded => Failures.Count == 0;

        public bool AnyAffectsFeel => UiOnly.Concat(NotExportedYet).Concat(Demoted).Any(item => item.AffectsFeelInJsm);

        internal JsmGenerationReport(int linesWritten, IReadOnlyList<JsmUiOnlyItem> uiOnly, IReadOnlyList<JsmUiOnlyItem> demoted,
            IReadOnlyList<JsmUiOnlyItem> notExportedYet, IReadOnlyList<JsmDiagnostic> failures, int selfCheckPasses)
        {
            LinesWritten = linesWritten;
            UiOnly = uiOnly ?? Array.Empty<JsmUiOnlyItem>();
            Demoted = demoted ?? Array.Empty<JsmUiOnlyItem>();
            NotExportedYet = notExportedYet ?? Array.Empty<JsmUiOnlyItem>();
            Failures = failures ?? Array.Empty<JsmDiagnostic>();
            SelfCheckPasses = selfCheckPasses;
        }

        // Plain text, one item per line, "\r\n" line endings: for tests, logs and the later report panel.
        public string Render()
        {
            StringBuilder text = new StringBuilder();
            text.Append("Lines written: ").Append(LinesWritten.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            if (Failures.Count > 0)
            {
                text.Append("Generation failed:\r\n");
                foreach (JsmDiagnostic failure in Failures)
                {
                    text.Append("  ").Append(failure.Code).Append(' ').Append(failure.Message).Append("\r\n");
                }
            }

            Section(text, "Not written: UI only", UiOnly);
            Section(text, "Not written yet: the projection arrives later", NotExportedYet);
            Section(text, "Removed by the self check", Demoted);
            return text.ToString();
        }

        public override string ToString() => Render();

        private static void Section(StringBuilder text, string title, IReadOnlyList<JsmUiOnlyItem> items)
        {
            text.Append(title).Append(" (").Append(items.Count.ToString(CultureInfo.InvariantCulture)).Append(")\r\n");
            foreach (JsmUiOnlyItem item in items)
            {
                text.Append("  ").Append(item).Append("\r\n");
            }
        }
    }
}

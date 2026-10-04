using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DS4MapperTest.Jsm.Commands
{
    // Generates docs/jsm-compatibility.md from the command table, so the page
    // cannot drift from the code (a test compares the checked in copy with this
    // text). Lines end with "\n".
    public static class JsmCompatibilityDocs
    {
        private static readonly string[] CategoryOrder =
        {
            "Gyro", "Calibration", "Sticks", "Triggers", "Timing", "Buttons", "Touchpad", "Output", "Macros", "App", "JSM-CC",
        };

        public static string Generate(JsmCommandTable table)
        {
            List<JsmCommandInfo> infos = table.All.Select(command => command.Info).ToList();
            StringBuilder text = new StringBuilder();

            text.Append("# JoyShockMapper compatibility\n");
            text.Append("\n");
            text.Append("Generated from the command table (`DS4MapperTest/Jsm/Commands`). Do not edit by hand: a test fails when this\n");
            text.Append("file differs from the table. To regenerate it, set the environment variable `JSM_UPDATE_DOCS=1` and run\n");
            text.Append("`dotnet test DS4MapperUnitTests/DS4MapperUnitTests.csproj -c \"Debug Tests\" -p:Platform=x64 --filter \"FullyQualifiedName~Docs_CompatibilityMatrix_IsUpToDate\"`.\n");
            text.Append("\n");
            text.Append("Every name JoyShockMapper (pinned in `DS4MapperUnitTests/JsmCorpus/jsm-3.6.2-commands.txt`) and JSM-CC\n");
            text.Append("(`jsm-cc-commands.txt`) accepts is listed. Status:\n");
            text.Append("\n");
            text.Append("- **Implemented**: applied to the profile.\n");
            text.Append("- **Pending**: valid JoyShockMapper that a later step of `JSM_PLAN.md` will apply. The step is shown.\n");
            text.Append("- **Preserved**: valid JoyShockMapper that the profile model cannot express yet. The line is kept untouched.\n");
            text.Append("- **Ignored**: valid JoyShockMapper that belongs to the app itself. The reason says what owns it.\n");
            text.Append("\n");

            text.Append("## Summary\n");
            text.Append("\n");
            text.Append("| Status | Commands |\n");
            text.Append("|---|---|\n");
            foreach (JsmSupport support in new[] { JsmSupport.Implemented, JsmSupport.Pending, JsmSupport.Preserved, JsmSupport.Ignored })
            {
                text.Append("| ").Append(support).Append(" | ").Append(infos.Count(info => info.Support == support)).Append(" |\n");
            }

            text.Append("| **Total** | ").Append(infos.Count).Append(" |\n");
            text.Append("\n");

            IEnumerable<string> categories = CategoryOrder.Where(name => infos.Any(info => info.Category == name))
                .Concat(infos.Select(info => info.Category).Where(name => !CategoryOrder.Contains(name)).Distinct().OrderBy(name => name, StringComparer.Ordinal));
            foreach (string category in categories)
            {
                List<JsmCommandInfo> group = infos.Where(info => info.Category == category).ToList();
                text.Append("## ").Append(category).Append(" (").Append(group.Count).Append(")\n");
                text.Append("\n");
                text.Append("| Command | Kind | Status | Step or reason | Default | Unit |\n");
                text.Append("|---|---|---|---|---|---|\n");
                foreach (JsmCommandInfo info in group)
                {
                    text.Append("| `").Append(info.Name).Append("` | ")
                        .Append(info.Kind).Append(" | ")
                        .Append(info.Support).Append(" | ")
                        .Append(Cell(StepOrReason(info))).Append(" | ")
                        .Append(Cell(info.DefaultText)).Append(" | ")
                        .Append(Cell(info.Unit)).Append(" |\n");
                }

                text.Append("\n");
            }

            return text.ToString().TrimEnd('\n') + "\n";
        }

        private static string StepOrReason(JsmCommandInfo info)
        {
            switch (info.Support)
            {
                case JsmSupport.Pending: return "Step " + info.PendingStep;
                case JsmSupport.Implemented: return string.Empty;
                default: return info.SupportReason;
            }
        }

        private static string Cell(string value)
        {
            return string.IsNullOrEmpty(value) ? string.Empty : value.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        }
    }
}

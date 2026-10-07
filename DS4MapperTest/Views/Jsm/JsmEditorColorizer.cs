using DS4MapperTest.Jsm.Document;
using DS4MapperTest.ViewModels.Jsm;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using System.Windows.Media;

namespace DS4MapperTest.Views.Jsm
{
    // Colours the editor text from the parsed document's spans (JSM_PLAN.md 9.2), so what is
    // coloured is what the parser understood. Runs are placed by offset (JsmTextMap) and clipped
    // to the editor line being drawn, so a lone '\r' (a line break to the editor, not to JSM)
    // can never put a run outside the line.
    internal sealed class JsmEditorColorizer : DocumentColorizingTransformer
    {
        private readonly JsmEditorColors colors;
        private JsmTextMap map = new JsmTextMap(JsmDocument.Parse(string.Empty));

        public JsmEditorColorizer(JsmEditorColors colors)
        {
            this.colors = colors;
        }

        public void SetMap(JsmTextMap textMap)
        {
            map = textMap ?? new JsmTextMap(JsmDocument.Parse(string.Empty));
        }

        protected override void ColorizeLine(DocumentLine line)
        {
            foreach (JsmTextRun run in map.RunsIn(line.Offset, line.EndOffset))
            {
                switch (run.Part)
                {
                    case JsmTextPart.CommentLine:
                    case JsmTextPart.Comment:
                        Paint(run, colors.Comment, italic: true);
                        break;
                    case JsmTextPart.Combo:
                        Paint(run, colors.Chord, bold: true);
                        break;
                    case JsmTextPart.Name:
                        Paint(run, CommandBrush(run.Line), bold: true);
                        break;
                    case JsmTextPart.Assign:
                        Paint(run, colors.Operator);
                        break;
                    case JsmTextPart.Value:
                        Paint(run, run.Line.IsReset ? colors.Reset : colors.Value);
                        break;
                }
            }
        }

        private Brush CommandBrush(JsmLine line)
        {
            return line.Status == JsmLineStatus.Error ? colors.ErrorCommand :
                line.Status == JsmLineStatus.Pending ? colors.PendingCommand :
                line.Status == JsmLineStatus.Preserved || line.Status == JsmLineStatus.Ignored ? colors.InactiveCommand :
                colors.Command;
        }

        private void Paint(JsmTextRun run, Brush brush, bool bold = false, bool italic = false)
        {
            ChangeLinePart(run.Start, run.End, element =>
            {
                element.TextRunProperties.SetForegroundBrush(brush);
                if (bold)
                {
                    element.TextRunProperties.SetTypeface(new Typeface(
                        element.TextRunProperties.Typeface.FontFamily,
                        element.TextRunProperties.Typeface.Style,
                        System.Windows.FontWeights.SemiBold,
                        element.TextRunProperties.Typeface.Stretch));
                }

                if (italic)
                {
                    element.TextRunProperties.SetTypeface(new Typeface(
                        element.TextRunProperties.Typeface.FontFamily,
                        System.Windows.FontStyles.Italic,
                        element.TextRunProperties.Typeface.Weight,
                        element.TextRunProperties.Typeface.Stretch));
                }
            });
        }
    }
}

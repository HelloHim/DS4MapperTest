using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.ViewModels.Jsm;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using System.Windows;
using System.Windows.Media;

namespace DS4MapperTest.Views.Jsm
{
    // Colours the editor text from the parsed document's spans (JSM_PLAN.md 9.2), so what is
    // coloured is what the parser understood. Runs are placed by offset (JsmTextMap) and clipped
    // to the editor line being drawn, so a lone '\r' (a line break to the editor, not to JSM)
    // can never put a run outside the line.
    //
    // One colour per kind of word: settings (also bold), buttons (also the chord button before a
    // comma), values, comments (also italic), and the '=' in the muted comment colour. A line the
    // app does not run looks like any other valid line; only an error turns its name red.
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
                        Paint(run, colors.Button);
                        break;
                    case JsmTextPart.Name:
                        PaintName(run);
                        break;
                    case JsmTextPart.Assign:
                        Paint(run, colors.Operator);
                        break;
                    case JsmTextPart.Value:
                        Paint(run, colors.Value);
                        break;
                }
            }
        }

        private void PaintName(JsmTextRun run)
        {
            bool button = run.Line.Command?.Kind == JsmCommandKind.Button;
            Brush brush = run.Line.Status == JsmLineStatus.Error ? colors.Error : button ? colors.Button : colors.Setting;
            Paint(run, brush, bold: !button);
        }

        private void Paint(JsmTextRun run, Brush brush, bool bold = false, bool italic = false)
        {
            ChangeLinePart(run.Start, run.End, element =>
            {
                element.TextRunProperties.SetForegroundBrush(brush);
                if (bold || italic)
                {
                    Typeface typeface = element.TextRunProperties.Typeface;
                    element.TextRunProperties.SetTypeface(new Typeface(
                        typeface.FontFamily,
                        italic ? FontStyles.Italic : typeface.Style,
                        bold ? FontWeights.Bold : typeface.Weight,
                        typeface.Stretch));
                }
            });
        }
    }
}

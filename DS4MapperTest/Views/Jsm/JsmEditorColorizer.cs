using DS4MapperTest.Jsm.Document;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using System.Windows.Media;

namespace DS4MapperTest.Views.Jsm
{
    internal sealed class JsmEditorColorizer : DocumentColorizingTransformer
    {
        private readonly JsmEditorColors colors;
        private JsmDocument jsmDocument = JsmDocument.Parse(string.Empty);

        public JsmEditorColorizer(JsmEditorColors colors)
        {
            this.colors = colors;
        }

        public void SetDocument(JsmDocument document)
        {
            jsmDocument = document ?? JsmDocument.Parse(string.Empty);
        }

        protected override void ColorizeLine(DocumentLine line)
        {
            if (line.LineNumber < 1 || line.LineNumber > jsmDocument.Lines.Count) return;

            JsmLine jsmLine = jsmDocument.Lines[line.LineNumber - 1];
            int offset = line.Offset;

            if (jsmLine.Kind == JsmLineKind.Comment)
            {
                Paint(offset, 0, jsmLine.Raw.Length, colors.Muted, italic: true);
                return;
            }

            if (jsmLine.Kind == JsmLineKind.Blank) return;

            PaintSpan(offset, jsmLine.Combo, colors.Accent, bold: true);
            PaintSpan(offset, jsmLine.Name, CommandBrush(jsmLine), bold: true);
            PaintSpan(offset, jsmLine.Assign, colors.Muted);
            PaintSpan(offset, jsmLine.Value, ValueBrush(jsmLine));
            PaintSpan(offset, jsmLine.Comment, colors.Muted, italic: true);
        }

        private Brush CommandBrush(JsmLine line)
        {
            return line.Status == JsmLineStatus.Error ? colors.Danger :
                line.Status == JsmLineStatus.Pending ? colors.Warning :
                line.Status == JsmLineStatus.Preserved || line.Status == JsmLineStatus.Ignored ? colors.Muted :
                colors.Accent;
        }

        private Brush ValueBrush(JsmLine line)
        {
            return line.IsReset ? colors.Warning : colors.Text;
        }

        private void PaintSpan(int lineOffset, JsmSpan span, Brush brush, bool bold = false, bool italic = false)
        {
            Paint(lineOffset, span.Start, span.Length, brush, bold, italic);
        }

        private void Paint(int lineOffset, int start, int length, Brush brush, bool bold = false, bool italic = false)
        {
            if (length <= 0) return;

            ChangeLinePart(lineOffset + start, lineOffset + start + length, element =>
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

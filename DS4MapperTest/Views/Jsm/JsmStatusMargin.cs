using DS4MapperTest.Jsm.Document;
using ICSharpCode.AvalonEdit.Rendering;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace DS4MapperTest.Views.Jsm
{
    internal sealed class JsmStatusMargin : FrameworkElement
    {
        private readonly TextView textView;
        private readonly JsmEditorColors colors;
        private Dictionary<int, JsmSeverity> lineSeverities = new Dictionary<int, JsmSeverity>();

        public JsmStatusMargin(TextView textView, JsmEditorColors colors)
        {
            this.textView = textView ?? throw new ArgumentNullException(nameof(textView));
            this.colors = colors ?? throw new ArgumentNullException(nameof(colors));
            Width = 14;
            textView.VisualLinesChanged += (sender, args) => InvalidateVisual();
            textView.ScrollOffsetChanged += (sender, args) => InvalidateVisual();
        }

        public void SetMarkers(IEnumerable<JsmEditorMarker> markers)
        {
            lineSeverities = markers
                .Where(marker => marker.EditorLine > 0)
                .GroupBy(marker => marker.EditorLine)
                .ToDictionary(group => group.Key, group => group.Any(marker => marker.Severity == JsmSeverity.Error)
                    ? JsmSeverity.Error
                    : group.Any(marker => marker.Severity == JsmSeverity.Warning) ? JsmSeverity.Warning : JsmSeverity.Info);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            if (textView.VisualLines == null) return;

            foreach (VisualLine line in textView.VisualLines)
            {
                int lineNumber = line.FirstDocumentLine.LineNumber;
                if (!lineSeverities.TryGetValue(lineNumber, out JsmSeverity severity)) continue;

                double y = line.VisualTop - textView.VerticalOffset + (line.Height / 2.0);
                Brush brush = colors.Severity(severity);
                Pen pen = new Pen(brush, 1.0);
                drawingContext.DrawEllipse(brush, pen, new Point(7, y), 3.5, 3.5);
            }
        }
    }
}

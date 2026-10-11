using DS4MapperTest.ViewModels.Jsm;
using ICSharpCode.AvalonEdit.Rendering;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace DS4MapperTest.Views.Jsm
{
    // The gutter left of the line numbers: a red dot on a line with an error, a smaller muted amber
    // dot on a line with only a warning, nothing otherwise.
    internal sealed class JsmStatusMargin : FrameworkElement
    {
        private readonly TextView textView;
        private readonly JsmEditorColors colors;
        private Dictionary<int, JsmMarkLevel> lineLevels = new Dictionary<int, JsmMarkLevel>();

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
            lineLevels = markers
                .Where(marker => marker.EditorLine > 0 && marker.Level != JsmMarkLevel.None)
                .GroupBy(marker => marker.EditorLine)
                .ToDictionary(group => group.Key, group => group.Max(marker => marker.Level));
            InvalidateVisual();
        }

        // The whole strip takes the pointer, not only the dots, so hovering a line's dot shows its message.
        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            return new PointHitTestResult(this, hitTestParameters.HitPoint);
        }

        // The editor line under a point of this margin, or 0.
        public int LineAt(Point point)
        {
            VisualLine line = textView.GetVisualLineFromVisualTop(point.Y + textView.VerticalOffset);
            return line?.FirstDocumentLine.LineNumber ?? 0;
        }

        public bool IsMarked(int line) => lineLevels.ContainsKey(line);

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            if (textView.VisualLines == null) return;

            foreach (VisualLine line in textView.VisualLines)
            {
                int lineNumber = line.FirstDocumentLine.LineNumber;
                if (!lineLevels.TryGetValue(lineNumber, out JsmMarkLevel level)) continue;

                double y = line.VisualTop - textView.VerticalOffset + (line.Height / 2.0);
                double radius = level == JsmMarkLevel.Error ? 3.5 : 2.75;
                drawingContext.DrawEllipse(colors.Mark(level), null, new Point(7, y), radius, radius);
            }
        }
    }
}

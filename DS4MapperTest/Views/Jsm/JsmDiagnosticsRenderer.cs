using DS4MapperTest.ViewModels.Jsm;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace DS4MapperTest.Views.Jsm
{
    // Wavy underlines under the problem span: red for an error, amber for a warning. Notes that the
    // editor does not mark (JsmMarkLevel.None) are never underlined.
    internal sealed class JsmDiagnosticsRenderer : IBackgroundRenderer
    {
        private readonly TextView textView;
        private readonly JsmEditorColors colors;
        private IReadOnlyList<JsmEditorMarker> markers = Array.Empty<JsmEditorMarker>();

        public JsmDiagnosticsRenderer(TextView textView, JsmEditorColors colors)
        {
            this.textView = textView ?? throw new ArgumentNullException(nameof(textView));
            this.colors = colors ?? throw new ArgumentNullException(nameof(colors));
        }

        public KnownLayer Layer => KnownLayer.Selection;

        public void SetMarkers(IReadOnlyList<JsmEditorMarker> markers)
        {
            this.markers = markers ?? Array.Empty<JsmEditorMarker>();
            textView.InvalidateLayer(Layer);
        }

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (markers.Count == 0 || textView.Document == null) return;
            textView.EnsureVisualLines();

            foreach (JsmEditorMarker marker in markers)
            {
                if (marker.Length <= 0 || marker.Level == JsmMarkLevel.None) continue;

                ISegment segment = new TextSegment { StartOffset = marker.Offset, Length = marker.Length };
                foreach (System.Windows.Rect rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, segment))
                {
                    DrawSquiggle(drawingContext, rect.Bottom - 2.0, rect.Left, rect.Right, colors.Mark(marker.Level));
                }
            }
        }

        private static void DrawSquiggle(DrawingContext context, double y, double left, double right, Brush brush)
        {
            Pen pen = new Pen(brush, 1.4);
            StreamGeometry geometry = new StreamGeometry();
            using (StreamGeometryContext stream = geometry.Open())
            {
                stream.BeginFigure(new System.Windows.Point(left, y), false, false);
                bool up = true;
                for (double x = left + 2.0; x <= right; x += 2.0)
                {
                    stream.LineTo(new System.Windows.Point(x, y + (up ? -2.0 : 2.0)), true, false);
                    up = !up;
                }
            }

            geometry.Freeze();
            context.DrawGeometry(null, pen, geometry);
        }
    }
}

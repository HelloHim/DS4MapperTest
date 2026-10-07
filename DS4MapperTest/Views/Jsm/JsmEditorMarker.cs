using DS4MapperTest.Jsm.Document;
using DS4MapperTest.ViewModels.Jsm;
using ICSharpCode.AvalonEdit.Document;
using System;
using System.Globalization;

namespace DS4MapperTest.Views.Jsm
{
    // One diagnostic placed in the editor. The diagnostic's line is a JSM line; it is placed by
    // offset (JsmTextMap) because the editor's line numbers differ after a lone '\r'. EditorLine
    // is the editor line the span starts on, for the gutter.
    internal sealed class JsmEditorMarker
    {
        public int EditorLine { get; }
        public int Offset { get; }
        public int Length { get; }
        public JsmSeverity Severity { get; }
        public string ToolTip { get; }

        public JsmEditorMarker(JsmTextMap map, TextDocument document, JsmDiagnosticRow row)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (document == null) throw new ArgumentNullException(nameof(document));
            if (row == null) throw new ArgumentNullException(nameof(row));

            Severity = row.Severity;
            ToolTip = BuildToolTip(row);

            if (row.Line < 1 || row.Line > map.Document.Lines.Count || map.TextLength != document.TextLength)
            {
                return;
            }

            Offset = map.OffsetOf(row.Line, row.Column);
            Length = map.LengthAt(row.Line, Offset, row.SpanLength);
            Length = Math.Max(0, Math.Min(Length, document.TextLength - Offset));
            EditorLine = document.GetLineByOffset(Offset).LineNumber;
        }

        public bool Contains(int offset)
        {
            return Length > 0 && offset >= Offset && offset <= Offset + Length;
        }

        private static string BuildToolTip(JsmDiagnosticRow row)
        {
            string location = row.Line.ToString(CultureInfo.InvariantCulture) + ":" +
                row.Column.ToString(CultureInfo.InvariantCulture);
            string detail = string.IsNullOrWhiteSpace(row.Detail) ? string.Empty : "\n\n" + row.Detail;
            return row.SeverityName + " " + location + "\n" + row.Code + " " + row.Message + detail;
        }
    }
}

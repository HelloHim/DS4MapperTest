using DS4MapperTest.Jsm.Document;
using DS4MapperTest.ViewModels.Jsm;
using ICSharpCode.AvalonEdit.Document;
using System;
using System.Globalization;

namespace DS4MapperTest.Views.Jsm
{
    internal sealed class JsmEditorMarker
    {
        public int Line { get; }
        public int Offset { get; }
        public int Length { get; }
        public JsmSeverity Severity { get; }
        public string ToolTip { get; }

        public JsmEditorMarker(TextDocument document, JsmDiagnosticRow row)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            if (row == null) throw new ArgumentNullException(nameof(row));

            Line = row.Line;
            Severity = row.Severity;
            ToolTip = BuildToolTip(row);

            if (row.Line < 1 || row.Line > document.LineCount)
            {
                Offset = 0;
                Length = 0;
                return;
            }

            DocumentLine line = document.GetLineByNumber(row.Line);
            int column = Math.Max(0, row.Column - 1);
            column = Math.Min(column, line.Length);
            Offset = line.Offset + column;
            Length = Math.Max(1, Math.Min(Math.Max(1, row.SpanLength), line.Length - column));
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

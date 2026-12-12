using DS4MapperTest.ViewModels.Jsm;
using ICSharpCode.AvalonEdit.Document;
using System;

namespace DS4MapperTest.Views.Jsm
{
    // One error or warning placed in the editor. The diagnostic's line is a JSM line; it is placed
    // by offset (JsmTextMap) because the editor's line numbers differ after a lone '\r'. EditorLine
    // is the editor line the span starts on, for the gutter. Diagnostics the editor does not mark
    // (JsmMarkLevel.None) never become markers: they are only in the hover.
    internal sealed class JsmEditorMarker
    {
        public int EditorLine { get; }
        public int Offset { get; }
        public int Length { get; }
        public JsmMarkLevel Level { get; }

        public JsmEditorMarker(JsmTextMap map, TextDocument document, JsmDiagnosticRow row)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (document == null) throw new ArgumentNullException(nameof(document));
            if (row == null) throw new ArgumentNullException(nameof(row));

            Level = JsmEditorText.LevelOf(row);
            if (row.Line < 1 || row.Line > map.Document.Lines.Count || map.TextLength != document.TextLength)
            {
                return;
            }

            Offset = map.OffsetOf(row.Line, row.Column);
            Length = map.LengthAt(row.Line, Offset, row.SpanLength);
            Length = Math.Max(0, Math.Min(Length, document.TextLength - Offset));
            EditorLine = document.GetLineByOffset(Offset).LineNumber;
        }
    }
}

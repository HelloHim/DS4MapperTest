using DS4MapperTest.Jsm.Document;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.ViewModels.Jsm
{
    // The part of a JSM line a coloured run belongs to.
    public enum JsmTextPart
    {
        CommentLine,
        Combo,
        Name,
        Assign,
        Value,
        Comment,
    }

    // One coloured run of the draft, in absolute offsets.
    public readonly struct JsmTextRun
    {
        public JsmTextRun(int start, int length, JsmTextPart part, JsmLine line)
        {
            Start = start;
            Length = length;
            Part = part;
            Line = line;
        }

        public int Start { get; }
        public int Length { get; }
        public int End => Start + Length;
        public JsmTextPart Part { get; }
        public JsmLine Line { get; }
    }

    // Where the lines of a JsmDocument sit in the draft text, so the editor places colours, squiggles
    // and the caret by absolute offset. The editor's own lines cannot be used: JsmDocument splits on
    // "\r\n" and "\n" only (a lone '\r' stays inside its line, as in JoyShockMapper), while the text
    // editor also breaks a line at a lone '\r'. Pure, no WPF types.
    public sealed class JsmTextMap
    {
        private readonly JsmDocument document;
        private readonly int[] starts;

        public JsmTextMap(JsmDocument document)
        {
            this.document = document ?? throw new ArgumentNullException(nameof(document));
            starts = new int[document.Lines.Count];
            int offset = 0;
            for (int i = 0; i < starts.Length; i++)
            {
                starts[i] = offset;
                offset += document.Lines[i].Raw.Length + document.Lines[i].Eol.Length;
            }

            TextLength = offset;
        }

        public JsmDocument Document => document;

        public int TextLength { get; }

        // The offset of a one based line and column, clamped into the line's text (its line
        // ending excluded). 0 when the document has no such line.
        public int OffsetOf(int line, int column)
        {
            if (line < 1 || line > starts.Length) return 0;
            int raw = document.Lines[line - 1].Raw.Length;
            return starts[line - 1] + Math.Max(0, Math.Min(column - 1, raw));
        }

        // How much of 'length' fits in the line from 'offset' (OffsetOf), at least 1 so an empty
        // span is still visible.
        public int LengthAt(int line, int offset, int length)
        {
            if (line < 1 || line > starts.Length) return 0;
            int lineEnd = starts[line - 1] + document.Lines[line - 1].Raw.Length;
            return Math.Max(1, Math.Min(Math.Max(1, length), lineEnd - offset));
        }

        // The zero based index of the JSM line holding 'offset', or -1 outside the text.
        public int LineIndexAt(int offset)
        {
            if (offset < 0 || starts.Length == 0 || offset > TextLength) return -1;
            int index = Array.BinarySearch(starts, offset);
            if (index < 0) index = ~index - 1;
            return Math.Min(index, starts.Length - 1);
        }

        // The coloured runs between 'start' and 'end', clipped to that range. Blank lines have none.
        public IReadOnlyList<JsmTextRun> RunsIn(int start, int end)
        {
            List<JsmTextRun> runs = new List<JsmTextRun>();
            int first = LineIndexAt(start);
            if (first < 0 || end <= start) return runs;

            for (int i = first; i < starts.Length && starts[i] < end; i++)
            {
                JsmLine line = document.Lines[i];
                int lineStart = starts[i];
                if (line.Kind == JsmLineKind.Blank) continue;

                if (line.Kind == JsmLineKind.Comment)
                {
                    Add(runs, start, end, lineStart, 0, line.Raw.Length, JsmTextPart.CommentLine, line);
                    continue;
                }

                Add(runs, start, end, lineStart, line.Combo.Start, line.Combo.Length, JsmTextPart.Combo, line);
                Add(runs, start, end, lineStart, line.Name.Start, line.Name.Length, JsmTextPart.Name, line);
                Add(runs, start, end, lineStart, line.Assign.Start, line.Assign.Length, JsmTextPart.Assign, line);
                Add(runs, start, end, lineStart, line.Value.Start, line.Value.Length, JsmTextPart.Value, line);
                Add(runs, start, end, lineStart, line.Comment.Start, line.Comment.Length, JsmTextPart.Comment, line);
            }

            return runs;
        }

        private static void Add(List<JsmTextRun> runs, int start, int end, int lineStart, int spanStart, int spanLength,
            JsmTextPart part, JsmLine line)
        {
            if (spanLength <= 0) return;
            int from = Math.Max(start, lineStart + spanStart);
            int to = Math.Min(end, lineStart + spanStart + spanLength);
            if (to > from)
            {
                runs.Add(new JsmTextRun(from, to - from, part, line));
            }
        }
    }
}

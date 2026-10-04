using DS4MapperTest.Jsm.Commands;
using System;
using System.Collections.Generic;
using System.Text;

namespace DS4MapperTest.Jsm.Document
{
    // An immutable, lossless JSM text document.
    //
    // Text is exactly the string the document was built from: whitespace, tabs,
    // comments, blank lines, line ending style and stray characters such as a
    // BOM in the middle of the text are never normalised. Every edit returns a
    // new document and shares the JsmLine instances it did not change.
    public sealed class JsmDocument
    {
        private readonly JsmLine[] lines;
        private readonly IReadOnlyList<JsmLine> readOnlyLines;

        public IReadOnlyList<JsmLine> Lines => readOnlyLines;

        // string.Concat(Raw + Eol) over every line. Equals the input exactly.
        public string Text { get; }

        // The most frequent line ending. "\r\n" when there are no line endings
        // or when "\r\n" and "\n" are equally common.
        public string DominantEol { get; }

        // Every diagnostic of every line, with the one based Line filled in,
        // sorted by (Line, Span.Start, Code). Syntactic only until the command
        // table and the interpreter exist.
        public IReadOnlyList<JsmDiagnostic> Diagnostics { get; }

        // The command table lines are resolved against; null for a document parsed without one.
        public JsmCommandTable Table { get; }

        private JsmDocument(JsmLine[] lines, JsmCommandTable table)
        {
            this.lines = lines;
            Table = table;
            readOnlyLines = Array.AsReadOnly(lines);

            int crLfCount = 0;
            int lfCount = 0;
            int length = 0;
            foreach (JsmLine line in lines)
            {
                length += line.Raw.Length + line.Eol.Length;
                if (line.Eol == JsmLine.EolCrLf)
                {
                    crLfCount++;
                }
                else if (line.Eol == JsmLine.EolLf)
                {
                    lfCount++;
                }
            }

            StringBuilder builder = new StringBuilder(length);
            foreach (JsmLine line in lines)
            {
                builder.Append(line.Raw);
                builder.Append(line.Eol);
            }

            Text = builder.ToString();
            DominantEol = lfCount > crLfCount ? JsmLine.EolLf : JsmLine.EolCrLf;

            List<JsmDiagnostic> placed = new List<JsmDiagnostic>();
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (JsmDiagnostic diagnostic in lines[i].Diagnostics)
                {
                    placed.Add(diagnostic.WithLine(i + 1));
                }
            }

            placed.Sort(JsmDiagnostic.Compare);
            Diagnostics = placed.AsReadOnly();
        }

        // Splits on "\r\n" and "\n". A lone '\r' stays inside its line. A final
        // segment with no line ending becomes a line with Eol "". Text that ends
        // with a line ending has no extra empty line after it.
        public static JsmDocument Parse(string text)
        {
            return Parse(text, null);
        }

        // As Parse(text), and resolves every line against the command table: Command, Status
        // and the JSM01xx, JSM0407 and JSM05xx diagnostics. WithText, ReplaceLine, InsertLine
        // and RemoveLine keep using the same table.
        public static JsmDocument Parse(string text, JsmCommandTable table)
        {
            List<string> raws = new List<string>();
            List<string> eols = new List<string>();
            Split(text ?? string.Empty, raws, eols);

            JsmLine[] parsed = new JsmLine[raws.Count];
            for (int i = 0; i < parsed.Length; i++)
            {
                parsed[i] = new JsmLine(raws[i], eols[i], table);
            }

            return new JsmDocument(parsed, table);
        }

        // Always returns a new document. Lines in the common prefix and the
        // common suffix of old and new text are the same JsmLine instances.
        public JsmDocument WithText(string newText)
        {
            List<string> raws = new List<string>();
            List<string> eols = new List<string>();
            Split(newText ?? string.Empty, raws, eols);

            int oldCount = lines.Length;
            int newCount = raws.Count;
            int shortest = Math.Min(oldCount, newCount);

            int prefix = 0;
            while (prefix < shortest && SameLine(lines[prefix], raws[prefix], eols[prefix]))
            {
                prefix++;
            }

            int suffix = 0;
            while (suffix < shortest - prefix &&
                SameLine(lines[oldCount - 1 - suffix], raws[newCount - 1 - suffix], eols[newCount - 1 - suffix]))
            {
                suffix++;
            }

            JsmLine[] result = new JsmLine[newCount];
            for (int i = 0; i < prefix; i++)
            {
                result[i] = lines[i];
            }

            for (int i = prefix; i < newCount - suffix; i++)
            {
                result[i] = new JsmLine(raws[i], eols[i], Table);
            }

            for (int i = 0; i < suffix; i++)
            {
                result[newCount - suffix + i] = lines[oldCount - suffix + i];
            }

            return new JsmDocument(result, Table);
        }

        // Replaces the text of one line and keeps its line ending. newRaw must
        // not contain a line feed (a lone '\r' is allowed).
        //
        // Two edge cases keep the result a canonical parse of its own text. An
        // emptied unterminated final line gets DominantEol (an empty line with
        // no ending cannot exist in text). A newRaw that ends in '\r' in front
        // of a "\n" ending is re-split as "\r\n", exactly as Parse would split
        // that text. Text is the same either way.
        public JsmDocument ReplaceLine(int index, string newRaw)
        {
            if (index < 0 || index >= lines.Length) throw new ArgumentOutOfRangeException(nameof(index));
            ValidateRaw(newRaw, nameof(newRaw));

            string eol = lines[index].Eol;
            if (newRaw.Length == 0 && eol.Length == 0)
            {
                eol = DominantEol;
            }

            JsmLine[] result = (JsmLine[])lines.Clone();
            if (result[index].Raw != newRaw || result[index].Eol != eol)
            {
                result[index] = new JsmLine(newRaw, eol, Table);
            }

            return Canonical(result, Table);
        }

        // Inserts a whole line before the line at index (index == Lines.Count
        // appends). The new line gets DominantEol.
        //
        // One exception to "only the target line changes": appending after an
        // unterminated final line gives that line DominantEol, because two
        // lines cannot share one line ending. The new final line stays
        // unterminated so a file without a trailing newline stays that way (an
        // empty line cannot be unterminated, so it gets DominantEol too).
        public JsmDocument InsertLine(int index, string raw)
        {
            if (index < 0 || index > lines.Length) throw new ArgumentOutOfRangeException(nameof(index));
            ValidateRaw(raw, nameof(raw));

            JsmLine[] result = new JsmLine[lines.Length + 1];
            Array.Copy(lines, 0, result, 0, index);
            Array.Copy(lines, index, result, index + 1, lines.Length - index);

            bool appendingAfterUnterminated = index == lines.Length &&
                index > 0 && lines[index - 1].Eol == JsmLine.EolNone;
            if (appendingAfterUnterminated)
            {
                result[index - 1] = new JsmLine(lines[index - 1].Raw, DominantEol, Table);
                result[index] = new JsmLine(raw, raw.Length == 0 ? DominantEol : JsmLine.EolNone, Table);
            }
            else
            {
                result[index] = new JsmLine(raw, DominantEol, Table);
            }

            return Canonical(result, Table);
        }

        // Removes the line and its line ending. Nothing else changes.
        public JsmDocument RemoveLine(int index)
        {
            if (index < 0 || index >= lines.Length) throw new ArgumentOutOfRangeException(nameof(index));

            JsmLine[] result = new JsmLine[lines.Length - 1];
            Array.Copy(lines, 0, result, 0, index);
            Array.Copy(lines, index + 1, result, index, lines.Length - index - 1);
            return Canonical(result, Table);
        }

        public override string ToString()
        {
            return Text;
        }

        // Builds a document from candidate lines and makes sure the lines are
        // what Parse would produce for the candidate's own Text. In the normal
        // case that is already true and every candidate line is kept; the
        // re-split only changes lines in the edge cases ReplaceLine documents.
        private static JsmDocument Canonical(JsmLine[] candidate, JsmCommandTable table)
        {
            JsmDocument document = new JsmDocument(candidate, table);
            return document.WithText(document.Text);
        }

        private static bool SameLine(JsmLine line, string raw, string eol)
        {
            return string.Equals(line.Raw, raw, StringComparison.Ordinal) &&
                string.Equals(line.Eol, eol, StringComparison.Ordinal);
        }

        private static void ValidateRaw(string raw, string paramName)
        {
            if (raw == null) throw new ArgumentNullException(paramName);
            if (raw.IndexOf('\n') >= 0)
            {
                throw new ArgumentException("A line cannot contain a line feed.", paramName);
            }
        }

        private static void Split(string text, List<string> raws, List<string> eols)
        {
            int start = 0;
            while (start < text.Length)
            {
                int lf = text.IndexOf('\n', start);
                if (lf < 0)
                {
                    raws.Add(text.Substring(start));
                    eols.Add(JsmLine.EolNone);
                    return;
                }

                if (lf > start && text[lf - 1] == '\r')
                {
                    raws.Add(text.Substring(start, lf - 1 - start));
                    eols.Add(JsmLine.EolCrLf);
                }
                else
                {
                    raws.Add(text.Substring(start, lf - start));
                    eols.Add(JsmLine.EolLf);
                }

                start = lf + 1;
            }
        }
    }
}

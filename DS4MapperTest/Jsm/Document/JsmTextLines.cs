using System;
using System.Collections.Generic;
using System.Text;

namespace DS4MapperTest.Jsm.Document
{
    // One replacement in a text: Length characters at Offset become Text.
    public readonly struct JsmTextEdit
    {
        public int Offset { get; }
        public int Length { get; }
        public string Text { get; }

        public JsmTextEdit(int offset, int length, string text)
        {
            Offset = offset;
            Length = length;
            Text = text ?? string.Empty;
        }

        public override string ToString() => Offset + "+" + Length + " -> '" + Text + "'";
    }

    // Line level differences between two texts, for the editor: a sync rewrites a few lines, and
    // replacing only those keeps the caret, the scroll position and the undo history. A line here is
    // everything up to and including its '\n', so the edits are exact whatever the line endings.
    public static class JsmTextLines
    {
        // Above this many line pairs the middle part is replaced in one edit instead of being compared.
        private const long MaxCompared = 4000000;

        // The edits that turn oldText into newText, from the end of the text to its start (so each can
        // be applied with the offsets of oldText). Unchanged lines are never in an edit. Empty when the
        // texts are equal.
        public static IReadOnlyList<JsmTextEdit> Edits(string oldText, string newText)
        {
            oldText = oldText ?? string.Empty;
            newText = newText ?? string.Empty;
            List<JsmTextEdit> edits = new List<JsmTextEdit>();
            if (string.Equals(oldText, newText, StringComparison.Ordinal)) return edits;

            List<string> a = Split(oldText);
            List<string> b = Split(newText);
            int[] offsets = new int[a.Count + 1];
            for (int i = 0; i < a.Count; i++) offsets[i + 1] = offsets[i] + a[i].Length;

            int prefix = 0;
            while (prefix < a.Count && prefix < b.Count && a[prefix] == b[prefix]) prefix++;
            int suffix = 0;
            while (suffix < a.Count - prefix && suffix < b.Count - prefix && a[a.Count - 1 - suffix] == b[b.Count - 1 - suffix]) suffix++;

            int n = a.Count - prefix - suffix;
            int m = b.Count - prefix - suffix;
            if ((long)n * m > MaxCompared || n == 0 || m == 0)
            {
                edits.Add(new JsmTextEdit(offsets[prefix], offsets[prefix + n] - offsets[prefix], Join(b, prefix, m)));
                return edits;
            }

            // Longest common subsequence of the middle lines.
            int[,] lcs = new int[n + 1, m + 1];
            for (int i = n - 1; i >= 0; i--)
            {
                for (int j = m - 1; j >= 0; j--)
                {
                    lcs[i, j] = a[prefix + i] == b[prefix + j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
                }
            }

            int x = 0, y = 0;
            int runStartA = -1, runStartB = -1;
            void Close(int endA, int endB)
            {
                if (runStartA < 0) return;
                edits.Add(new JsmTextEdit(offsets[prefix + runStartA], offsets[prefix + endA] - offsets[prefix + runStartA],
                    Join(b, prefix + runStartB, endB - runStartB)));
                runStartA = runStartB = -1;
            }

            while (x < n || y < m)
            {
                if (x < n && y < m && a[prefix + x] == b[prefix + y])
                {
                    Close(x, y);
                    x++;
                    y++;
                    continue;
                }

                if (runStartA < 0)
                {
                    runStartA = x;
                    runStartB = y;
                }

                if (y < m && (x == n || lcs[x, y + 1] >= lcs[x + 1, y]))
                {
                    y++;
                }
                else
                {
                    x++;
                }
            }

            Close(x, y);
            edits.Reverse();
            return edits;
        }

        // The number of lines of newText that are new or changed.
        public static int ChangedLineCount(string oldText, string newText)
        {
            int count = 0;
            foreach (JsmTextEdit edit in Edits(oldText, newText))
            {
                count += Split(edit.Text).Count;
            }

            return count;
        }

        public static string Apply(string text, IEnumerable<JsmTextEdit> edits)
        {
            StringBuilder builder = new StringBuilder(text ?? string.Empty);
            foreach (JsmTextEdit edit in edits)
            {
                builder.Remove(edit.Offset, edit.Length).Insert(edit.Offset, edit.Text);
            }

            return builder.ToString();
        }

        private static List<string> Split(string text)
        {
            List<string> lines = new List<string>();
            int start = 0;
            while (start < text.Length)
            {
                int lf = text.IndexOf('\n', start);
                int end = lf < 0 ? text.Length : lf + 1;
                lines.Add(text.Substring(start, end - start));
                start = end;
            }

            return lines;
        }

        private static string Join(List<string> lines, int start, int count)
        {
            StringBuilder builder = new StringBuilder();
            for (int i = start; i < start + count; i++) builder.Append(lines[i]);
            return builder.ToString();
        }
    }
}

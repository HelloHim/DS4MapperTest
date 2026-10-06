using DS4MapperTest.Jsm.Document;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Interpretation
{
    // The status a line ends up with after the whole run: the line's own status (JsmLine.Status, from the
    // parse pass), except that a line with any Error diagnostic from either pass is Error. A value is only
    // read in the interpreter's pass ("GYRO_SPACE = FOO"), so its line can be Ok in the document and still
    // have been rejected; Apply and the generator's self check go by this status.
    public readonly struct JsmEffectiveLineStatus
    {
        // Null for the document that was run, otherwise the name of the included file (or OnReset).
        public string File { get; }

        // One based.
        public int Line { get; }

        public JsmLineStatus Status { get; }

        public JsmEffectiveLineStatus(string file, int line, JsmLineStatus status)
        {
            File = file;
            Line = line;
            Status = status;
        }

        public override string ToString()
        {
            return (File == null ? string.Empty : File + ":") + Line + " " + Status;
        }
    }

    // The outcome of running a script (JSM_PLAN.md 5.3, 7.1).
    public sealed class JsmInterpretResult
    {
        private readonly Dictionary<(string File, int Line), JsmLineStatus> statusByLine;

        // The final state of JoyShockMapper after the script.
        public JsmScriptState State { get; }

        // Semantic diagnostics only (JSM0401 and the like). The syntactic ones stay in JsmDocument.Diagnostics.
        // Lines are one based; Line and File say where (File is null for the document that was run, otherwise
        // the name of the included file). Sorted by file (document first), line, column, code.
        public IReadOnlyList<JsmDiagnostic> Diagnostics { get; }

        // The winning line of every stored value; the same object as State.Origins.
        public JsmLineMap Origins => State.Origins;

        // The effective status of every line the run went through (the document, its includes and OnReset),
        // sorted by file (document first) then line.
        public IReadOnlyList<JsmEffectiveLineStatus> LineStatuses { get; }

        // True when any line is Error, or the run reported an Error that is not tied to a line.
        public bool HasErrors { get; }

        internal JsmInterpretResult(JsmScriptState state, IReadOnlyList<JsmDiagnostic> diagnostics,
            IReadOnlyList<JsmEffectiveLineStatus> parsedLines)
        {
            State = state;
            Diagnostics = diagnostics;

            HashSet<(string File, int Line)> erroredLines = new HashSet<(string File, int Line)>(
                diagnostics.Where(diagnostic => diagnostic.Severity == JsmSeverity.Error)
                    .Select(diagnostic => (diagnostic.File, diagnostic.Line)));

            statusByLine = new Dictionary<(string File, int Line), JsmLineStatus>();
            List<JsmEffectiveLineStatus> statuses = new List<JsmEffectiveLineStatus>();
            foreach (JsmEffectiveLineStatus parsed in parsedLines)
            {
                (string File, int Line) key = (parsed.File, parsed.Line);
                if (statusByLine.ContainsKey(key))
                {
                    continue; // an include run twice has the same lines
                }

                JsmLineStatus status = erroredLines.Contains(key) ? JsmLineStatus.Error : parsed.Status;
                statusByLine.Add(key, status);
                statuses.Add(new JsmEffectiveLineStatus(parsed.File, parsed.Line, status));
            }

            statuses.Sort((a, b) =>
            {
                int byFile = a.File == null ? (b.File == null ? 0 : -1) : (b.File == null ? 1 : string.CompareOrdinal(a.File, b.File));
                return byFile != 0 ? byFile : a.Line.CompareTo(b.Line);
            });
            LineStatuses = statuses.AsReadOnly();
            HasErrors = statuses.Any(entry => entry.Status == JsmLineStatus.Error) ||
                diagnostics.Any(diagnostic => diagnostic.Severity == JsmSeverity.Error);
        }

        // The effective status of a line the run went through; false for a line it never reached.
        public bool TryGetStatus(int line, string file, out JsmLineStatus status)
        {
            return statusByLine.TryGetValue((file, line), out status);
        }

        // The effective status of a line of the document that was run (file null) or of an included file.
        public JsmLineStatus StatusOf(int line, string file = null)
        {
            if (!TryGetStatus(line, file, out JsmLineStatus status))
            {
                throw new ArgumentOutOfRangeException(nameof(line), "the run did not reach line " + line + (file == null ? string.Empty : " of " + file));
            }

            return status;
        }
    }
}

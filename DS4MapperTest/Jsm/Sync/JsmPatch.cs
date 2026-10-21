using DS4MapperTest.Jsm.Document;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Sync
{
    public enum JsmPatchKind
    {
        // The value of an existing line was replaced; everything else on the line is as it was.
        Replace,

        // A new "KEY = value" line.
        Insert,

        // The blank line put in front of lines added at the end of the document.
        BlankLine,

        // A chord or modeshift line removed because the model no longer has it (it had no comment).
        Delete,
    }

    // One line the patcher wrote (JSM_PLAN.md 8.5). Immutable.
    public sealed class JsmPatch
    {
        // The projection whose change it writes ("GYRO_SENS", "E"); empty for a blank line.
        public string Projection { get; }

        // The line's command key ("GYRO_SENS", "N,N"); empty for a blank line.
        public string CommandKey { get; }

        public JsmPatchKind Kind { get; }

        // One based, in the patched document. For Delete: the line that now stands where it was.
        public int Line { get; }

        // The line before the patch (Replace and Delete, null otherwise) and after it (empty for Delete).
        public string OldRaw { get; }
        public string NewRaw { get; }

        // The value text written.
        public string Value { get; }

        internal JsmPatch(string projection, string commandKey, JsmPatchKind kind, int line, string oldRaw, string newRaw, string value)
        {
            Projection = projection ?? string.Empty;
            CommandKey = commandKey ?? string.Empty;
            Kind = kind;
            Line = line;
            OldRaw = oldRaw;
            NewRaw = newRaw ?? string.Empty;
            Value = value ?? string.Empty;
        }

        public override string ToString()
        {
            switch (Kind)
            {
                case JsmPatchKind.Replace: return "line " + Line + ": '" + OldRaw + "' -> '" + NewRaw + "'";
                case JsmPatchKind.Insert: return "line " + Line + ": + '" + NewRaw + "'";
                case JsmPatchKind.Delete: return "line " + Line + ": - '" + OldRaw + "'";
                default: return "line " + Line + ": + blank";
            }
        }
    }

    public enum JsmPatchSkipReason
    {
        // The text says something other than the baseline for this projection: both views changed it,
        // so the text wins (JSM0420 on its line).
        Conflict,

        // The line that would be patched has an error.
        ErrorLine,

        // Writing the change did not give the model back when the text was merged (a bug in a read):
        // the change is left out (JSM0700).
        SelfCheck,
    }

    // A change that was not written, and why. Immutable.
    public sealed class JsmSkippedPatch
    {
        public string Projection { get; }

        // The line's command key, when the reason belongs to one line; empty otherwise.
        public string CommandKey { get; }

        public JsmPatchSkipReason Reason { get; }
        public string Detail { get; }

        // One based, in the patched document; 0 when there is no line.
        public int Line { get; }

        internal JsmSkippedPatch(string projection, string commandKey, JsmPatchSkipReason reason, string detail, int line)
        {
            Projection = projection ?? string.Empty;
            CommandKey = commandKey ?? string.Empty;
            Reason = reason;
            Detail = detail ?? string.Empty;
            Line = line;
        }

        public override string ToString() => Projection + " " + Reason + (Line > 0 ? " (line " + Line + ")" : string.Empty) + ": " + Detail;
    }

    // What JsmLinePatcher did to one text. Immutable. When Failed is true Document is Original and
    // nothing was patched.
    public sealed class JsmPatchSet
    {
        public JsmDocument Original { get; }
        public JsmDocument Document { get; }

        // Every line written, sorted by line.
        public IReadOnlyList<JsmPatch> Patches { get; }

        public IReadOnlyList<JsmSkippedPatch> Skipped { get; }

        // JSM0420 (Info) on the lines both views changed, placed in Document; JSM0700 for a change the
        // self check left out, or for a patch that could not be made at all (Failed).
        public IReadOnlyList<JsmDiagnostic> Diagnostics { get; }

        // The projections whose read changed between the two models, in registry order.
        public IReadOnlyList<string> ChangedProjections { get; }

        // The projections whose change was written.
        public IReadOnlyList<string> PatchedProjections { get; }

        // The patch could not be made: the original text is returned with a JSM0700.
        public bool Failed { get; }

        // How many times the result was checked.
        public int Passes { get; }

        public bool HasChanges => !string.Equals(Document.Text, Original.Text, StringComparison.Ordinal);

        // The lines that hold a value the patch wrote (Replace and Insert), one based.
        public IEnumerable<int> ValueLines => Patches.Where(patch => patch.Kind == JsmPatchKind.Replace || patch.Kind == JsmPatchKind.Insert).Select(patch => patch.Line);

        internal JsmPatchSet(JsmDocument original, JsmDocument document, IReadOnlyList<JsmPatch> patches, IReadOnlyList<JsmSkippedPatch> skipped,
            IReadOnlyList<JsmDiagnostic> diagnostics, IReadOnlyList<string> changed, IReadOnlyList<string> patched, bool failed, int passes)
        {
            Original = original ?? throw new ArgumentNullException(nameof(original));
            Document = document ?? original;
            Patches = (patches ?? Array.Empty<JsmPatch>()).OrderBy(patch => patch.Line).ToList().AsReadOnly();
            Skipped = (skipped ?? Array.Empty<JsmSkippedPatch>()).ToList().AsReadOnly();
            Diagnostics = (diagnostics ?? Array.Empty<JsmDiagnostic>()).ToList().AsReadOnly();
            ChangedProjections = (changed ?? Array.Empty<string>()).ToList().AsReadOnly();
            PatchedProjections = (patched ?? Array.Empty<string>()).ToList().AsReadOnly();
            Failed = failed;
            Passes = passes;
        }

        // A short account for logs and test output.
        public string Render()
        {
            List<string> lines = new List<string>();
            lines.Add((Failed ? "failed" : HasChanges ? "patched" : "unchanged") + ", " + Patches.Count + " line(s), " + Passes + " pass(es)");
            lines.AddRange(Patches.Select(patch => "  " + patch));
            lines.AddRange(Skipped.Select(skip => "  skipped " + skip));
            lines.AddRange(Diagnostics.Select(diagnostic => "  " + diagnostic.Code + " line " + diagnostic.Line + ": " + diagnostic.Message));
            return string.Join(Environment.NewLine, lines);
        }
    }
}

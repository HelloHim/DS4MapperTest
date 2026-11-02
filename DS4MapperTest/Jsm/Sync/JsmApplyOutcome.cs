using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Universal.Profiles;
using System;
using System.Collections.Generic;

namespace DS4MapperTest.Jsm.Sync
{
    public enum JsmApplyStatus
    {
        // The text was applied: the session's applied text and model moved on. When the summary
        // says NoChanges the runtime was not switched (there was nothing to switch to).
        Applied,

        // Strict policy and the draft has Error lines. Nothing changed.
        Rejected,

        // More than JsmApplyCoordinator.ConfirmResetsAbove projections would reset only because
        // their lines are gone. Nothing changed; Apply again with confirmResets to go ahead.
        NeedsConfirmation,

        // The merge, the validation or the runtime switch failed (JSM0700 for the first two).
        // Nothing changed.
        Failed,

        // UndoApply switched back to the model before the last Apply.
        Undone,

        // UndoApply with nothing to undo (no Apply yet, or it was already undone). Nothing changed.
        NothingToUndo,
    }

    // The result of JsmProfileSession.Apply and UndoApply. Immutable.
    public sealed class JsmApplyOutcome
    {
        public JsmApplyStatus Status { get; }

        // One line for a status bar.
        public string Message { get; }

        // Applied and NeedsConfirmation: what changed or would change. Null otherwise.
        public JsmApplySummary Summary { get; }

        // Rejected: the Error diagnostics. Failed: the JSM0700 (or the switch failure). Applied: every
        // diagnostic of the document, the run and the merge.
        public IReadOnlyList<JsmDiagnostic> Diagnostics { get; }

        // Applied and Undone: the model now in the session (and the runtime, when a controller is
        // connected). Null otherwise.
        public UniversalProfile Model { get; }

        // True when the model changed, so the editor has to rebind and the profile is dirty.
        public bool ModelChanged { get; }

        // What the sync at the start of the Apply wrote into the text (JSM_PLAN.md 8.4 step 1); null when
        // the Apply stopped before it (a rejected draft).
        public JsmSyncOutcome Sync { get; internal set; }

        // Applied, but the virtual controller the profile asks for is not running: why (null otherwise).
        public string OutputProblem { get; internal set; }

        public bool Succeeded => Status == JsmApplyStatus.Applied || Status == JsmApplyStatus.Undone;

        internal JsmApplyOutcome(JsmApplyStatus status, string message, JsmApplySummary summary = null,
            IReadOnlyList<JsmDiagnostic> diagnostics = null, UniversalProfile model = null, bool modelChanged = false)
        {
            Status = status;
            Message = message ?? string.Empty;
            Summary = summary;
            Diagnostics = diagnostics ?? Array.Empty<JsmDiagnostic>();
            Model = model;
            ModelChanged = modelChanged;
        }

        public override string ToString() => Status + ": " + Message;
    }

    public enum JsmSyncStatus
    {
        // Nothing in the text had to change: nothing JoyShockMapper can say changed in the app, or there
        // is no live profile to read (no controller).
        NoChanges,

        // The text was updated to match the app (or only the notes of a conflict changed).
        Synced,

        // The text could not be updated (JSM0700); both texts were kept as they were.
        Failed,
    }

    // The result of JsmProfileSession.SyncFromModel (JSM_PLAN.md 8.5). Immutable.
    public sealed class JsmSyncOutcome
    {
        public JsmSyncStatus Status { get; }
        public string Message { get; }

        // Lines of the draft (what the editor shows) the sync wrote.
        public int DraftLinesChanged { get; }

        // The text the model last matched changed.
        public bool AppliedTextChanged { get; }

        // Projections both views changed: the draft keeps the typed value (JSM0420 on its lines).
        public IReadOnlyList<JsmSyncConflict> Conflicts { get; }

        // Failed: the JSM0700.
        public IReadOnlyList<JsmDiagnostic> Diagnostics { get; }

        internal JsmSyncOutcome(JsmSyncStatus status, string message, int draftLinesChanged = 0, bool appliedTextChanged = false,
            IReadOnlyList<JsmSyncConflict> conflicts = null, IReadOnlyList<JsmDiagnostic> diagnostics = null)
        {
            Status = status;
            Message = message ?? string.Empty;
            DraftLinesChanged = draftLinesChanged;
            AppliedTextChanged = appliedTextChanged;
            Conflicts = conflicts ?? Array.Empty<JsmSyncConflict>();
            Diagnostics = diagnostics ?? Array.Empty<JsmDiagnostic>();
        }

        internal static JsmSyncOutcome Nothing(string message) => new JsmSyncOutcome(JsmSyncStatus.NoChanges, message);

        public override string ToString() => Status + ": " + Message;
    }
}

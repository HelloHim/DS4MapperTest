using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using System;
using System.Linq;

namespace DS4MapperTest.Jsm.Sync
{
    // The JSM text view of one open profile (JSM_PLAN.md 8.2): the draft the editor shows, the text
    // last applied or generated, the model as of that text, and the model before the last Apply.
    //
    // The profile model runs the mapper; the text is a second view of it. Looking at a profile never
    // changes it: FromProfile only reads (a profile without stored text gets generated text, kept in
    // the session until StampInto writes it into a profile that is being saved). Apply merges the
    // draft onto the live model through JsmApplyCoordinator.
    //
    // Threading: the session is single threaded (the UI thread owns it) and raises Changed on the
    // thread that changed it. The pure parts (JsmDocument.Parse, JsmInterpreter.Run,
    // JsmMergeCompiler.Merge, JsmExporter.Generate) can be run off the UI thread on the immutable
    // DraftText and on clones of the models; the session's own state is only changed by its methods.
    public sealed class JsmProfileSession
    {
        // The text a brand new text profile starts from (8.8).
        public const string NewProfileTemplate =
            "RESET_MAPPINGS\r\n# A new JoyShockMapper text profile: everything not set below is JoyShockMapper's default.\r\n";

        private readonly JsmApplyCoordinator coordinator;
        private JsmDocument document;
        private JsmGenerationReport report;
        private string appliedTextHash;
        private string undoTextHash;
        private bool undoHadUnappliedChanges;
        private bool draftEdited;
        private bool appliedOnce;

        // What the editor shows.
        public string DraftText { get; private set; }

        // The parse of DraftText.
        public JsmDocument Document => document ?? (document = JsmDocument.Parse(DraftText, JsmCommandTable.Default));

        // The text last applied or generated (the stored text on load).
        public string AppliedText { get; private set; }

        // "sha256:<hex>" of the text last applied or generated, as StampInto stores it. On load it
        // is the stored hash, which differs from AppliedText's when the stored text was never applied.
        public string AppliedTextHash => appliedTextHash;

        // The model as of AppliedText: what "the UI changed" is measured against. Not to be changed.
        public UniversalProfile Baseline { get; private set; }

        // The model before the last Apply, and the text it came with; null when there is nothing to undo.
        public UniversalProfile UndoModel { get; private set; }
        public string UndoText { get; private set; }

        // UI only features and why (8.3): the generation report on first open, otherwise generated
        // from Baseline when first asked for (it describes the model, not the text).
        public JsmGenerationReport Report => report ?? (report = JsmExporter.Generate(Baseline).Report);

        // What the profile stored in ExtensionData["jsm"] when the session was made.
        public JsmStoredText StoredText { get; }

        public bool IsDraftDirty => !string.Equals(DraftText, AppliedText, StringComparison.Ordinal);

        // True after first open generated the text, until StampInto writes it into a profile.
        public bool IsGeneratedUnsaved { get; private set; }

        // True when the stored text was not the text last applied (its hash differs) and it has no
        // Error lines, or when no text was ever applied (no applied hash). Nothing is applied
        // automatically; the next successful Apply clears it.
        public bool HasUnappliedChanges { get; private set; }

        // True for a session from CreateNew: the model is JsmBaseline's and nothing is applied yet.
        public bool IsNewProfile { get; }

        // True when first open could not generate text (JSM0700 in Report). The draft is then empty
        // and Apply refuses it until the user types something.
        public bool GenerationFailed { get; }

        public bool CanUndo => UndoModel != null;

        public event EventHandler Changed;

        // The model Apply merges onto when no live model is available (no controller).
        internal UniversalProfile ModelForMerge => Baseline;

        private JsmProfileSession(JsmApplyCoordinator coordinator, JsmStoredText storedText, string draftText, string appliedText,
            string appliedTextHash, UniversalProfile baseline, JsmGenerationReport report, bool isGeneratedUnsaved,
            bool hasUnappliedChanges, bool isNewProfile, bool generationFailed)
        {
            this.coordinator = coordinator ?? new JsmApplyCoordinator(null, null);
            StoredText = storedText;
            DraftText = draftText;
            AppliedText = appliedText;
            this.appliedTextHash = appliedTextHash;
            Baseline = baseline;
            this.report = report;
            IsGeneratedUnsaved = isGeneratedUnsaved;
            HasUnappliedChanges = hasUnappliedChanges;
            IsNewProfile = isNewProfile;
            GenerationFailed = generationFailed;
        }

        // ---- making a session ----------------------------------------------------------------------

        public static JsmProfileSession FromProfile(UniversalProfile profile, IJsmLiveModelSource live, IJsmRuntimeSwitch runtime)
        {
            return FromProfile(profile, new JsmApplyCoordinator(live, runtime));
        }

        // What the editor opens (8.3 step 1): the live model, unsaved classic edits included, so the
        // generated text describes what is running and its first Apply changes nothing. The stored
        // text always comes from the profile file. With no live model, the file is the model.
        public static JsmProfileSession Open(UniversalProfile storedProfile, IJsmLiveModelSource live, IJsmRuntimeSwitch runtime)
        {
            if (storedProfile == null) throw new ArgumentNullException(nameof(storedProfile));
            UniversalProfile model = live?.GetLiveModel();
            if (model == null)
            {
                return FromProfile(storedProfile, live, runtime);
            }

            model.ExtensionData ??= new JObject();
            if (storedProfile.ExtensionData?[JsmProfileTextStore.ExtensionKey] is JToken node)
            {
                model.ExtensionData[JsmProfileTextStore.ExtensionKey] = node.DeepClone();
            }
            else
            {
                model.ExtensionData.Remove(JsmProfileTextStore.ExtensionKey);
            }

            return FromProfile(model, live, runtime);
        }

        // A profile with stored text loads it as it is; one without (or with a "jsm" node this version
        // cannot read) gets text generated from the model (first open, 8.3). Neither changes the profile.
        public static JsmProfileSession FromProfile(UniversalProfile profile, JsmApplyCoordinator coordinator)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            UniversalProfile model = profile.Clone();
            JsmStoredText stored = JsmProfileTextStore.Read(model);
            if (stored.HasText)
            {
                bool unapplied = HasUnappliedText(stored);
                return new JsmProfileSession(coordinator, stored, stored.Text, stored.Text, stored.AppliedTextHash, model, null,
                    isGeneratedUnsaved: false, hasUnappliedChanges: unapplied, isNewProfile: false, generationFailed: false);
            }

            (string text, JsmGenerationReport generated) = JsmExporter.Generate(model);
            bool failed = !generated.Succeeded;
            return new JsmProfileSession(coordinator, stored, text, text, failed ? null : JsmProfileTextStore.Hash(text), model, generated,
                isGeneratedUnsaved: !failed, hasUnappliedChanges: false, isNewProfile: false, generationFailed: failed);
        }

        public static JsmProfileSession CreateNew(string name, string text, IJsmLiveModelSource live, IJsmRuntimeSwitch runtime)
        {
            return CreateNew(name, text, new JsmApplyCoordinator(live, runtime));
        }

        // A brand new text profile (8.8): the model is JsmBaseline's, the draft the given text or the
        // template. Nothing is applied yet: the first Apply merges the draft onto the baseline.
        public static JsmProfileSession CreateNew(string name, string text, JsmApplyCoordinator coordinator)
        {
            UniversalProfile model = JsmBaseline.CreateProfile(name);
            return new JsmProfileSession(coordinator, JsmProfileTextStore.Read(model), text ?? NewProfileTemplate, string.Empty, null, model, null,
                isGeneratedUnsaved: false, hasUnappliedChanges: false, isNewProfile: true, generationFailed: false);
        }

        // Stored text that was never applied (its hash differs from the applied one) and has no Error
        // lines, or text with no applied hash at all (a new text profile created from text with
        // errors, JsmNewTextProfile): what a loaded session reports as HasUnappliedChanges, without
        // making one.
        public static bool HasUnappliedText(JsmStoredText stored)
        {
            return stored != null && stored.TextDiffersFromApplied &&
                (stored.AppliedTextHash == null || !HasErrorLines(stored.Text));
        }

        private static bool HasErrorLines(string text)
        {
            return JsmInterpreter.Run(JsmDocument.Parse(text, JsmCommandTable.Default), null, null).HasErrors;
        }

        // ---- the draft -------------------------------------------------------------------------------

        // Replaces the draft and reparses it. No effect on the model or the runtime.
        public void SetDraft(string text)
        {
            text = text ?? string.Empty;
            if (string.Equals(text, DraftText, StringComparison.Ordinal))
            {
                return;
            }

            draftEdited = true;
            DraftText = text;
            document = null;
            OnChanged();
        }

        // Back to the text last applied (or generated, or stored).
        public void Revert()
        {
            SetDraft(AppliedText);
        }

        // ---- apply and undo -------------------------------------------------------------------------

        // Applies the draft (JsmApplyCoordinator). Rejected, NeedsConfirmation and Failed change nothing.
        public JsmApplyOutcome Apply(JsmApplyPolicy policy = JsmApplyPolicy.Strict, bool confirmResets = false)
        {
            return coordinator.Apply(this, policy, confirmResets);
        }

        // Switches back to the model before the last Apply and restores the text it came with. Only
        // one level: a second UndoApply returns NothingToUndo.
        public JsmApplyOutcome UndoApply()
        {
            return coordinator.Undo(this);
        }

        // 'before' is the model the Apply replaced, or null when the Apply changed nothing: then there
        // is nothing to undo (a text that differs only in whitespace or comments, for example).
        internal void CommitApply(string appliedDraft, UniversalProfile model, UniversalProfile before)
        {
            UndoModel = before;
            UndoText = before == null ? null : AppliedText;
            undoTextHash = appliedTextHash;
            undoHadUnappliedChanges = HasUnappliedChanges;

            appliedOnce = true;
            AppliedText = appliedDraft;
            appliedTextHash = JsmProfileTextStore.Hash(appliedDraft);
            Baseline = model;
            HasUnappliedChanges = false;
            report = null;
            OnChanged();
        }

        internal void CommitUndo()
        {
            Baseline = UndoModel;
            AppliedText = UndoText;
            DraftText = UndoText;
            appliedTextHash = undoTextHash;
            HasUnappliedChanges = undoHadUnappliedChanges;
            UndoModel = null;
            UndoText = null;
            undoTextHash = null;
            document = null;
            report = null;
            OnChanged();
        }

        // ---- model to text (Step 10) ------------------------------------------------------------------

        // Writes UI edits made since the last Apply into the draft (8.5). Not implemented yet: it
        // changes nothing and says so. Apply works without it, so until Step 10 an Apply merges the
        // draft as typed (a UI edit to a value the text also states is overwritten by the text).
        public JsmSyncOutcome SyncFromModel(UniversalProfile liveModel)
        {
            return new JsmSyncOutcome(JsmSyncStatus.NotSupported,
                "Model to text sync (JSM_PLAN.md 8.5) arrives in Step 10; nothing was changed.");
        }

        // ---- saving ----------------------------------------------------------------------------------

        // Writes ExtensionData["jsm"] into a profile being saved: the draft exactly as typed and the hash
        // of the text last applied. Only ExtensionData["jsm"] is touched, so saving an invalid or
        // unapplied draft stores the draft but never replaces the model or the applied hash.
        //
        // Text that first open generated and nobody touched (not typed, not applied) describes the
        // model as it was when the view opened, and the classic editor may have changed it since; a
        // later Apply of that text would undo those edits. So it is generated again from 'target',
        // the model being saved, and the session moves on to it. If that generation fails nothing is
        // stored (stale text is worse than none), the report says why and the next save tries again.
        public void StampInto(UniversalProfile target)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (IsUntouchedGeneratedText)
            {
                StampRegenerated(target);
                return;
            }

            JsmProfileTextStore.Write(target, DraftText, appliedTextHash);
            if (IsGeneratedUnsaved)
            {
                IsGeneratedUnsaved = false;
                OnChanged();
            }
        }

        // Generated on first open, never stored, typed into or applied.
        private bool IsUntouchedGeneratedText => IsGeneratedUnsaved && !draftEdited && !appliedOnce &&
            string.Equals(DraftText, AppliedText, StringComparison.Ordinal);

        private void StampRegenerated(UniversalProfile target)
        {
            UniversalProfile model = target.Clone();
            model.ExtensionData?.Remove(JsmProfileTextStore.ExtensionKey);
            (string text, JsmGenerationReport generated) = JsmExporter.Generate(model);
            if (!generated.Succeeded)
            {
                report = NotStored(generated);
                OnChanged();
                return;
            }

            string hash = JsmProfileTextStore.Hash(text);
            JsmProfileTextStore.Write(target, text, hash);
            DraftText = text;
            AppliedText = text;
            appliedTextHash = hash;
            Baseline = model;
            document = null;
            report = generated;
            IsGeneratedUnsaved = false;
            OnChanged();
        }

        private static JsmGenerationReport NotStored(JsmGenerationReport failed)
        {
            JsmDiagnostic[] failures = failed.Failures
                .Select(failure => JsmDiagnosticCodes.CreateWithMessage(failure.Code, failure.Span,
                    "the text was not stored with the profile: " + failure.Message))
                .ToArray();
            return new JsmGenerationReport(failed.LinesWritten, failed.UiOnly, failed.Demoted, failed.NotExportedYet, failures,
                failed.SelfCheckPasses);
        }

        private void OnChanged()
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}

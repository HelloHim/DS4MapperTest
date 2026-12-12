using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using Newtonsoft.Json.Linq;
using NLog;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DS4MapperTest.Jsm.Sync
{
    // The JSM text view of one open profile: the draft the editor shows, the text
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
            "# Required Settings\r\nRESET_MAPPINGS\r\nTELEMETRY_ENABLED = ON\r\nTELEMETRY_PORT = 8974\r\n";

        private readonly JsmApplyCoordinator coordinator;
        private JsmDocument document;
        private JsmGenerationReport report;
        private string appliedTextHash;
        private string undoTextHash;
        private bool undoHadUnappliedChanges;
        private bool draftEdited;
        private bool listsEverySetting;
        private bool appliedOnce;
        private List<JsmSyncConflict> conflicts = new List<JsmSyncConflict>();
        private UniversalProfile undoReference;

        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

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

        // Projections both views changed since the text last matched the model: the draft keeps what
        // the user typed and its lines carry JSM0420 (JsmSyncCoordinator.ConflictNotes places them).
        // Cleared by Apply, Revert and Undo Apply.
        public IReadOnlyList<JsmSyncConflict> Conflicts => conflicts;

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

        // What the editor opens: the live model, unsaved classic edits included, so the
        // generated text describes what is running and its first Apply changes nothing. The stored
        // text always comes from the profile file. With no live model, the file is the model.
        public static JsmProfileSession Open(UniversalProfile storedProfile, IJsmLiveModelSource live, IJsmRuntimeSwitch runtime)
        {
            if (storedProfile == null) throw new ArgumentNullException(nameof(storedProfile));
            UniversalProfile model = live?.GetLiveModel();
            if (model == null)
            {
                return FromProfile(storedProfile, live, runtime).ListEverySetting();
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

            return FromProfile(model, live, runtime).ListEverySetting();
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

        // What the editor shows: a line for every setting the app and the text share, also at its default value, as JSM_custom_curve's editor lists
        // them. A text written before gets the lines it lacks (a default line says what its absence says, so the profile does not change), text
        // generated on first open has them, and so does text generated again. Text with unapplied typing, or that has no applied hash, is left as it is.
        internal JsmProfileSession ListEverySetting()
        {
            listsEverySetting = true;
            if (IsNewProfile || GenerationFailed) return this;

            if (IsGeneratedUnsaved && !draftEdited && !appliedOnce)
            {
                (string text, JsmGenerationReport generated) = JsmExporter.GenerateComplete(Baseline);
                if (generated.Succeeded)
                {
                    DraftText = text;
                    AppliedText = text;
                    appliedTextHash = JsmProfileTextStore.Hash(text);
                    report = generated;
                    document = null;
                }

                return this;
            }

            bool untouched = !IsDraftDirty && !HasUnappliedChanges && string.Equals(appliedTextHash, JsmProfileTextStore.Hash(AppliedText), StringComparison.Ordinal);
            if (!untouched) return this;

            string complete = JsmTextTidy.Tidy(JsmTextTidy.Complete(DraftText, Baseline), Baseline);
            if (!string.Equals(complete, DraftText, StringComparison.Ordinal))
            {
                DraftText = complete;
                AppliedText = complete;
                appliedTextHash = JsmProfileTextStore.Hash(complete);
                document = null;
            }

            return this;
        }

        // The text of a profile: with a line for every setting when the editor lists them.
        private (string Text, JsmGenerationReport Report) Generate(UniversalProfile model) =>
            listsEverySetting ? JsmExporter.GenerateComplete(model) : JsmExporter.Generate(model);

        public static JsmProfileSession CreateNew(string name, string text, IJsmLiveModelSource live, IJsmRuntimeSwitch runtime)
        {
            return CreateNew(name, text, new JsmApplyCoordinator(live, runtime));
        }

        // A brand new text profile (8.8): the model is JsmBaseline's, the draft the given text or the
        // template. Nothing is applied yet: the first Apply merges the draft onto the baseline.
        public static JsmProfileSession CreateNew(string name, string text, JsmApplyCoordinator coordinator)
        {
            UniversalProfile model = JsmBaseline.CreateNewTextProfile(name);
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
            bool hadConflicts = conflicts.Count > 0;
            conflicts = new List<JsmSyncConflict>();
            if (string.Equals(DraftText, AppliedText, StringComparison.Ordinal))
            {
                if (hadConflicts) OnChanged();
                return;
            }

            SetDraft(AppliedText);
        }

        // ---- apply and undo -------------------------------------------------------------------------

        // Applies the draft (JsmApplyCoordinator). Rejected, NeedsConfirmation and Failed change nothing.
        public JsmApplyOutcome Apply(JsmApplyPolicy policy = JsmApplyPolicy.Strict, bool confirmResets = false)
        {
            return coordinator.Apply(this, policy, confirmResets);
        }

        // An auto apply (the editor's timer): as Apply, but a VIRTUAL_CONTROLLER line takes the controller
        // selection back from the UI only when that line changed (JsmApplyCoordinator.Apply).
        public JsmApplyOutcome ApplyAutomatically(JsmApplyPolicy policy = JsmApplyPolicy.Strict)
        {
            return coordinator.Apply(this, policy, false, automatic: true);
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
            if (!string.Equals(DraftText, appliedDraft, StringComparison.Ordinal))
            {
                // The text came back laid out (JsmTextTidy): the editor shows that.
                DraftText = appliedDraft;
                document = null;
            }

            AppliedText = appliedDraft;
            appliedTextHash = JsmProfileTextStore.Hash(appliedDraft);
            Baseline = model;
            HasUnappliedChanges = false;
            report = null;
            conflicts = new List<JsmSyncConflict>();
            undoReference = before == null ? null : model.Clone();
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
            conflicts = new List<JsmSyncConflict>();
            undoReference = null;
            OnChanged();
        }

        // ---- model to text ------------------------------------------------------------------

        // Writes into the text what changed in the app since the text last matched the model (8.5):
        // Baseline is the model as of the last generation, Apply or sync, 'liveModel' the model now
        // (unsaved UI edits included). Runs when the editor is shown, at the start of an Apply and
        // before a save, never while the user types. Only the lines whose JoyShockMapper reading changed
        // are rewritten (JsmLinePatcher); UI only changes leave the text as it is.
        //
        // The applied text always gets the change, so it describes the model again. The draft gets it
        // only for projections the user did not touch; where both views changed something the draft
        // keeps what the user typed (Apply will use it) and Conflicts says so (JsmSyncCoordinator).
        // Text that first open generated and nobody touched is simply generated again from the model.
        //
        // A sync changes no model and makes nothing dirty: the UI edit it follows already did. With no
        // live model (no controller) it is a no-op. It never throws: a failure (JSM0700) keeps both
        // texts as they were and is logged.
        public JsmSyncOutcome SyncFromModel(UniversalProfile liveModel)
        {
            if (liveModel == null)
            {
                return JsmSyncOutcome.Nothing("There is no live profile to compare with.");
            }

            try
            {
                // Nothing changed in the app since the text last matched it (the usual case): no read needed.
                if (JToken.DeepEquals(WithoutText(liveModel), WithoutText(Baseline)))
                {
                    return JsmSyncOutcome.Nothing("The text already matches the app.");
                }

                UniversalProfile now = liveModel.Clone();
                if (IsUntouchedGeneratedText)
                {
                    return SyncByGeneratingAgain(now);
                }

                JsmSyncResult result = JsmSyncCoordinator.Sync(AppliedText, DraftText, Baseline, now);
                if (result.Failed)
                {
                    IReadOnlyList<JsmDiagnostic> failures = result.AppliedPatch.Diagnostics;
                    logger.Error("JSM sync failed, the text was kept as it was: {0}",
                        string.Join("; ", failures.Select(diagnostic => diagnostic.Code + " " + diagnostic.Message)));
                    return new JsmSyncOutcome(JsmSyncStatus.Failed, "The text could not be updated from the app; it was kept as it was.",
                        diagnostics: failures);
                }

                foreach (JsmDiagnostic dropped in result.AppliedPatch.Diagnostics.Where(diagnostic => diagnostic.Code == JsmDiagnosticCodes.InternalError))
                {
                    logger.Error("JSM sync left a change out: {0} {1}", dropped.Code, dropped.Message);
                }

                bool appliedChanged = !string.Equals(result.AppliedText, AppliedText, StringComparison.Ordinal);
                bool draftChanged = !string.Equals(result.DraftText, DraftText, StringComparison.Ordinal);
                if (appliedChanged)
                {
                    // The stored hash follows the applied text only when it was the applied text's hash:
                    // saved text that was never applied stays unapplied.
                    if (string.Equals(appliedTextHash, JsmProfileTextStore.Hash(AppliedText), StringComparison.Ordinal))
                    {
                        appliedTextHash = JsmProfileTextStore.Hash(result.AppliedText);
                    }

                    AppliedText = result.AppliedText;
                }

                if (draftChanged)
                {
                    DraftText = result.DraftText;
                    document = null;
                }

                bool conflictsChanged = UpdateConflicts(result);
                Baseline = now;
                report = null;
                bool synced = appliedChanged || draftChanged || conflictsChanged;
                if (synced)
                {
                    OnChanged();
                }

                return new JsmSyncOutcome(synced ? JsmSyncStatus.Synced : JsmSyncStatus.NoChanges,
                    synced ? "The text was updated to match the app." : "The text already matches the app.",
                    result.DraftLinesChanged, appliedChanged, conflicts.ToList());
            }
            catch (Exception exception)
            {
                logger.Error(exception, "JSM sync failed, the text was kept as it was");
                JsmDiagnostic failure = JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.InternalError, new JsmSpan(0, 0),
                    "The text could not be updated from the app: " + exception.GetType().Name + ": " + exception.Message);
                return new JsmSyncOutcome(JsmSyncStatus.Failed, "The text could not be updated from the app; it was kept as it was.",
                    diagnostics: new[] { failure });
            }
        }

        // The same, with the live model of the controller being edited (a no-op without one).
        public JsmSyncOutcome SyncWithApp()
        {
            return SyncFromModel(coordinator.ReadLiveModel());
        }

        // Untouched generated text is generated again (as StampInto does), so it never goes stale.
        private JsmSyncOutcome SyncByGeneratingAgain(UniversalProfile now)
        {
            UniversalProfile model = now.Clone();
            model.ExtensionData?.Remove(JsmProfileTextStore.ExtensionKey);
            (string text, JsmGenerationReport generated) = Generate(model);
            if (!generated.Succeeded)
            {
                logger.Error("JSM sync could not generate the text again, it was kept as it was: {0}",
                    string.Join("; ", generated.Failures.Select(failure => failure.Message)));
                return new JsmSyncOutcome(JsmSyncStatus.Failed, "The text could not be updated from the app; it was kept as it was.",
                    diagnostics: generated.Failures);
            }

            Baseline = model;
            if (string.Equals(text, DraftText, StringComparison.Ordinal))
            {
                return JsmSyncOutcome.Nothing("The text already matches the app.");
            }

            int changed = JsmTextLines.ChangedLineCount(DraftText, text);
            DraftText = text;
            AppliedText = text;
            appliedTextHash = JsmProfileTextStore.Hash(text);
            document = null;
            report = generated;
            OnChanged();
            return new JsmSyncOutcome(JsmSyncStatus.Synced, "The text was updated to match the app.", changed, true);
        }

        private bool UpdateConflicts(JsmSyncResult result)
        {
            List<JsmSyncConflict> next = conflicts
                .Where(conflict => !result.PatchedInDraft.Contains(conflict.Projection))
                .Where(conflict => !result.Conflicts.Any(found => found.Projection == conflict.Projection))
                .Concat(result.Conflicts)
                .ToList();
            bool changed = next.Count != conflicts.Count ||
                next.Select(conflict => conflict.ToString()).Except(conflicts.Select(conflict => conflict.ToString())).Any();
            if (changed)
            {
                conflicts = next;
            }

            return changed;
        }

        // ---- undo and the app ------------------------------------------------------------------------

        // The live model right after the last Apply, as the app reads it: what "changed in the app since
        // the Apply" is measured against. The editor takes it again once the app has rebuilt its pages.
        public void CaptureUndoReference()
        {
            if (UndoModel == null) return;
            UniversalProfile live = coordinator.ReadLiveModel();
            undoReference = (live ?? Baseline)?.Clone();
        }

        // True when the model was changed in the app after the last Apply, so Undo Apply would also take
        // those changes back. False with nothing to undo or no live model.
        public bool HasAppEditsSinceApply()
        {
            if (UndoModel == null || undoReference == null) return false;
            UniversalProfile live = coordinator.ReadLiveModel();
            if (live == null) return false;
            return !JsmModelEquivalence.AreEquivalent(WithoutText(live), WithoutText(undoReference));
        }

        // The stored text is not part of the model (a save rewrites it).
        private static JObject WithoutText(UniversalProfile model)
        {
            UniversalProfile copy = model.Clone();
            copy.ExtensionData?.Remove(JsmProfileTextStore.ExtensionKey);
            return UniversalProfileSerializer.ToJObject(copy);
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

            LayOutDraft(target);
            JsmProfileTextStore.Write(target, DraftText, appliedTextHash);
            if (IsGeneratedUnsaved)
            {
                IsGeneratedUnsaved = false;
                OnChanged();
            }
        }

        // A save lays the text out as JSM_custom_curve's editor does (JsmTextTidy). Text that was the applied text stays the applied
        // text, so saving does not make it look unapplied.
        private void LayOutDraft(UniversalProfile target)
        {
            string tidy = JsmTextTidy.Tidy(listsEverySetting ? JsmTextTidy.Complete(DraftText, target) : DraftText, target);
            if (string.Equals(tidy, DraftText, StringComparison.Ordinal)) return;

            bool wasApplied = string.Equals(DraftText, AppliedText, StringComparison.Ordinal);
            bool hashFollows = string.Equals(appliedTextHash, JsmProfileTextStore.Hash(AppliedText), StringComparison.Ordinal);
            DraftText = tidy;
            document = null;
            if (wasApplied)
            {
                AppliedText = tidy;
                if (hashFollows) appliedTextHash = JsmProfileTextStore.Hash(tidy);
            }

            OnChanged();
        }

        // Generated on first open, never stored, typed into or applied.
        private bool IsUntouchedGeneratedText => IsGeneratedUnsaved && !draftEdited && !appliedOnce &&
            string.Equals(DraftText, AppliedText, StringComparison.Ordinal);

        private void StampRegenerated(UniversalProfile target)
        {
            UniversalProfile model = target.Clone();
            model.ExtensionData?.Remove(JsmProfileTextStore.ExtensionKey);
            (string text, JsmGenerationReport generated) = Generate(model);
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

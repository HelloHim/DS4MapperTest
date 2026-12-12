using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Interpretation;
using DS4MapperTest.Jsm.Projection;
using DS4MapperTest.Jsm.Translation;
using DS4MapperTest.Universal.Profiles;
using NLog;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DS4MapperTest.Jsm.Sync
{
    // Text to model:
    //
    //   1. parse and interpret the draft (always from JSM's defaults, as a JSM file is run);
    //   2. the policy (8.7): Strict refuses any Error line and changes nothing; SkipInvalidLines
    //      applies the valid lines (an errored line already changes nothing in the interpreter);
    //   3. B = the live model, unsaved UI edits included (IJsmLiveModelSource), or the session's own
    //      model when no controller is connected; never a stale disk copy. The UI edits made since the
    //      text last matched the model are synced into the text first (JsmProfileSession.SyncFromModel),
    //      so an Apply never takes a UI edit back; a line the user changed too keeps the typed value;
    //   4. merge onto B (JsmMergeCompiler: only what JSM can express changes, residue is kept, a
    //      projection whose line is gone goes back to its default);
    //   5. validate; a failure is JSM0700, logged, and nothing is applied;
    //   6. more than ConfirmResetsAbove resets caused only by missing lines need confirmation; so does a
    //      stick mode change that would replace settings the text cannot describe;
    //   7. switch the runtime (IJsmRuntimeSwitch); only after it succeeds does the session move on
    //      (applied text, Baseline = M', UndoModel = B). A merge that changes nothing observable is
    //      not switched.
    //
    // Steps 1 to 6 are pure (they only read the session and the live model and work on copies), so
    // they could run off the UI thread; the coordinator itself is called from the session, which is
    // single threaded (see JsmProfileSession).
    public sealed class JsmApplyCoordinator
    {
        // More resets than this, caused only by missing lines, ask for confirmation (8.6(c)).
        public const int ConfirmResetsAbove = 10;

        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        private readonly IJsmLiveModelSource live;
        private readonly IJsmRuntimeSwitch runtime;
        private readonly Func<UniversalProfile, JsmScriptState, JsmMergeOptions, JsmMergeResult> merge;

        // 'live' may be null (no controller, the session's model is the merge base); 'runtime' may be
        // null only while no controller is connected.
        public JsmApplyCoordinator(IJsmLiveModelSource live, IJsmRuntimeSwitch runtime)
            : this(live, runtime, null)
        {
        }

        // 'merge' replaces JsmMergeCompiler.Merge (tests only: the JSM0700 path).
        internal JsmApplyCoordinator(IJsmLiveModelSource live, IJsmRuntimeSwitch runtime,
            Func<UniversalProfile, JsmScriptState, JsmMergeResult> merge)
        {
            this.live = live;
            this.runtime = runtime;
            this.merge = merge == null ? (Func<UniversalProfile, JsmScriptState, JsmMergeOptions, JsmMergeResult>)JsmMergeCompiler.Merge
                : (model, state, _) => merge(model, state);
        }

        // 'automatic': an auto apply. It claims the virtual controller selection back from the UI (JsmMergeOptions)
        // only when the draft's VIRTUAL_CONTROLLER differs from the applied text's, that is when that line was
        // edited; an explicit Apply always does, even of an unchanged document.
        internal JsmApplyOutcome Apply(JsmProfileSession session, JsmApplyPolicy policy, bool confirmResets, bool automatic = false)
        {
            string draft = session.DraftText;
            if (session.GenerationFailed && !session.IsDraftDirty)
            {
                return new JsmApplyOutcome(JsmApplyStatus.Rejected,
                    "The text could not be generated from this profile, so there is nothing to apply.", diagnostics: session.Report.Failures);
            }

            JsmDocument document = JsmDocument.Parse(draft, JsmCommandTable.Default);
            JsmInterpretResult run = JsmInterpreter.Run(document, null, null);
            List<int> errorLines = run.LineStatuses
                .Where(status => status.File == null && status.Status == JsmLineStatus.Error)
                .Select(status => status.Line)
                .ToList();
            List<JsmDiagnostic> errors = document.Diagnostics.Concat(run.Diagnostics)
                .Where(diagnostic => diagnostic.Severity == JsmSeverity.Error)
                .OrderBy(diagnostic => diagnostic.File ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(diagnostic => diagnostic.Line)
                .ThenBy(diagnostic => diagnostic.Code, StringComparer.Ordinal)
                .ToList();

            if (run.HasErrors && policy == JsmApplyPolicy.Strict)
            {
                // Errored lines; an error not tied to a line (an include that cannot be read) counts once.
                int count = errorLines.Count > 0 ? errorLines.Count : Math.Max(1, errors.Count);
                JsmDiagnostic first = errors.FirstOrDefault();
                string where = first == null ? "an error not tied to a line" :
                    "first at line " + first.Line.ToString(CultureInfo.InvariantCulture) + ": " + first.Code + " " + first.Message;
                string errorCount = count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " error" : " errors");
                logger.Warn("JSM apply rejected: {0}, {1}", errorCount, where);
                return new JsmApplyOutcome(JsmApplyStatus.Rejected,
                    errorCount + ", " + where +
                    ". Nothing was applied; the running profile is unchanged.", diagnostics: errors);
            }

            // Sync first: the draft gets the UI edits made since the text last matched the model.
            UniversalProfile liveModel = live?.GetLiveModel();
            JsmSyncOutcome sync = session.SyncFromModel(liveModel);
            if (!string.Equals(draft, session.DraftText, StringComparison.Ordinal))
            {
                draft = session.DraftText;
                document = JsmDocument.Parse(draft, JsmCommandTable.Default);
                run = JsmInterpreter.Run(document, null, null);
                errorLines = run.LineStatuses
                    .Where(status => status.File == null && status.Status == JsmLineStatus.Error)
                    .Select(status => status.Line)
                    .ToList();
            }

            JsmApplyOutcome outcome = MergeAndSwitch();
            outcome.Sync = sync;
            return outcome;

            // Steps 3 to 7, on the synced draft.
            JsmApplyOutcome MergeAndSwitch()
            {
                UniversalProfile baseModel = (liveModel ?? session.ModelForMerge).Clone();
                JsmMergeResult merged;
                try
                {
                    JsmMergeOptions options = !automatic || VirtualControllerRequestChanged(session.AppliedText, run.State)
                        ? JsmMergeOptions.Apply : JsmMergeOptions.KeepUiController;
                    merged = merge(baseModel.Clone(), run.State, options);
                }
                catch (Exception exception)
                {
                    return Fail("the merge threw " + exception.GetType().Name + ": " + exception.Message, null, exception);
                }

                if (merged == null || !merged.Succeeded)
                {
                    string why = merged == null ? "the merge returned nothing" :
                        string.Join("; ", merged.Diagnostics.Where(diagnostic => diagnostic.Code == JsmDiagnosticCodes.InternalError).Select(diagnostic => diagnostic.Message));
                    return Fail(why.Length == 0 ? "the merge failed" : why, merged?.Diagnostics, null);
                }

                UniversalProfileValidationResult validation = UniversalProfileValidator.Validate(merged.Model);
                if (!validation.IsValid)
                {
                    return Fail("the merged profile does not validate: " +
                        string.Join("; ", validation.Issues.Select(issue => issue.Location + ": " + issue.Message)), merged.Diagnostics, null);
                }

                bool noChanges = JsmModelEquivalence.AreEquivalent(UniversalProfileSerializer.ToJObject(merged.Model), UniversalProfileSerializer.ToJObject(baseModel));
                List<JsmDiagnostic> all = document.Diagnostics.Concat(run.Diagnostics).Concat(merged.Diagnostics).ToList();
                JsmApplySummary summary = new JsmApplySummary(merged.Report, all, policy == JsmApplyPolicy.SkipInvalidLines ? errorLines : null, noChanges);

                if (summary.ReplacedUiOnly.Count > 0 && !confirmResets)
                {
                    // A stick mode change would replace settings the text cannot describe: never silently.
                    return new JsmApplyOutcome(JsmApplyStatus.NeedsConfirmation,
                        string.Join(" ", summary.ReplacedUiOnly) + " Continue?", summary, all);
                }

                if (summary.ResetBecauseLineGone.Count > ConfirmResetsAbove && !confirmResets)
                {
                    return new JsmApplyOutcome(JsmApplyStatus.NeedsConfirmation,
                        summary.ResetBecauseLineGone.Count.ToString(CultureInfo.InvariantCulture) +
                        " settings and bindings would go back to JoyShockMapper's defaults because their lines are gone. Apply again to confirm.",
                        summary, all);
                }

                if (!noChanges)
                {
                    string switchFailure = Switch(merged.Model);
                    if (switchFailure != null)
                    {
                        return new JsmApplyOutcome(JsmApplyStatus.Failed, switchFailure, diagnostics: all);
                    }
                }

                UniversalProfile applied = noChanges ? baseModel : merged.Model;
                // An Apply the user asks for lays the text out as JSM_custom_curve's editor does (JsmccLayout); the timer's apply leaves
                // what is being typed alone.
                string committed = automatic ? draft : JsmTextTidy.Tidy(draft, baseModel);
                session.CommitApply(committed, applied, noChanges ? null : baseModel);
                string message = noChanges ? "Applied: nothing changed." :
                    summary.ResetBecauseLineGone.Count > 0 ? "Applied. Reset to defaults because their lines are gone: " + string.Join(", ", summary.ResetBecauseLineGone) + "."
                    : "Applied.";
                // The profile was applied, but the virtual controller it asks for did not start: never just "Applied".
                string outputProblem = noChanges ? null : OutputProblem();
                if (outputProblem != null)
                {
                    message += " The virtual controller is not running: " + outputProblem + ".";
                }

                if (summary.SkippedLineCount > 0)
                {
                    message += " " + summary.SkippedLineCount.ToString(CultureInfo.InvariantCulture) + " invalid " +
                        (summary.SkippedLineCount == 1 ? "line was" : "lines were") + " skipped.";
                }

                return new JsmApplyOutcome(JsmApplyStatus.Applied, message, summary, all, applied.Clone(), !noChanges) { OutputProblem = outputProblem };
            }
        }

        // Whether the draft asks for another virtual controller than the applied text did (both as run from
        // JoyShockMapper's defaults: no line is NONE).
        private static bool VirtualControllerRequestChanged(string appliedText, JsmScriptState draft)
        {
            JsmScriptState applied = JsmInterpreter.Run(JsmDocument.Parse(appliedText ?? string.Empty, JsmCommandTable.Default), null, null).State;
            bool draftLine = draft.Origins.TryGetSetting("VIRTUAL_CONTROLLER", JsmButton.NONE, out _);
            bool appliedLine = applied.Origins.TryGetSetting("VIRTUAL_CONTROLLER", JsmButton.NONE, out _);
            return draftLine != appliedLine || draft.VirtualController != applied.VirtualController;
        }

        // The live model, unsaved UI edits included; null with no live source or no controller.
        internal UniversalProfile ReadLiveModel()
        {
            return live?.GetLiveModel();
        }

        internal JsmApplyOutcome Undo(JsmProfileSession session)
        {
            if (session.UndoModel == null)
            {
                return new JsmApplyOutcome(JsmApplyStatus.NothingToUndo, "There is no Apply to undo.");
            }

            UniversalProfile target = session.UndoModel;
            bool changes = !JsmModelEquivalence.AreEquivalent(UniversalProfileSerializer.ToJObject(target),
                UniversalProfileSerializer.ToJObject(session.ModelForMerge));
            if (changes)
            {
                string switchFailure = Switch(target);
                if (switchFailure != null)
                {
                    return new JsmApplyOutcome(JsmApplyStatus.Failed, switchFailure);
                }
            }

            session.CommitUndo();
            return new JsmApplyOutcome(JsmApplyStatus.Undone, "The last Apply was undone.", model: target.Clone(), modelChanged: changes);
        }

        private string OutputProblem()
        {
            Guid? controller = live?.LogicalControllerId;
            if (controller == null || runtime == null) return null;
            try
            {
                return runtime.VirtualOutputProblem(controller.Value);
            }
            catch (Exception exception)
            {
                logger.Warn(exception, "JSM apply could not read the virtual output state");
                return null;
            }
        }

        // Switches the runtime when a controller is connected; returns why it failed, or null.
        private string Switch(UniversalProfile model)
        {
            Guid? controller = live?.LogicalControllerId;
            if (controller == null)
            {
                return null;
            }

            if (runtime == null)
            {
                logger.Warn("JSM apply rejected: a controller is connected but there is no runtime switch");
                return "The running profile could not be switched (no runtime). Nothing was applied.";
            }

            try
            {
                runtime.SwitchProfile(controller.Value, model.Clone());
                return null;
            }
            catch (Exception exception)
            {
                logger.Error(exception, "JSM apply rejected: switching the running profile failed");
                return "The running profile could not be switched: " + exception.Message + ". Nothing was applied.";
            }
        }

        private static JsmApplyOutcome Fail(string why, IReadOnlyList<JsmDiagnostic> diagnostics, Exception exception)
        {
            JsmDiagnostic failure = JsmDiagnosticCodes.CreateWithMessage(JsmDiagnosticCodes.InternalError, new JsmSpan(0, 0),
                "Internal error: " + why);
            if (exception != null)
            {
                logger.Error(exception, "JSM apply rejected: {0} {1}", JsmDiagnosticCodes.InternalError, why);
            }
            else
            {
                logger.Error("JSM apply rejected: {0} {1}", JsmDiagnosticCodes.InternalError, why);
            }

            List<JsmDiagnostic> all = new List<JsmDiagnostic> { failure };
            all.AddRange((diagnostics ?? Array.Empty<JsmDiagnostic>()).Where(diagnostic => diagnostic.Code == JsmDiagnosticCodes.InternalError));
            return new JsmApplyOutcome(JsmApplyStatus.Failed,
                JsmDiagnosticCodes.InternalError + ": " + why + ". Nothing was applied; the running profile is unchanged.", diagnostics: all);
        }
    }
}

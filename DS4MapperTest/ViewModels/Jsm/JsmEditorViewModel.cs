using DS4MapperTest.Common;
using DS4MapperTest.Jsm.Files;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal.Profiles;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DS4MapperTest.ViewModels.Jsm
{
    // The JSM text view of the open profile (JSM_PLAN.md 9.3, 9.4): JsmProfileSession as bindable
    // state for Views/Jsm/JsmEditorControl. No WPF types, so it is unit tested with fakes.
    //
    // Typing only changes the draft. Diagnostics follow 150 ms after the last keystroke, computed
    // off the UI thread (JsmEditorAnalysis); they never touch the runtime. Apply is explicit (the
    // button or Ctrl+Enter) unless "Auto apply when valid" is on, which applies 800 ms after the
    // last keystroke and only when the draft has no Error lines.
    //
    // An Apply or Undo apply that changed the model raises ModelChanged: the host rebinds the
    // classic editor and marks the profile dirty. Until model to text sync exists (Step 10), an
    // Apply writes every value the text states, so it overwrites a classic UI edit of the same
    // value; ApplyToolTip and the summary say so.
    public sealed class JsmEditorViewModel : INotifyPropertyChanged, IDisposable
    {
        public static readonly TimeSpan AnalysisDelay = TimeSpan.FromMilliseconds(150);
        public static readonly TimeSpan AutoApplyDelay = TimeSpan.FromMilliseconds(800);

        public const string ApplyToolTip =
            "Apply the text to the running profile (Ctrl+Enter). Every value the text states replaces the profile's value, " +
            "including one you changed in the other pages since the last Apply; settings the text cannot express are kept.";

        public const string OverwriteNote =
            "Values stated in the text replace the same values edited in the other pages. Settings the text cannot express were kept.";

        private readonly JsmProfileSession session;
        private readonly IJsmEditorScheduler scheduler;
        private readonly IJsmEditorDialogs dialogs;
        private readonly IJsmEditorSettings settings;

        private JsmEditorAnalysis analysis;
        private IDisposable analysisTimer;
        private IDisposable autoApplyTimer;
        private int analysisGeneration;
        private bool typing;
        private string lastSeenDraft;
        private string savedText;
        private bool savedAtLeastOnce;
        private DateTime runningSince;
        private JsmApplySummary lastSummary;
        private bool appliedBannerDismissed;
        private string failure;
        private string statusMessage = string.Empty;
        private string scopeNotice = string.Empty;
        private string reportText;
        private bool isReportExpanded;
        private bool isSummaryExpanded;
        private bool isErrorListExpanded = true;
        private bool showErrors = true;
        private bool showWarnings = true;
        private bool showInfo = true;
        private string exportFileName = "profile.txt";
        private bool disposed;

        public event PropertyChangedEventHandler PropertyChanged;

        // An Apply or Undo apply changed the model (and switched the runtime when a controller is
        // connected). Raised after the session has moved on.
        public event EventHandler<JsmApplyOutcome> ModelChanged;

        // Anything the host shows outside the editor may have changed (dirty state, markers).
        public event EventHandler StateChanged;

        public JsmEditorViewModel(JsmProfileSession session, IJsmEditorScheduler scheduler, IJsmEditorDialogs dialogs, IJsmEditorSettings settings)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            this.scheduler = scheduler ?? throw new ArgumentNullException(nameof(scheduler));
            this.dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));

            lastSeenDraft = session.DraftText;
            savedText = session.DraftText;
            runningSince = scheduler.Now;
            isReportExpanded = session.IsGeneratedUnsaved || session.GenerationFailed;
            analysis = JsmEditorAnalysis.Analyze(session.DraftText);
            RebuildVisibleDiagnostics();

            ApplyCommand = new JsmEditorCommand(() => CanApply, () => Apply(JsmApplyPolicy.Strict), AnalyzeNow);
            ApplySkippingInvalidCommand = new JsmEditorCommand(() => CanApplySkippingInvalid, () => Apply(JsmApplyPolicy.SkipInvalidLines), AnalyzeNow);
            UndoApplyCommand = new JsmEditorCommand(() => CanUndoApply, () => UndoApply());
            RevertCommand = new JsmEditorCommand(() => CanRevert, Revert);
            ImportCommand = new BasicActionCommand(_ => Import());
            ExportCommand = new BasicActionCommand(_ => Export());
            DismissBannerCommand = new BasicActionCommand(_ => DismissBanner());

            session.Changed += Session_Changed;
        }

        public JsmProfileSession Session => session;

        // Identifies the profile for the editor's remembered caret and scroll position.
        public string ViewStateKey => session.Baseline?.ProfileId.ToString();

        // ---- the draft -------------------------------------------------------------------------------

        // What the editor shows. Setting it is typing: the draft changes, diagnostics follow after
        // AnalysisDelay, and with AutoApply on an Apply is tried after AutoApplyDelay.
        public string DraftText
        {
            get => session.DraftText;
            set
            {
                value = value ?? string.Empty;
                if (disposed || string.Equals(value, session.DraftText, StringComparison.Ordinal)) return;

                // What the last action said no longer describes the text.
                statusMessage = string.Empty;
                typing = true;
                try
                {
                    session.SetDraft(value);
                }
                finally
                {
                    typing = false;
                }

                if (AutoApply)
                {
                    ScheduleAutoApply();
                }
            }
        }

        public bool IsDraftDirty => session.IsDraftDirty;

        // The draft differs from the text last saved or loaded (or first generated). This, not
        // IsDraftDirty, is what the unsaved changes prompts use: a saved draft that was never
        // applied is not unsaved, and generated text that nobody edited is not a change.
        public bool HasUnsavedDraft => !string.Equals(session.DraftText, savedText, StringComparison.Ordinal);

        // An Apply or Undo apply changed the model since the profile was last saved (or opened).
        public bool HasUnsavedModelChange { get; private set; }

        // What makes the profile dirty for the Save and Discard prompts. IsGeneratedUnsaved alone
        // is not a change.
        public bool HasUnsavedChanges => HasUnsavedDraft || HasUnsavedModelChange;

        // The profile has JSM text stored in it (it was saved with text, or loaded with it).
        public bool HasText => session.StoredText.HasText || savedAtLeastOnce;

        // First open generated the text and it has not been saved yet. Not a change on its own.
        public bool IsGeneratedUnsaved => session.IsGeneratedUnsaved;

        public bool HasUnappliedChanges => session.HasUnappliedChanges;

        // For the nav marker: something in the text is not running.
        public bool HasPendingChanges => session.IsDraftDirty || session.HasUnappliedChanges;

        // ---- diagnostics ------------------------------------------------------------------------------

        public JsmEditorAnalysis Analysis => analysis;

        // True when the diagnostics describe the draft as it is now (false for up to AnalysisDelay
        // after a keystroke, plus the time the analysis takes).
        public bool IsAnalysisCurrent => string.Equals(analysis.Text, session.DraftText, StringComparison.Ordinal);

        public IReadOnlyList<JsmDiagnosticRow> AllDiagnostics => analysis.Rows;

        // The error list: AllDiagnostics through the severity filters.
        public ObservableCollection<JsmDiagnosticRow> Diagnostics { get; } = new ObservableCollection<JsmDiagnosticRow>();

        public int ErrorCount => analysis.ErrorCount;
        public int WarningCount => analysis.WarningCount;
        public int InfoCount => analysis.InfoCount;
        public int PendingCount => analysis.PendingLineCount;
        public int ErrorLineCount => analysis.ErrorLineCount;

        // "2 errors, 5 warnings, 3 pending".
        public string StatusText => analysis.StatusText;

        public bool ShowErrors
        {
            get => showErrors;
            set { if (showErrors == value) return; showErrors = value; RebuildVisibleDiagnostics(); Raise(nameof(ShowErrors)); }
        }

        public bool ShowWarnings
        {
            get => showWarnings;
            set { if (showWarnings == value) return; showWarnings = value; RebuildVisibleDiagnostics(); Raise(nameof(ShowWarnings)); }
        }

        public bool ShowInfo
        {
            get => showInfo;
            set { if (showInfo == value) return; showInfo = value; RebuildVisibleDiagnostics(); Raise(nameof(ShowInfo)); }
        }

        public bool IsErrorListExpanded
        {
            get => isErrorListExpanded;
            set { if (isErrorListExpanded == value) return; isErrorListExpanded = value; Raise(nameof(IsErrorListExpanded)); }
        }

        // ---- report and summary ------------------------------------------------------------------

        // "Not in the text": the generation report, as plain text. Built when the panel is first
        // opened (for stored text it means generating from the model, which is not free).
        public string ReportText
        {
            get
            {
                if (!isReportExpanded) return string.Empty;
                return reportText ?? (reportText = session.Report.Render());
            }
        }

        public bool IsReportExpanded
        {
            get => isReportExpanded;
            set
            {
                if (isReportExpanded == value) return;
                isReportExpanded = value;
                Raise(nameof(IsReportExpanded));
                Raise(nameof(ReportText));
            }
        }

        public JsmApplySummary LastSummary => lastSummary;

        public bool HasApplySummary => lastSummary != null;

        // What the last Apply did, as plain text, with the note that stated values replace UI edits.
        public string ApplySummaryText => lastSummary == null ? string.Empty : lastSummary.Render() + OverwriteNote + "\r\n";

        public bool IsSummaryExpanded
        {
            get => isSummaryExpanded;
            set { if (isSummaryExpanded == value) return; isSummaryExpanded = value; Raise(nameof(IsSummaryExpanded)); }
        }

        // ---- banner, notices, status -----------------------------------------------------------------

        public JsmBanner Banner
        {
            get
            {
                if (analysis.HasErrors)
                {
                    return new JsmBanner(JsmBannerKind.Errors,
                        JsmEditorAnalysis.Count(analysis.ErrorCount, "error", "errors") + ", running config is from " + RunningSinceText);
                }

                if (failure != null)
                {
                    return new JsmBanner(JsmBannerKind.ApplyFailed, failure);
                }

                if (session.IsDraftDirty)
                {
                    return new JsmBanner(JsmBannerKind.Unapplied,
                        "Unapplied changes. Apply (Ctrl+Enter) to run them; the mapper keeps the config from " + RunningSinceText + ".");
                }

                if (lastSummary != null && !appliedBannerDismissed)
                {
                    return new JsmBanner(JsmBannerKind.Applied, AppliedBannerText(lastSummary));
                }

                if (session.HasUnappliedChanges)
                {
                    return new JsmBanner(JsmBannerKind.UnappliedAfterLoad,
                        "The saved text has changes that were never applied. Apply (Ctrl+Enter) to run them.");
                }

                return JsmBanner.None;
            }
        }

        public string RunningSinceText => runningSince.ToString("HH:mm", CultureInfo.InvariantCulture);

        // The last thing Apply, Undo apply, Revert, Import or Export said.
        public string StatusMessage
        {
            get => statusMessage;
            private set { value = value ?? string.Empty; if (statusMessage == value) return; statusMessage = value; Raise(nameof(StatusMessage)); }
        }

        // Set by the host when the classic editor shows another set or layer (8.6(d)).
        public string ScopeNotice => scopeNotice;
        public bool HasScopeNotice => scopeNotice.Length > 0;

        // The action set and layer the classic editor has open, zero based.
        public void SetOpenScope(int actionSetIndex, int layerIndex)
        {
            string notice = actionSetIndex == 0 && layerIndex == 0 ? string.Empty : "The text describes Set 1, layer 0.";
            if (notice == scopeNotice) return;
            scopeNotice = notice;
            Raise(nameof(ScopeNotice));
            Raise(nameof(HasScopeNotice));
        }

        public string ExportFileName
        {
            get => exportFileName;
            set => exportFileName = string.IsNullOrWhiteSpace(value) ? "profile.txt" : value;
        }

        // ---- commands -----------------------------------------------------------------------------

        public JsmEditorCommand ApplyCommand { get; }
        public JsmEditorCommand ApplySkippingInvalidCommand { get; }
        public JsmEditorCommand UndoApplyCommand { get; }
        public JsmEditorCommand RevertCommand { get; }
        public BasicActionCommand ImportCommand { get; }
        public BasicActionCommand ExportCommand { get; }
        public BasicActionCommand DismissBannerCommand { get; }

        // Something in the text is not running: the draft differs from the text last applied, or the
        // saved text was never applied. A change of whitespace or comments counts.
        public bool HasSomethingToApply => session.IsDraftDirty || session.HasUnappliedChanges;

        // Strict Apply is possible: there is something to apply and the diagnostics, which describe
        // the draft as it is now, found no Error. While an analysis is in flight Apply is off, so it
        // is never on for a text with errors; the Apply command analyses first, so Ctrl+Enter straight
        // after a keystroke still works.
        public bool CanApply => !disposed && IsAnalysisCurrent && HasSomethingToApply && !analysis.HasErrors;

        public bool CanApplySkippingInvalid => !disposed && IsAnalysisCurrent && HasSomethingToApply && analysis.HasErrors;

        public string ApplySkippingInvalidLabel => "Apply, skipping " + JsmEditorAnalysis.Count(analysis.ErrorLineCount, "invalid line", "invalid lines");

        // Only an Apply that changed the model leaves something to undo.
        public bool CanUndoApply => !disposed && session.CanUndo;

        public bool CanRevert => !disposed && session.IsDraftDirty;

        public bool AutoApply
        {
            get => settings.AutoApply;
            set
            {
                if (settings.AutoApply == value) return;
                settings.AutoApply = value;
                Raise(nameof(AutoApply));
                if (value)
                {
                    ScheduleAutoApply();
                }
                else
                {
                    CancelAutoApply();
                }
            }
        }

        // ---- apply and undo ----------------------------------------------------------------------

        public JsmApplyOutcome Apply(JsmApplyPolicy policy)
        {
            return ApplyCore(policy, automatic: false);
        }

        private JsmApplyOutcome ApplyCore(JsmApplyPolicy policy, bool automatic)
        {
            CancelAutoApply();
            if (disposed) return null;

            statusMessage = string.Empty;
            JsmApplyOutcome outcome = session.Apply(policy);
            if (outcome.Status == JsmApplyStatus.NeedsConfirmation)
            {
                if (automatic)
                {
                    StatusMessage = "Auto apply stopped: " + outcome.Message;
                    RefreshAll();
                    return outcome;
                }

                if (!dialogs.ConfirmResets(outcome.Message, outcome.Summary?.ResetBecauseLineGone ?? Array.Empty<string>()))
                {
                    StatusMessage = "Apply cancelled; nothing changed.";
                    RefreshAll();
                    return outcome;
                }

                outcome = session.Apply(policy, confirmResets: true);
            }

            StatusMessage = outcome.Message;
            switch (outcome.Status)
            {
                case JsmApplyStatus.Applied:
                    lastSummary = outcome.Summary;
                    appliedBannerDismissed = false;
                    failure = null;
                    isSummaryExpanded = isSummaryExpanded || outcome.Summary?.ResetBecauseLineGone.Count > 0;
                    if (outcome.ModelChanged)
                    {
                        runningSince = scheduler.Now;
                        HasUnsavedModelChange = true;
                    }

                    break;
                case JsmApplyStatus.Rejected:
                    AnalyzeNow();
                    failure = analysis.HasErrors ? null : outcome.Message;
                    break;
                case JsmApplyStatus.Failed:
                    failure = outcome.Message;
                    break;
            }

            RefreshAll();
            if (outcome.Status == JsmApplyStatus.Applied && outcome.ModelChanged)
            {
                ModelChanged?.Invoke(this, outcome);
            }

            return outcome;
        }

        public JsmApplyOutcome UndoApply()
        {
            CancelAutoApply();
            if (disposed) return null;

            JsmApplyOutcome outcome = session.UndoApply();
            StatusMessage = outcome.Message;
            if (outcome.Status == JsmApplyStatus.Undone)
            {
                lastSummary = null;
                failure = null;
                if (outcome.ModelChanged)
                {
                    runningSince = scheduler.Now;
                    HasUnsavedModelChange = true;
                }
            }
            else if (outcome.Status == JsmApplyStatus.Failed)
            {
                failure = outcome.Message;
            }

            RefreshAll();
            if (outcome.Status == JsmApplyStatus.Undone && outcome.ModelChanged)
            {
                ModelChanged?.Invoke(this, outcome);
            }

            return outcome;
        }

        public void Revert()
        {
            CancelAutoApply();
            if (disposed || !session.IsDraftDirty) return;
            session.Revert();
            StatusMessage = "Reverted to the text last applied.";
        }

        public void DismissBanner()
        {
            JsmBannerKind kind = Banner.Kind;
            if (kind == JsmBannerKind.Applied)
            {
                appliedBannerDismissed = true;
            }
            else if (kind == JsmBannerKind.ApplyFailed)
            {
                failure = null;
            }

            RefreshAll();
        }

        // ---- import and export ---------------------------------------------------------------------

        public bool Import()
        {
            string path = dialogs.PickImportFile();
            return path != null && ImportFrom(path);
        }

        // Replaces the draft with the file's text (JsmTextFile rules). Nothing is applied. A draft
        // with changes that were never applied is only replaced after the user confirms.
        public bool ImportFrom(string path)
        {
            if (disposed) return false;

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                dialogs.ShowError("Import JSM text", "The file could not be read: " + exception.Message);
                return false;
            }

            string text = JsmTextFile.Decode(bytes, out string encoding);
            if (session.IsDraftDirty && !dialogs.ConfirmReplaceDraft())
            {
                return false;
            }

            CancelAutoApply();
            session.SetDraft(text);
            StatusMessage = "Imported " + Path.GetFileName(path) + " (" + encoding + "). Nothing is applied until you press Apply.";
            return true;
        }

        public bool Export()
        {
            string path = dialogs.PickExportFile(exportFileName);
            return path != null && ExportTo(path);
        }

        // Writes the draft exactly as it is (UTF-8 without a byte order mark). The profile's stored
        // text is not touched.
        public bool ExportTo(string path)
        {
            try
            {
                File.WriteAllBytes(path, JsmTextFile.Encode(session.DraftText));
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                dialogs.ShowError("Export JSM text", "The file could not be written: " + exception.Message);
                return false;
            }

            StatusMessage = "Exported to " + Path.GetFileName(path) + ".";
            return true;
        }

        // ---- saving --------------------------------------------------------------------------------

        // The profile Save writes (JSM_PLAN.md 8.4 "Save"), with ExtensionData["jsm"] stamped into it.
        // When the text changed the model since the last save and nothing was edited in the classic
        // editor since, it is the model as of that Apply, exact, with no legacy round trip (which
        // drops some content, Step 8 known difference 7). Otherwise it is the classic editor's
        // projection, which holds the applied model plus the classic edits. Stamping stores the
        // draft only: an invalid or unapplied draft never replaces the model or the applied hash.
        // displayName is the profile's current name (a rename since the Apply is kept); null keeps
        // the applied model's.
        public UniversalProfile BuildProfileToSave(bool classicEditsSinceApply, string displayName, Func<UniversalProfile> projectClassicEditor)
        {
            if (projectClassicEditor == null) throw new ArgumentNullException(nameof(projectClassicEditor));
            UniversalProfile profile;
            if (HasUnsavedModelChange && !classicEditsSinceApply)
            {
                profile = session.Baseline.Clone();
                if (!string.IsNullOrEmpty(displayName))
                {
                    profile.DisplayName = displayName;
                }
            }
            else
            {
                profile = projectClassicEditor();
            }

            session.StampInto(profile);
            return profile;
        }

        // The host saved the profile with this draft stamped into it. Generated text the save could
        // not generate again was not stored (the session is still IsGeneratedUnsaved).
        public void MarkSaved(string savedDraft)
        {
            savedText = savedDraft ?? string.Empty;
            savedAtLeastOnce = savedAtLeastOnce || !session.IsGeneratedUnsaved;
            HasUnsavedModelChange = false;
            RefreshAll();
        }

        // ---- internals -----------------------------------------------------------------------------

        private void Session_Changed(object sender, EventArgs e)
        {
            // A save stamps the text on a worker thread; everything else happens on the UI thread.
            scheduler.Post(OnSessionChanged);
        }

        private void OnSessionChanged()
        {
            if (disposed) return;

            if (!string.Equals(lastSeenDraft, session.DraftText, StringComparison.Ordinal))
            {
                lastSeenDraft = session.DraftText;
                if (typing)
                {
                    ScheduleAnalysis();
                }
                else
                {
                    AnalyzeNow();
                }
            }

            reportText = null;
            RefreshAll();
        }

        private void ScheduleAnalysis()
        {
            analysisTimer?.Dispose();
            int generation = ++analysisGeneration;
            analysisTimer = scheduler.Schedule(AnalysisDelay, () =>
            {
                analysisTimer = null;
                string text = session.DraftText;
                scheduler.RunInBackground(() => JsmEditorAnalysis.Analyze(text), result =>
                {
                    // A later keystroke started a newer analysis; this one is stale.
                    if (disposed || generation != analysisGeneration) return;
                    Publish(result);
                });
            });
        }

        private void AnalyzeNow()
        {
            analysisTimer?.Dispose();
            analysisTimer = null;
            analysisGeneration++;
            if (!string.Equals(analysis.Text, session.DraftText, StringComparison.Ordinal))
            {
                Publish(JsmEditorAnalysis.Analyze(session.DraftText));
            }
        }

        private void Publish(JsmEditorAnalysis result)
        {
            analysis = result;
            RebuildVisibleDiagnostics();
            RefreshAll();
        }

        private void ScheduleAutoApply()
        {
            CancelAutoApply();
            if (disposed || !settings.AutoApply) return;
            autoApplyTimer = scheduler.Schedule(AutoApplyDelay, () =>
            {
                autoApplyTimer = null;
                if (disposed || !settings.AutoApply || !session.IsDraftDirty) return;

                // The diagnostics may be a keystroke behind; never apply text that has errors.
                AnalyzeNow();
                if (analysis.HasErrors) return;
                ApplyCore(JsmApplyPolicy.Strict, automatic: true);
            });
        }

        private void CancelAutoApply()
        {
            autoApplyTimer?.Dispose();
            autoApplyTimer = null;
        }

        private void RebuildVisibleDiagnostics()
        {
            Diagnostics.Clear();
            foreach (JsmDiagnosticRow row in analysis.Rows.Where(Visible))
            {
                Diagnostics.Add(row);
            }
        }

        private bool Visible(JsmDiagnosticRow row)
        {
            return row.IsError ? showErrors : row.IsWarning ? showWarnings : showInfo;
        }

        private static string AppliedBannerText(JsmApplySummary summary)
        {
            string text = summary.NoChanges ? "Applied: nothing changed"
                : "Applied: " + JsmEditorAnalysis.Count(summary.Changed.Count, "change", "changes") + ", " +
                    summary.ResetBecauseLineGone.Count.ToString(CultureInfo.InvariantCulture) + " reset because their lines are gone";
            if (summary.SkippedLineCount > 0)
            {
                text += ", " + JsmEditorAnalysis.Count(summary.SkippedLineCount, "invalid line", "invalid lines") + " skipped";
            }

            return text + ".";
        }

        private void RefreshAll()
        {
            // An empty name refreshes every binding of this view model.
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
            StateChanged?.Invoke(this, EventArgs.Empty);
            ApplyCommand.RaiseCanExecuteChanged();
            ApplySkippingInvalidCommand.RaiseCanExecuteChanged();
            UndoApplyCommand.RaiseCanExecuteChanged();
            RevertCommand.RaiseCanExecuteChanged();
        }

        private void Raise(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            analysisTimer?.Dispose();
            analysisTimer = null;
            CancelAutoApply();
            session.Changed -= Session_Changed;
        }
    }
}

using DS4MapperTest.Common;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.Jsm.Files;
using DS4MapperTest.Jsm.Sync;
using DS4MapperTest.Universal.Profiles;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DS4MapperTest.ViewModels.Jsm
{
    // Where the editor should put the caret (F8, Shift+F8 or a click on the error count).
    public sealed class JsmNavigationEventArgs : EventArgs
    {
        // One based, in the draft's JSM lines (JsmTextMap places them).
        public int Line { get; }
        public int Column { get; }
        public int Length { get; }

        public JsmNavigationEventArgs(int line, int column, int length)
        {
            Line = line;
            Column = column;
            Length = length;
        }
    }

    // The JSM Editor of the open profile (JSM_PLAN.md 9.3, 9.4): JsmProfileSession as bindable state
    // for Views/Jsm/JsmEditorControl. No WPF types, so it is unit tested with fakes. Every string it
    // shows comes from JsmEditorText and is in plain words.
    //
    // Typing only changes the draft. Diagnostics follow 150 ms after the last keystroke, computed
    // off the UI thread (JsmEditorAnalysis); they never touch the runtime. Apply is explicit (the
    // button or Ctrl+Enter) unless Auto apply is on, which applies 800 ms after the last keystroke
    // and only when the draft has no errors.
    //
    // An Apply or Undo Apply that changed the model raises ModelChanged: the host rebinds the
    // classic editor and marks the profile dirty. Changes made on the other pages reach the text
    // when the editor is shown (SyncWithApp), at the start of an Apply and before a save, as minimal
    // line edits; a line the user changed too keeps the typed value and says so on hover.
    public sealed class JsmEditorViewModel : INotifyPropertyChanged, IDisposable
    {
        public static readonly TimeSpan AnalysisDelay = TimeSpan.FromMilliseconds(150);
        public static readonly TimeSpan AutoApplyDelay = TimeSpan.FromMilliseconds(800);
        public static readonly TimeSpan AppliedBannerTime = TimeSpan.FromSeconds(8);
        public static readonly TimeSpan NoticeBannerTime = TimeSpan.FromSeconds(4);

        // After the pointer leaves a banner that has run out of time.
        public static readonly TimeSpan BannerTimeAfterHover = TimeSpan.FromSeconds(2);

        public const double DefaultFontSize = 14;
        public const double MinimumFontSize = 9;
        public const double MaximumFontSize = 32;

        public const string ApplyToolTip =
            "Apply your changes (Ctrl+Enter). Changes made on the other pages are written into the text first, so Apply keeps them. " +
            "Press F8 to go to the next error and Shift+F8 to go back.";

        public const string ApplySkippingInvalidToolTip =
            "Apply every line that is valid and leave out the lines with errors, as JoyShockMapper does.";

        public const string UndoApplyToolTip = "Go back to the setup from before the last Apply.";

        public const string UndoAfterAppEditsQuestion =
            "Undo will also revert changes you made in the app since you applied. Continue?";

        public const string UndoCancelledText = "Undo cancelled. Nothing was changed.";
        public const string RevertToolTip = "Throw away the changes you have not applied.";
        public const string ImportToolTip = "Replace the text with a JoyShockMapper .txt file. Nothing is applied until you press Apply.";
        public const string ExportToolTip = "Save the text to a JoyShockMapper .txt file.";
        public const string ErrorStatusToolTip = "Go to the next error (F8). Shift+F8 goes to the previous one.";

        public const string AutoApplyToolTip =
            "Apply changes automatically 0.8 seconds after you stop typing, when the text has no errors.";

        private readonly JsmProfileSession session;
        private readonly IJsmEditorScheduler scheduler;
        private readonly IJsmEditorDialogs dialogs;
        private readonly IJsmEditorSettings settings;

        private JsmEditorAnalysis analysis;
        private IDisposable analysisTimer;
        private IDisposable autoApplyTimer;
        private IDisposable bannerTimer;
        private int analysisGeneration;
        private bool typing;
        private string lastSeenDraft;
        private string savedText;
        private bool savedAtLeastOnce;
        private DateTime runningSince;
        private JsmApplySummary lastSummary;
        private JsmBanner notice;
        private bool bannerHovered;
        private bool bannerExpiredWhileHovered;
        private bool unappliedAfterLoadDismissed;
        private string scopeNotice = string.Empty;
        private string exportFileName = "profile.txt";
        private int caretLine = 1;
        private int caretColumn = 1;
        private int statusErrorIndex = -1;
        private JsmEditorAnalysis statusErrorAnalysis;
        private bool disposed;
        private IReadOnlyList<JsmSyncConflict> lastSeenConflicts;
        private int syncedLinesAtSave;

        public event PropertyChangedEventHandler PropertyChanged;

        // An Apply or Undo Apply changed the model (and switched the runtime when a controller is
        // connected). Raised after the session has moved on.
        public event EventHandler<JsmApplyOutcome> ModelChanged;

        // Anything the host shows outside the editor may have changed (dirty state, the nav dot).
        public event EventHandler StateChanged;

        // The editor should move the caret here and show it.
        public event EventHandler<JsmNavigationEventArgs> NavigationRequested;

        public JsmEditorViewModel(JsmProfileSession session, IJsmEditorScheduler scheduler, IJsmEditorDialogs dialogs, IJsmEditorSettings settings)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            this.scheduler = scheduler ?? throw new ArgumentNullException(nameof(scheduler));
            this.dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));

            lastSeenDraft = session.DraftText;
            savedText = session.DraftText;
            runningSince = scheduler.Now;
            lastSeenConflicts = session.Conflicts;
            analysis = JsmEditorAnalysis.Analyze(session.DraftText, session.Baseline, session.Conflicts);

            ApplyCommand = new JsmEditorCommand(() => CanApply, () => Apply(JsmApplyPolicy.Strict), AnalyzeNow);
            ApplySkippingInvalidCommand = new JsmEditorCommand(() => CanApplySkippingInvalid, () => Apply(JsmApplyPolicy.SkipInvalidLines), AnalyzeNow);
            UndoApplyCommand = new JsmEditorCommand(() => CanUndoApply, () => UndoApply());
            RevertCommand = new JsmEditorCommand(() => CanRevert, Revert);
            ImportCommand = new BasicActionCommand(_ => Import());
            ExportCommand = new BasicActionCommand(_ => Export());
            DismissBannerCommand = new BasicActionCommand(_ => DismissBanner());
            GoToErrorFromStatusCommand = new JsmEditorCommand(() => CanGoToError, GoToErrorFromStatus);
            NextErrorCommand = new JsmEditorCommand(() => CanGoToError, () => GoToNextError());
            PreviousErrorCommand = new JsmEditorCommand(() => CanGoToError, () => GoToPreviousError());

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
                ClearNotice();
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

        // An Apply or Undo Apply changed the model since the profile was last saved (or opened).
        public bool HasUnsavedModelChange { get; private set; }

        // What makes the profile dirty for the Save and Discard prompts. IsGeneratedUnsaved alone
        // is not a change.
        public bool HasUnsavedChanges => HasUnsavedDraft || HasUnsavedModelChange;

        // The profile has JSM text stored in it (it was saved with text, or loaded with it).
        public bool HasText => session.StoredText.HasText || savedAtLeastOnce;

        // First open generated the text and it has not been saved yet. Not a change on its own.
        public bool IsGeneratedUnsaved => session.IsGeneratedUnsaved;

        public bool HasUnappliedChanges => session.HasUnappliedChanges;

        // Something in the text is not running: the draft differs from the text last applied, or the
        // saved text was never applied. A change of whitespace or comments counts. The nav dot and
        // "Unapplied changes" in the status bar show it.
        // An overridden VIRTUAL_CONTROLLER line (JSM0413) counts: Apply of the unchanged text takes the selection back.
        public bool HasSomethingToApply => session.IsDraftDirty || session.HasUnappliedChanges || analysis.HasVirtualControllerOverride;

        // ---- diagnostics ------------------------------------------------------------------------------

        public JsmEditorAnalysis Analysis => analysis;

        // True when the diagnostics describe the draft as it is now (false for up to AnalysisDelay
        // after a keystroke, plus the time the analysis takes).
        public bool IsAnalysisCurrent => string.Equals(analysis.Text, session.DraftText, StringComparison.Ordinal);

        public IReadOnlyList<JsmDiagnosticRow> AllDiagnostics => analysis.Rows;

        public int ErrorCount => analysis.ErrorCount;
        public int WarningCount => analysis.WarningCount;
        public int ErrorLineCount => analysis.ErrorLineCount;

        // What the pointer resting on a line shows: its problems, what the command does and any
        // note, in plain words. Null for a blank line, a comment or a line out of range. Line and
        // column are one based, in the draft's JSM lines.
        public JsmHoverInfo Hover(int line, int column)
        {
            JsmDocument document = session.Document;
            if (line < 1 || line > document.Lines.Count) return null;
            JsmLine jsmLine = document.Lines[line - 1];
            if (jsmLine.Kind == JsmLineKind.Blank || jsmLine.Kind == JsmLineKind.Comment) return null;

            List<JsmDiagnosticRow> rows = IsAnalysisCurrent
                ? analysis.Rows.Where(row => row.File == null && row.Line == line).ToList()
                : new List<JsmDiagnosticRow>();
            List<(JsmMarkLevel, string)> problems = rows
                .Where(row => JsmEditorText.LevelOf(row) != JsmMarkLevel.None)
                .OrderByDescending(row => JsmEditorText.LevelOf(row))
                .ThenBy(row => row.Column)
                .Select(row => (JsmEditorText.LevelOf(row), Join(JsmEditorText.Message(row), JsmEditorText.Suggestion(row))))
                .Distinct()
                .ToList();
            List<string> notes = rows
                .Where(row => JsmEditorText.LevelOf(row) == JsmMarkLevel.None)
                .Select(JsmEditorText.Message)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (jsmLine.Command == null)
            {
                return problems.Count == 0 && notes.Count == 0
                    ? null
                    : new JsmHoverInfo(problems.Count > 0 ? "Problem on this line" : string.Empty, problems, notes,
                        null, null, null, JsmEditorText.Details(rows));
            }

            return new JsmHoverInfo(jsmLine.Command.Name, problems, notes, JsmEditorText.Description(jsmLine.Command),
                JsmEditorText.Syntax(jsmLine.Command), JsmEditorText.Default(jsmLine.Command), JsmEditorText.Details(rows));
        }

        private static string Join(string message, string suggestion)
        {
            return suggestion.Length == 0 ? message : message + " " + suggestion;
        }

        // ---- status bar -------------------------------------------------------------------------------

        // "No problems", "1 error", "3 errors" or, when there are no errors, "2 warnings".
        public string StatusText => analysis.StatusText;

        public bool HasErrorStatus => analysis.ErrorCount > 0;
        public bool HasWarningStatus => analysis.ErrorCount == 0 && analysis.WarningCount > 0;
        public bool HasNoProblems => analysis.ErrorCount == 0 && analysis.WarningCount == 0;

        public string UnappliedStatusText => HasSomethingToApply ? "Unapplied changes" : string.Empty;

        // "Line 12, column 5".
        public string CaretText => "Line " + caretLine.ToString(CultureInfo.InvariantCulture) + ", column " +
            caretColumn.ToString(CultureInfo.InvariantCulture);

        public int CaretLine => caretLine;
        public int CaretColumn => caretColumn;

        // The editor reports where the caret is (one based, JSM lines).
        public void SetCaret(int line, int column)
        {
            line = Math.Max(1, line);
            column = Math.Max(1, column);
            if (line == caretLine && column == caretColumn) return;
            caretLine = line;
            caretColumn = column;
            Raise(nameof(CaretText));
        }

        // ---- going to errors ----------------------------------------------------------------------------

        public bool CanGoToError => !disposed && IsAnalysisCurrent && analysis.ErrorStops.Count > 0;

        // F8: the first error after the caret, from the top again after the last one.
        public JsmErrorStop? GoToNextError()
        {
            if (!CanGoToError) return null;
            IReadOnlyList<JsmErrorStop> stops = analysis.ErrorStops;
            JsmErrorStop target = stops.FirstOrDefault(stop => stop.Line > caretLine || (stop.Line == caretLine && stop.Column > caretColumn));
            if (target.Line == 0) target = stops[0];
            return Navigate(target);
        }

        // Shift+F8: the last error before the caret, from the bottom again before the first one.
        public JsmErrorStop? GoToPreviousError()
        {
            if (!CanGoToError) return null;
            IReadOnlyList<JsmErrorStop> stops = analysis.ErrorStops;
            JsmErrorStop target = stops.LastOrDefault(stop => stop.Line < caretLine || (stop.Line == caretLine && stop.Column < caretColumn));
            if (target.Line == 0) target = stops[stops.Count - 1];
            return Navigate(target);
        }

        // A click on the error count: the first error, then the next one on every further click.
        public void GoToErrorFromStatus()
        {
            if (!CanGoToError) return;
            if (!ReferenceEquals(statusErrorAnalysis, analysis))
            {
                statusErrorAnalysis = analysis;
                statusErrorIndex = -1;
            }

            statusErrorIndex = (statusErrorIndex + 1) % analysis.ErrorStops.Count;
            Navigate(analysis.ErrorStops[statusErrorIndex]);
        }

        private JsmErrorStop Navigate(JsmErrorStop stop)
        {
            caretLine = stop.Line;
            caretColumn = stop.Column;
            Raise(nameof(CaretText));
            NavigationRequested?.Invoke(this, new JsmNavigationEventArgs(stop.Line, stop.Column, stop.Length));
            return stop;
        }

        // ---- banner ------------------------------------------------------------------------------------

        // The one message under the toolbar. The result of the last action comes first (it fades),
        // then the errors of the draft, then saved text that was never applied.
        public JsmBanner Banner
        {
            get
            {
                if (notice != null)
                {
                    return notice;
                }

                if (analysis.HasErrors)
                {
                    return new JsmBanner(JsmBannerKind.Errors, JsmEditorText.Count(analysis.ErrorCount, "error", "errors") +
                        ". Your running setup is unchanged since " + RunningSinceText + ".");
                }

                if (session.HasUnappliedChanges && !unappliedAfterLoadDismissed)
                {
                    return new JsmBanner(JsmBannerKind.UnappliedAfterLoad,
                        "This profile's saved text has changes that are not running yet. Press Apply to use them.");
                }

                return JsmBanner.None;
            }
        }

        public string RunningSinceText => runningSince.ToString("HH:mm", CultureInfo.InvariantCulture);

        // The pointer is over the banner: it does not fade until the pointer leaves.
        public bool IsBannerHovered
        {
            get => bannerHovered;
            set
            {
                if (bannerHovered == value) return;
                bannerHovered = value;
                if (!value && bannerExpiredWhileHovered && notice != null)
                {
                    bannerExpiredWhileHovered = false;
                    StartBannerTimer(BannerTimeAfterHover);
                }
            }
        }

        public void DismissBanner()
        {
            JsmBannerKind kind = Banner.Kind;
            if (notice != null)
            {
                ClearNotice();
            }
            else if (kind == JsmBannerKind.UnappliedAfterLoad)
            {
                unappliedAfterLoadDismissed = true;
            }

            RefreshAll();
        }

        private void ShowNotice(JsmBannerKind kind, string text, TimeSpan? lifetime, bool showsUndoApply = false)
        {
            ClearNotice();
            notice = new JsmBanner(kind, text, showsUndoApply);
            if (lifetime.HasValue)
            {
                StartBannerTimer(lifetime.Value);
            }
        }

        private void StartBannerTimer(TimeSpan lifetime)
        {
            bannerTimer?.Dispose();
            bannerTimer = scheduler.Schedule(lifetime, () =>
            {
                bannerTimer = null;
                if (disposed || notice == null) return;
                if (bannerHovered)
                {
                    bannerExpiredWhileHovered = true;
                    return;
                }

                notice = null;
                RefreshAll();
            });
        }

        private void ClearNotice()
        {
            bannerTimer?.Dispose();
            bannerTimer = null;
            bannerExpiredWhileHovered = false;
            notice = null;
        }

        // ---- scope -------------------------------------------------------------------------------------

        // Set by the host when the other pages show another action set or layer (8.6(d)).
        public string ScopeNotice => scopeNotice;
        public bool HasScopeNotice => scopeNotice.Length > 0;

        // The action set and layer the other pages have open, zero based.
        public void SetOpenScope(int actionSetIndex, int layerIndex)
        {
            string text = actionSetIndex == 0 && layerIndex == 0 ? string.Empty
                : "This text sets up the first action set and its default layer only.";
            if (text == scopeNotice) return;
            scopeNotice = text;
            Raise(nameof(ScopeNotice));
            Raise(nameof(HasScopeNotice));
        }

        public string ExportFileName
        {
            get => exportFileName;
            set => exportFileName = string.IsNullOrWhiteSpace(value) ? "profile.txt" : SafeFileName(value);
        }

        private static string SafeFileName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string safe = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
            return safe.Length == 0 ? "profile.txt" : safe;
        }

        // ---- text size ---------------------------------------------------------------------------------

        // The editor's font size; Ctrl and the mouse wheel change it, and it is remembered.
        public double EditorFontSize => Math.Max(MinimumFontSize, Math.Min(MaximumFontSize,
            settings.EditorFontSize > 0 ? settings.EditorFontSize : DefaultFontSize));

        public void ZoomIn() => SetFontSize(EditorFontSize + 1);
        public void ZoomOut() => SetFontSize(EditorFontSize - 1);
        public void ResetZoom() => SetFontSize(DefaultFontSize);

        private void SetFontSize(double size)
        {
            size = Math.Max(MinimumFontSize, Math.Min(MaximumFontSize, Math.Round(size)));
            if (size == EditorFontSize) return;
            settings.EditorFontSize = size;
            Raise(nameof(EditorFontSize));
        }

        // ---- commands -----------------------------------------------------------------------------

        public JsmEditorCommand ApplyCommand { get; }
        public JsmEditorCommand ApplySkippingInvalidCommand { get; }
        public JsmEditorCommand UndoApplyCommand { get; }
        public JsmEditorCommand RevertCommand { get; }
        public BasicActionCommand ImportCommand { get; }
        public BasicActionCommand ExportCommand { get; }
        public BasicActionCommand DismissBannerCommand { get; }
        public JsmEditorCommand GoToErrorFromStatusCommand { get; }
        public JsmEditorCommand NextErrorCommand { get; }
        public JsmEditorCommand PreviousErrorCommand { get; }

        // Strict Apply is possible: there is something to apply and the diagnostics, which describe
        // the draft as it is now, found no error. While an analysis is in flight Apply is off, so it
        // is never on for a text with errors; the Apply command analyses first, so Ctrl+Enter straight
        // after a keystroke still works.
        public bool CanApply => !disposed && IsAnalysisCurrent && HasSomethingToApply && !analysis.HasErrors;

        public bool CanApplySkippingInvalid => !disposed && IsAnalysisCurrent && HasSomethingToApply && analysis.HasErrors;

        public string ApplySkippingInvalidLabel => "Apply, skipping " + JsmEditorText.Count(analysis.ErrorLineCount, "invalid line", "invalid lines");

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

        public JsmApplySummary LastSummary => lastSummary;

        public JsmApplyOutcome Apply(JsmApplyPolicy policy)
        {
            return ApplyCore(policy, automatic: false);
        }

        private JsmApplyOutcome ApplyCore(JsmApplyPolicy policy, bool automatic)
        {
            CancelAutoApply();
            if (disposed) return null;

            ClearNotice();
            bool savedBefore = !HasUnsavedDraft;
            JsmApplyOutcome outcome = automatic ? session.ApplyAutomatically(policy) : session.Apply(policy);
            FollowSync(outcome.Sync, savedBefore);
            if (outcome.Status == JsmApplyStatus.NeedsConfirmation)
            {
                int resets = outcome.Summary?.ResetBecauseLineGone.Count ?? 0;
                IReadOnlyList<string> replaced = outcome.Summary?.ReplacedUiOnly ?? Array.Empty<string>();
                if (automatic)
                {
                    ShowNotice(JsmBannerKind.Notice, replaced.Count > 0
                        ? "Auto apply paused: this change would replace settings that JoyShockMapper cannot describe. Press Apply to confirm."
                        : "Auto apply paused: this change would reset " +
                        JsmEditorText.Count(resets, "setting", "settings") + " to JoyShockMapper defaults. Press Apply to confirm.", AppliedBannerTime);
                    RefreshAll();
                    return outcome;
                }

                bool confirmed = replaced.Count > 0
                    ? dialogs.ConfirmResets("Apply changes an action's mode and replaces settings that JoyShockMapper cannot describe.",
                        replaced.Concat(outcome.Summary.ResetBecauseLineGone.Count > JsmApplyCoordinator.ConfirmResetsAbove
                            ? new[] { ConfirmResetsText(resets) } : Array.Empty<string>()).ToList())
                    : dialogs.ConfirmResets(ConfirmResetsText(resets), outcome.Summary?.ResetBecauseLineGone ?? Array.Empty<string>());
                if (!confirmed)
                {
                    ShowNotice(JsmBannerKind.Notice, "Apply cancelled. Nothing was changed.", NoticeBannerTime);
                    RefreshAll();
                    return outcome;
                }

                outcome = session.Apply(policy, confirmResets: true);
            }

            switch (outcome.Status)
            {
                case JsmApplyStatus.Applied:
                    lastSummary = outcome.Summary;
                    if (outcome.ModelChanged)
                    {
                        runningSince = scheduler.Now;
                        HasUnsavedModelChange = true;
                    }

                    if (outcome.OutputProblem != null)
                    {
                        // Applied, but the virtual controller did not start: say so and keep the banner up.
                        ShowNotice(JsmBannerKind.ApplyFailed, WithSyncedLines(AppliedText(outcome.Summary), outcome.Sync) +
                            " The virtual controller is not running: " + outcome.OutputProblem + ".", null, showsUndoApply: session.CanUndo);
                        break;
                    }

                    ShowNotice(JsmBannerKind.Applied, WithSyncedLines(AppliedText(outcome.Summary), outcome.Sync), AppliedBannerTime,
                        showsUndoApply: session.CanUndo);
                    break;
                case JsmApplyStatus.Rejected:
                    AnalyzeNow();
                    if (!analysis.HasErrors)
                    {
                        ShowNotice(JsmBannerKind.Notice, "There is nothing to apply yet.", NoticeBannerTime);
                    }

                    break;
                case JsmApplyStatus.Failed:
                    ShowNotice(JsmBannerKind.ApplyFailed, FailureText(outcome), null);
                    break;
            }

            RefreshAll();
            if (outcome.Status == JsmApplyStatus.Applied && outcome.ModelChanged)
            {
                ModelChanged?.Invoke(this, outcome);

                // The host has rebuilt its pages on the new model: what Undo compares app edits with.
                session.CaptureUndoReference();
            }

            return outcome;
        }

        // Undo Apply. When the profile was changed in the app after the Apply, Undo would take those
        // changes back too, so it asks first; null when the user says no (nothing changes).
        public JsmApplyOutcome UndoApply()
        {
            CancelAutoApply();
            if (disposed) return null;

            if (session.CanUndo && session.HasAppEditsSinceApply() && !dialogs.ConfirmUndoAfterAppEdits(UndoAfterAppEditsQuestion))
            {
                ShowNotice(JsmBannerKind.Notice, UndoCancelledText, NoticeBannerTime);
                RefreshAll();
                return null;
            }

            JsmApplyOutcome outcome = session.UndoApply();
            if (outcome.Status == JsmApplyStatus.Undone)
            {
                lastSummary = null;
                if (outcome.ModelChanged)
                {
                    runningSince = scheduler.Now;
                    HasUnsavedModelChange = true;
                }

                ShowNotice(JsmBannerKind.Notice, "Apply undone.", NoticeBannerTime);
            }
            else if (outcome.Status == JsmApplyStatus.Failed)
            {
                ShowNotice(JsmBannerKind.ApplyFailed, FailureText(outcome), null);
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
            ClearNotice();
            session.Revert();
            ShowNotice(JsmBannerKind.Notice, "Changes thrown away.", NoticeBannerTime);
            RefreshAll();
        }

        // "Applied. 3 settings changed and 2 reset to JoyShockMapper defaults because their lines were removed."
        public static string AppliedText(JsmApplySummary summary)
        {
            if (summary == null || summary.NoChanges) return "Applied. Nothing changed.";

            int changed = summary.Changed.Select(SubjectOf).Distinct(StringComparer.Ordinal).Count();
            int reset = summary.ResetBecauseLineGone.Count;
            string text;
            if (changed > 0 && reset > 0)
            {
                text = "Applied. " + JsmEditorText.Count(changed, "setting", "settings") + " changed and " + reset.ToString(CultureInfo.InvariantCulture) +
                    " reset to JoyShockMapper defaults because their lines were removed.";
            }
            else if (reset > 0)
            {
                text = "Applied. " + JsmEditorText.Count(reset, "setting", "settings") +
                    " reset to JoyShockMapper defaults because their lines were removed.";
            }
            else if (changed > 0)
            {
                text = "Applied. " + JsmEditorText.Count(changed, "setting", "settings") + " changed.";
            }
            else
            {
                text = "Applied.";
            }

            if (summary.SkippedLineCount > 0)
            {
                text += " " + JsmEditorText.Count(summary.SkippedLineCount, "line with an error was", "lines with errors were") + " left out.";
            }

            return text;
        }

        // "E [FaceButtonEast]: now R" -> "E".
        private static string SubjectOf(string entry)
        {
            int end = entry.IndexOfAny(new[] { ' ', ':' });
            return end < 0 ? entry : entry.Substring(0, end);
        }

        private static string ConfirmResetsText(int resets)
        {
            return JsmEditorText.Count(resets, "setting goes", "settings go") +
                " back to JoyShockMapper defaults because their lines were removed from the text.";
        }

        private static string FailureText(JsmApplyOutcome outcome)
        {
            string message = outcome.Message ?? string.Empty;
            if (message.StartsWith("JSM", StringComparison.Ordinal) || JsmEditorText.HasBannedTerm(message))
            {
                return "Apply did not work because of a problem inside the app. Nothing was changed.";
            }

            return "Apply did not work: " + message;
        }

        // ---- changes made in the app ----------------------------------------------------------------

        // The host shows the editor: changes made on the other pages since the text last matched the
        // profile are written into the text (JsmProfileSession.SyncFromModel). Nothing is applied and
        // nothing becomes unsaved because of it; a notice says how many lines changed.
        public JsmSyncOutcome SyncWithApp()
        {
            if (disposed) return null;
            bool savedBefore = !HasUnsavedDraft;
            JsmSyncOutcome outcome = session.SyncWithApp();
            FollowSync(outcome, savedBefore);
            if (outcome.DraftLinesChanged > 0)
            {
                ShowNotice(JsmBannerKind.Notice, SyncedText(outcome.DraftLinesChanged), NoticeBannerTime);
            }

            RefreshAll();
            return outcome;
        }

        // "Updated 1 line to match changes you made in the app."
        public static string SyncedText(int lines)
        {
            return "Updated " + JsmEditorText.Count(lines, "line", "lines") + " to match changes you made in the app.";
        }

        // A sync is not an edit of the user's: when the draft was saved before it, the synced draft
        // counts as saved too, so the sync alone never makes the profile dirty (the UI edit did).
        private void FollowSync(JsmSyncOutcome sync, bool savedBefore)
        {
            if (sync != null && sync.Status == JsmSyncStatus.Synced && savedBefore)
            {
                savedText = session.DraftText;
            }

            // Always analysed again, even when the text is the same: a change in the app that writes no line
            // (Split Axes turned on or off) can still change what the lines mean (JsmStickProjection).
            lastSeenDraft = session.DraftText;
            lastSeenConflicts = session.Conflicts;
            AnalyzeNow(force: true);
        }

        private static string WithSyncedLines(string text, JsmSyncOutcome sync)
        {
            return sync == null || sync.DraftLinesChanged == 0 ? text : text + " " + SyncedText(sync.DraftLinesChanged);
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
                dialogs.ShowError("Import into JSM Editor", "The file could not be read: " + exception.Message);
                return false;
            }

            string text = JsmTextFile.Decode(bytes, out string encoding);
            if (session.IsDraftDirty && !dialogs.ConfirmReplaceDraft())
            {
                return false;
            }

            CancelAutoApply();
            ClearNotice();
            session.SetDraft(text);
            ShowNotice(JsmBannerKind.Notice, "Imported " + Path.GetFileName(path) + " (" + encoding + "). Press Apply to use it.", AppliedBannerTime);
            RefreshAll();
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
                dialogs.ShowError("Export from JSM Editor", "The file could not be written: " + exception.Message);
                return false;
            }

            ShowNotice(JsmBannerKind.Notice, "Exported to " + Path.GetFileName(path) + ".", NoticeBannerTime);
            RefreshAll();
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
                // The classic edits since the last sync go into the text first, so the stored text
                // describes the model being saved. A sync that fails keeps the text and never stops the save.
                profile = projectClassicEditor();
                JsmSyncOutcome sync = session.SyncFromModel(profile);
                syncedLinesAtSave = sync.DraftLinesChanged;

                // The saved model's lines may read differently now (Split Axes): the editor shows it after the save.
                scheduler.Post(() =>
                {
                    if (!disposed) AnalyzeNow(force: true);
                });
            }

            session.StampInto(profile);
            return profile;
        }

        // What the host saves. A profile whose JSM Editor was never opened (no editor) is the classic
        // editor's projection, untouched: no sync, no "jsm" node, the same bytes as before the editor
        // existed.
        public static UniversalProfile ProfileToSave(JsmEditorViewModel editor, bool classicEditsSinceApply, string displayName,
            Func<UniversalProfile> projectClassicEditor)
        {
            if (projectClassicEditor == null) throw new ArgumentNullException(nameof(projectClassicEditor));
            return editor == null ? projectClassicEditor() : editor.BuildProfileToSave(classicEditsSinceApply, displayName, projectClassicEditor);
        }

        // The host saved the profile with this draft stamped into it. Generated text the save could
        // not generate again was not stored (the session is still IsGeneratedUnsaved).
        public void MarkSaved(string savedDraft)
        {
            savedText = savedDraft ?? string.Empty;
            savedAtLeastOnce = savedAtLeastOnce || !session.IsGeneratedUnsaved;
            HasUnsavedModelChange = false;
            int synced = syncedLinesAtSave;
            syncedLinesAtSave = 0;
            if (synced > 0 && !disposed)
            {
                ShowNotice(JsmBannerKind.Notice, SyncedText(synced), NoticeBannerTime);
            }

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
                lastSeenConflicts = session.Conflicts;
                if (typing)
                {
                    ScheduleAnalysis();
                }
                else
                {
                    AnalyzeNow();
                }
            }
            else if (!ReferenceEquals(lastSeenConflicts, session.Conflicts))
            {
                // The notes of a conflict changed, not the text.
                lastSeenConflicts = session.Conflicts;
                AnalyzeNow(force: true);
            }

            if (!session.HasUnappliedChanges)
            {
                unappliedAfterLoadDismissed = false;
            }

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
                UniversalProfile model = session.Baseline;
                IReadOnlyList<JsmSyncConflict> conflicts = session.Conflicts;
                scheduler.RunInBackground(() => JsmEditorAnalysis.Analyze(text, model, conflicts), result =>
                {
                    // A later keystroke started a newer analysis; this one is stale.
                    if (disposed || generation != analysisGeneration) return;
                    Publish(result);
                });
            });
        }

        private void AnalyzeNow()
        {
            AnalyzeNow(force: false);
        }

        private void AnalyzeNow(bool force)
        {
            analysisTimer?.Dispose();
            analysisTimer = null;
            analysisGeneration++;
            if (force || !string.Equals(analysis.Text, session.DraftText, StringComparison.Ordinal))
            {
                Publish(JsmEditorAnalysis.Analyze(session.DraftText, session.Baseline, session.Conflicts));
            }
        }

        private void Publish(JsmEditorAnalysis result)
        {
            analysis = result;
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

        private void RefreshAll()
        {
            // An empty name refreshes every binding of this view model.
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
            StateChanged?.Invoke(this, EventArgs.Empty);
            ApplyCommand.RaiseCanExecuteChanged();
            ApplySkippingInvalidCommand.RaiseCanExecuteChanged();
            UndoApplyCommand.RaiseCanExecuteChanged();
            RevertCommand.RaiseCanExecuteChanged();
            GoToErrorFromStatusCommand.RaiseCanExecuteChanged();
            NextErrorCommand.RaiseCanExecuteChanged();
            PreviousErrorCommand.RaiseCanExecuteChanged();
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
            ClearNotice();
            session.Changed -= Session_Changed;
        }
    }
}

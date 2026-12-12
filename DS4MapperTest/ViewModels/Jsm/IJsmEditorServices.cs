using System;
using System.Collections.Generic;

namespace DS4MapperTest.ViewModels.Jsm
{
    // Time and threads for the JSM editor view model. The real one (Views/Jsm) uses the WPF
    // dispatcher and the thread pool; tests use a manual clock so debouncing is deterministic.
    public interface IJsmEditorScheduler
    {
        DateTime Now { get; }

        // Runs 'action' on the UI thread once 'delay' has passed. Disposing the result cancels it.
        IDisposable Schedule(TimeSpan delay, Action action);

        // Runs 'work' off the UI thread, then 'done' on the UI thread with its result.
        void RunInBackground<T>(Func<T> work, Action<T> done);

        // Runs 'action' on the UI thread: now when already on it, otherwise as soon as possible.
        void Post(Action action);
    }

    // Questions and file pickers the editor needs. The real one shows WPF dialogs.
    public interface IJsmEditorDialogs
    {
        // More settings would go back to their defaults than Apply does without asking.
        bool ConfirmResets(string message, IReadOnlyList<string> resets);

        // Import would replace a draft with changes that were never applied.
        bool ConfirmReplaceDraft();

        // Undo Apply would also take back changes made in the app since that Apply.
        bool ConfirmUndoAfterAppEdits(string message);

        // A path, or null when cancelled.
        string PickImportFile();

        // A path, or null when cancelled.
        string PickExportFile(string suggestedFileName);

        void ShowError(string title, string message);
    }

    // The editor's persisted preferences (AppSettingsStore).
    public interface IJsmEditorSettings
    {
        bool AutoApply { get; set; }

        // The editor font size; 0 or less means the default.
        double EditorFontSize { get; set; }
    }
}

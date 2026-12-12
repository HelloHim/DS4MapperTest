using DS4MapperTest.ViewModels.Jsm;
using Microsoft.Win32;
using NLog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace DS4MapperTest.Views.Jsm
{
    // IJsmEditorScheduler on the WPF dispatcher and the thread pool.
    public sealed class DispatcherJsmEditorScheduler : IJsmEditorScheduler
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private readonly Dispatcher dispatcher;

        public DispatcherJsmEditorScheduler(Dispatcher dispatcher)
        {
            this.dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        }

        public DateTime Now => DateTime.Now;

        public IDisposable Schedule(TimeSpan delay, Action action)
        {
            DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = delay };
            timer.Tick += (sender, args) =>
            {
                timer.Stop();
                action();
            };
            timer.Start();
            return new TimerHandle(timer);
        }

        public void RunInBackground<T>(Func<T> work, Action<T> done)
        {
            Task.Run(work).ContinueWith(task =>
            {
                if (task.IsFaulted)
                {
                    logger.Error(task.Exception, "JSM editor analysis failed");
                    return;
                }

                dispatcher.BeginInvoke(new Action(() => done(task.Result)));
            }, TaskScheduler.Default);
        }

        public void Post(Action action)
        {
            if (dispatcher.CheckAccess())
            {
                action();
            }
            else
            {
                dispatcher.BeginInvoke(action);
            }
        }

        private sealed class TimerHandle : IDisposable
        {
            private DispatcherTimer timer;

            public TimerHandle(DispatcherTimer timer)
            {
                this.timer = timer;
            }

            public void Dispose()
            {
                timer?.Stop();
                timer = null;
            }
        }
    }

    // IJsmEditorDialogs with message boxes and the common file dialogs.
    public sealed class JsmEditorDialogs : IJsmEditorDialogs
    {
        private const string TextFileFilter = "JoyShockMapper text file (*.txt)|*.txt|All files (*.*)|*.*";
        private const int MaxListedResets = 25;

        private readonly Func<Window> owner;

        public JsmEditorDialogs(Func<Window> owner)
        {
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
        }

        public bool ConfirmResets(string message, IReadOnlyList<string> resets)
        {
            IEnumerable<string> listed = resets.Take(MaxListedResets);
            string more = resets.Count > MaxListedResets ? "\n... and " + (resets.Count - MaxListedResets) + " more" : string.Empty;
            string text = message + "\n\n" + string.Join("\n", listed) + more + "\n\nApply anyway?";
            return MessageBox.Show(owner(), text, "Apply in JSM Editor", MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.OK;
        }

        public bool ConfirmReplaceDraft()
        {
            return MessageBox.Show(owner(),
                "The text has changes you have not applied. Replace them with the file?",
                "Import into JSM Editor", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;
        }

        public bool ConfirmUndoAfterAppEdits(string message)
        {
            return MessageBox.Show(owner(), message, "Undo apply", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }

        public string PickImportFile()
        {
            OpenFileDialog dialog = new OpenFileDialog { Filter = TextFileFilter, Title = "Import into JSM Editor" };
            return dialog.ShowDialog(owner()) == true ? dialog.FileName : null;
        }

        public string PickExportFile(string suggestedFileName)
        {
            SaveFileDialog dialog = new SaveFileDialog
            {
                Filter = TextFileFilter,
                Title = "Export from JSM Editor",
                FileName = suggestedFileName,
                DefaultExt = ".txt",
            };
            return dialog.ShowDialog(owner()) == true ? dialog.FileName : null;
        }

        public void ShowError(string title, string message)
        {
            MessageBox.Show(owner(), message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // IJsmEditorSettings over AppSettingsStore; a change is written straight away.
    public sealed class AppSettingsJsmEditorSettings : IJsmEditorSettings
    {
        private readonly AppGlobalData appGlobal;

        public AppSettingsJsmEditorSettings(AppGlobalData appGlobal)
        {
            this.appGlobal = appGlobal;
        }

        public bool AutoApply
        {
            get => appGlobal?.appSettings?.JsmAutoApply ?? false;
            set
            {
                if (appGlobal?.appSettings == null) return;
                appGlobal.appSettings.JsmAutoApply = value;
                appGlobal.SaveAppSettings();
            }
        }

        public double EditorFontSize
        {
            get => appGlobal?.appSettings?.JsmEditorFontSize ?? 0;
            set
            {
                if (appGlobal?.appSettings == null) return;
                appGlobal.appSettings.JsmEditorFontSize = value;
                appGlobal.SaveAppSettings();
            }
        }
    }
}

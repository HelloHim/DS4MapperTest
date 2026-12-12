using System;
using System.Windows.Input;

namespace DS4MapperTest.ViewModels.Jsm
{
    // A command of the JSM editor whose availability follows the view model. The view model raises
    // CanExecuteChanged itself whenever something it depends on changes; WPF's CommandManager is
    // not involved, so the command works the same in unit tests.
    public sealed class JsmEditorCommand : ICommand
    {
        private readonly Func<bool> canExecute;
        private readonly Action execute;
        private readonly Action prepare;

        public event EventHandler CanExecuteChanged;

        public JsmEditorCommand(Func<bool> canExecute, Action execute, Action prepare = null)
        {
            this.prepare = prepare;
            this.canExecute = canExecute ?? throw new ArgumentNullException(nameof(canExecute));
            this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
        }

        public bool CanExecute(object parameter)
        {
            return canExecute();
        }

        // Does nothing when the command is not available, so a stale button or a shortcut can never
        // run it. 'prepare' runs first: the Apply commands bring the diagnostics up to date, so a
        // shortcut pressed straight after a keystroke is judged on the text as it is.
        public void Execute(object parameter)
        {
            prepare?.Invoke();
            if (canExecute())
            {
                execute();
            }
        }

        public void RaiseCanExecuteChanged()
        {
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}

using System.Collections.Concurrent;
using System.Windows;

namespace DS4MapperUnitTests
{
    // WPF allows one Application per process, and its objects belong to the thread that made them. Every test that needs the real
    // window or controls runs on this one thread, which makes the Application and merges the app's styles once.
    internal static class WpfStaRunner
    {
        private static readonly BlockingCollection<Action> queue = new BlockingCollection<Action>();
        private static Thread thread;
        private static readonly object sync = new object();

        private static readonly string[] Dictionaries =
        {
            "pack://application:,,,/HandyControl;component/Themes/SkinDark.xaml",
            "pack://application:,,,/HandyControl;component/Themes/Theme.xaml",
            "pack://application:,,,/DS4MapperTest;component/Views/Styles/JsmccThemeDark.xaml",
            "pack://application:,,,/DS4MapperTest;component/Views/Styles/JsmccThemeBase.xaml",
        };

        // Runs 'action' on the shared thread and waits; whatever it throws is thrown here.
        public static void Run(Action action, int seconds = 90)
        {
            lock (sync)
            {
                if (thread == null)
                {
                    thread = new Thread(Loop) { IsBackground = true, Name = "WpfStaRunner" };
                    thread.SetApartmentState(ApartmentState.STA);
                    thread.Start();
                }
            }

            Exception failure = null;
            using (ManualResetEventSlim done = new ManualResetEventSlim())
            {
                queue.Add(() =>
                {
                    try
                    {
                        action();
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                    }
                    finally
                    {
                        done.Set();
                    }
                });

                if (!done.Wait(TimeSpan.FromSeconds(seconds))) throw new TimeoutException("the WPF test did not finish");
            }

            if (failure != null) throw new InvalidOperationException(failure.Message, failure);
        }

        private static void Loop()
        {
            Application app = Application.Current ?? new Application();
            foreach (string source in Dictionaries)
            {
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(source, UriKind.Absolute) });
            }

            foreach (Action action in queue.GetConsumingEnumerable()) action();
        }
    }
}

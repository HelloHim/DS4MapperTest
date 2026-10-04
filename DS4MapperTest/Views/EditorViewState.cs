using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DS4MapperTest.Views
{
    // Saving a profile rebuilds the editor from the stored profile, which makes every scroll
    // viewer jump back to the top and every tab fall back to its first page. This remembers
    // where each one was, in visual tree order, and puts them back once the new editor has
    // been built. If the rebuilt editor has a different shape the state is dropped rather
    // than applied to the wrong controls.
    internal sealed class EditorViewState
    {
        private readonly List<double> scrollOffsets = new List<double>();
        private readonly List<int> tabIndexes = new List<int>();

        public static EditorViewState Capture(DependencyObject root)
        {
            EditorViewState state = new EditorViewState();
            Walk(root, scroll => state.scrollOffsets.Add(scroll.VerticalOffset),
                tab => state.tabIndexes.Add(tab.SelectedIndex));
            return state;
        }

        public void RestoreWhenReady(DependencyObject root, Dispatcher dispatcher, Action beforeRestore = null)
        {
            // Tabs first, because switching page changes how much there is to scroll.
            dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => RestoreTabs(root)));
            dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                beforeRestore?.Invoke();
                (root as UIElement)?.UpdateLayout();
                RestoreTabs(root);
                RestoreScrolling(root);
            }));
        }

        private void RestoreTabs(DependencyObject root)
        {
            List<TabControl> tabs = new List<TabControl>();
            Walk(root, null, tabs.Add);
            if (tabs.Count != tabIndexes.Count) return;

            for (int i = 0; i < tabs.Count; i++)
            {
                if (tabIndexes[i] >= 0 && tabIndexes[i] < tabs[i].Items.Count &&
                    tabs[i].SelectedIndex != tabIndexes[i])
                {
                    tabs[i].SelectedIndex = tabIndexes[i];
                }
            }
        }

        private void RestoreScrolling(DependencyObject root)
        {
            List<ScrollViewer> scrollers = new List<ScrollViewer>();
            Walk(root, scrollers.Add, null);
            if (scrollers.Count != scrollOffsets.Count) return;

            for (int i = 0; i < scrollers.Count; i++)
            {
                scrollers[i].ScrollToVerticalOffset(scrollOffsets[i]);
            }
        }

        private static void Walk(DependencyObject node, Action<ScrollViewer> onScroll, Action<TabControl> onTab)
        {
            if (node is ScrollViewer scroll) onScroll?.Invoke(scroll);
            if (node is TabControl tab) onTab?.Invoke(tab);

            int count = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++)
            {
                Walk(VisualTreeHelper.GetChild(node, i), onScroll, onTab);
            }
        }
    }
}

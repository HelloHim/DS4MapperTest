using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DS4MapperTest.ActionUtil;
using DS4MapperTest.ButtonActions;
using DS4MapperTest.ViewModels;

namespace DS4MapperTest.Views
{
    internal static class InlineBindingEditorService
    {
        private static ContentControl activeHost;
        private static InlineOutputBindingEditorControl activeEditor;
        private static FrameworkElement activeOpener;

        public static void Open(ContentControl host, EditFaceBindingContext context,
            string title, Action refresh, FrameworkElement opener = null)
        {
            if (host == null || context == null) return;

            // Closing the editor keeps what was set in it, the same as a quick bind does.
            // Only the editor's Cancel button or Escape undoes the edit.
            if (activeHost == host)
            {
                CloseActive(refresh, cancel: false);
                return;
            }

            CloseActive(null, cancel: false);

            InlineOutputBindingEditorControl editor = new InlineOutputBindingEditorControl();
            editor.PostInit(context.Mapper, context.Action, context.Func, title,
                context.OutputIndex ?? 0);
            editor.Cancelled += (_, _) => CloseHost(host, refresh);

            host.Content = editor;
            host.Visibility = Visibility.Visible;
            activeHost = host;
            activeEditor = editor;
            activeOpener = opener;
        }

        // Keeps the open editor's edits unless cancel is set, which discarding the
        // profile's changes needs.
        public static void CloseAny(bool cancel = false)
        {
            CloseActive(null, cancel);
        }

        // Saving rebuilds the whole editor, which closes any open inline editor. These let the
        // window put back the one opened from a binding's settings cog: the position of its
        // quick bind row is remembered before the rebuild and the same row is reopened after.
        // Returns -1 when no such editor is open.
        public static int GetOpenQuickBindIndex(DependencyObject root)
        {
            if (activeEditor == null || activeOpener is not QuickBindControl) return -1;

            int index = 0;
            int found = -1;
            VisitQuickBinds(root, quickBind =>
            {
                if (ReferenceEquals(quickBind, activeOpener)) found = index;
                index++;
            });
            return found;
        }

        public static bool ReopenQuickBindEditor(DependencyObject root, int index)
        {
            if (index < 0) return false;

            QuickBindControl match = null;
            int current = 0;
            VisitQuickBinds(root, quickBind =>
            {
                if (current == index) match = quickBind;
                current++;
            });

            if (match == null) return false;

            match.ReopenAdvancedEditor();
            return true;
        }

        private static void VisitQuickBinds(DependencyObject node, Action<QuickBindControl> visit)
        {
            if (node is QuickBindControl quickBind) visit(quickBind);

            int count = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++)
            {
                VisitQuickBinds(VisualTreeHelper.GetChild(node, i), visit);
            }
        }

        public static ContentControl FindInlineHost(DependencyObject source)
        {
            DependencyObject current = source;
            while (current != null)
            {
                if (current is Border border)
                {
                    ContentControl host = FindVisualChild<ContentControl>(border, "InlineEditorHost");
                    if (host != null) return host;
                }

                current = VisualTreeHelper.GetParent(current);
            }

            return null;
        }

        private static void CloseActive(Action refresh, bool cancel)
        {
            if (activeEditor != null && cancel)
            {
                InlineOutputBindingEditorControl editor = activeEditor;
                activeEditor = null;
                editor.CancelEdit();
            }
            else if (activeHost != null)
            {
                CloseHost(activeHost, refresh);
            }
        }

        private static void CloseHost(ContentControl host, Action refresh)
        {
            if (host != null)
            {
                host.Content = null;
                host.Visibility = Visibility.Collapsed;
            }

            if (activeHost == host)
            {
                activeHost = null;
                activeOpener = null;
                activeEditor = null;
            }

            refresh?.Invoke();
        }

        private static T FindVisualChild<T>(DependencyObject parent, string name)
            where T : FrameworkElement
        {
            if (parent == null) return null;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                if (child is T element && element.Name == name)
                {
                    return element;
                }

                T result = FindVisualChild<T>(child, name);
                if (result != null) return result;
            }

            return null;
        }
    }
}

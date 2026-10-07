using DS4MapperTest.ViewModels.Jsm;
using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using ICSharpCode.AvalonEdit.Search;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DS4MapperTest.Views.Jsm
{
    public partial class JsmEditorControl : UserControl
    {
        private static readonly JsmEditorViewStates editorStates = new JsmEditorViewStates();

        private bool updatingText;
        private readonly JsmEditorColorizer colorizer;
        private readonly JsmDiagnosticsRenderer diagnosticsRenderer;
        private readonly JsmStatusMargin statusMargin;
        private readonly ToolTip hoverToolTip = new ToolTip();
        private readonly List<JsmEditorMarker> markers = new List<JsmEditorMarker>();
        private JsmTextMap textMap = new JsmTextMap(JsmDocument.Parse(string.Empty, JsmCommandTable.Default));

        public JsmEditorControl()
        {
            InitializeComponent();
            SearchPanel.Install(textEditor);

            var colors = new JsmEditorColors(this);
            colorizer = new JsmEditorColorizer(colors);
            textEditor.TextArea.TextView.LineTransformers.Add(colorizer);
            diagnosticsRenderer = new JsmDiagnosticsRenderer(textEditor.TextArea.TextView, colors);
            textEditor.TextArea.TextView.BackgroundRenderers.Add(diagnosticsRenderer);
            statusMargin = new JsmStatusMargin(textEditor.TextArea.TextView, colors);
            textEditor.TextArea.LeftMargins.Insert(0, statusMargin);
            textEditor.TextArea.TextView.MouseHover += TextView_MouseHover;
            textEditor.TextArea.TextView.MouseHoverStopped += TextView_MouseHoverStopped;

            DataContextChanged += JsmEditorControl_DataContextChanged;
            Loaded += (sender, args) =>
            {
                ThemeService.ThemeChanged -= ThemeService_ThemeChanged;
                ThemeService.ThemeChanged += ThemeService_ThemeChanged;
            };
            Unloaded += (sender, args) => ThemeService.ThemeChanged -= ThemeService_ThemeChanged;
        }

        // The colours are looked up as they are drawn; draw again once the new theme is in place.
        private void ThemeService_ThemeChanged(object sender, ThemeMode mode)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                textEditor.TextArea.TextView.Redraw();
                statusMargin.InvalidateVisual();
            }));
        }

        private void JsmEditorControl_DataContextChanged(object sender, System.Windows.DependencyPropertyChangedEventArgs e)
        {
            if (e.OldValue is JsmEditorViewModel oldVm)
            {
                SaveEditorState(oldVm);
                oldVm.PropertyChanged -= ViewModel_PropertyChanged;
            }

            if (e.NewValue is JsmEditorViewModel newVm)
            {
                newVm.PropertyChanged += ViewModel_PropertyChanged;
                SetEditorText(newVm.DraftText);
                UpdateEditorAdornments(newVm);
                RestoreEditorState(newVm);
            }
            else
            {
                SetEditorText(string.Empty);
                markers.Clear();
                diagnosticsRenderer.SetMarkers(markers);
                statusMargin.SetMarkers(markers);
            }
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (sender is not JsmEditorViewModel vm) return;

            if (e.PropertyName == string.Empty || e.PropertyName == nameof(JsmEditorViewModel.DraftText))
            {
                SetEditorText(vm.DraftText);
            }

            if (e.PropertyName == string.Empty || e.PropertyName == nameof(JsmEditorViewModel.Analysis) ||
                e.PropertyName == nameof(JsmEditorViewModel.AllDiagnostics))
            {
                UpdateEditorAdornments(vm);
            }
        }

        private void TextEditor_TextChanged(object sender, System.EventArgs e)
        {
            if (updatingText || DataContext is not JsmEditorViewModel vm) return;
            ReparseForColouring();
            vm.DraftText = textEditor.Text;
        }

        private void TextEditor_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (DataContext is not JsmEditorViewModel vm) return;

            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
            {
                vm.ApplyCommand.Execute(null);
                e.Handled = true;
            }
        }

        // Double clicking a diagnostic puts the caret on its span (JSM_PLAN.md 9.3).
        private void DiagnosticsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is not ListView list || list.SelectedItem is not JsmDiagnosticRow row || row.File != null) return;
            if (row.Line < 1 || row.Line > textMap.Document.Lines.Count) return;

            int offset = Math.Min(textMap.OffsetOf(row.Line, row.Column), textEditor.Document.TextLength);
            textEditor.CaretOffset = offset;
            textEditor.ScrollTo(textEditor.TextArea.Caret.Line, textEditor.TextArea.Caret.Column);
            textEditor.TextArea.Focus();
            e.Handled = true;
        }

        private void SetEditorText(string text)
        {
            text ??= string.Empty;
            if (textEditor.Text == text) return;

            updatingText = true;
            try
            {
                textEditor.Text = text;
            }
            finally
            {
                updatingText = false;
            }

            ReparseForColouring();
            if (DataContext is JsmEditorViewModel vm)
            {
                UpdateEditorAdornments(vm);
            }
        }

        private void ReparseForColouring()
        {
            textMap = new JsmTextMap(JsmDocument.Parse(textEditor.Text, JsmCommandTable.Default));
            colorizer.SetMap(textMap);
            textEditor.TextArea.TextView.Redraw();
        }

        private void UpdateEditorAdornments(JsmEditorViewModel vm)
        {
            markers.Clear();
            foreach (JsmDiagnosticRow row in vm.AllDiagnostics.Where(row => row.File == null))
            {
                markers.Add(new JsmEditorMarker(textMap, textEditor.Document, row));
            }

            diagnosticsRenderer.SetMarkers(markers);
            statusMargin.SetMarkers(markers);
        }

        private void TextView_MouseHover(object sender, MouseEventArgs e)
        {
            string tip = FindToolTip(e);
            if (string.IsNullOrEmpty(tip)) return;

            hoverToolTip.Content = tip;
            hoverToolTip.PlacementTarget = textEditor;
            hoverToolTip.IsOpen = true;
            e.Handled = true;
        }

        private void TextView_MouseHoverStopped(object sender, MouseEventArgs e)
        {
            hoverToolTip.IsOpen = false;
        }

        private string FindToolTip(MouseEventArgs e)
        {
            TextViewPosition? position = textEditor.GetPositionFromPoint(e.GetPosition(textEditor));
            if (!position.HasValue) return null;

            int offset = textEditor.Document.GetOffset(position.Value.Line, position.Value.Column);
            JsmEditorMarker marker = markers.FirstOrDefault(item => item.Contains(offset));
            if (marker != null) return marker.ToolTip;

            int index = textMap.LineIndexAt(offset);
            if (index < 0) return null;
            JsmLine line = textMap.Document.Lines[index];
            if (line.Command == null) return line.StatusReason;

            string text = line.Command.Name;
            if (!string.IsNullOrEmpty(line.Command.Syntax))
            {
                text += " = " + line.Command.Syntax;
            }

            if (!string.IsNullOrEmpty(line.Command.Help))
            {
                text += "\n" + line.Command.Help;
            }

            if (!string.IsNullOrEmpty(line.Command.SupportSummary))
            {
                text += "\n" + line.Command.SupportSummary;
            }

            return text;
        }

        private void SaveEditorState(JsmEditorViewModel vm)
        {
            editorStates.Remember(vm.ViewStateKey,
                new JsmEditorViewState(textEditor.CaretOffset, textEditor.VerticalOffset, textEditor.HorizontalOffset));
        }

        private void RestoreEditorState(JsmEditorViewModel vm)
        {
            if (!editorStates.TryRecall(vm.ViewStateKey, out JsmEditorViewState state)) return;
            textEditor.CaretOffset = System.Math.Max(0, System.Math.Min(state.CaretOffset, textEditor.Document.TextLength));
            textEditor.ScrollToVerticalOffset(state.VerticalOffset);
            textEditor.ScrollToHorizontalOffset(state.HorizontalOffset);
        }
    }
}

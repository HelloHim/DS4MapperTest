using DS4MapperTest.Jsm.Commands;
using DS4MapperTest.Jsm.Document;
using DS4MapperTest.ViewModels.Jsm;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Search;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DS4MapperTest.Views.Jsm
{
    public partial class JsmEditorControl : UserControl
    {
        private static readonly JsmEditorViewStates editorStates = new JsmEditorViewStates();
        private static readonly Duration BannerFade = new Duration(TimeSpan.FromMilliseconds(220));

        private bool updatingText;
        private readonly JsmEditorColors colors;
        private readonly JsmEditorColorizer colorizer;
        private readonly JsmDiagnosticsRenderer diagnosticsRenderer;
        private readonly JsmStatusMargin statusMargin;
        private readonly ToolTip hoverToolTip = new ToolTip { MaxWidth = 460 };
        private readonly List<JsmEditorMarker> markers = new List<JsmEditorMarker>();
        private JsmTextMap textMap = new JsmTextMap(JsmDocument.Parse(string.Empty, JsmCommandTable.Default));
        private bool bannerShown;
        private int hoveredMarginLine;

        public JsmEditorControl()
        {
            InitializeComponent();
            SearchPanel.Install(textEditor);

            colors = new JsmEditorColors(this);
            colorizer = new JsmEditorColorizer(colors);
            textEditor.TextArea.TextView.LineTransformers.Add(colorizer);
            diagnosticsRenderer = new JsmDiagnosticsRenderer(textEditor.TextArea.TextView, colors);
            textEditor.TextArea.TextView.BackgroundRenderers.Add(diagnosticsRenderer);
            statusMargin = new JsmStatusMargin(textEditor.TextArea.TextView, colors);
            textEditor.TextArea.LeftMargins.Insert(0, statusMargin);
            statusMargin.MouseMove += StatusMargin_MouseMove;
            statusMargin.MouseLeave += (sender, args) => CloseHover();
            textEditor.TextArea.TextView.MouseHover += TextView_MouseHover;
            textEditor.TextArea.TextView.MouseHoverStopped += TextView_MouseHoverStopped;
            textEditor.TextArea.Caret.PositionChanged += Caret_PositionChanged;

            // Theme colours for the editor's own parts; resource references follow a theme switch.
            textEditor.Options.HighlightCurrentLine = true;
            textEditor.Options.EnableHyperlinks = false;
            textEditor.Options.EnableEmailHyperlinks = false;
            textEditor.TextArea.TextView.SetResourceReference(ICSharpCode.AvalonEdit.Rendering.TextView.CurrentLineBackgroundProperty, "JsmEditorCurrentLineBrush");
            textEditor.TextArea.TextView.CurrentLineBorder = new Pen(Brushes.Transparent, 0);
            textEditor.TextArea.SetResourceReference(ICSharpCode.AvalonEdit.Editing.TextArea.SelectionBrushProperty, "JsmEditorSelectionBrush");
            textEditor.TextArea.SelectionBorder = null;
            textEditor.TextArea.SelectionForeground = null;
            textEditor.TextArea.SelectionCornerRadius = 2;
            hoverToolTip.SetResourceReference(BackgroundProperty, "JsmccBg2Brush");
            hoverToolTip.SetResourceReference(BorderBrushProperty, "JsmccBorderStrongBrush");
            hoverToolTip.SetResourceReference(ForegroundProperty, "JsmccTextStrongBrush");
            ApplyThemeColours();

            DataContextChanged += JsmEditorControl_DataContextChanged;
            Loaded += (sender, args) =>
            {
                ThemeService.ThemeChanged -= ThemeService_ThemeChanged;
                ThemeService.ThemeChanged += ThemeService_ThemeChanged;
                ApplyThemeColours();
            };
            Unloaded += (sender, args) => ThemeService.ThemeChanged -= ThemeService_ThemeChanged;
        }

        // The colours are looked up as they are drawn; draw again once the new theme is in place.
        private void ThemeService_ThemeChanged(object sender, ThemeMode mode)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                ApplyThemeColours();
                textEditor.TextArea.TextView.Redraw();
                statusMargin.InvalidateVisual();
            }));
        }

        // The caret is not a dependency object, so its colour is set by hand.
        private void ApplyThemeColours()
        {
            textEditor.TextArea.Caret.CaretBrush = colors.Caret;
        }

        private void JsmEditorControl_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.OldValue is JsmEditorViewModel oldVm)
            {
                SaveEditorState(oldVm);
                oldVm.PropertyChanged -= ViewModel_PropertyChanged;
                oldVm.NavigationRequested -= ViewModel_NavigationRequested;
            }

            if (e.NewValue is JsmEditorViewModel newVm)
            {
                newVm.PropertyChanged += ViewModel_PropertyChanged;
                newVm.NavigationRequested += ViewModel_NavigationRequested;
                SetEditorText(newVm.DraftText);
                UpdateEditorAdornments(newVm);
                RestoreEditorState(newVm);
                UpdateBanner(newVm, animate: false);
            }
            else
            {
                SetEditorText(string.Empty);
                markers.Clear();
                diagnosticsRenderer.SetMarkers(markers);
                statusMargin.SetMarkers(markers);
                UpdateBanner(null, animate: false);
            }
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (sender is not JsmEditorViewModel vm) return;

            if (e.PropertyName == string.Empty || e.PropertyName == nameof(JsmEditorViewModel.DraftText))
            {
                UpdateEditorText(vm.DraftText);
            }

            if (e.PropertyName == string.Empty || e.PropertyName == nameof(JsmEditorViewModel.Analysis) ||
                e.PropertyName == nameof(JsmEditorViewModel.AllDiagnostics))
            {
                UpdateEditorAdornments(vm);
            }

            if (e.PropertyName == string.Empty || e.PropertyName == nameof(JsmEditorViewModel.Banner))
            {
                UpdateBanner(vm, animate: true);
            }
        }

        private void TextEditor_TextChanged(object sender, EventArgs e)
        {
            if (updatingText || DataContext is not JsmEditorViewModel vm) return;
            ReparseForColouring();
            vm.DraftText = textEditor.Text;
        }

        // Ctrl+Enter applies, F8 and Shift+F8 go to the next and previous error, Ctrl+0 resets the
        // text size. Ctrl+F (find), Ctrl+Z and Ctrl+Y stay with the editor.
        private void Control_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (DataContext is not JsmEditorViewModel vm) return;

            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
            {
                vm.ApplyCommand.Execute(null);
                e.Handled = true;
            }
            else if (e.Key == Key.F8 && (Keyboard.Modifiers == ModifierKeys.None || Keyboard.Modifiers == ModifierKeys.Shift))
            {
                ReportCaret(vm);
                if (Keyboard.Modifiers == ModifierKeys.Shift)
                {
                    vm.PreviousErrorCommand.Execute(null);
                }
                else
                {
                    vm.NextErrorCommand.Execute(null);
                }

                e.Handled = true;
            }
            else if ((e.Key == Key.D0 || e.Key == Key.NumPad0) && Keyboard.Modifiers == ModifierKeys.Control)
            {
                vm.ResetZoom();
                e.Handled = true;
            }
        }

        // Ctrl and the mouse wheel change the text size; the wheel alone scrolls.
        private void TextEditor_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control || DataContext is not JsmEditorViewModel vm) return;
            if (e.Delta > 0) vm.ZoomIn(); else vm.ZoomOut();
            e.Handled = true;
        }

        private void AutoApplyLabel_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            autoApplyToggle.IsChecked = autoApplyToggle.IsChecked != true;
            e.Handled = true;
        }

        private void ViewModel_NavigationRequested(object sender, JsmNavigationEventArgs e)
        {
            if (e.Line < 1 || e.Line > textMap.Document.Lines.Count) return;
            int offset = Math.Min(textMap.OffsetOf(e.Line, e.Column), textEditor.Document.TextLength);
            textEditor.TextArea.ClearSelection();
            textEditor.CaretOffset = offset;
            textEditor.ScrollTo(textEditor.TextArea.Caret.Line, textEditor.TextArea.Caret.Column);
            textEditor.TextArea.Focus();
        }

        private void Caret_PositionChanged(object sender, EventArgs e)
        {
            if (DataContext is JsmEditorViewModel vm)
            {
                ReportCaret(vm);
            }
        }

        // The caret as a JSM line and column (the editor's own line numbers differ after a lone '\r').
        private void ReportCaret(JsmEditorViewModel vm)
        {
            if (textMap.TextLength != textEditor.Document.TextLength) return;
            int offset = textEditor.CaretOffset;
            int index = textMap.LineIndexAt(offset);
            if (index < 0)
            {
                index = Math.Max(0, textMap.Document.Lines.Count - 1);
            }

            int start = textMap.OffsetOf(index + 1, 1);
            vm.SetCaret(index + 1, Math.Max(1, offset - start + 1));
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

        // The draft changed without typing (a sync with the app, Revert, Undo Apply, Import): only the
        // lines that differ are replaced, as one undo step, so the caret, the scroll position and the
        // editor's undo history stay.
        private void UpdateEditorText(string text)
        {
            text ??= string.Empty;
            string current = textEditor.Text;
            if (current == text) return;

            IReadOnlyList<JsmTextEdit> edits = JsmTextLines.Edits(current, text);
            updatingText = true;
            try
            {
                textEditor.Document.BeginUpdate();
                try
                {
                    foreach (JsmTextEdit edit in edits)
                    {
                        textEditor.Document.Replace(edit.Offset, edit.Length, edit.Text);
                    }
                }
                finally
                {
                    textEditor.Document.EndUpdate();
                }

                if (textEditor.Text != text)
                {
                    textEditor.Text = text;
                }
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

        // Only errors and warnings are marked; the analysis must describe the text on screen.
        private void UpdateEditorAdornments(JsmEditorViewModel vm)
        {
            markers.Clear();
            if (vm.IsAnalysisCurrent)
            {
                foreach (JsmDiagnosticRow row in vm.AllDiagnostics.Where(row => row.File == null && JsmEditorText.LevelOf(row) != JsmMarkLevel.None))
                {
                    markers.Add(new JsmEditorMarker(textMap, textEditor.Document, row));
                }
            }

            diagnosticsRenderer.SetMarkers(markers);
            statusMargin.SetMarkers(markers);
        }

        // ---- hover ----------------------------------------------------------------------------------

        private void TextView_MouseHover(object sender, MouseEventArgs e)
        {
            if (DataContext is not JsmEditorViewModel vm || textMap.TextLength != textEditor.Document.TextLength) return;

            TextViewPosition? position = textEditor.GetPositionFromPoint(e.GetPosition(textEditor));
            if (!position.HasValue) return;
            int offset = textEditor.Document.GetOffset(position.Value.Line, position.Value.Column);
            int index = textMap.LineIndexAt(offset);
            if (index < 0) return;

            int column = offset - textMap.OffsetOf(index + 1, 1) + 1;
            if (ShowHover(vm, index + 1, column, textEditor))
            {
                e.Handled = true;
            }
        }

        private void TextView_MouseHoverStopped(object sender, MouseEventArgs e)
        {
            CloseHover();
        }

        // The pointer over a dot in the gutter shows the same message as the line's text.
        private void StatusMargin_MouseMove(object sender, MouseEventArgs e)
        {
            if (DataContext is not JsmEditorViewModel vm || textMap.TextLength != textEditor.Document.TextLength) return;

            int editorLine = statusMargin.LineAt(e.GetPosition(statusMargin));
            if (editorLine == hoveredMarginLine && hoverToolTip.IsOpen) return;
            CloseHover();
            if (editorLine < 1 || !statusMargin.IsMarked(editorLine)) return;

            int index = textMap.LineIndexAt(textEditor.Document.GetLineByNumber(editorLine).Offset);
            if (index >= 0 && ShowHover(vm, index + 1, 1, statusMargin))
            {
                hoveredMarginLine = editorLine;
            }
        }

        private bool ShowHover(JsmEditorViewModel vm, int line, int column, UIElement target)
        {
            JsmHoverInfo info = vm.Hover(line, column);
            if (info == null || info.IsEmpty) return false;

            hoverToolTip.Content = BuildToolTip(info);
            hoverToolTip.PlacementTarget = target;
            hoverToolTip.Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse;
            hoverToolTip.IsOpen = true;
            return true;
        }

        private void CloseHover()
        {
            hoveredMarginLine = 0;
            hoverToolTip.IsOpen = false;
        }

        private FrameworkElement BuildToolTip(JsmHoverInfo info)
        {
            StackPanel panel = new StackPanel { MaxWidth = 440, Margin = new Thickness(2) };
            if (info.Title.Length > 0)
            {
                panel.Children.Add(Text(info.Title, 13, FontWeights.SemiBold, "JsmccTextStrongBrush", new Thickness(0, 0, 0, 4)));
            }

            foreach ((JsmMarkLevel level, string text) in info.Problems)
            {
                panel.Children.Add(Text(text, 12, FontWeights.Normal,
                    level == JsmMarkLevel.Error ? "JsmccDangerTextBrush" : "JsmccWarningTextBrush", new Thickness(0, 0, 0, 4)));
            }

            if (info.Description.Length > 0)
            {
                panel.Children.Add(Text(info.Description, 12, FontWeights.Normal, "JsmccTextMidBrush", new Thickness(0, 0, 0, 4)));
            }

            if (info.Syntax.Length > 0)
            {
                TextBlock syntax = Text(info.Syntax, 12, FontWeights.Normal, "JsmccTextStrongBrush", new Thickness(0, 0, 0, 2));
                syntax.FontFamily = new FontFamily("Consolas");
                panel.Children.Add(syntax);
            }

            if (info.Default.Length > 0)
            {
                panel.Children.Add(Text(info.Default, 12, FontWeights.Normal, "JsmccTextMutedBrush", new Thickness(0, 0, 0, 2)));
            }

            foreach (string note in info.Notes)
            {
                panel.Children.Add(Text(note, 12, FontWeights.Normal, "JsmccTextMidBrush", new Thickness(0, 4, 0, 0)));
            }

            if (info.Details.Length > 0)
            {
                panel.Children.Add(Text(info.Details, 10.5, FontWeights.Normal, "JsmccTextMutedBrush", new Thickness(0, 6, 0, 0)));
            }

            return panel;
        }

        private static TextBlock Text(string text, double size, FontWeight weight, string brushKey, Thickness margin)
        {
            TextBlock block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap, Margin = margin };
            block.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            return block;
        }

        // ---- banner ---------------------------------------------------------------------------------

        // Shows the view model's banner, fading in and out. The text is set here, not bound, so the
        // last message stays readable while it fades out.
        private void UpdateBanner(JsmEditorViewModel vm, bool animate)
        {
            bool visible = vm?.Banner.IsVisible == true;
            if (visible)
            {
                bannerText.Text = vm.Banner.Text;
            }

            if (visible == bannerShown)
            {
                return;
            }

            bannerShown = visible;
            bannerBorder.BeginAnimation(OpacityProperty, null);
            if (visible)
            {
                bannerBorder.Visibility = Visibility.Visible;
                if (animate)
                {
                    bannerBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, BannerFade));
                }
                else
                {
                    bannerBorder.Opacity = 1;
                }

                return;
            }

            if (!animate)
            {
                bannerBorder.Visibility = Visibility.Collapsed;
                return;
            }

            DoubleAnimation fade = new DoubleAnimation(1, 0, BannerFade);
            fade.Completed += (sender, args) =>
            {
                if (bannerShown) return;
                bannerBorder.Visibility = Visibility.Collapsed;
                bannerBorder.BeginAnimation(OpacityProperty, null);
                bannerBorder.Opacity = 1;
            };
            bannerBorder.BeginAnimation(OpacityProperty, fade);
        }

        private void Banner_MouseEnter(object sender, MouseEventArgs e)
        {
            if (DataContext is JsmEditorViewModel vm) vm.IsBannerHovered = true;
        }

        private void Banner_MouseLeave(object sender, MouseEventArgs e)
        {
            if (DataContext is JsmEditorViewModel vm) vm.IsBannerHovered = false;
        }

        // ---- caret and scroll memory -----------------------------------------------------------------

        private void SaveEditorState(JsmEditorViewModel vm)
        {
            editorStates.Remember(vm.ViewStateKey,
                new JsmEditorViewState(textEditor.CaretOffset, textEditor.VerticalOffset, textEditor.HorizontalOffset));
        }

        private void RestoreEditorState(JsmEditorViewModel vm)
        {
            if (!editorStates.TryRecall(vm.ViewStateKey, out JsmEditorViewState state)) return;
            textEditor.CaretOffset = Math.Max(0, Math.Min(state.CaretOffset, textEditor.Document.TextLength));
            textEditor.ScrollToVerticalOffset(state.VerticalOffset);
            textEditor.ScrollToHorizontalOffset(state.HorizontalOffset);
        }
    }
}

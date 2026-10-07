using DS4MapperTest.ViewModels.Jsm;
using ICSharpCode.AvalonEdit.Search;
using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Input;

namespace DS4MapperTest.Views.Jsm
{
    public partial class JsmEditorControl : UserControl
    {
        private bool updatingText;

        public JsmEditorControl()
        {
            InitializeComponent();
            SearchPanel.Install(textEditor);
            DataContextChanged += JsmEditorControl_DataContextChanged;
        }

        private void JsmEditorControl_DataContextChanged(object sender, System.Windows.DependencyPropertyChangedEventArgs e)
        {
            if (e.OldValue is JsmEditorViewModel oldVm)
            {
                oldVm.PropertyChanged -= ViewModel_PropertyChanged;
            }

            if (e.NewValue is JsmEditorViewModel newVm)
            {
                newVm.PropertyChanged += ViewModel_PropertyChanged;
                SetEditorText(newVm.DraftText);
            }
            else
            {
                SetEditorText(string.Empty);
            }
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(JsmEditorViewModel.DraftText) && sender is JsmEditorViewModel vm)
            {
                SetEditorText(vm.DraftText);
            }
        }

        private void TextEditor_TextChanged(object sender, System.EventArgs e)
        {
            if (updatingText || DataContext is not JsmEditorViewModel vm) return;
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
        }
    }
}

using DS4MapperTest.ViewModels.Jsm;
using System;
using System.Windows;
using System.Windows.Media;

namespace DS4MapperTest.Views.Jsm
{
    // The JSM Editor's brushes, looked up in the theme dictionaries (JsmccThemeLight.xaml and
    // JsmccThemeDark.xaml) as they are drawn, so a theme switch only needs a redraw. The colours are
    // defined there and nowhere else; the fallbacks only cover a missing dictionary.
    internal sealed class JsmEditorColors
    {
        private readonly FrameworkElement owner;

        public JsmEditorColors(FrameworkElement owner)
        {
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
        }

        public Brush Text => Brush("JsmEditorTextBrush", Brushes.Black);
        public Brush Setting => Brush("JsmEditorSettingBrush", Text);
        public Brush Button => Brush("JsmEditorButtonBrush", Text);
        public Brush Value => Brush("JsmEditorValueBrush", Text);
        public Brush Comment => Brush("JsmEditorCommentBrush", Brushes.Gray);
        public Brush Operator => Brush("JsmEditorOperatorBrush", Brushes.Gray);
        public Brush Error => Brush("JsmEditorErrorBrush", Brushes.Firebrick);
        public Brush WarningDot => Brush("JsmEditorWarningDotBrush", Brushes.DarkGoldenrod);
        public Brush Caret => Brush("JsmEditorCaretBrush", Text);

        public Brush Mark(JsmMarkLevel level)
        {
            return level == JsmMarkLevel.Error ? Error : WarningDot;
        }

        private Brush Brush(string key, Brush fallback)
        {
            return owner.TryFindResource(key) as Brush ?? fallback;
        }
    }
}

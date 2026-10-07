using DS4MapperTest.Jsm.Document;
using System;
using System.Windows;
using System.Windows.Media;

namespace DS4MapperTest.Views.Jsm
{
    internal sealed class JsmEditorColors
    {
        private readonly FrameworkElement owner;

        public JsmEditorColors(FrameworkElement owner)
        {
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
        }

        public Brush Text => Brush("JsmccTextStrongBrush", Brushes.Black);
        public Brush Muted => Brush("JsmccTextMutedBrush", Brushes.Gray);
        public Brush Accent => Brush("JsmccAccentBrush", Brushes.SteelBlue);
        public Brush Warning => Brush("JsmccWarningTextBrush", Brushes.DarkOrange);
        public Brush Danger => Brush("JsmccDangerTextBrush", Brushes.Firebrick);
        public Brush Success => Brush("JsmccSuccessTextBrush", Brushes.SeaGreen);
        public Brush Background => Brush("JsmccBgInputBrush", Brushes.White);
        public Brush CurrentLine => Brush("JsmccBgButtonHoverBrush", Brushes.LightSteelBlue);

        // What the colouriser paints with.
        public Brush Comment => Brush("JsmEditorCommentBrush", Muted);
        public Brush Chord => Brush("JsmEditorChordBrush", Accent);
        public Brush Operator => Brush("JsmEditorOperatorBrush", Muted);
        public Brush Value => Brush("JsmEditorValueBrush", Text);
        public Brush Reset => Brush("JsmEditorResetBrush", Warning);
        public Brush Command => Brush("JsmEditorCommandBrush", Accent);
        public Brush ErrorCommand => Brush("JsmEditorErrorBrush", Danger);
        public Brush PendingCommand => Brush("JsmEditorPendingBrush", Warning);
        public Brush InactiveCommand => Brush("JsmEditorInactiveBrush", Muted);

        public Brush Severity(JsmSeverity severity)
        {
            return severity == JsmSeverity.Error ? Danger :
                severity == JsmSeverity.Warning ? Warning :
                Accent;
        }

        private Brush Brush(string key, Brush fallback)
        {
            return owner.TryFindResource(key) as Brush ?? fallback;
        }
    }
}

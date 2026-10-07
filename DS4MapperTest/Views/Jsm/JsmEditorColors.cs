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

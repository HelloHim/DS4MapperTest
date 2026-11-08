using System;
using System.Runtime.InteropServices;

namespace DS4MapperTest.MapperUtil
{
    // Where the primary monitor sits on the virtual desktop. The mapper's absolute mouse output is a fraction
    // of the whole virtual desktop (SendInput with MOUSEEVENTF_VIRTUALDESK), while JoyShockMapper's
    // setMouseNorm sends a fraction of the primary monitor (MOUSEEVENTF_ABSOLUTE alone). With one monitor the
    // two are the same; with several, this converts so JoyShockMapper's coordinates land on the primary monitor.
    public static class DesktopGeometry
    {
        public readonly struct Layout
        {
            public Layout(int virtualLeft, int virtualTop, int virtualWidth, int virtualHeight, int primaryWidth, int primaryHeight)
            {
                VirtualLeft = virtualLeft;
                VirtualTop = virtualTop;
                VirtualWidth = virtualWidth;
                VirtualHeight = virtualHeight;
                PrimaryWidth = primaryWidth;
                PrimaryHeight = primaryHeight;
            }

            // The virtual desktop's bounds; the primary monitor's top left corner is (0, 0) on it.
            public int VirtualLeft { get; }
            public int VirtualTop { get; }
            public int VirtualWidth { get; }
            public int VirtualHeight { get; }
            public int PrimaryWidth { get; }
            public int PrimaryHeight { get; }

            public bool Valid => VirtualWidth > 0 && VirtualHeight > 0 && PrimaryWidth > 0 && PrimaryHeight > 0;
        }

        private const int SM_CXSCREEN = 0;
        private const int SM_CYSCREEN = 1;
        private const int SM_XVIRTUALSCREEN = 76;
        private const int SM_YVIRTUALSCREEN = 77;
        private const int SM_CXVIRTUALSCREEN = 78;
        private const int SM_CYVIRTUALSCREEN = 79;

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        // Reads the layout; tests replace it with a fixed one.
        public static Func<Layout> Source { get; set; } = ReadSystem;

        public static Layout ReadSystem()
        {
            try
            {
                return new Layout(GetSystemMetrics(SM_XVIRTUALSCREEN), GetSystemMetrics(SM_YVIRTUALSCREEN),
                    GetSystemMetrics(SM_CXVIRTUALSCREEN), GetSystemMetrics(SM_CYVIRTUALSCREEN),
                    GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN));
            }
            catch (Exception exception) when (exception is DllNotFoundException || exception is EntryPointNotFoundException)
            {
                return default;
            }
        }

        // A position as fractions of the primary monitor (clamped to it, as Windows clamps an absolute move
        // there) to fractions of the virtual desktop.
        public static (double X, double Y) PrimaryToVirtualDesktop(double x, double y)
        {
            x = double.IsNaN(x) ? 0.5 : Math.Clamp(x, 0.0, 1.0);
            y = double.IsNaN(y) ? 0.5 : Math.Clamp(y, 0.0, 1.0);
            Layout layout = Source();
            if (!layout.Valid) return (x, y);
            return ((x * layout.PrimaryWidth - layout.VirtualLeft) / layout.VirtualWidth,
                (y * layout.PrimaryHeight - layout.VirtualTop) / layout.VirtualHeight);
        }
    }
}

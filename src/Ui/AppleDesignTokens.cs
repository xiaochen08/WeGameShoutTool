using System;

namespace WeGameShoutTool.Ui
{
    internal enum AppleThemeMode
    {
        Light,
        Dark
    }

    internal static class AppleDesignTokens
    {
        public static AppleThemeMode CurrentMode { get; private set; }

        public static event EventHandler ThemeChanged;

        public static void ApplyTheme(AppleThemeMode mode, bool raiseEvent = true)
        {
            CurrentMode = mode;
            if (raiseEvent && ThemeChanged != null)
            {
                ThemeChanged(null, EventArgs.Empty);
            }
        }
    }
}

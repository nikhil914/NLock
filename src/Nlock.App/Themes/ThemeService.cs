using System.Windows;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Nlock.App.Themes;

public static class ThemeService
{
    public static void Apply(string theme)
    {
        var backdrop = WindowBackdropType.Mica;
        if (string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase))
        {
            ApplicationThemeManager.Apply(ApplicationTheme.Light, backdrop);
            return;
        }

        if (string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase))
        {
            ApplicationThemeManager.Apply(ApplicationTheme.Dark, backdrop);
            return;
        }

        ApplicationThemeManager.ApplySystemTheme();
        if (Application.Current.MainWindow is FluentWindow window)
        {
            window.WindowBackdropType = backdrop;
        }
    }
}

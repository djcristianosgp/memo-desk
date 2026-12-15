using System.Windows;
using MemoDesk.Core.Enums;
using Microsoft.Win32;
using WpfApplication = System.Windows.Application;

namespace MemoDesk.App.Services;

public sealed class ThemeService
{
    public ThemePreference CurrentPreference { get; private set; } = ThemePreference.Light;
    public bool IsDarkActive { get; private set; }

    public event EventHandler<bool>? ThemeChanged;

    public void ApplyTheme(ThemePreference preference)
    {
        CurrentPreference = preference;
        var useDark = preference switch
        {
            ThemePreference.Dark => true,
            ThemePreference.Light => false,
            ThemePreference.System => IsWindowsDarkMode(),
            _ => false
        };

        IsDarkActive = useDark;
        var themeUri = new Uri(
            useDark ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml",
            UriKind.Relative);

        var dicts = WpfApplication.Current.Resources.MergedDictionaries;
        var existingTheme = dicts.FirstOrDefault(d =>
            d.Source?.OriginalString.EndsWith("Theme.xaml", StringComparison.OrdinalIgnoreCase) == true);

        var newDict = new ResourceDictionary { Source = themeUri };
        if (existingTheme is not null)
        {
            var idx = dicts.IndexOf(existingTheme);
            dicts[idx] = newDict;
        }
        else
        {
            dicts.Insert(0, newDict);
        }

        ThemeChanged?.Invoke(this, useDark);
    }

    private static bool IsWindowsDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            return val is int i && i == 0;
        }
        catch
        {
            return false;
        }
    }
}

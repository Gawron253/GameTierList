using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace GameTierList.Desktop;

// Same preference / Windows override model as AnimeTierlist's ThemeManager.
// Window-scoped tokens also support detached offscreen WPF visual trees.
public partial class MainWindow
{
    internal enum Palette { Dark, Light, System }
    private Palette preference;
    private static readonly Dictionary<string, string> Light = new()
    {
        ["CanvasBrush"] = "#F3F5F9", ["PanelBrush"] = "#FFFFFF", ["Raised"] = "#E8EDF5",
        ["Input"] = "#FFFFFF", ["Line"] = "#CFD6E4", ["Outline"] = "#7889A4",
        ["Ink"] = "#152136", ["Secondary"] = "#425575", ["Accent"] = "#214EA7",
        ["AccentSurface"] = "#DCE8FF", ["SuccessSurface"] = "#E2F8EA", ["SuccessText"] = "#136539",
        ["WarningSurface"] = "#FFF0CE", ["WarningText"] = "#784900", ["Alternate"] = "#F5F7FC",
        ["SelectionLine"] = "#214EA7", ["PrimaryFill"] = "#234FAB", ["OnAccent"] = "#FFFFFF"
    };

    private void MonitorTheme(object sender, RoutedEventArgs e)
    {
        Loaded -= MonitorTheme;
        SystemParameters.StaticPropertyChanged += ParametersChanged;
        SystemEvents.UserPreferenceChanged += PreferenceChanged;
        Closed += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged -= ParametersChanged;
            SystemEvents.UserPreferenceChanged -= PreferenceChanged;
        };
        RefreshPalette();
    }

    private void ParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast)) _ = Dispatcher.InvokeAsync(RefreshPalette);
    }

    private void PreferenceChanged(object sender, UserPreferenceChangedEventArgs e) =>
        _ = Dispatcher.InvokeAsync(RefreshPalette);

    private void CycleTheme(object sender, RoutedEventArgs e)
    {
        preference = preference switch { Palette.Dark => Palette.Light, Palette.Light => Palette.System, _ => Palette.Dark };
        RefreshPalette();
    }

    private void RefreshPalette()
    {
        bool light = false;
        if (preference == Palette.System)
        {
            try
            {
                light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 0) is 1;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }
        ApplyPalette(preference, light, SystemParameters.HighContrast);
    }

    internal void ApplyPalette(Palette mode, bool systemLight, bool highContrast)
    {
        preference = mode;
        foreach (var (key, hex) in Light)
        {
            if (highContrast)
            {
                Resources[key] = key switch
                {
                    "Ink" or "Secondary" or "SuccessText" or "WarningText" or "Line" or "Outline" or "Accent" => SystemColors.WindowTextBrush,
                    "OnAccent" => SystemColors.WindowBrush,
                    "PrimaryFill" => SystemColors.WindowTextBrush,
                    "AccentSurface" => SystemColors.ControlBrush,
                    "SelectionLine" => SystemColors.HighlightBrush,
                    _ => SystemColors.WindowBrush
                };
            }
            else if (mode == Palette.Light || (mode == Palette.System && systemLight))
                Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            else Resources.Remove(key);
        }
        PickerTheme.Content = SidebarTheme.Content = highContrast ? "High contrast" : $"Theme · {mode}";
        SetSort(sortedColumn, descending);
        ProjectChanged();
    }
}

using System.Windows;
using System.Windows.Media;

namespace Notch.App;

public static class TaskbarTheme
{
    public static void Apply()
    {
        void Set(string key, string hex, Color accessible)
        {
            var brush = new SolidColorBrush(SystemParameters.HighContrast ? accessible : (Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze(); Application.Current.Resources[key] = brush;
        }
        Set("Shell", "#080808", SystemColors.WindowColor);
        Set("Surface", "#181818", SystemColors.ControlColor);
        Set("Hover", "#262626", SystemColors.HighlightColor);
        Set("Pressed", "#303030", SystemColors.HighlightColor);
        Set("Selected", "#2D2D2D", SystemColors.HighlightColor);
        Set("Text", "#F3F3F3", SystemColors.WindowTextColor);
        Set("Muted", "#B0B0B0", SystemColors.WindowTextColor);
        Set("Line", "#20FFFFFF", SystemColors.WindowTextColor);
        Set("Accent", "#D0D0D0", SystemColors.WindowTextColor);
        Set("ControlBorder", "#666666", SystemColors.WindowTextColor);
    }
}

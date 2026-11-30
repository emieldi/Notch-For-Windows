using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Notch.Infrastructure.Windows;
namespace Notch.App;
public sealed class NotificationWindow : Window
{
    private readonly DispatcherTimer expiry = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly TextBlock label;
    public event Action? OpenRequested;
    public NotificationWindow(string text, string? monitor)
    {
        Width = 300; Height = 72; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true; AllowsTransparency = true; Background = Brushes.Transparent; Title = "Notch notification";
        label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 11, MaxHeight = 50, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = text };
        var surface = new Border { CornerRadius = new CornerRadius(11), Background = (Brush)Application.Current.FindResource("Shell"), BorderBrush = (Brush)Application.Current.FindResource("Line"), BorderThickness = new Thickness(1), Padding = new Thickness(13, 9, 13, 9), Child = label };
        Content = surface;
        surface.SetResourceReference(Border.BackgroundProperty,"Shell");
        surface.SetResourceReference(Border.BorderBrushProperty,"Line");
        SourceInitialized += (_, _) => { var handle = new WindowInteropHelper(this).Handle; NativeWindow.SetNoActivate(handle, true); NativeWindow.Place(handle, monitor, Width, Height, 37); };
        MouseLeftButtonUp += (_, _) => { OpenRequested?.Invoke(); Close(); };
        expiry.Tick += (_, _) => Close();
        Loaded += (_, _) => { Motion.Reveal(surface); expiry.Start(); };
        Closed += (_, _) => expiry.Stop();
    }
}

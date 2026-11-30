using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace Notch.App;
public sealed class TabVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value?.ToString() == parameter?.ToString() ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
public sealed class InverseVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
public sealed class EmptyVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is int count && count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
public static class Field
{
    public static readonly DependencyProperty HintProperty = DependencyProperty.RegisterAttached("Hint", typeof(string), typeof(Field), new PropertyMetadata(""));
    public static void SetHint(DependencyObject obj, string value) => obj.SetValue(HintProperty, value);
    public static string GetHint(DependencyObject obj) => (string)obj.GetValue(HintProperty);
}
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(nameof(Values), typeof(IEnumerable), typeof(Sparkline), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(nameof(Maximum), typeof(double), typeof(Sparkline), new FrameworkPropertyMetadata(100d, FrameworkPropertyMetadataOptions.AffectsRender));
    public IEnumerable? Values { get => (IEnumerable?)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc); var values = Values?.Cast<double?>().ToArray() ?? [];
        var max = Maximum > 0 ? Maximum : Math.Max(1, values.Where(x => x.HasValue).Select(x => x!.Value).DefaultIfEmpty(1).Max());
        var pen = new Pen((Brush)FindResource("Accent"), 1.3); Point? last = null;
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] is not { } value) { last = null; continue; }
            var point = new Point(i * ActualWidth / Math.Max(59, values.Length - 1), ActualHeight * (1 - Math.Clamp(value / max, 0, 1)));
            if (last is { } prior) dc.DrawLine(pen, prior, point); last = point;
        }
    }
}

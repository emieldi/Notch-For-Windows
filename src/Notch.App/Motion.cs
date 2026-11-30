using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Notch.Core;

namespace Notch.App;

// Short, interruptible feedback; no timers or perpetual animation clocks while idle.
public static class Motion
{
    internal static bool? DiagnosticOverride { get; set; }
    public static MotionMode Mode { get; set; }
    public static bool Allowed => DiagnosticOverride ?? (!SystemParameters.HighContrast && (Mode switch { MotionMode.On=>true, MotionMode.Reduced=>false, _=>SystemParameters.ClientAreaAnimation }));
    public static readonly DependencyProperty InteractiveProperty = DependencyProperty.RegisterAttached("Interactive", typeof(bool), typeof(Motion), new PropertyMetadata(false, Changed));
    public static bool GetInteractive(DependencyObject obj) => (bool)obj.GetValue(InteractiveProperty);
    public static void SetInteractive(DependencyObject obj, bool value) => obj.SetValue(InteractiveProperty, value);
    private static void Changed(DependencyObject obj, DependencyPropertyChangedEventArgs args)
    {
        if (obj is not FrameworkElement element) return;
        if ((bool)args.NewValue)
        {
            element.RenderTransformOrigin = new(.5,.5);
            element.RenderTransform = new ScaleTransform(1,1);
            element.MouseEnter += Enter; element.MouseLeave += Leave;
            element.PreviewMouseLeftButtonDown += Press; element.PreviewMouseLeftButtonUp += Release;
            element.PreviewKeyDown += KeyDown; element.PreviewKeyUp += KeyUp;
            element.LostMouseCapture += Release; element.Unloaded += Unloaded;
        }
        else
        {
            element.MouseEnter -= Enter; element.MouseLeave -= Leave;
            element.PreviewMouseLeftButtonDown -= Press; element.PreviewMouseLeftButtonUp -= Release;
            element.PreviewKeyDown -= KeyDown; element.PreviewKeyUp -= KeyUp;
            element.LostMouseCapture -= Release; element.Unloaded -= Unloaded;
            Scale(element,1);
        }
    }
    private static void Enter(object sender, MouseEventArgs e) => Scale((FrameworkElement)sender,1);
    private static void Leave(object sender, MouseEventArgs e) => Scale((FrameworkElement)sender,1);
    private static void Press(object sender, MouseButtonEventArgs e) => Scale((FrameworkElement)sender,.985);
    private static void Release(object sender, MouseEventArgs e) => Scale((FrameworkElement)sender,1);
    private static void KeyDown(object sender, KeyEventArgs e) { if(e.Key is Key.Space or Key.Enter) Scale((FrameworkElement)sender,.985); }
    private static void KeyUp(object sender, KeyEventArgs e) { if(e.Key is Key.Space or Key.Enter) Scale((FrameworkElement)sender,1); }
    private static void Unloaded(object sender, RoutedEventArgs e) => Scale((FrameworkElement)sender,1,false);
    private static void Scale(FrameworkElement element,double target,bool animate=true)
    {
        if(element.RenderTransform is not ScaleTransform scale) return;
        if(!Allowed || !animate) { scale.BeginAnimation(ScaleTransform.ScaleXProperty,null); scale.BeginAnimation(ScaleTransform.ScaleYProperty,null); scale.ScaleX=scale.ScaleY=1; return; }
        var animation=new DoubleAnimation(target,TimeSpan.FromMilliseconds(target<1?60:95)) { EasingFunction=new CubicEase { EasingMode=EasingMode.EaseOut } };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,animation); scale.BeginAnimation(ScaleTransform.ScaleYProperty,animation);
    }
    public static void Reveal(FrameworkElement element)
    {
        var from=element.HasAnimatedProperties ? element.Opacity : .88;
        element.BeginAnimation(UIElement.OpacityProperty,null);
        element.Opacity=1;
        if(!Allowed || !element.IsVisible) return;
        element.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(from,1,TimeSpan.FromMilliseconds(120)) { FillBehavior=FillBehavior.Stop });
    }
}

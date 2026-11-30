using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Notch.Core;

namespace Notch.App;

public sealed class NotchBorder : Border
{
    public static readonly DependencyProperty BottomRadiusProperty = DependencyProperty.Register(
        nameof(BottomRadius), typeof(double), typeof(NotchBorder), new FrameworkPropertyMetadata(18d, Changed));
    public double BottomRadius { get => (double)GetValue(BottomRadiusProperty); set => SetValue(BottomRadiusProperty, value); }
    private double? profileWidth, profileHeight;
    private (double Width, double Height, double Radius, double Offset, Vector ChildOffset)? renderedProfile;
    public Geometry Profile { get; private set; } = Geometry.Empty;

    public void SetProfile(double width, double height, double radius)
    {
        profileWidth = width; profileHeight = height;
        // Set the radius and profile together so an animation frame needs just one geometry.
        if (BottomRadius != radius) BottomRadius = radius;
        else UpdateProfile();
    }
    private static void Changed(DependencyObject obj, DependencyPropertyChangedEventArgs e) => ((NotchBorder)obj).UpdateProfile();
    protected override void OnRenderSizeChanged(SizeChangedInfo info) { base.OnRenderSizeChanged(info); UpdateProfile(); }
    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var size = base.ArrangeOverride(arrangeSize);
        UpdateProfile();
        return size;
    }
    protected override void OnRender(DrawingContext context)
    {
        // Draw the antialiased silhouette directly. Masking the entire control tree
        // allocated an offscreen surface and repainted every child on every frame.
        context.DrawGeometry(Background, null, Profile);
    }
    private void UpdateProfile()
    {
        var w = Math.Min(profileWidth ?? ActualWidth, ActualWidth);
        var h = Math.Min(profileHeight ?? ActualHeight, ActualHeight);
        var offset = (ActualWidth - w) / 2;
        var childOffset = Child is null ? default : VisualTreeHelper.GetOffset(Child);
        var stamp = (w, h, BottomRadius, offset, childOffset);
        if (renderedProfile == stamp) return;
        renderedProfile = stamp;
        if (w <= 0 || h <= 0)
        {
            Profile = Geometry.Empty;
            if (Child is not null) Child.Clip = Geometry.Empty;
            InvalidateVisual();
            return;
        }
        var (f, r) = NotchProfile.Corners(w, h, 8, BottomRadius);
        Point At(double x, double y) => new(offset + x, y);
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(At(0, 0), true, true);
            context.LineTo(At(w, 0), true, false);
            context.ArcTo(At(w - f, f), new Size(f, f), 0, false, SweepDirection.Counterclockwise, true, true);
            context.LineTo(At(w - f, h - r), true, false);
            context.ArcTo(At(w - f - r, h), new Size(r, r), 0, false, SweepDirection.Clockwise, true, true);
            context.LineTo(At(f + r, h), true, false);
            context.ArcTo(At(f, h - r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, true);
            context.LineTo(At(f, f), true, false);
            context.ArcTo(At(0, 0), new Size(f, f), 0, false, SweepDirection.Counterclockwise, true, true);
        }
        geometry.Freeze(); Profile = geometry;
        // Only clip the content viewport; leave the background's fractional edge
        // coverage intact. The viewport itself has no layout or render transform.
        if (Child is not null)
        {
            var clip = new GeometryGroup { Transform = new TranslateTransform(-childOffset.X, -childOffset.Y) };
            clip.Children.Add(geometry);
            clip.Freeze();
            Child.Clip = clip;
        }
        InvalidateVisual();
    }
    protected override HitTestResult? HitTestCore(PointHitTestParameters parameters)
        => Profile.FillContains(parameters.HitPoint) ? base.HitTestCore(parameters) : null;
}

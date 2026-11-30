namespace Notch.Core;

public readonly record struct ViewportFit(double Width, double Height, double Scale)
{
    public static ViewportFit Within(double width, double height, double availableWidth, double availableHeight)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        var scale = Math.Min(1, Math.Min(Math.Max(1, availableWidth) / width, Math.Max(1, availableHeight) / height));
        return new(width * scale, height * scale, scale);
    }
}

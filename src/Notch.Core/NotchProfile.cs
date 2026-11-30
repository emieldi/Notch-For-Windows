namespace Notch.Core;

public readonly record struct ProfilePoint(double X, double Y);
public static class NotchProfile
{
    public static (double Shoulder, double Radius) Corners(double width, double height, double shoulder, double radius)
    {
        var f = Math.Clamp(shoulder, 0, Math.Min(width / 4, height / 2));
        return (f, Math.Clamp(radius, 0, Math.Min((width - 2 * f) / 2, Math.Max(0, height - f))));
    }
    public static ProfilePoint[] Outline(double width, double height, double shoulder = 8, double radius = 18, int segments = 16)
    {
        if (width <= 0 || height <= 0) return [];
        var (f, r) = Corners(width, height, shoulder, radius);
        var points = new List<ProfilePoint> {new(0,0),new(width,0)};
        void Arc(double cx,double cy,double size,double start,double end)
        {
            for(var i=1;i<=Math.Max(2,segments);i++)
            {
                var angle=(start+(end-start)*i/Math.Max(2,segments))*Math.PI/180;
                points.Add(new(cx+size*Math.Cos(angle),cy+size*Math.Sin(angle)));
            }
        }
        // Concave shoulders join the screen edge; the lower corners remain convex.
        Arc(width,f,f,-90,-180);
        points.Add(new(width-f,height-r)); Arc(width-f-r,height-r,r,0,90);
        points.Add(new(f+r,height)); Arc(f+r,height-r,r,90,180);
        points.Add(new(f,f)); Arc(0,f,f,0,-90);
        return points.ToArray();
    }
}

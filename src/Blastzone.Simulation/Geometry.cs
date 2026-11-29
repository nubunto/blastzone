using Blastzone.Simulation.Numerics;

namespace Blastzone.Simulation;

/// <summary>Fixed-point shape tests for Hitboxes and Hurtboxes (ADR 0004, ADR 0008).</summary>
public static class Geometry
{
    /// <summary>Two capsules (circles when their ends match) overlap or touch.</summary>
    public static bool Overlaps(Capsule a, Capsule b)
    {
        var reach = a.Radius + b.Radius;
        return SegmentDistanceSquared(a.X1, a.Y1, a.X2, a.Y2, b.X1, b.Y1, b.X2, b.Y2) <= reach * reach;
    }

    /// <summary>Squared distance between segments p1-q1 and p2-q2 (closest points, after Ericson's Real-Time Collision Detection).</summary>
    public static Fixed SegmentDistanceSquared(Fixed p1x, Fixed p1y, Fixed q1x, Fixed q1y, Fixed p2x, Fixed p2y, Fixed q2x, Fixed q2y)
    {
        var d1x = q1x - p1x; var d1y = q1y - p1y;
        var d2x = q2x - p2x; var d2y = q2y - p2y;
        var rx = p1x - p2x; var ry = p1y - p2y;
        var a = d1x * d1x + d1y * d1y;
        var e = d2x * d2x + d2y * d2y;
        var f = d2x * rx + d2y * ry;
        Fixed s, t;
        if (a == Fixed.Zero && e == Fixed.Zero)
        {
            s = Fixed.Zero;
            t = Fixed.Zero;
        }
        else if (a == Fixed.Zero)
        {
            s = Fixed.Zero;
            t = Clamp01(f / e);
        }
        else
        {
            var c = d1x * rx + d1y * ry;
            if (e == Fixed.Zero)
            {
                t = Fixed.Zero;
                s = Clamp01(-c / a);
            }
            else
            {
                var b = d1x * d2x + d1y * d2y;
                var denominator = a * e - b * b;
                s = denominator != Fixed.Zero ? Clamp01((b * f - c * e) / denominator) : Fixed.Zero;
                t = (b * s + f) / e;
                if (t < Fixed.Zero)
                {
                    t = Fixed.Zero;
                    s = Clamp01(-c / a);
                }
                else if (t > Fixed.One)
                {
                    t = Fixed.One;
                    s = Clamp01((b - c) / a);
                }
            }
        }
        var dx = p1x + d1x * s - (p2x + d2x * t);
        var dy = p1y + d1y * s - (p2y + d2y * t);
        return dx * dx + dy * dy;
    }

    static Fixed Clamp01(Fixed v) => v < Fixed.Zero ? Fixed.Zero : v > Fixed.One ? Fixed.One : v;
}

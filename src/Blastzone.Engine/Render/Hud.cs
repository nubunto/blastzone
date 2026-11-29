using Brutal.Numerics;

namespace Blastzone.Engine.Render;

/// <summary>
/// Damage % and Stocks drawn with the same shapes as the Match (no text rendering or ImGui yet): numbers are
/// seven-segment digits, Stocks are pips. Positions are in Stage units, under the fixed camera.
/// </summary>
public static class Hud
{
    // Segments a-g: top, top-right, bottom-right, bottom, bottom-left, top-left, middle.
    static readonly byte[] DigitSegments = [0b0111111, 0b0000110, 0b1011011, 0b1001111, 0b1100110, 0b1101101, 0b1111101, 0b0000111, 0b1111111, 0b1101111];

    /// <summary>How many segments a digit lights.</summary>
    public static int SegmentCount(int digit) => System.Numerics.BitOperations.PopCount(DigitSegments[digit]);

    /// <summary>Adds a whole number, right-aligned so its last digit ends at <paramref name="right"/>; returns its left edge.</summary>
    public static float Number(List<Shape> shapes, int value, float right, float bottom, float height, float4 color)
    {
        var width = height * 0.55f;
        var gap = height * 0.2f;
        var x = right - width;
        do
        {
            Digit(shapes, value % 10, x, bottom, width, height, color);
            value /= 10;
            x -= width + gap;
        } while (value > 0);
        return x + width + gap;
    }

    public static void Digit(List<Shape> shapes, int digit, float left, float bottom, float width, float height, float4 color)
    {
        var t = height * 0.14f; // stroke
        var mid = bottom + height / 2;
        var top = bottom + height;
        var right = left + width;
        var bits = DigitSegments[digit];
        void Segment(int bit, float x1, float y1, float x2, float y2)
        {
            if ((bits & (1 << bit)) != 0)
                shapes.Add(Shape.Rect(x1, y1, x2, y2, color));
        }
        Segment(0, left, top - t, right, top);
        Segment(1, right - t, mid, right, top);
        Segment(2, right - t, bottom, right, mid);
        Segment(3, left, bottom, right, bottom + t);
        Segment(4, left, bottom, left + t, mid);
        Segment(5, left, mid, left + t, top);
        Segment(6, left, mid - t / 2, right, mid + t / 2);
    }

    /// <summary>A percent sign: two dots and a slash.</summary>
    public static void Percent(List<Shape> shapes, float left, float bottom, float height, float4 color)
    {
        var w = height * 0.6f;
        var r = height * 0.12f;
        // Slash from bottom-left to top-right, a dot top-left and a dot bottom-right.
        shapes.Add(Shape.Capsule(left, bottom, left + w, bottom + height, r * 0.6f, color));
        shapes.Add(Shape.Capsule(left + r, bottom + height - r, left + r, bottom + height - r, r, color));
        shapes.Add(Shape.Capsule(left + w - r, bottom + r, left + w - r, bottom + r, r, color));
    }

    /// <summary>One pip per Stock left, from <paramref name="left"/> rightward.</summary>
    public static void Stocks(List<Shape> shapes, int stocks, float left, float y, float radius, float4 color)
    {
        for (var i = 0; i < stocks; i++)
        {
            var x = left + radius + i * radius * 2.8f;
            shapes.Add(Shape.Capsule(x, y, x, y, radius, color));
        }
    }
}

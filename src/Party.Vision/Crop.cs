using System.Numerics;

namespace Party.Vision;

/// <summary>Square model input in camera pixels. Down points from the knuckles towards the wrist.</summary>
internal readonly record struct Crop(Vector2 Center, Vector2 Down, float Size)
{
    public Vector2 Right => new(Down.Y, -Down.X);

    public Vector2 Map(Vector2 uv) => Center + Rotate(uv - new Vector2(0.5f)) * Size;
    public Vector2 Rotate(Vector2 v) => Right * v.X + Down * v.Y;

    public static Crop Track(ReadOnlySpan<Vector2> points)
    {
        var knuckles = (points[5] + 2 * points[9] + points[13]) * 0.25f;
        var down = Vector2.Normalize(points[0] - knuckles);
        var right = new Vector2(down.Y, -down.X);
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        // Exclude fingertips so a change from fist to palm does not scale the crop abruptly.
        ReadOnlySpan<int> palmIndices = [0, 1, 2, 3, 5, 6, 9, 10, 13, 14, 17, 18];
        foreach (int i in palmIndices)
        {
            var p = new Vector2(Vector2.Dot(points[i], right), Vector2.Dot(points[i], down));
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }
        var center = (min + max) * 0.5f;
        var extent = max - min;
        return new Crop(right * center.X + down * (center.Y - extent.Y * 0.1f), down,
            2 * Math.Max(extent.X, extent.Y));
    }

    // One fused affine resample, BGRA -> NHWC RGB. No intermediate full-frame copies.
    public void Sample(ReadOnlySpan<byte> pixels, int width, int height, Span<float> target, int side, bool pad,
        bool monochrome)
    {
        var dx = Right * (Size / side);
        var dy = Down * (Size / side);
        var start = Center - (dx + dy) * ((side - 1) * 0.5f) - new Vector2(0.5f);
        int offset = 0;
        for (int row = 0; row < side; row++)
        {
            var origin = start + dy * row;
            for (int col = 0; col < side; col++)
            {
                var p = origin + dx * col;
                Vector3 rgb = default;
                if (!pad || (p.X >= -0.5f && p.X < width - 0.5f && p.Y >= -0.5f && p.Y < height - 0.5f))
                {
                    float x = Math.Clamp(p.X, 0, width - 1);
                    float y = Math.Clamp(p.Y, 0, height - 1);
                    int x0 = Math.Min((int)x, width - 2), y0 = Math.Min((int)y, height - 2);
                    int index = (y0 * width + x0) * 4;
                    var top = Vector3.Lerp(Read(pixels, index), Read(pixels, index + 4), x - x0);
                    index += width * 4;
                    var bottom = Vector3.Lerp(Read(pixels, index), Read(pixels, index + 4), x - x0);
                    rgb = Vector3.Lerp(top, bottom, y - y0) * (1f / 255f);
                    if (monochrome)
                        rgb = new Vector3(Math.Max(rgb.X, Math.Max(rgb.Y, rgb.Z)));
                }
                target[offset++] = rgb.X;
                target[offset++] = rgb.Y;
                target[offset++] = rgb.Z;
            }
        }
    }

    private static Vector3 Read(ReadOnlySpan<byte> pixels, int offset) =>
        new(pixels[offset + 2], pixels[offset + 1], pixels[offset]);
}

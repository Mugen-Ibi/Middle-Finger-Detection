using System.Numerics;

namespace Party.Vision;

internal sealed class PalmDetector : IDisposable
{
    private const int Side = 192;
    private const int RecordSize = 18;
    private static readonly Vector2[] Anchors = GenerateAnchors();
    private readonly TensorModel model = new("palm_detection_mediapipe_2023feb", Side, "Identity", "Identity_1");
    private readonly List<Palm> candidates = [];

    private readonly record struct Palm(Vector2 Center, Vector2 Size, Vector2 Down, float Weight)
    {
        public bool Overlaps(Palm other)
        {
            var extent = Vector2.Max(Vector2.Zero,
                Vector2.Min(Center + Size / 2, other.Center + other.Size / 2) -
                Vector2.Max(Center - Size / 2, other.Center - other.Size / 2));
            float intersection = extent.X * extent.Y;
            return intersection > 0.3f * (Size.X * Size.Y + other.Size.X * other.Size.Y - intersection);
        }
    }

    private static Vector2[] GenerateAnchors()
    {
        // The two feature maps predict two and six boxes per cell, in row-major order.
        var anchors = new Vector2[2016];
        int index = 0;
        foreach (var (stride, count) in new[] { (8, 2), (16, 6) })
        {
            for (int y = stride / 2; y < Side; y += stride)
                for (int x = stride / 2; x < Side; x += stride)
                    for (int n = 0; n < count; n++)
                        anchors[index++] = new Vector2(x, y);
        }
        return anchors;
    }

    public int Find(ReadOnlySpan<byte> pixels, int width, int height, Crop frame, Span<Crop> results, bool monochrome)
    {
        frame.Sample(pixels, width, height, model.Input, Side, pad: true, monochrome);
        model.Run();

        candidates.Clear();
        var scores = model.Output(1);
        var boxes = model.Output(0);
        for (int i = 0; i < Anchors.Length; i++)
        {
            if (scores[i] < 0) // sigmoid(score) < 0.5
                continue;
            var box = boxes.Slice(i * RecordSize, RecordSize);
            var center = Anchors[i] + new Vector2(box[0], box[1]);
            var down = new Vector2(box[4] - box[8], box[5] - box[9]);
            if (box[2] > 0 && box[3] > 0 && down.LengthSquared() > 0)
                candidates.Add(new(center, new(box[2], box[3]), down, 1 / (1 + MathF.Exp(-scores[i]))));
        }

        candidates.Sort(static (a, b) => b.Weight.CompareTo(a.Weight));
        int count = 0;
        while (count < results.Length && candidates.Count > 0)
        {
            var best = candidates[0];
            Vector2 center = default, size = default, direction = default;
            float weight = 0;
            // Confidence-weighted suppression stabilizes orientation at cell boundaries.
            for (int i = candidates.Count - 1; i >= 0; --i)
            {
                var item = candidates[i];
                if (i != 0 && !best.Overlaps(item))
                    continue;
                center += item.Center * item.Weight;
                size += item.Size * item.Weight;
                direction += item.Down * item.Weight;
                weight += item.Weight;
                candidates.RemoveAt(i);
            }
            size /= weight;
            var down = Vector2.Normalize(direction);
            var handCenter = center / weight - down * (size.Y * 0.5f);
            results[count++] = new Crop(frame.Map(handCenter / Side), down,
                frame.Size * Math.Max(size.X, size.Y) * 2.6f / Side);
        }
        return count;
    }

    public void Dispose() => model.Dispose();
}

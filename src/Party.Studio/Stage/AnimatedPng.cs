using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.IO.Hashing;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Party.Studio.Stage;

/// <summary>
/// Full-frame, straight-alpha PNG animation. The separate IDAT poster lets
/// non-animating viewers show the peak of the reaction instead of a blank frame.
/// https://www.w3.org/TR/png-3/#11acTL
/// </summary>
internal sealed class AnimatedPng : IDisposable
{
    private readonly Stream output;
    private readonly byte[] bgra;
    private readonly byte[] row;
    private readonly MemoryStream compressed = new();
    private readonly int width;
    private readonly int height;
    private int sequence;

    public AnimatedPng(Stream output, int width, int height, int count)
    {
        this.output = output;
        this.width = width;
        this.height = height;
        bgra = new byte[width * height * 4];
        row = new byte[width * 4 + 1]; // leading zero selects the None scanline filter

        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = 8;
        header[9] = 6; // RGBA
        header[10..].Clear();
        Chunk("IHDR"u8, header);
        Chunk("sRGB"u8, [0]);
        BinaryPrimitives.WriteInt32BigEndian(header, count);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], 0); // infinite loop
        Chunk("acTL"u8, header[..8]);
    }

    public void WritePoster(BitmapSource frame) => WritePixels(frame, poster: true);

    public void WriteFrame(BitmapSource frame, ushort fps)
    {
        Span<byte> control = stackalloc byte[26];
        control.Clear();
        BinaryPrimitives.WriteInt32BigEndian(control, sequence++);
        BinaryPrimitives.WriteInt32BigEndian(control[4..], width);
        BinaryPrimitives.WriteInt32BigEndian(control[8..], height);
        BinaryPrimitives.WriteUInt16BigEndian(control[20..], 1);
        BinaryPrimitives.WriteUInt16BigEndian(control[22..], fps);
        // source blend at (0, 0) replaces all pixels, including fully transparent ones
        Chunk("fcTL"u8, control);
        WritePixels(frame, poster: false);
    }

    public void Finish() => Chunk("IEND"u8, []);

    private void WritePixels(BitmapSource frame, bool poster)
    {
        // WPF renders premultiplied BGRA. Let WIC undo premultiplication before
        // converting the byte order to RGBA, preserving translucent antialiasing.
        var straight = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        straight.CopyPixels(bgra, width * 4, 0);
        compressed.SetLength(0);
        if (!poster)
        {
            Span<byte> index = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(index, sequence++);
            compressed.Write(index);
        }
        using (var encoder = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            int offset = 0;
            for (int y = 0; y < height; y++)
            {
                for (int i = 1; i < row.Length; i += 4, offset += 4)
                {
                    row[i] = bgra[offset + 2];
                    row[i + 1] = bgra[offset + 1];
                    row[i + 2] = bgra[offset];
                    row[i + 3] = bgra[offset + 3];
                }
                encoder.Write(row);
            }
        }
        Chunk(poster ? "IDAT"u8 : "fdAT"u8, compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
    }

    private void Chunk(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        output.Write(word);
        output.Write(type);
        output.Write(data);
        var crc = new Crc32();
        crc.Append(type);
        crc.Append(data);
        BinaryPrimitives.WriteUInt32BigEndian(word, crc.GetCurrentHashAsUInt32());
        output.Write(word);
    }

    public void Dispose() => compressed.Dispose();
}

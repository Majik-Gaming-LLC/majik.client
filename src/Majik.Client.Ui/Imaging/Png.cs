using System.IO.Compression;

namespace Majik.Client.Ui.Imaging;

/// <summary>An 8-bit RGBA image in memory (row-major, 4 bytes a pixel).</summary>
public sealed class RgbaImage
{
    public RgbaImage(int width, int height, byte[]? pixels = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Width = width;
        Height = height;
        Pixels = pixels ?? new byte[width * height * 4];
        if (Pixels.Length != width * height * 4) throw new ArgumentException("Pixel buffer does not match the size.", nameof(pixels));
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }

    public (byte R, byte G, byte B, byte A) this[int x, int y]
    {
        get
        {
            var i = (y * Width + x) * 4;
            return (Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]);
        }
        set
        {
            var i = (y * Width + x) * 4;
            (Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]) = value;
        }
    }

    /// <summary>A copy of the rectangle (clamped to the image).</summary>
    public RgbaImage Crop(int x, int y, int width, int height)
    {
        x = Math.Clamp(x, 0, Width - 1);
        y = Math.Clamp(y, 0, Height - 1);
        width = Math.Clamp(width, 1, Width - x);
        height = Math.Clamp(height, 1, Height - y);
        var o = new RgbaImage(width, height);
        for (var row = 0; row < height; row++)
            Array.Copy(Pixels, ((y + row) * Width + x) * 4, o.Pixels, row * width * 4, width * 4);
        return o;
    }

    /// <summary>Box-filter downscale to <paramref name="width"/> (height keeps the aspect).</summary>
    public RgbaImage Downscale(int width)
    {
        width = Math.Clamp(width, 1, Width);
        var height = Math.Max(1, (int)Math.Round(Height * (double)width / Width));
        var o = new RgbaImage(width, height);
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            int x0 = x * Width / width, x1 = Math.Max(x0 + 1, (x + 1) * Width / width);
            int y0 = y * Height / height, y1 = Math.Max(y0 + 1, (y + 1) * Height / height);
            long r = 0, g = 0, b = 0, a = 0, n = 0;
            for (var sy = y0; sy < y1; sy++)
            for (var sx = x0; sx < x1; sx++)
            {
                var p = this[sx, sy];
                r += p.R; g += p.G; b += p.B; a += p.A; n++;
            }
            o[x, y] = ((byte)(r / n), (byte)(g / n), (byte)(b / n), (byte)(a / n));
        }
        return o;
    }

    /// <summary>Paste <paramref name="src"/> with its top-left at (x, y), clipped.</summary>
    public void Paste(RgbaImage src, int x, int y)
    {
        for (var row = 0; row < src.Height; row++)
        {
            var ty = y + row;
            if (ty < 0 || ty >= Height) continue;
            for (var col = 0; col < src.Width; col++)
            {
                var tx = x + col;
                if (tx < 0 || tx >= Width) continue;
                this[tx, ty] = src[col, row];
            }
        }
    }

    public void Fill(int x, int y, int width, int height, (byte R, byte G, byte B, byte A) colour)
    {
        for (var ty = Math.Max(0, y); ty < Math.Min(Height, y + height); ty++)
        for (var tx = Math.Max(0, x); tx < Math.Min(Width, x + width); tx++)
            this[tx, ty] = colour;
    }
}

/// <summary>
/// A small PNG codec (no native dependency): decodes 8-bit greyscale, grey+alpha, RGB, RGBA and
/// palette images, non-interlaced (what Godot's <c>Image.SavePng</c> writes); encodes RGBA.
/// </summary>
public static class Png
{
    private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];

    public static RgbaImage Load(string path) => Decode(File.ReadAllBytes(path));

    public static void Save(RgbaImage image, string path)
    {
        ArgumentNullException.ThrowIfNull(image);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, Encode(image));
    }

    public static RgbaImage Decode(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length < 8 || !data.AsSpan(0, 8).SequenceEqual(Signature)) throw new InvalidDataException("Not a PNG file.");
        int width = 0, height = 0, depth = 0, colour = 0, interlace = 0;
        byte[]? palette = null, alpha = null;
        using var idat = new MemoryStream();
        var pos = 8;
        while (pos + 8 <= data.Length)
        {
            var length = ReadInt(data, pos);
            var type = System.Text.Encoding.ASCII.GetString(data, pos + 4, 4);
            var body = data.AsSpan(pos + 8, length);
            switch (type)
            {
                case "IHDR":
                    width = ReadInt(data, pos + 8);
                    height = ReadInt(data, pos + 12);
                    depth = body[8];
                    colour = body[9];
                    interlace = body[12];
                    break;
                case "PLTE": palette = body.ToArray(); break;
                case "tRNS": alpha = body.ToArray(); break;
                case "IDAT": idat.Write(body); break;
            }
            pos += 12 + length;
            if (type == "IEND") break;
        }
        if (depth != 8) throw new NotSupportedException($"PNG bit depth {depth} is not supported (8 only).");
        if (interlace != 0) throw new NotSupportedException("Interlaced PNGs are not supported.");
        var channels = colour switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new NotSupportedException($"PNG colour type {colour}.") };
        idat.Position = 0;
        using var z = new ZLibStream(idat, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        var bytes = raw.GetBuffer();
        var stride = width * channels;
        var image = new RgbaImage(width, height);
        var prev = new byte[stride];
        var line = new byte[stride];
        for (var y = 0; y < height; y++)
        {
            var at = y * (stride + 1);
            var filter = bytes[at];
            Array.Copy(bytes, at + 1, line, 0, stride);
            Unfilter(filter, line, prev, channels);
            for (var x = 0; x < width; x++)
            {
                var i = x * channels;
                image[x, y] = colour switch
                {
                    0 => (line[i], line[i], line[i], 255),
                    2 => (line[i], line[i + 1], line[i + 2], 255),
                    3 => (palette![line[i] * 3], palette[line[i] * 3 + 1], palette[line[i] * 3 + 2], alpha != null && line[i] < alpha.Length ? alpha[line[i]] : (byte)255),
                    4 => (line[i], line[i], line[i], line[i + 1]),
                    _ => (line[i], line[i + 1], line[i + 2], line[i + 3]),
                };
            }
            (prev, line) = (line, prev);
        }
        return image;
    }

    private static void Unfilter(byte filter, byte[] line, byte[] prev, int bpp)
    {
        for (var i = 0; i < line.Length; i++)
        {
            int a = i >= bpp ? line[i - bpp] : 0, b = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
            line[i] = filter switch
            {
                0 => line[i],
                1 => (byte)(line[i] + a),
                2 => (byte)(line[i] + b),
                3 => (byte)(line[i] + ((a + b) >> 1)),
                4 => (byte)(line[i] + Paeth(a, b, c)),
                _ => throw new InvalidDataException($"PNG filter {filter}."),
            };
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    public static byte[] Encode(RgbaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        using var output = new MemoryStream();
        output.Write(Signature);
        var header = new byte[13];
        WriteInt(header, 0, image.Width);
        WriteInt(header, 4, image.Height);
        header[8] = 8; // depth
        header[9] = 6; // RGBA
        Chunk(output, "IHDR", header);
        using (var compressed = new MemoryStream())
        {
            using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                var stride = image.Width * 4;
                var prev = new byte[stride];
                var filtered = new byte[stride];
                for (var y = 0; y < image.Height; y++)
                {
                    // Filter "Up" for every row but the first: small and deterministic.
                    var row = image.Pixels.AsSpan(y * stride, stride);
                    z.WriteByte(y == 0 ? (byte)0 : (byte)2);
                    for (var i = 0; i < stride; i++) filtered[i] = y == 0 ? row[i] : (byte)(row[i] - prev[i]);
                    z.Write(filtered);
                    row.CopyTo(prev);
                }
            }
            Chunk(output, "IDAT", compressed.ToArray());
        }
        Chunk(output, "IEND", []);
        return output.ToArray();
    }

    private static void Chunk(Stream s, string type, byte[] body)
    {
        var head = new byte[8];
        WriteInt(head, 0, body.Length);
        System.Text.Encoding.ASCII.GetBytes(type, 0, 4, head, 4);
        s.Write(head);
        s.Write(body);
        var crc = Crc(head.AsSpan(4, 4), body);
        var tail = new byte[4];
        WriteInt(tail, 0, (int)crc);
        s.Write(tail);
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    private static uint Crc(ReadOnlySpan<byte> type, ReadOnlySpan<byte> body)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in type) c = CrcTable[(c ^ b) & 0xff] ^ (c >> 8);
        foreach (var b in body) c = CrcTable[(c ^ b) & 0xff] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    private static int ReadInt(byte[] d, int at) => (d[at] << 24) | (d[at + 1] << 16) | (d[at + 2] << 8) | d[at + 3];

    private static void WriteInt(byte[] d, int at, int v)
    {
        d[at] = (byte)(v >> 24);
        d[at + 1] = (byte)(v >> 16);
        d[at + 2] = (byte)(v >> 8);
        d[at + 3] = (byte)v;
    }
}

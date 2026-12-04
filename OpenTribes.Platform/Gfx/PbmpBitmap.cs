namespace OpenTribes.Platform.Gfx;

using System.Buffers.Binary;
using System.IO.Compression;

// Windows BMP fallback of 2.2.4. Pixels are top-down rows of palette indices (8-bit), or
// B, G, R triples for the 24-bit Windows variant.
/// <summary>A <c>.bmp</c> PBMP bitmap, also <c>.pbm</c>, read by the same reader, with the Windows BMP fallback (docs/renderer.md 2.2, 2.2.4).</summary>
/// <remarks>Pixels are top-down rows of 8-bit palette indices, or B, G, R triples for the 24-bit Windows variant.</remarks>
public sealed class PbmpBitmap
{
    /// <summary>The width in pixels.</summary>
    public int Width { get; set; }
    /// <summary>The height in pixels.</summary>
    public int Height { get; set; }
    /// <summary>The bits per pixel.</summary>
    public int Depth { get; set; } = 8;
    /// <summary>The attribute bits.</summary>
    public BitmapAttributes Attributes { get; set; }
    /// <summary>The number of chunks after the head chunk (low 24 bits of the first head dword).</summary>
    public uint ChunkCount { get; set; }
    /// <summary>Level 0, Stride * Height bytes. The guard rows of the original are not kept.</summary>
    public byte[] Pixels { get; set; } = [];
    /// <summary>The number of levels from DETL, 1 when the chunk is absent.</summary>
    public int MipCount { get; set; } = 1;
    /// <summary>The levels 1 to MipCount - 1 that fit in the data chunk, (w &gt;&gt; k) * (h &gt;&gt; k) bytes each with unpadded rows (docs/renderer.md 2.2.2).</summary>
    public List<byte[]> MipLevels { get; set; } = [];
    /// <summary>The PiDX palette id. 0xffffffff selects the first subpalette (docs/renderer.md 2.2.3).</summary>
    public uint PaletteId { get; set; } = SubPalette.NoId;
    /// <summary>The embedded RIFF palette. It is read only when the caller asked for it (docs/renderer.md 2.2.1).</summary>
    public PaletteBank? Palette { get; set; }

    /// <summary>Gets the row stride in bytes, padded to 4 (docs/renderer.md 2.2.2).</summary>
    public int Stride => ((Width * Depth / 8) + 3) & ~3;

    /// <summary>Gets the blend mode of the attributes.</summary>
    public BlendMode Blend => Attributes.Blend();

    /// <summary>Parses a bitmap file.</summary>
    /// <param name="data">The file bytes.</param>
    /// <param name="includePalette">Whether to read the embedded palette.</param>
    /// <param name="bitmap">Receives the bitmap.</param>
    /// <param name="error">Receives the failure reason.</param>
    /// <returns>True on success.</returns>
    public static bool TryParse(ReadOnlySpan<byte> data, bool includePalette, out PbmpBitmap? bitmap, out string error)
    {
        bitmap = null;
        error = "";
        try
        {
            var c = new Cursor(data);
            bitmap = Read(ref c, includePalette);
            return true;
        }
        catch (GfxFormatException e)
        {
            error = e.Message;
            return false;
        }
    }

    // Reads one bitmap at the cursor. The cursor may be at `PBMP` (a no-op tag, its size is ignored) or at
    // `head`; it ends after the last chunk of the bitmap, which is what the array reader needs (2.3).
    internal static PbmpBitmap Read(ref Cursor c, bool includePalette)
    {
        if (c.Remaining >= 8 && c.Data[c.Pos] == 0x89 && c.Data[c.Pos + 1] == (byte)'P' &&
            c.Data[c.Pos + 2] == (byte)'N' && c.Data[c.Pos + 3] == (byte)'G' &&
            c.Data[c.Pos + 4] == 0x0D && c.Data[c.Pos + 5] == 0x0A &&
            c.Data[c.Pos + 6] == 0x1A && c.Data[c.Pos + 7] == 0x0A)
            return ReadPng(ref c);
        if (c.Remaining >= 2 && c.Data[c.Pos] == (byte)'B' && c.Data[c.Pos + 1] == (byte)'M')
            return ReadWindows(ref c, includePalette);

        if (c.PeekTag() == "PBMP")
        {
            c.Tag();
            c.U32(); // size field: not the length of the rest (2.2.5), ignored
        }
        if (c.Tag() != "head")
            throw new GfxFormatException("first chunk is not head");
        var headSize = c.U32();
        if (headSize < 20)
            throw new GfxFormatException("head chunk too small");
        var head = c.Bytes(headSize);
        var bmp = new PbmpBitmap();
        var first = BinaryPrimitives.ReadUInt32LittleEndian(head);
        bmp.ChunkCount = first & 0xFFFFFF;
        var w = BinaryPrimitives.ReadUInt32LittleEndian(head[4..]);
        var h = BinaryPrimitives.ReadUInt32LittleEndian(head[8..]);
        var depth = BinaryPrimitives.ReadUInt32LittleEndian(head[12..]);
        var attrs = BinaryPrimitives.ReadUInt32LittleEndian(head[16..]);
        if (w > 16384 || h > 16384)
            throw new GfxFormatException("bitmap too large");
        if (depth is not 8 and not 24)
            throw new GfxFormatException("unsupported depth");
        bmp.Width = (int)w;
        bmp.Height = (int)h;
        bmp.Depth = (int)depth;
        bmp.Attributes = (BitmapAttributes)(attrs | (uint)BitmapAttributes.OwnsMemory);

        byte[]? data = null;
        for (uint i = 0; i < bmp.ChunkCount; ++i)
        {
            var tag = c.Tag();
            var size = c.U32();
            var body = c.Bytes(size);
            switch (tag)
            {
                case "data":
                    data = body.ToArray();
                    break;
                case "DETL":
                    if (size >= 4)
                        bmp.MipCount = (int)Math.Clamp(BinaryPrimitives.ReadUInt32LittleEndian(body), 1u, 16u);
                    break;
                case "PiDX":
                    if (size >= 4)
                        bmp.PaletteId = BinaryPrimitives.ReadUInt32LittleEndian(body);
                    break;
                case "RIFF":
                    if (includePalette)
                    {
                        // The payload starts at `PAL `; the palette reader accepts that (2.5).
                        var rc = new Cursor(body.ToArray());
                        bmp.Palette = PaletteBank.ReadPal(ref rc);
                    }
                    break;
                default:
                    break; // unknown chunks are skipped by size (2.2.1)
            }
        }
        if (data == null)
            throw new GfxFormatException("no data chunk");

        var level0 = (long)bmp.Stride * bmp.Height;
        if (data.Length < level0)
            throw new GfxFormatException("data chunk shorter than the bitmap");
        bmp.Pixels = new byte[level0];
        Array.Copy(data, bmp.Pixels, level0);

        // Mip chain (2.2.2): level k has (w >> k) * (h >> k) bytes after level 0.
        var offset = level0;
        for (var k = 1; k < bmp.MipCount; ++k)
        {
            var size = (long)Math.Max(1, bmp.Width >> k) * Math.Max(1, bmp.Height >> k) * (bmp.Depth / 8);
            if (offset + size > data.Length)
                break;
            var level = new byte[size];
            Array.Copy(data, offset, level, 0, size);
            bmp.MipLevels.Add(level);
            offset += size;
        }
        return bmp;
    }

    // 2.2.4: classic Windows bitmap, 8 or 24 bit. The cursor must be at `BM`.
    private static PbmpBitmap ReadWindows(ref Cursor c, bool includePalette)
    {
        var start = c.Pos;
        c.U16();
        c.U32(); // file size
        var res1 = c.U16();
        var res2 = c.U16();
        var offBits = c.U32();
        var infoSize = c.U32();
        if (infoSize < 40)
            throw new GfxFormatException("unsupported BMP info header");
        var width = (int)c.U32();
        var height = (int)c.U32();
        c.U16(); // planes
        int bits = c.U16();
        c.U32(); // compression
        c.U32(); // image size
        c.U32();
        c.U32();
        var colorsUsed = c.U32();
        c.U32();
        if (bits is not 8 and not 24)
            throw new GfxFormatException("only 8 and 24 bit BMP files are read");
        if (width <= 0 || height == 0 || width > 16384 || Math.Abs((long)height) > 16384)
            throw new GfxFormatException("bad BMP size");
        var bottomUp = height > 0;
        var h = Math.Abs(height);

        var bmp = new PbmpBitmap
        {
            Width = width,
            Height = h,
            Depth = bits,
            Attributes = BitmapAttributes.OwnsMemory,
        };
        // Palette index in the reserved words (2.2.4).
        if (res1 == 0xF5F7 && res2 != 0xFFFF)
            bmp.PaletteId = res2;

        if (bits == 8)
        {
            long colors = colorsUsed == 0 ? 256 : colorsUsed;
            if (colors > 256)
                throw new GfxFormatException("bad BMP palette size");
            // Stock (005c7e20) reads the 40 byte info header, skips the table and reads the pixels right after it. It never
            // seeks by offBits or infoSize. Here both fields are range checked before they move the cursor.
            if (start + 14L + infoSize > c.Data.Length)
                throw new GfxFormatException("BMP info header runs past the data");
            c.Pos = start + 14 + (int)infoSize;
            var table = c.Bytes(colors * 4); // B, G, R, reserved
            if (includePalette)
            {
                var rgba = new byte[1024];
                for (var i = 0; i < colors; ++i)
                {
                    rgba[i * 4] = table[(i * 4) + 2];
                    rgba[(i * 4) + 1] = table[(i * 4) + 1];
                    rgba[(i * 4) + 2] = table[i * 4];
                    rgba[(i * 4) + 3] = 4;
                }
                bmp.Palette = PaletteBank.FromColors(rgba, 256);
            }
        }

        var stride = bmp.Stride;
        if (start + offBits > c.Data.Length)
            throw new GfxFormatException("BMP pixel offset runs past the data");
        c.Pos = start + (int)offBits;
        var src = c.Bytes((long)stride * h);
        bmp.Pixels = new byte[(long)stride * h];
        for (var y = 0; y < h; ++y)
        {
            var sy = bottomUp ? h - 1 - y : y;
            src.Slice(sy * stride, stride).CopyTo(bmp.Pixels.AsSpan(y * stride, stride));
        }
        return bmp;
    }

    // Reads a non-interlaced PNG image (Tribes 1.40+ texture format) into a 32-bit RGBA bitmap.
    private static PbmpBitmap ReadPng(ref Cursor c)
    {
        var data = c.Data[c.Pos..];
        int pos = 8;
        int width = 0, height = 0;
        byte bitDepth = 0, colorType = 0, interlace = 0;
        bool sawIhdr = false;
        byte[]? plte = null;
        byte[]? trns = null;
        using var idat = new MemoryStream();

        while (pos + 12 <= data.Length)
        {
            uint len = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(pos, 4));
            var type = data.Slice(pos + 4, 4);
            pos += 8;
            if (len > (uint)(data.Length - pos - 4))
                throw new GfxFormatException("truncated PNG chunk");
            var body = data.Slice(pos, (int)len);
            pos += (int)len + 4; // skip CRC

            if (type[0] == 'I' && type[1] == 'H' && type[2] == 'D' && type[3] == 'R')
            {
                if (len < 13)
                    throw new GfxFormatException("invalid PNG IHDR");
                width = (int)BinaryPrimitives.ReadUInt32BigEndian(body[..4]);
                height = (int)BinaryPrimitives.ReadUInt32BigEndian(body.Slice(4, 4));
                bitDepth = body[8];
                colorType = body[9];
                interlace = body[12];
                sawIhdr = true;
            }
            else if (type[0] == 'P' && type[1] == 'L' && type[2] == 'T' && type[3] == 'E')
            {
                plte = body.ToArray();
            }
            else if (type[0] == 't' && type[1] == 'R' && type[2] == 'N' && type[3] == 'S')
            {
                trns = body.ToArray();
            }
            else if (type[0] == 'I' && type[1] == 'D' && type[2] == 'A' && type[3] == 'T')
            {
                idat.Write(body);
            }
            else if (type[0] == 'I' && type[1] == 'E' && type[2] == 'N' && type[3] == 'D')
            {
                break;
            }
        }
        c.Pos = c.Data.Length;

        if (!sawIhdr || width <= 0 || height <= 0 || width > 16384 || height > 16384)
            throw new GfxFormatException("invalid PNG size");
        if (interlace != 0)
            throw new GfxFormatException("interlaced PNG is not supported");
        int channels = colorType switch
        {
            0 => 1,
            2 => 3,
            3 => 1,
            4 => 2,
            6 => 4,
            _ => throw new GfxFormatException("unsupported PNG color type"),
        };
        if (bitDepth is not (1 or 2 or 4 or 8))
            throw new GfxFormatException("unsupported PNG bit depth");
        if (colorType == 3 && plte == null)
            throw new GfxFormatException("indexed PNG has no PLTE chunk");

        int rowBytes = ((width * channels * bitDepth) + 7) / 8;
        int bpp = Math.Max(1, (channels * bitDepth) / 8);
        byte[] raw = new byte[(rowBytes + 1) * height];
        idat.Position = 0;
        try
        {
            using var z = new ZLibStream(idat, CompressionMode.Decompress);
            int filled = 0;
            while (filled < raw.Length)
            {
                int n = z.Read(raw, filled, raw.Length - filled);
                if (n <= 0)
                    break;
                filled += n;
            }
            if (filled < raw.Length)
                throw new GfxFormatException("truncated PNG image data");
        }
        catch (InvalidDataException e)
        {
            throw new GfxFormatException("corrupt PNG zlib data: " + e.Message);
        }

        byte[] prev = new byte[rowBytes];
        byte[] cur = new byte[rowBytes];
        byte[] rgba = new byte[width * height * 4];
        bool hasZeroAlpha = false;
        bool hasPartialAlpha = false;

        for (int y = 0; y < height; ++y)
        {
            int srcOff = y * (rowBytes + 1);
            byte filter = raw[srcOff];
            Buffer.BlockCopy(raw, srcOff + 1, cur, 0, rowBytes);
            UnfilterPngRow(filter, cur, prev, bpp);
            int dstRow = y * width * 4;

            for (int x = 0; x < width; ++x)
            {
                byte r, g, b, a = 255;
                if (colorType == 3)
                {
                    int idx = ReadSubByte(cur, x, bitDepth);
                    int pOff = idx * 3;
                    if (pOff + 2 < plte!.Length)
                    {
                        r = plte[pOff];
                        g = plte[pOff + 1];
                        b = plte[pOff + 2];
                    }
                    else
                    {
                        r = g = b = 0;
                    }
                    if (trns != null && idx < trns.Length)
                        a = trns[idx];
                }
                else if (colorType == 0)
                {
                    int v = ReadSubByte(cur, x, bitDepth);
                    byte gray = bitDepth == 8 ? (byte)v : (byte)(v * 255 / ((1 << bitDepth) - 1));
                    r = g = b = gray;
                    if (trns != null && trns.Length >= 2 && BinaryPrimitives.ReadUInt16BigEndian(trns) == v)
                        a = 0;
                }
                else if (colorType == 2)
                {
                    int s = x * 3;
                    r = cur[s];
                    g = cur[s + 1];
                    b = cur[s + 2];
                    if (trns != null && trns.Length >= 6 &&
                        BinaryPrimitives.ReadUInt16BigEndian(trns.AsSpan(0, 2)) == r &&
                        BinaryPrimitives.ReadUInt16BigEndian(trns.AsSpan(2, 2)) == g &&
                        BinaryPrimitives.ReadUInt16BigEndian(trns.AsSpan(4, 2)) == b)
                        a = 0;
                }
                else if (colorType == 4)
                {
                    int s = x * 2;
                    r = g = b = cur[s];
                    a = cur[s + 1];
                }
                else
                {
                    int s = x * 4;
                    r = cur[s];
                    g = cur[s + 1];
                    b = cur[s + 2];
                    a = cur[s + 3];
                }
                if (a == 0)
                    hasZeroAlpha = true;
                else if (a < 255)
                    hasPartialAlpha = true;
                int d = dstRow + (x * 4);
                rgba[d] = r;
                rgba[d + 1] = g;
                rgba[d + 2] = b;
                rgba[d + 3] = a;
            }
            (prev, cur) = (cur, prev);
        }

        var attrs = BitmapAttributes.OwnsMemory;
        if (hasPartialAlpha)
            attrs |= BitmapAttributes.Translucent;
        else if (hasZeroAlpha)
            attrs |= BitmapAttributes.Transparent;

        return new PbmpBitmap
        {
            Width = width,
            Height = height,
            Depth = 32,
            Attributes = attrs,
            Pixels = rgba,
        };
    }

    private static int ReadSubByte(byte[] row, int x, int bitDepth)
    {
        if (bitDepth == 8)
            return row[x];
        int perByte = 8 / bitDepth;
        int shift = 8 - bitDepth - ((x % perByte) * bitDepth);
        return (row[x / perByte] >> shift) & ((1 << bitDepth) - 1);
    }

    private static void UnfilterPngRow(byte filter, byte[] cur, byte[] prev, int bpp)
    {
        switch (filter)
        {
            case 0:
                return;
            case 1:
                for (int i = bpp; i < cur.Length; ++i)
                    cur[i] = unchecked((byte)(cur[i] + cur[i - bpp]));
                return;
            case 2:
                for (int i = 0; i < cur.Length; ++i)
                    cur[i] = unchecked((byte)(cur[i] + prev[i]));
                return;
            case 3:
                for (int i = 0; i < cur.Length; ++i)
                {
                    int left = i >= bpp ? cur[i - bpp] : 0;
                    cur[i] = unchecked((byte)(cur[i] + ((left + prev[i]) >> 1)));
                }
                return;
            case 4:
                for (int i = 0; i < cur.Length; ++i)
                {
                    int a = i >= bpp ? cur[i - bpp] : 0;
                    int b = prev[i];
                    int cc = i >= bpp ? prev[i - bpp] : 0;
                    int p = a + b - cc;
                    int pa = Math.Abs(p - a);
                    int pb = Math.Abs(p - b);
                    int pc = Math.Abs(p - cc);
                    int pr = (pa <= pb && pa <= pc) ? a : (pb <= pc ? b : cc);
                    cur[i] = unchecked((byte)(cur[i] + pr));
                }
                return;
            default:
                throw new GfxFormatException("unsupported PNG filter");
        }
    }
}

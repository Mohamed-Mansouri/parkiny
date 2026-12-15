using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Parkiny.Tests;

/// <summary>
/// Test images built in code, so every byte the tests rely on is visible here (003 T014): a real PNG of
/// any size, a JPEG header with any EXIF orientation, a text file, and files of an exact length.
/// </summary>
public static class TestImages
{
    /// <summary>A valid PNG of <paramref name="width"/> × <paramref name="height"/> grey pixels.</summary>
    public static byte[] Png(int width = 40, int height = 20)
    {
        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // bit depth
        header[9] = 0; // greyscale
        WriteChunk(output, "IHDR", header);

        using var raw = new MemoryStream();
        for (var y = 0; y < height; y++)
        {
            raw.WriteByte(0); // filter: none
            raw.Write(Enumerable.Repeat((byte)0x80, width).ToArray());
        }

        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            raw.Position = 0;
            raw.CopyTo(z);
        }

        WriteChunk(output, "IDAT", compressed.ToArray());
        WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    /// <summary>
    /// A JPEG header (SOI, APP1 "Exif" with the orientation tag when given, SOF0, EOI) of a
    /// <paramref name="width"/> × <paramref name="height"/> frame, as stored before orientation.
    /// </summary>
    public static byte[] Jpeg(int width = 40, int height = 20, int? orientation = null, bool bigEndian = false)
    {
        using var output = new MemoryStream();
        output.Write([0xFF, 0xD8]); // SOI

        if (orientation is { } o)
        {
            // TIFF: byte order, 42, IFD0 at 8; one entry: tag 0x0112, type SHORT, count 1, value; next IFD 0.
            var tiff = new byte[8 + 2 + 12 + 4];
            if (bigEndian)
            {
                tiff[0] = tiff[1] = (byte)'M';
                BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(2), 42);
                BinaryPrimitives.WriteUInt32BigEndian(tiff.AsSpan(4), 8);
                BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(8), 1);
                BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(10), 0x0112);
                BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(12), 3);
                BinaryPrimitives.WriteUInt32BigEndian(tiff.AsSpan(14), 1);
                BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(18), (ushort)o);
            }
            else
            {
                tiff[0] = tiff[1] = (byte)'I';
                BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(2), 42);
                BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(4), 8);
                BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(8), 1);
                BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(10), 0x0112);
                BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(12), 3);
                BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(14), 1);
                BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(18), (ushort)o);
            }

            var app1 = Encoding.ASCII.GetBytes("Exif\0\0").Concat(tiff).ToArray();
            WriteSegment(output, 0xE1, app1);
        }

        var sof = new byte[] { 8, 0, 0, 0, 0, 1, 1, 0x11, 0 }; // precision, height, width, 1 component
        BinaryPrimitives.WriteUInt16BigEndian(sof.AsSpan(1), (ushort)height);
        BinaryPrimitives.WriteUInt16BigEndian(sof.AsSpan(3), (ushort)width);
        WriteSegment(output, 0xC0, sof);
        output.Write([0xFF, 0xD9]); // EOI
        return output.ToArray();
    }

    /// <summary>A text file (what a ".txt renamed .png" holds).</summary>
    public static byte[] Text() => Encoding.UTF8.GetBytes("This is not an image.\n");

    /// <summary>A PNG followed by padding, exactly <paramref name="length"/> bytes long.</summary>
    public static byte[] PngOfLength(int length)
    {
        var png = Png(4, 4);
        var bytes = new byte[length];
        png.CopyTo(bytes, 0);
        return bytes;
    }

    private static void WriteChunk(Stream output, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        output.Write(length);
        var typeBytes = Encoding.ASCII.GetBytes(type);
        output.Write(typeBytes);
        output.Write(data);
        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(typeBytes.Concat(data).ToArray()));
        output.Write(crc);
    }

    private static void WriteSegment(Stream output, byte marker, byte[] data)
    {
        output.Write([0xFF, marker]);
        Span<byte> length = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(length, (ushort)(data.Length + 2));
        output.Write(length);
        output.Write(data);
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}

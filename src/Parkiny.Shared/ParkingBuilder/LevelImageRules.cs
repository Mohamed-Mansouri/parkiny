using System.Buffers.Binary;

namespace Parkiny.Shared.ParkingBuilder;

/// <summary>What <see cref="LevelImageRules.Check"/> found: an error code, or the type and size of the image.</summary>
public readonly record struct ImageCheck(string? Error, string? ContentType, int PixelWidth, int PixelHeight)
{
    public bool IsValid => Error is null;
}

/// <summary>
/// Rules for a level image (003 data-model.md <c>LevelImage.ContentType</c>, <c>LevelImage.Bytes</c>,
/// <c>LevelImage.PixelWidth</c>, <c>LevelImage.PixelHeight</c>; research.md R4). The type is judged by the
/// file's first bytes, never by its name or the request's content type. The size in pixels is read from
/// the header, after the JPEG EXIF orientation (5–8 turn the picture a quarter, so width and height swap).
/// Shared so the browser gives the same messages before it uploads.
/// </summary>
public static class LevelImageRules
{
    /// <summary>Largest image: 10 MB.</summary>
    public const int MaxBytes = 10 * 1024 * 1024;

    /// <summary>Largest detection copy made by the browser: 2 MB (contracts/api.md "Detection").</summary>
    public const int MaxCopyBytes = 2 * 1024 * 1024;

    /// <summary>Longest side of the detection copy, in pixels (research.md R10).</summary>
    public const int CopyLongSide = 1600;

    public const string Png = "image/png";
    public const string Jpeg = "image/jpeg";

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// Checks an uploaded file: <see cref="ImageErrors.ImageTooLarge"/> over <paramref name="maxBytes"/>,
    /// <see cref="ImageErrors.ImageType"/> when it isn't a PNG or JPEG whose size can be read.
    /// </summary>
    public static ImageCheck Check(ReadOnlySpan<byte> bytes, int maxBytes = MaxBytes)
    {
        if (bytes.Length > maxBytes)
        {
            return new ImageCheck(ImageErrors.ImageTooLarge, null, 0, 0);
        }

        var (type, width, height) = ReadHeader(bytes);
        return type is null || width <= 0 || height <= 0
            ? new ImageCheck(ImageErrors.ImageType, null, 0, 0)
            : new ImageCheck(null, type, width, height);
    }

    /// <summary>The content type from the first bytes, or null when it is neither PNG nor JPEG.</summary>
    public static string? SniffType(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith(PngSignature) ? Png
        : bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF ? Jpeg
        : null;

    private static (string? Type, int Width, int Height) ReadHeader(ReadOnlySpan<byte> bytes)
    {
        switch (SniffType(bytes))
        {
            case Png:
                // The IHDR chunk comes first: length (4), "IHDR" (4), width (4), height (4).
                if (bytes.Length < 24 || !bytes.Slice(12, 4).SequenceEqual("IHDR"u8))
                {
                    return (null, 0, 0);
                }

                var w = BinaryPrimitives.ReadInt32BigEndian(bytes[16..]);
                var h = BinaryPrimitives.ReadInt32BigEndian(bytes[20..]);
                return (Png, w, h);

            case Jpeg:
                var (jw, jh, orientation) = ReadJpeg(bytes);
                return orientation is >= 5 and <= 8 ? (Jpeg, jh, jw) : (Jpeg, jw, jh);

            default:
                return (null, 0, 0);
        }
    }

    /// <summary>The frame size (SOFn) and the EXIF orientation (APP1) of a JPEG; 0 when not found.</summary>
    private static (int Width, int Height, int Orientation) ReadJpeg(ReadOnlySpan<byte> bytes)
    {
        var orientation = 1;
        var i = 2; // after SOI
        while (i + 4 <= bytes.Length)
        {
            if (bytes[i] != 0xFF)
            {
                return (0, 0, orientation);
            }

            var marker = bytes[i + 1];
            if (marker == 0xFF)
            {
                i++; // fill byte
                continue;
            }

            if (marker is 0x01 or (>= 0xD0 and <= 0xD7))
            {
                i += 2; // markers without a length
                continue;
            }

            if (marker is 0xD9 or 0xDA)
            {
                return (0, 0, orientation); // end of image or start of scan before any frame header
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[(i + 2)..]);
            if (length < 2 || i + 2 + length > bytes.Length)
            {
                return (0, 0, orientation);
            }

            var segment = bytes.Slice(i + 4, length - 2);
            if (marker == 0xE1)
            {
                orientation = ReadExifOrientation(segment) ?? orientation;
            }
            else if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                // SOFn: precision (1), height (2), width (2).
                if (segment.Length < 5)
                {
                    return (0, 0, orientation);
                }

                return (BinaryPrimitives.ReadUInt16BigEndian(segment[3..]), BinaryPrimitives.ReadUInt16BigEndian(segment[1..]), orientation);
            }

            i += 2 + length;
        }

        return (0, 0, orientation);
    }

    /// <summary>Tag 0x0112 of IFD0 in an APP1 "Exif" segment, or null.</summary>
    private static int? ReadExifOrientation(ReadOnlySpan<byte> app1)
    {
        if (app1.Length < 14 || !app1[..6].SequenceEqual("Exif\0\0"u8))
        {
            return null;
        }

        var tiff = app1[6..];
        bool little;
        if (tiff[0] == 'I' && tiff[1] == 'I')
        {
            little = true;
        }
        else if (tiff[0] == 'M' && tiff[1] == 'M')
        {
            little = false;
        }
        else
        {
            return null;
        }

        ushort U16(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);
        uint U32(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt32LittleEndian(s) : BinaryPrimitives.ReadUInt32BigEndian(s);

        var ifd = U32(tiff[4..]);
        if (ifd > (uint)(tiff.Length - 2))
        {
            return null;
        }

        var count = U16(tiff[(int)ifd..]);
        for (var n = 0; n < count; n++)
        {
            var entry = (int)ifd + 2 + (n * 12);
            if (entry + 12 > tiff.Length)
            {
                return null;
            }

            if (U16(tiff[entry..]) == 0x0112)
            {
                var value = U16(tiff[(entry + 8)..]);
                return value is >= 1 and <= 8 ? value : null;
            }
        }

        return null;
    }
}

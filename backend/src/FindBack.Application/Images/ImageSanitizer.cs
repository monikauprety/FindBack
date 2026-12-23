using System.Buffers.Binary;

namespace FindBack.Application.Images;

public sealed record SanitizedImage(byte[] Content, string ContentType, string Extension);

/// <summary>
/// Validates uploads by content (magic bytes and structure, not the client-supplied type or name) and removes
/// everything not needed to show the picture: metadata that can disclose location or device details, and data hidden
/// after the end of the image. Only JPEG and PNG are accepted. Pixel data is not modified.
/// </summary>
public static class ImageSanitizer
{
    public static SanitizedImage? TrySanitize(byte[] data, out string? error)
    {
        error = null;
        if (data.Length < 32)
        {
            error = "The file is too small to be an image.";
            return null;
        }

        if (data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            var jpeg = StripJpeg(data);
            if (jpeg is null) error = "The JPEG file appears to be damaged.";
            return jpeg is null ? null : new SanitizedImage(jpeg, "image/jpeg", ".jpg");
        }

        if (data.AsSpan(0, 8).SequenceEqual(PngSignature))
        {
            var png = StripPng(data);
            if (png is null) error = "The PNG file appears to be damaged.";
            return png is null ? null : new SanitizedImage(png, "image/png", ".png");
        }

        error = "Only JPEG and PNG images are accepted.";
        return null;
    }

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// Copies only the JPEG segments needed to show the picture and stops at the end-of-image marker. Phones append
    /// further images and motion-photo video, each with its own EXIF/GPS, after that marker. Metadata segments are
    /// dropped by allow-list, because makers also put data in APP segments other than EXIF.
    /// </summary>
    internal static byte[]? StripJpeg(byte[] data)
    {
        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 2); // SOI
        var pos = 2;
        var sawScan = false;
        while (pos + 2 <= data.Length)
        {
            if (data[pos] != 0xFF) return null;
            var marker = data[pos + 1];
            if (marker == 0xFF) { pos++; continue; } // fill byte
            if (marker == 0xD9) // EOI: anything after it is not part of this picture
            {
                if (!sawScan) return null;
                output.Write(data, pos, 2);
                return output.ToArray();
            }

            if (pos + 4 > data.Length) return null;
            var length = (data[pos + 2] << 8) | data[pos + 3];
            if (length < 2 || pos + 2 + length > data.Length) return null;
            if (KeepJpegSegment(marker, data.AsSpan(pos + 4, length - 2))) output.Write(data, pos, 2 + length);
            pos += 2 + length;
            if (marker != 0xDA) continue;

            // Entropy-coded data runs to the next real marker; progressive files have several scans.
            sawScan = true;
            var start = pos;
            while (pos + 1 < data.Length && !(data[pos] == 0xFF && data[pos + 1] is not (0x00 or 0xFF or (>= 0xD0 and <= 0xD7)))) pos++;
            if (pos + 1 >= data.Length) return null; // cut off before the end-of-image marker
            output.Write(data, start, pos - start);
        }

        return null;
    }

    private static bool KeepJpegSegment(byte marker, ReadOnlySpan<byte> body) => marker switch
    {
        0xE0 => body.StartsWith("JFIF\0"u8),
        0xE2 => body.StartsWith("ICC_PROFILE\0"u8), // colour profile; other APP2 data indexes the appended images
        0xEE => body.StartsWith("Adobe"u8),         // colour transform, needed to decode
        (>= 0xE1 and <= 0xEF) or 0xFE => false,     // EXIF, XMP, IPTC, maker data, comments
        _ => true
    };

    /// <summary>Ancillary PNG chunks that affect how the picture looks (including animation). All others are dropped.</summary>
    private static readonly HashSet<string> PngDisplayChunks =
        ["tRNS", "gAMA", "cHRM", "sRGB", "iCCP", "cICP", "sBIT", "bKGD", "pHYs", "acTL", "fcTL", "fdAT"];

    /// <summary>Copies critical and display-related PNG chunks up to IEND, dropping text, EXIF, time and private chunks.</summary>
    internal static byte[]? StripPng(byte[] data)
    {
        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 8);
        var pos = 8;
        while (pos + 12 <= data.Length)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos, 4));
            if (length > int.MaxValue || pos + 12 + (long)length > data.Length) return null;
            var type = System.Text.Encoding.ASCII.GetString(data, pos + 4, 4);
            var total = 12 + (int)length;
            if (char.IsAsciiLetterUpper(type[0]) || PngDisplayChunks.Contains(type)) output.Write(data, pos, total);
            pos += total;
            if (type == "IEND") return output.ToArray();
        }

        return null;
    }
}

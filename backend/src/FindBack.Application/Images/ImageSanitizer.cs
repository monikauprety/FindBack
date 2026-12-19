using System.Buffers.Binary;

namespace FindBack.Application.Images;

public sealed record SanitizedImage(byte[] Content, string ContentType, string Extension);

/// <summary>
/// Validates uploads by content (magic bytes and structure, not the client-supplied type or name) and removes
/// embedded metadata that can disclose location or device details (EXIF/XMP/IPTC in JPEG; textual and EXIF
/// chunks in PNG). Only JPEG and PNG are accepted. Pixel data is not modified.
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

    /// <summary>Copies JPEG segments, dropping APP1 (EXIF/XMP), APP13 (IPTC) and COM segments.</summary>
    internal static byte[]? StripJpeg(byte[] data)
    {
        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 2); // SOI
        var pos = 2;
        while (pos + 4 <= data.Length)
        {
            if (data[pos] != 0xFF) return null;
            var marker = data[pos + 1];
            if (marker == 0xFF) { pos++; continue; } // fill byte
            if (marker == 0xD9) { output.Write(data, pos, 2); return output.ToArray(); } // EOI without scan (unusual)

            var length = (data[pos + 2] << 8) | data[pos + 3];
            if (length < 2 || pos + 2 + length > data.Length) return null;

            if (marker == 0xDA) // SOS: the rest is entropy-coded data up to EOI; copy verbatim.
            {
                output.Write(data, pos, data.Length - pos);
                return output.ToArray();
            }

            var drop = marker == 0xE1 || marker == 0xED || marker == 0xFE;
            if (!drop) output.Write(data, pos, 2 + length);
            pos += 2 + length;
        }

        return null;
    }

    /// <summary>Copies PNG chunks, dropping eXIf, tEXt, zTXt, iTXt and tIME. Verifies chunk framing.</summary>
    internal static byte[]? StripPng(byte[] data)
    {
        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 8);
        var pos = 8;
        var sawEnd = false;
        while (pos + 12 <= data.Length)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos, 4));
            if (length > int.MaxValue || pos + 12 + (long)length > data.Length) return null;
            var type = System.Text.Encoding.ASCII.GetString(data, pos + 4, 4);
            var total = 12 + (int)length;
            if (type is not ("eXIf" or "tEXt" or "zTXt" or "iTXt" or "tIME")) output.Write(data, pos, total);
            pos += total;
            if (type == "IEND") { sawEnd = true; break; }
        }

        return sawEnd ? output.ToArray() : null;
    }
}

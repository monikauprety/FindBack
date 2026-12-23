using System.Buffers.Binary;
using System.Text;
using FindBack.Application.Images;

namespace FindBack.Api.Tests;

/// <summary>Review item B6: nothing but the picture survives an upload.</summary>
public class ImageSanitizerTests
{
    private static readonly byte[] Eoi = [0xFF, 0xD9];
    // Entropy-coded data with a stuffed 0xFF and a restart marker, which must not be taken for the end.
    private static readonly byte[] Scan = [.. Segment(0xDA, [1, 1, 0, 0, 63, 0]), 0x12, 0xFF, 0x00, 0x34, 0xFF, 0xD0, 0x56];

    [Fact]
    public void B6_Jpeg_data_after_the_end_marker_is_removed()
    {
        byte[] picture = [0xFF, 0xD8, .. Segment(0xE0, "JFIF\0\u0001\u0002"u8), .. Segment(0xDB, new byte[65]), .. Scan, .. Eoi];
        byte[] second = [0xFF, 0xD8, .. Segment(0xE1, "Exif\0\0GPS-SECOND"u8), .. Scan, .. Eoi];
        byte[] upload = [.. picture, .. second, .. "TRAILER-AFTER-EOI home=27.7034,85.3158"u8];
        Assert.Equal(picture, Sanitize(upload));
    }

    [Fact]
    public void B6_Jpeg_metadata_is_removed_wherever_it_is_and_colour_information_kept()
    {
        byte[] upload =
        [
            0xFF, 0xD8, .. Segment(0xE1, "Exif\0\0SECRET"u8), .. Segment(0xE2, "MPF\0SECRET"u8), .. Segment(0xE2, "ICC_PROFILE\0colour"u8),
            .. Segment(0xE5, "SECRET maker"u8), .. Segment(0xED, "SECRET iptc"u8), .. Segment(0xEE, "Adobe\0transform"u8), .. Segment(0xFE, "SECRET comment"u8),
            .. Segment(0xDB, new byte[65]), .. Scan, .. Segment(0xFE, "SECRET between scans"u8), .. Segment(0xC4, new byte[20]), .. Scan, .. Eoi
        ];
        var text = Encoding.Latin1.GetString(Sanitize(upload)!);
        Assert.DoesNotContain("SECRET", text);
        Assert.Contains("ICC_PROFILE", text);
        Assert.Contains("Adobe", text);
        Assert.Equal(2, text.Split(Encoding.Latin1.GetString(Scan)).Length - 1); // both scans of a progressive picture
    }

    [Fact]
    public void Damaged_or_other_files_are_refused()
    {
        Assert.Null(Sanitize([0xFF, 0xD8, .. Segment(0xDB, new byte[65]), .. Scan]));
        Assert.Null(Sanitize([.. "GIF89a"u8, .. new byte[60]]));
        Assert.Null(Sanitize([0xFF, 0xD8, 0xFF, 0xD9, .. new byte[60]]));
    }

    [Fact]
    public void B6_Png_text_private_chunks_and_trailer_are_removed()
    {
        byte[] upload =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Chunk("IHDR", new byte[13]), .. Chunk("gAMA", new byte[4]), .. Chunk("tEXt", "SECRET"u8),
            .. Chunk("eXIf", "SECRET"u8), .. Chunk("caBX", "SECRET"u8), .. Chunk("IDAT", new byte[10]), .. Chunk("IEND", []), .. "SECRET"u8
        ];
        var text = Encoding.Latin1.GetString(Sanitize(upload)!);
        Assert.DoesNotContain("SECRET", text);
        foreach (var kept in new[] { "IHDR", "gAMA", "IDAT", "IEND" }) Assert.Contains(kept, text);
    }

    private static byte[]? Sanitize(byte[] data) => ImageSanitizer.TrySanitize(data, out _)?.Content;

    private static byte[] Segment(byte marker, ReadOnlySpan<byte> body) => [0xFF, marker, (byte)((body.Length + 2) >> 8), (byte)(body.Length + 2), .. body];

    private static byte[] Chunk(string type, ReadOnlySpan<byte> body)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, body.Length);
        return [.. length, .. Encoding.ASCII.GetBytes(type), .. body, 0, 0, 0, 0];
    }
}

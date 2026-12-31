using System.Buffers.Binary;
using System.Text;
using ChamberQ.Application.Profile;

namespace ChamberQ.Domain.Tests;

/// <summary>Uploaded photos lose their camera metadata (EXIF GPS in particular) before they are stored.</summary>
public sealed class ImageMetadataTests
{
    private static readonly byte[] Gps = Encoding.ASCII.GetBytes("GPS 23.7465N 90.3760E home");

    private static byte[] Segment(byte marker, byte[] payload)
    {
        var seg = new byte[4 + payload.Length];
        seg[0] = 0xFF;
        seg[1] = marker;
        BinaryPrimitives.WriteUInt16BigEndian(seg.AsSpan(2), (ushort)(payload.Length + 2));
        payload.CopyTo(seg, 4);
        return seg;
    }

    private static byte[] Jpeg(params byte[][] segments)
    {
        byte[] scan = [0xFF, 0xDA, 0x00, 0x02, 0x11, 0x22, 0x33, 0xFF, 0xD9];
        return [0xFF, 0xD8, .. segments.SelectMany(s => s), .. scan];
    }

    private static byte[] PngChunk(string type, byte[] data)
    {
        var chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)data.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(chunk, 4);
        data.CopyTo(chunk, 8);
        return chunk; // CRC left as zero: the stripper copies chunks verbatim and doesn't check it
    }

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static byte[] WebpChunk(string fourCc, byte[] data)
    {
        var padded = data.Length + (data.Length & 1);
        var chunk = new byte[8 + padded];
        Encoding.ASCII.GetBytes(fourCc).CopyTo(chunk, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)data.Length);
        data.CopyTo(chunk, 8);
        return chunk;
    }

    private static byte[] Webp(params byte[][] chunks)
    {
        byte[] body = [.. "WEBP"u8, .. chunks.SelectMany(c => c)];
        var file = new byte[8 + body.Length];
        "RIFF"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)body.Length);
        body.CopyTo(file, 8);
        return file;
    }

    private static bool Contains(byte[] haystack, byte[] needle) => haystack.AsSpan().IndexOf(needle) >= 0;

    [Fact]
    public void Jpeg_loses_exif_and_comments_but_keeps_jfif_colour_profile_and_image_data()
    {
        var jfif = Segment(0xE0, Encoding.ASCII.GetBytes("JFIF\0"));
        var icc = Segment(0xE2, Encoding.ASCII.GetBytes("ICC_PROFILE\0"));
        var quant = Segment(0xDB, [1, 2, 3, 4]);
        var original = Jpeg(jfif, Segment(0xE1, [.. "Exif\0\0"u8, .. Gps]), icc, Segment(0xFE, Gps), quant);

        var clean = ImageMetadata.Strip(original, "image/jpeg")!;

        Contains(clean, Gps).ShouldBeFalse();
        clean.ShouldBe(Jpeg(jfif, icc, quant));
    }

    [Fact]
    public void Png_loses_text_and_exif_chunks_but_keeps_image_chunks()
    {
        var ihdr = PngChunk("IHDR", new byte[13]);
        var idat = PngChunk("IDAT", [9, 9, 9]);
        var iend = PngChunk("IEND", []);
        byte[] original = [.. PngSignature, .. ihdr, .. PngChunk("eXIf", Gps), .. PngChunk("tEXt", Gps), .. idat, .. iend];

        var clean = ImageMetadata.Strip(original, "image/png")!;

        Contains(clean, Gps).ShouldBeFalse();
        clean.ShouldBe([.. PngSignature, .. ihdr, .. idat, .. iend]);
    }

    [Fact]
    public void Webp_loses_exif_and_xmp_and_its_header_stops_announcing_them()
    {
        byte[] flags = [0x08 | 0x04 | 0x10, 0, 0, 0, 0, 0, 0, 0, 0, 0]; // EXIF + XMP + alpha
        var image = WebpChunk("VP8L", [1, 2, 3]);
        var original = Webp(WebpChunk("VP8X", flags), image, WebpChunk("EXIF", Gps), WebpChunk("XMP ", Gps));

        var clean = ImageMetadata.Strip(original, "image/webp")!;

        Contains(clean, Gps).ShouldBeFalse();
        clean[20].ShouldBe((byte)0x10); // only the alpha flag left
        BinaryPrimitives.ReadUInt32LittleEndian(clean.AsSpan(4)).ShouldBe((uint)(clean.Length - 8));
        Contains(clean, image).ShouldBeTrue();
    }

    [Theory]
    [InlineData("image/jpeg")]
    [InlineData("image/png")]
    [InlineData("image/webp")]
    public void A_file_whose_structure_does_not_parse_is_refused(string contentType)
    {
        ImageMetadata.Strip([0xFF, 0xD8, 0xFF, 0xE1, 0xFF, 0xFF, 1, 2], contentType).ShouldBeNull();
        ImageMetadata.Strip([.. PngSignature, 0, 0, 0, 50, .. "IHDR"u8], contentType).ShouldBeNull();
    }
}

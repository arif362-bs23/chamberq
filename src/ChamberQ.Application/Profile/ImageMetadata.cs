using System.Buffers.Binary;

namespace ChamberQ.Application.Profile;

/// <summary>
/// Removes metadata from uploaded photos before they are stored: EXIF (camera, time and often the GPS position of
/// where the photo was taken, such as a doctor's home), XMP, IPTC and text comments. Pixels are not touched.
/// Works on the container structure of JPEG, PNG and WebP; a file whose structure doesn't parse is refused (null),
/// so nothing unchecked is stored.
/// </summary>
public static class ImageMetadata
{
    public static byte[]? Strip(byte[] data, string contentType) => contentType switch
    {
        "image/jpeg" => StripJpeg(data),
        "image/png" => StripPng(data),
        "image/webp" => StripWebp(data),
        _ => null,
    };

    /// <summary>Keeps APP0 (JFIF), APP2 (ICC colour profile) and APP14 (Adobe colour transform); drops other APPn and comments.</summary>
    private static byte[]? StripJpeg(byte[] data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
        {
            return null;
        }

        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 2);
        var i = 2;
        while (i + 4 <= data.Length)
        {
            if (data[i] != 0xFF)
            {
                return null;
            }

            var marker = data[i + 1];
            if (marker == 0xFF)
            {
                i++; // fill byte
                continue;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i + 2, 2));
            if (length < 2 || i + 2 + length > data.Length)
            {
                return null;
            }

            if (marker == 0xDA)
            {
                // Start of scan: the compressed image follows to the end of the file. Copy it unchanged.
                output.Write(data, i, data.Length - i);
                return output.ToArray();
            }

            var isMetadata = (marker is >= 0xE0 and <= 0xEF && marker is not (0xE0 or 0xE2 or 0xEE)) || marker == 0xFE;
            if (!isMetadata)
            {
                output.Write(data, i, 2 + length);
            }

            i += 2 + length;
        }

        return null; // no image data
    }

    private static readonly HashSet<string> PngMetadataChunks = ["eXIf", "tEXt", "zTXt", "iTXt", "tIME"];

    private static byte[]? StripPng(byte[] data)
    {
        const int Signature = 8;
        if (data.Length < Signature + 12)
        {
            return null;
        }

        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, Signature);
        var i = Signature;
        while (i + 12 <= data.Length)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(i, 4));
            if (length > int.MaxValue || i + 12 + (long)length > data.Length)
            {
                return null;
            }

            var type = System.Text.Encoding.ASCII.GetString(data, i + 4, 4);
            var total = 12 + (int)length;
            if (!PngMetadataChunks.Contains(type))
            {
                output.Write(data, i, total);
            }

            i += total;
            if (type == "IEND")
            {
                return output.ToArray();
            }
        }

        return null; // no IEND
    }

    private static byte[]? StripWebp(byte[] data)
    {
        if (data.Length < 20 || !data.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !data.AsSpan(8, 4).SequenceEqual("WEBP"u8))
        {
            return null;
        }

        var riffEnd = 8 + (long)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4, 4));
        if (riffEnd > data.Length)
        {
            return null;
        }

        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 12);
        var i = 12;
        while (i + 8 <= riffEnd)
        {
            var fourCc = data.AsSpan(i, 4);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i + 4, 4));
            var padded = size + (size & 1);
            if (i + 8 + (long)padded > riffEnd)
            {
                return null;
            }

            var total = 8 + (int)padded;
            if (fourCc.SequenceEqual("VP8X"u8) && size >= 1)
            {
                var chunk = data.AsSpan(i, total).ToArray();
                chunk[8] &= unchecked((byte)~0x0C); // clear the "has EXIF" (0x08) and "has XMP" (0x04) flags
                output.Write(chunk);
            }
            else if (!fourCc.SequenceEqual("EXIF"u8) && !fourCc.SequenceEqual("XMP "u8))
            {
                output.Write(data, i, total);
            }

            i += total;
        }

        if (i != riffEnd)
        {
            return null;
        }

        var result = output.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4, 4), (uint)(result.Length - 8));
        return result;
    }
}

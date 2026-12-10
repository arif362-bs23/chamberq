using System.Text;
using ChamberQ.Application.Profile;

namespace ChamberQ.Domain.Tests;

public sealed class ProfilePhotoRulesTests
{
    [Fact]
    public void Recognises_jpeg_png_and_webp_by_their_bytes()
    {
        ProfilePhotoRules.DetectContentType([0xFF, 0xD8, 0xFF, 0xE0, 0x00]).ShouldBe("image/jpeg");
        ProfilePhotoRules.DetectContentType([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00]).ShouldBe("image/png");
        ProfilePhotoRules.DetectContentType(Encoding.ASCII.GetBytes("RIFF\0\0\0\0WEBPVP8 ")).ShouldBe("image/webp");
    }

    [Theory]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>")] // script inside an "image"
    [InlineData("<html><body>photo.jpg</body></html>")]
    [InlineData("GIF89a")]                                                                  // not an accepted format
    [InlineData("RIFF\0\0\0\0WAVEfmt ")]                                                    // RIFF, but audio
    [InlineData("")]
    public void Rejects_everything_else_whatever_the_file_is_called(string content) =>
        ProfilePhotoRules.DetectContentType(Encoding.ASCII.GetBytes(content)).ShouldBeNull();
}

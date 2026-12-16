using System.Text;
using AI.Enterprise.Core;

namespace AI.Enterprise.Tests;

public sealed class AttachmentPolicyTests
{
    [Theory]
    [InlineData("notes.md")]
    [InlineData("notes.TXT")]
    [InlineData("data.json")]
    public void AcceptsUtf8TextIncludingNonAsciiCharacters(string name)
    {
        var bytes = Encoding.UTF8.GetBytes("Résumé — 日本語");
        var result = AttachmentPolicy.Validate(name, bytes);
        Assert.Equal("text/plain", result.ContentType);
        Assert.Same(bytes, result.Bytes);
    }

    [Fact]
    public void RejectsBinaryContentDisguisedAsText()
    {
        Assert.Throws<ArgumentException>(() => AttachmentPolicy.Validate("notes.txt", [0xC3, 0x28]));
        Assert.Throws<ArgumentException>(() => AttachmentPolicy.Validate("notes.txt", [0x61, 0x00, 0x62]));
    }

    [Fact]
    public void RejectsEmptyOversizedAndUnsupportedFiles()
    {
        Assert.Throws<ArgumentException>(() => AttachmentPolicy.Validate("notes.txt", []));
        Assert.Throws<ArgumentException>(() => AttachmentPolicy.Validate("photo.png", new byte[5 * 1024 * 1024 + 1]));
        Assert.Throws<ArgumentException>(() => AttachmentPolicy.Validate("program.exe", [0x4D, 0x5A]));
    }

    [Fact]
    public void TextFilesHaveALowerSizeLimit()
    {
        Assert.Equal("text/plain", AttachmentPolicy.Validate("notes.txt", Enumerable.Repeat((byte)'a', 1024 * 1024).ToArray()).ContentType);
        Assert.Throws<ArgumentException>(() => AttachmentPolicy.Validate("notes.txt", new byte[1024 * 1024 + 1]));
    }

    [Fact]
    public void RejectsMismatchedExtensionAndSignature()
    {
        Assert.Throws<ArgumentException>(() => AttachmentPolicy.Validate("fake.pdf", Encoding.UTF8.GetBytes("not a PDF")));
        Assert.Throws<ArgumentException>(() => AttachmentPolicy.Validate("fake.png", "%PDF-1.7"u8.ToArray()));
    }

    [Fact]
    public void AcceptsSupportedBinarySignatures()
    {
        Assert.Equal("application/pdf", AttachmentPolicy.Validate("file.pdf", "%PDF-1.7"u8.ToArray()).ContentType);
        Assert.Equal("image/png", AttachmentPolicy.Validate("image.png", [137, 80, 78, 71, 13, 10, 26, 10]).ContentType);
        Assert.Equal("image/jpeg", AttachmentPolicy.Validate("image.jpg", [255, 216, 255, 224]).ContentType);
        Assert.Equal("image/webp", AttachmentPolicy.Validate("image.webp", "RIFF0000WEBP"u8.ToArray()).ContentType);
    }
}

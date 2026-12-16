using System.Text;

namespace AI.Enterprise.Core;

public static class AttachmentPolicy
{
    public const long MaxFileBytes = 5 * 1024 * 1024;
    public const int MaxAttachmentsPerMessage = 3;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static (string ContentType, byte[] Bytes) Validate(string name, byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.LongLength > MaxFileBytes) throw new ArgumentException("Each file must be between 1 byte and 5 MB.");
        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (extension == ".pdf" && bytes.AsSpan().StartsWith("%PDF-"u8)) return ("application/pdf", bytes);
        if (extension == ".png" && bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return ("image/png", bytes);
        if ((extension == ".jpg" || extension == ".jpeg") && bytes.AsSpan().StartsWith(new byte[] { 255, 216, 255 })) return ("image/jpeg", bytes);
        if (extension == ".webp" && bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8)) return ("image/webp", bytes);
        if (extension is ".txt" or ".md" or ".csv" or ".json" or ".log")
        {
            if (bytes.Length > 1024 * 1024) throw new ArgumentException("Text files must not exceed 1 MB.");
            try
            {
                var text = StrictUtf8.GetString(bytes);
                if (text.Contains('\0')) throw new ArgumentException("Text files must contain UTF-8 text.");
                return ("text/plain", bytes);
            }
            catch (DecoderFallbackException) { throw new ArgumentException("Text files must contain UTF-8 text."); }
        }
        throw new ArgumentException("Supported formats: PDF, PNG, JPEG, WebP, TXT, Markdown, CSV, JSON, and log files.");
    }
}

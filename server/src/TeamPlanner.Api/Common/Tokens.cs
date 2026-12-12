using System.Security.Cryptography;
using System.Text;

namespace TeamPlanner.Api.Common;

/// <summary>Random secret tokens (for example the address of a personal calendar feed) and their stored hash.</summary>
public static class SecretTokens
{
    /// <summary>A new random token, 32 bytes, URL safe.</summary>
    public static string Create() => Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>The hash of a token as it is stored; the token itself is never stored.</summary>
    public static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>Recognises the image kinds accepted for uploads by their first bytes, never by the name.</summary>
public static class ImageTypes
{
    /// <summary>The content type of a JPEG, PNG or WebP picture, or null.</summary>
    public static string? Detect(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (head.Length >= 8 && head[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return "image/png";
        }

        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        return null;
    }
}

/// <summary>Recognises attachments (pictures and PDF documents) by their first bytes.</summary>
public static class AttachmentTypes
{
    /// <summary>The content type of an accepted attachment, or null when the file is not accepted.</summary>
    public static string? Detect(ReadOnlySpan<byte> head) =>
        ImageTypes.Detect(head) ?? (head.Length >= 5 && head[..5].SequenceEqual("%PDF-"u8) ? "application/pdf" : null);

    /// <summary>Whether the content type is a picture.</summary>
    public static bool IsImage(string contentType) => contentType.StartsWith("image/", StringComparison.Ordinal);
}

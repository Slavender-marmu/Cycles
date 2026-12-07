namespace BicycleRacing.Services;

public record ImageUpload(byte[] Data, string ContentType);

public static class ImageUploadReader
{
    public const int MaxImageBytes = 4 * 1024 * 1024;

    public static async Task<ImageUpload> ReadAsync(Stream stream, long length)
    {
        if (length is <= 0 or > MaxImageBytes)
            throw new InvalidDataException("Choose an image up to 4 MB.");

        using var buffer = new MemoryStream();
        // Enforce the limit on the stream as well as the declared upload length.
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk)) > 0)
        {
            if (buffer.Length + read > MaxImageBytes)
                throw new InvalidDataException("Choose an image up to 4 MB.");
            await buffer.WriteAsync(chunk.AsMemory(0, read));
        }
        var data = buffer.ToArray();
        var contentType = DetectContentType(data)
            ?? throw new InvalidDataException("Choose a PNG, JPEG, or WebP image.");
        return new(data, contentType);
    }

    private static string? DetectContentType(byte[] data)
    {
        if (data.Length >= 24 && data.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
            && data.AsSpan(12, 4).SequenceEqual("IHDR"u8)) return "image/png";
        if (data.Length >= 4 && data[0] == 255 && data[1] == 216 && data[2] == 255) return "image/jpeg";
        if (data.Length >= 16 && data.AsSpan(0, 4).SequenceEqual("RIFF"u8)
            && data.AsSpan(8, 4).SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }
}

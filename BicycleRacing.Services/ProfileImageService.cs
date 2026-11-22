using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Services;

public record ProfileImageUpload(byte[] Data, string ContentType);

public class ProfileImageService(ApplicationDbContext database)
{
    public const int MaxImageBytes = 4 * 1024 * 1024;
    public const string Avatar = "avatar";
    public const string Banner = "banner";

    public static async Task<ProfileImageUpload> ReadUploadAsync(Stream stream, long length)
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

    // Stage changes in the shared context; the caller commits them with the account update.
    public async Task StageUpdateAsync(string userId, string kind, ProfileImageUpload? upload, bool remove)
    {
        if (upload is null && !remove) return;
        var image = await database.ProfileImages.SingleOrDefaultAsync(image => image.UserId == userId && image.Kind == kind);
        if (remove)
        {
            if (image is not null) database.ProfileImages.Remove(image);
            return;
        }
        if (image is null)
        {
            image = new ProfileImage { UserId = userId, Kind = kind };
            database.ProfileImages.Add(image);
        }
        image.Data = upload!.Data;
        image.ContentType = upload.ContentType;
        image.Version = Guid.NewGuid();
    }

    public Task<ProfileImage?> GetAsync(string userId, string kind) => database.ProfileImages.AsNoTracking()
        .SingleOrDefaultAsync(image => image.UserId == userId && image.Kind == kind);

    public Task<Dictionary<string, Guid>> GetVersionsAsync(string userId) => database.ProfileImages.AsNoTracking()
        .Where(image => image.UserId == userId).Select(image => new { image.Kind, image.Version })
        .ToDictionaryAsync(image => image.Kind, image => image.Version);
}

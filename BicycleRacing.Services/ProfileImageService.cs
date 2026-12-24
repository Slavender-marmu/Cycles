using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Services.Models.Dtos;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Services;

public class ProfileImageService(ApplicationDbContext applicationDbContext)
{
    // Stage changes in the shared context; the caller commits them with the account update.
    public async Task StageUpdateAsync(string userId, string kind, ImageUploadDto? upload, bool remove)
    {
        if (upload is null && !remove) return;
        var image = await applicationDbContext.ProfileImages
            .SingleOrDefaultAsync(image => image.UserId == userId && image.Kind == kind);
        if (remove)
        {
            if (image is not null) applicationDbContext.ProfileImages.Remove(image);
            return;
        }
        if (image is null)
        {
            image = new ProfileImage { UserId = userId, Kind = kind };
            applicationDbContext.ProfileImages.Add(image);
        }
        image.Data = upload!.Data;
        image.ContentType = upload.ContentType;
        image.Version = Guid.NewGuid();
    }

    public Task<ProfileImage?> GetAsync(string userId, string kind) => applicationDbContext.ProfileImages.AsNoTracking()
        .SingleOrDefaultAsync(image => image.UserId == userId && image.Kind == kind);

    public Task<Dictionary<string, Guid>> GetVersionsAsync(string userId) => applicationDbContext.ProfileImages.AsNoTracking()
        .Where(image => image.UserId == userId).Select(image => new { image.Kind, image.Version })
        .ToDictionaryAsync(image => image.Kind, image => image.Version);
}

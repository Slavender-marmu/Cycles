using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;

namespace BicycleRacing.Database
{
    public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<User>(options)
    {
        public DbSet<Race> Races => Set<Race>();

        public DbSet<Score> Scores => Set<Score>();

        public DbSet<ProfileImage> ProfileImages => Set<ProfileImage>();

        public DbSet<RaceBanner> RaceBanners => Set<RaceBanner>();

        public DbSet<Club> Clubs => Set<Club>();

        public DbSet<ClubMembership> ClubMemberships => Set<ClubMembership>();

        public DbSet<ClubMessage> ClubMessages => Set<ClubMessage>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<User>().Property(user => user.DisplayName).IsUnicode(false);
            builder.Entity<User>().HasIndex(user => user.NormalizedEmail)
                .IsUnique().HasFilter("[NormalizedEmail] IS NOT NULL");

            builder.Entity<RaceBanner>().HasKey(image => image.RaceId);
            builder.Entity<RaceBanner>().HasOne(image => image.Race).WithOne()
                .HasForeignKey<RaceBanner>(image => image.RaceId).OnDelete(DeleteBehavior.Cascade);

            builder.Entity<ProfileImage>().HasIndex(image => new { image.UserId, image.Kind }).IsUnique();
            builder.Entity<ProfileImage>().HasOne<User>().WithMany()
                .HasForeignKey(image => image.UserId).OnDelete(DeleteBehavior.Cascade);

            builder.Entity<ClubMembership>(membership =>
            {
                // The club ID and a full-length Identity user ID can exceed SQL Server's clustered key limit.
                membership.HasKey(member => new { member.ClubId, member.UserId }).IsClustered(false);
                membership.HasOne(member => member.Club).WithMany(club => club.Memberships)
                    .HasForeignKey(member => member.ClubId).OnDelete(DeleteBehavior.Cascade);
                membership.HasOne(member => member.User).WithMany(user => user.ClubMemberships)
                    .HasForeignKey(member => member.UserId).OnDelete(DeleteBehavior.Cascade);
                membership.HasIndex(member => member.ClubId).IsUnique()
                    .HasDatabaseName("IX_ClubMemberships_ClubId_Owner")
                    .HasFilter($"[Role] = {(int)ClubRole.Owner}");
                membership.ToTable(table => table.HasCheckConstraint(
                    "CK_ClubMemberships_Role", $"[Role] IN ({(int)ClubRole.Member}, {(int)ClubRole.Owner})"));
            });

            builder.Entity<ClubMessage>(message =>
            {
                message.HasIndex(chat => new { chat.ClubId, chat.Id });
                message.HasOne(chat => chat.Club).WithMany()
                    .HasForeignKey(chat => chat.ClubId).OnDelete(DeleteBehavior.Cascade);
                message.HasOne(chat => chat.Author).WithMany()
                    .HasForeignKey(chat => chat.AuthorId).OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<Race>().HasIndex(race => new { race.ClubId, race.StartDate });
            // Require explicit handling of linked races before deleting a club.
            builder.Entity<Race>().HasOne(race => race.Club).WithMany(club => club.Races)
                .HasForeignKey(race => race.ClubId).OnDelete(DeleteBehavior.ClientNoAction);

            builder.Entity<Race>()
                .HasMany(race => race.Participants)
                .WithMany(user => user.Races)
                .UsingEntity<Dictionary<string, object>>(
                    "RaceParticipants",
                    participants => participants.HasOne<User>().WithMany().HasForeignKey("UserId"),
                    participants => participants.HasOne<Race>().WithMany().HasForeignKey("RaceId"),
                    participants => participants.HasKey("RaceId", "UserId"));

            builder.Entity<Race>()
                .HasMany(race => race.Organizers)
                .WithMany(user => user.OrganizedRaces)
                .UsingEntity<Dictionary<string, object>>(
                    "RaceOrganizers",
                    organizers => organizers.HasOne<User>().WithMany().HasForeignKey("UserId"),
                    organizers => organizers.HasOne<Race>().WithMany().HasForeignKey("RaceId"),
                    organizers => organizers.HasKey("RaceId", "UserId"));

            builder.Entity<User>()
                .HasMany(user => user.Friends)
                .WithMany()
                .UsingEntity<Dictionary<string, object>>(
                    "UserFriends",
                    friends => friends.HasOne<User>().WithMany().HasForeignKey("FriendId")
                        .OnDelete(DeleteBehavior.Restrict),
                    friends => friends.HasOne<User>().WithMany().HasForeignKey("UserId"),
                    friends =>
                    {
                        friends.HasKey("UserId", "FriendId");
                        friends.ToTable(table => table.HasCheckConstraint(
                            "CK_UserFriends_DifferentUsers", "[UserId] <> [FriendId]"));
                    });

            // Multiple anonymous finishers can share a race after account deletion.
            builder.Entity<Score>().HasIndex(score => new { score.RaceId, score.UserId })
                .IsUnique().HasFilter("[UserId] IS NOT NULL");

            // Store elapsed ticks rather than SQL Server time, which is limited to 24 hours.
            builder.Entity<Score>()
                .Property(score => score.Time)
                .HasConversion(time => time.Ticks, ticks => TimeSpan.FromTicks(ticks));
        }
    }
}

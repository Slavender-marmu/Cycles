using BicycleRacing.Database.Enums;

namespace BicycleRacing.Services;

// The database stores deliberate transitions. The clock supplies the intermediate stages.
public record RaceSchedule(RaceStatus Stored, DateTimeOffset Start, DateTimeOffset? End,
    DateTime? PublishAtUtc, DateTime? OpensUtc, DateTime? ClosesUtc, DateTime? PreliminaryAtUtc)
{
    public RaceStatus At(DateTimeOffset now)
    {
        if (Stored is RaceStatus.Draft or RaceStatus.Cancelled or RaceStatus.Abandoned
            or RaceStatus.Completed or RaceStatus.Preliminary or RaceStatus.AwaitingResults)
            return Stored;
        if (PublishAtUtc > now.UtcDateTime) return RaceStatus.Scheduled;
        if (End <= now) return RaceStatus.AwaitingResults;
        if (Start <= now || Stored == RaceStatus.InProgress) return RaceStatus.InProgress;
        if (ClosesUtc <= now.UtcDateTime || Stored == RaceStatus.RegistrationClosed)
            return RaceStatus.RegistrationClosed;
        return OpensUtc > now.UtcDateTime ? RaceStatus.Published : RaceStatus.RegistrationOpen;
    }

    public DateTime? ConfirmationUtc => PreliminaryAtUtc?.AddHours(48);

    public static bool ValidWindow(DateTime startUtc, DateTime? publish, DateTime? opens, DateTime? closes) =>
        !(publish >= startUtc || opens >= startUtc || closes > startUtc ||
          publish > opens || publish >= closes || opens >= closes);
}

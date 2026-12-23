using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;

namespace BicycleRacing.Api.Development;

internal static class RaceDevelopmentSeed
{
    internal static void AddExamples(ApplicationDbContext applicationDbContext, User organizer, User rider, DateTimeOffset now)
    {
        var existing = applicationDbContext.Races.Where(r => r.Organizers.Any(o => o.Id == organizer.Id))
            .Select(r => r.Name).ToHashSet();

        void Example(string name, int hours, RaceStatus status = RaceStatus.Published,
            int? opens = null, int? closes = null, int? publish = null, int? preliminary = null,
            RegistrationStatus? registration = null, bool approval = false, int capacity = 20)
        {
            name = $"Demo · {name}";
            if (existing.Contains(name)) return;
            var race = new Race
            {
                Name = name, Organizers = [organizer], Status = status, Category = RaceCategory.MountainBike,
                StartDate = now.AddHours(hours), EndDate = now.AddHours(hours + 4),
                Capacity = capacity, RequestApproval = approval,
                PublishAtUtc = publish.HasValue ? now.AddHours(publish.Value).UtcDateTime : null,
                RegistrationStartsUtc = opens.HasValue ? now.AddHours(opens.Value).UtcDateTime : null,
                RegistrationEndsUtc = closes.HasValue ? now.AddHours(closes.Value).UtcDateTime : null,
                PreliminaryAtUtc = preliminary.HasValue ? now.AddHours(preliminary.Value).UtcDateTime : null,
                WhatDescription = "A single timed lap on a marked mountain trail.",
                WhereDescription = "Vitosha, Sofia · Meet at the trailhead.",
                WhoDescription = "Intermediate riders with a mountain bike and helmet.",
                WhenDescription = "Rider briefing 30 minutes before the start."
            };
            if (registration.HasValue)
                race.Registrations.Add(new RaceRegistration { User = rider, Status = registration.Value,
                    RegisteredAtUtc = now.AddHours(Math.Min(-1, hours - 24)).UtcDateTime });
            if (preliminary.HasValue)
                race.Scores.Add(new Score { User = rider, Placement = 1, Time = TimeSpan.FromMinutes(42) });
            applicationDbContext.Races.Add(race);
        }

        Example("Ridge draft", 240, RaceStatus.Draft);
        Example("Scheduled release", 192, publish: 24);
        Example("Entries opening soon", 168, opens: 24, closes: 144);
        Example("Open trail", 144, closes: 120);
        Example("Approval required", 120, approval: true, registration: RegistrationStatus.Pending);
        Example("Last place filled", 96, capacity: 1, registration: RegistrationStatus.Confirmed);
        Example("Entries closed", 24, closes: -1, registration: RegistrationStatus.Confirmed);
        Example("On the course", -1, registration: RegistrationStatus.Confirmed);
        Example("Awaiting times", -24, registration: RegistrationStatus.Confirmed);
        Example("Provisional standings", -48, RaceStatus.Preliminary, preliminary: -12, registration: RegistrationStatus.Confirmed);
        Example("Ready to confirm", -96, RaceStatus.Preliminary, preliminary: -72, registration: RegistrationStatus.Confirmed);
        Example("Final standings", -168, RaceStatus.Completed, preliminary: -144, registration: RegistrationStatus.Confirmed);
        Example("Cancelled ride", 48, RaceStatus.Cancelled);
    }
}

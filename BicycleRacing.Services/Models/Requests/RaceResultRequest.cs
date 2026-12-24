using BicycleRacing.Database.Entities;

namespace BicycleRacing.Services.Models.Requests;

public sealed record RaceResultRequest(string UserId, TimeSpan? Time, FinishStatus Outcome = FinishStatus.Finished);

using BicycleRacing.Services.Models.Dtos;

namespace BicycleRacing.Services.Models.Results;

public record SignupResult(bool Succeeded, bool RequiresConfirmation, IReadOnlyList<AccountErrorDto> Errors);

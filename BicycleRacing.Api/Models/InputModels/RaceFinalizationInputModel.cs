using System.ComponentModel.DataAnnotations;

namespace BicycleRacing.Api.Models.InputModels;

public sealed class RaceFinalizationInputModel : IValidatableObject
{
    public bool SchedulePublish { get; set; }
    public DateTime? PublishAtUtc { get; set; }
    public DateTime? RegistrationStartsUtc { get; set; }
    public DateTime? RegistrationEndsUtc { get; set; }
    [Range(1, int.MaxValue)]
    public int? Capacity { get; set; }
    public int? ClubId { get; set; }
    public bool RequestApproval { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (SchedulePublish && PublishAtUtc is null)
            yield return new ValidationResult("Choose a publish time.", [nameof(PublishAtUtc)]);
        if (RegistrationEndsUtc <= RegistrationStartsUtc)
            yield return new ValidationResult("Registration must end after it starts.", [nameof(RegistrationEndsUtc)]);
    }
}

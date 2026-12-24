using System.ComponentModel.DataAnnotations;

namespace BicycleRacing.Services.Models.Enums;

public enum RaceSortOrder
{
    [Display(Name = "Creation date")]
    CreationDate,

    [Display(Name = "Hosting date")]
    HostingDate,

    [Display(Name = "Last updated")]
    LastUpdated,

    [Display(Name = "Participant count")]
    ParticipantCount
}

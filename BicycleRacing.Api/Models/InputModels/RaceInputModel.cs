using System.ComponentModel.DataAnnotations;
using BicycleRacing.Database.Enums;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BicycleRacing.Api.Models.InputModels;

public class RaceInputModel : IValidatableObject
{
    [Required, StringLength(200)]
    [Display(Name = "Race name")]
    public string Name { get; set; } = string.Empty;

    [EnumDataType(typeof(RaceCategory))]
    public RaceCategory Category { get; set; } = RaceCategory.Unspecified;

    // datetime-local inputs have no offset. Interpret them explicitly as UTC when saving.
    [Required, DataType(DataType.DateTime)]
    [Display(Name = "Start date and time (UTC)")]
    public DateTime? StartDate { get; set; }

    [DataType(DataType.DateTime)]
    [Display(Name = "End date and time (UTC)")]
    public DateTime? EndDate { get; set; }

    [Display(Name = "Banner image")]
    public IFormFile? BannerImage { get; set; }

    [BindNever]
    public string? ExistingBannerUrl { get; set; }

    [StringLength(4000), Display(Name = "What?")]
    public string? WhatDescription { get; set; }

    [StringLength(4000), Display(Name = "Who?")]
    public string? WhoDescription { get; set; }

    [StringLength(4000), Display(Name = "Where?")]
    public string? WhereDescription { get; set; }

    [StringLength(4000), Display(Name = "When?")]
    public string? WhenDescription { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartDate.HasValue && EndDate.HasValue && EndDate.Value < StartDate.Value)
        {
            yield return new ValidationResult("The end date must be on or after the start date.",
                [nameof(EndDate)]);
        }
    }
}

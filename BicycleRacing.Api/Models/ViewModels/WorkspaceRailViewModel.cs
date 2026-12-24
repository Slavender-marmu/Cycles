using BicycleRacing.Api.Models.Enums;

namespace BicycleRacing.Api.Models.ViewModels;

public sealed record WorkspaceRailViewModel(string Destination, string PanelId, string Label, string CssClass,
    WorkspaceRailIcon Icon, string? AccessibleLabel = null, bool Hidden = false);

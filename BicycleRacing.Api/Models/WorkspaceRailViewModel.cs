namespace BicycleRacing.Api.Models;

public sealed record WorkspaceRailViewModel(string Destination, string PanelId, string Label, string CssClass,
    WorkspaceRailIcon Icon, string? AccessibleLabel = null, bool Hidden = false);

public enum WorkspaceRailIcon
{
    Edit,
    Check,
    Profile,
    Options,
    Back
}

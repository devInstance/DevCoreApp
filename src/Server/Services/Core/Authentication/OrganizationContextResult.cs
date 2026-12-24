namespace DevInstance.DevCoreApp.Server.Services.Core.Authentication;

/// <summary>
/// Result of resolving a user's organization context.
/// </summary>
public class OrganizationContextResult
{
    public Guid? PrimaryOrganizationId { get; init; }
    public HashSet<Guid> VisibleOrganizationIds { get; init; } = new();
}

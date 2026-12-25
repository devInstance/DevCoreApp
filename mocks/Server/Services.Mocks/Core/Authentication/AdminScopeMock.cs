using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;

namespace DevInstance.DevCoreApp.Server.Services.Mocks.Core.Authentication;

/// <summary>Everyone is a system administrator, so that every page can be opened.</summary>
[BlazorServiceMock]
public class AdminScopeMock : IAdminScope
{
    public Task<bool> IsSystemAdministratorAsync() => Task.FromResult(true);

    public Task EnsureSystemAdministratorAsync(string message) => Task.CompletedTask;

    public Task<OrganizationFilter> GetFilterAsync() => Task.FromResult(OrganizationFilter.Unrestricted);

    public Task<bool> HasWithChildrenAsync(Organization organization) => Task.FromResult(true);

    public Task<Guid?> ResolveOrganizationIdAsync(string? organizationPublicId, Guid? current = null) =>
        Task.FromResult(current);
}

using DevInstance.BlazorToolkit.Services;
using DevInstance.DevCoreApp.Client.Services.Core.Roles;
using DevInstance.DevCoreApp.Shared.Model.Core.Roles;
using Microsoft.AspNetCore.Components;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Client.Desktop.Core.UI.Pages.Admin;

/// <summary>
/// Role name, description and permission matrix on a full page — the permission grid outgrew the
/// modal the roles list used to open.
/// </summary>
public partial class EditRole
{
    [Parameter]
    public string RoleId { get; set; } = string.Empty;

    [Inject]
    private IRoleManagementService RoleService { get; set; } = default!;

    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [CascadingParameter]
    private IServiceExecutionHost Host { get; set; } = default!;

    private RoleItem? Role { get; set; }
    private List<PermissionItem>? allPermissions;
    private HashSet<string> selectedPermissionKeys = new();

    protected override async Task OnParametersSetAsync()
    {
        Role = null;
        allPermissions = null;
        selectedPermissionKeys = new HashSet<string>();

        await Host.BeginServiceCall()
            .DispatchCall(async () => await RoleService.GetRoleAsync(RoleId), result => Role = result)
            .DispatchCall(async () => await RoleService.GetAllPermissionsAsync(), result => allPermissions = result)
            .DispatchCall(async () => await RoleService.GetRolePermissionKeysAsync(RoleId),
                          result => selectedPermissionKeys = new HashSet<string>(result))
            .ExecuteAsync();
    }

    private async Task SaveRoleAndPermissions()
    {
        if (Role == null) return;

        var save = Host.BeginServiceCall(ServiceExecutionType.Submitting)
            .DispatchCall(async () => await RoleService.UpdateRoleAsync(Role.Id, Role));

        if (!Role.IsSystemRole)
        {
            var request = new RolePermissionsRequest { PermissionKeys = selectedPermissionKeys.ToList() };
            save = save.DispatchCall(async () => await RoleService.SetRolePermissionsAsync(Role.Id, request));
        }

        if (await save.ExecuteAsync())
        {
            NavigationManager.NavigateTo("/admin/roles");
        }
    }
}

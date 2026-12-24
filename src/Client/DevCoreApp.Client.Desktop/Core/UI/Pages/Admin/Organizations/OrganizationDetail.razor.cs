
// Copyright (c) DevInstance LLC. All rights reserved.

using DevInstance.BlazorToolkit.Services;
using DevInstance.DevCoreApp.Client.Services.Core.Organizations;
using DevInstance.DevCoreApp.Shared.Model.Core.Organizations;
using Microsoft.AspNetCore.Components;

namespace DevInstance.DevCoreApp.Client.Desktop.Core.UI.Pages.Admin.Organizations;

public partial class OrganizationDetail
{
    [Parameter] public string Id { get; set; } = string.Empty;

    [Inject] private IOrganizationService OrgService { get; set; } = default!;
    [CascadingParameter] private IServiceExecutionHost Host { get; set; } = default!;

    private OrganizationItem? Org { get; set; }

    // The flat hierarchy backs the parent link, the children list and the move picker.
    private List<OrganizationItem> TreeData { get; set; } = new();

    private string? LoadedId { get; set; }

    private bool ShowOverflowMenu { get; set; }

    private bool ShowEditModal { get; set; }
    private OrganizationItem? Input { get; set; }

    private bool ShowChildModal { get; set; }
    private OrganizationItem? ChildInput { get; set; }

    private bool ShowMoveModal { get; set; }
    private string? MoveTargetId { get; set; }

    // ---------- Derived view state ----------

    private OrganizationItem? Parent =>
        Org?.ParentId == null ? null : TreeData.FirstOrDefault(o => o.Id == Org.ParentId);

    private List<OrganizationItem> Children =>
        Org == null
            ? new List<OrganizationItem>()
            : TreeData.Where(o => o.ParentId == Org.Id)
                      .OrderBy(o => o.SortOrder).ThenBy(o => o.Name)
                      .ToList();

    private int DescendantCount =>
        Org == null ? 0 : TreeData.Count(o => o.Path.StartsWith(Org.Path + "/"));

    private List<OrganizationItem> MoveCandidates =>
        Org == null
            ? new List<OrganizationItem>()
            : TreeData.Where(o => o.IsActive && o.Id != Org.Id && !o.Path.StartsWith(Org.Path + "/"))
                      .ToList();

    private bool HasContactInfo =>
        Org != null && (!string.IsNullOrEmpty(Org.ContactPerson)
                        || !string.IsNullOrEmpty(Org.ContactEmail)
                        || !string.IsNullOrEmpty(Org.ContactPhone)
                        || !string.IsNullOrEmpty(Org.Location));

    private static string Display(string? value) => string.IsNullOrEmpty(value) ? "—" : value;

    // Non-breaking spaces so the browser preserves the indent inside <option>.
    private static string Indent(int level) => new string((char)0x00A0, level * 3);

    // ---------- Loading ----------

    protected override async Task OnParametersSetAsync()
    {
        // The parent/child links route back to this same component with a different Id.
        if (LoadedId == Id) return;

        LoadedId = Id;
        CloseAllModals();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await Host.BeginServiceCall()
            .DispatchCall(async () => await OrgService.GetAsync(Id), result => Org = result)
            .DispatchCall(async () => await OrgService.GetTreeAsync(), result => TreeData = result ?? new List<OrganizationItem>())
            .ExecuteAsync();
    }

    private void CloseAllModals()
    {
        ShowEditModal = false;
        ShowChildModal = false;
        ShowMoveModal = false;
        ShowOverflowMenu = false;
        Input = null;
        ChildInput = null;
        MoveTargetId = null;
    }

    // ---------- Overflow menu ----------

    private void ToggleOverflow() => ShowOverflowMenu = !ShowOverflowMenu;

    private void CloseOverflow() => ShowOverflowMenu = false;

    // ---------- Edit ----------

    private void OpenEdit()
    {
        if (Org == null) return;

        ShowOverflowMenu = false;
        // Edit a copy so a cancelled edit leaves the displayed record untouched.
        Input = new OrganizationItem
        {
            Id = Org.Id,
            Name = Org.Name,
            Code = Org.Code,
            Type = Org.Type,
            SortOrder = Org.SortOrder,
            Settings = Org.Settings,
            IsActive = Org.IsActive,
            Path = Org.Path,
            Level = Org.Level,
            ParentId = Org.ParentId,
            Location = Org.Location,
            ContactPerson = Org.ContactPerson,
            ContactPhone = Org.ContactPhone,
            ContactEmail = Org.ContactEmail
        };
        ShowEditModal = true;
    }

    private void CloseEdit()
    {
        ShowEditModal = false;
        Input = null;
    }

    private async Task SaveOrg()
    {
        if (Input == null) return;

        await Host.ServiceSubmitAsync(async () => await OrgService.UpdateAsync(Id, Input),
            success: _ => CloseEdit(),
            sucessAsync: _ => LoadAsync());
    }

    // ---------- Create child ----------

    private void OpenCreateChild()
    {
        ShowOverflowMenu = false;
        ChildInput = new OrganizationItem { Type = "Department" };
        ShowChildModal = true;
    }

    private void CloseCreateChild()
    {
        ShowChildModal = false;
        ChildInput = null;
    }

    private async Task SaveChild()
    {
        if (ChildInput == null || Org == null) return;

        await Host.ServiceSubmitAsync(async () => await OrgService.CreateAsync(ChildInput, Org.Id),
            success: _ => CloseCreateChild(),
            sucessAsync: _ => LoadAsync());
    }

    // ---------- Toggle active ----------

    private async Task OnToggleActive()
    {
        if (Org == null) return;

        ShowOverflowMenu = false;
        await Host.ServiceSubmitAsync(async () => await OrgService.ToggleActiveAsync(Org.Id),
            sucessAsync: _ => LoadAsync());
    }

    // ---------- Move ----------

    private void OpenMove()
    {
        ShowOverflowMenu = false;
        MoveTargetId = string.Empty;
        ShowMoveModal = true;
    }

    private void CloseMove()
    {
        ShowMoveModal = false;
        MoveTargetId = null;
    }

    private async Task ConfirmMove()
    {
        if (Org == null || string.IsNullOrEmpty(MoveTargetId)) return;

        await Host.ServiceSubmitAsync(async () => await OrgService.MoveAsync(Org.Id, MoveTargetId),
            success: _ => CloseMove(),
            sucessAsync: _ => LoadAsync());
    }
}

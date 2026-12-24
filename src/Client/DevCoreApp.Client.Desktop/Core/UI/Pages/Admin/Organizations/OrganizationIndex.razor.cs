
// Copyright (c) DevInstance LLC. All rights reserved.

using DevInstance.DevCoreApp.Client.Services.Core.GridProfiles;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.BlazorToolkit.Services;
using DevInstance.DevCoreApp.Client.Services.Core.Organizations;
using DevInstance.DevCoreApp.Client.Desktop.Core.UI.Components;
using DevInstance.BlazorToolkit.Components.DataGrid;
using DevInstance.DevCoreApp.Client.Desktop.Core.UI.Model.Grid;
using DevInstance.DevCoreApp.Shared.Model.Core.Organizations;
using DevInstance.DevCoreApp.Shared.Model.Core.Settings;
using DevInstance.WebServiceToolkit.Common.Model;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace DevInstance.DevCoreApp.Client.Desktop.Core.UI.Pages.Admin.Organizations;

public partial class OrganizationIndex
{
    private const string GridName = "AdminOrganizations";

    [Inject] private IOrganizationService OrgService { get; set; } = default!;
    [Inject] private IGridProfileService GridProfileService { get; set; } = default!;
    [CascadingParameter] private IServiceExecutionHost Host { get; set; } = default!;

    private PagedList<OrganizationItem>? OrgList { get; set; }

    public List<ColumnDescriptor<OrganizationItem>> Columns { get; set; } = new()
    {
        new() { Label = "Name", Field = "name", ValueSelector = o => o.Name, Width = "22%" },
        new() { Label = "Code", Field = "code", ValueSelector = o => o.Code, Width = "10%" },
        new() { Label = "Type", Field = "type", ValueSelector = o => o.Type, Width = "10%" },
        new() { Label = "Location", Field = "location", ValueSelector = o => o.Location ?? "", Width = "14%" },
        new() { Label = "Contact", Field = "contactperson", ValueSelector = o => o.ContactPerson ?? "", Width = "13%" },
        new() { Label = "Contact Email", Field = "contactemail", ValueSelector = o => o.ContactEmail ?? "", Width = "16%" },
        new() { Label = "Contact Phone", Field = "contactphone", ValueSelector = o => o.ContactPhone ?? "", Width = "11%", IsVisible = false },
        new() { Label = "Path", Field = "path", ValueSelector = o => o.Path, Width = "16%", IsVisible = false },
        new() { Label = "Level", Field = "level", ValueSelector = o => o.Level, Width = "7%", IsVisible = false },
        new() { Label = "Status", Field = "status", ValueSelector = o => o.IsActive ? "Active" : "Inactive", IsSortable = false, Width = "9%" },
    };

    private int pageCount = 20;
    private string SearchTerm { get; set; } = string.Empty;
    private string SortField { get; set; } = string.Empty;
    private bool IsAsc { get; set; } = true;
    private string ActiveFilter { get; set; } = string.Empty;

    // Tree view state
    private bool ShowTreeView { get; set; } = true;
    private List<OrganizationItem>? TreeData { get; set; }
    private HashSet<string> ExpandedNodes { get; set; } = new();

    // Preview state
    private OrganizationItem? SelectedOrg { get; set; }
    private bool PreviewExpanded { get; set; }
    private ElementReference PreviewPanelRef { get; set; }

    // Create modal state
    private OrganizationItem? EditItem { get; set; }
    private string? SelectedParentId { get; set; }

    // Move modal state
    private OrganizationItem? MoveItem { get; set; }
    private string? MoveTargetId { get; set; }

    protected override async Task OnInitializedAsync()
    {
        await LoadGridProfile();
        await LoadTreeData();
    }

    // ---------- Data Loading ----------

    private async Task LoadTreeData()
    {
        await Host.ServiceReadAsync(
            async () => await OrgService.GetTreeAsync(),
            result =>
            {
                TreeData = result;
                // Auto-expand all nodes on first load
                if (ExpandedNodes.Count == 0 && TreeData != null)
                {
                    foreach (var org in TreeData)
                    {
                        ExpandedNodes.Add(org.Id);
                    }
                }
            }
        );
    }

    private async Task LoadOrgs(int page, string? sortField, bool? isAsc, string? search)
    {
        bool? isActive = null;
        if (bool.TryParse(ActiveFilter, out var val))
            isActive = val;

        await Host.ServiceReadAsync(
            async () => await OrgService.GetAllAsync(pageCount, page, sortField, isAsc, search, isActive),
            result => OrgList = result
        );
    }

    private async Task LoadGridProfile()
    {
        await Host.ServiceReadAsync(
            async () => await GridProfileService.GetAsync(GridName),
            profile =>
            {
                if (profile != null)
                    ApplyGridProfile(profile);
            }
        );
    }

    private void ApplyGridProfile(GridProfileItem profile)
    {
        pageCount = profile.PageSize;
        SortField = profile.SortField ?? string.Empty;
        IsAsc = profile.IsAsc;

        Columns = Columns.ApplyProfile(profile);
    }

    private async Task SaveGridProfile()
    {
        var profileItem = new GridProfileItem
        {
            GridName = GridName,
            ProfileName = "Default",
            PageSize = pageCount,
            SortField = string.IsNullOrEmpty(SortField) ? null : SortField,
            IsAsc = IsAsc,
            Columns = Columns.ToColumnStates()
        };

        // Not through Host: it would flip Host.InProgress, which the grid shows as loading rows on
        // every resize / move / sort. A layout preference that fails to save is not worth an error banner.
        await GridProfileService.SaveAsync(profileItem);
    }

    // ---------- View Toggle ----------

    private async Task ToggleTreeView()
    {
        ShowTreeView = !ShowTreeView;
        ClosePreview();

        if (ShowTreeView)
            await LoadTreeData();
        else
            await LoadOrgs(0, SortField, IsAsc, string.IsNullOrEmpty(SearchTerm) ? null : SearchTerm);
    }

    private void ToggleNode(string id)
    {
        if (!ExpandedNodes.Remove(id))
            ExpandedNodes.Add(id);
    }

    // ---------- Grid Events ----------

    public async Task OnPageChangedAsync(int page)
        => await LoadOrgs(page, OrgList?.SortField(), OrgList?.IsAscending(), OrgList?.Search);

    public async Task OnSortAsync(HSortableHeaderSortArgs args)
    {
        SortField = args.SortBy;
        IsAsc = args.IsAscending;
        await SaveGridProfile();
        await LoadOrgs(OrgList?.Page ?? 0, args.SortBy, args.IsAscending, OrgList?.Search);
    }

    public async Task OnColumnsChanged() => await SaveGridProfile();

    public async Task OnSave(GridSettingsResult<OrganizationItem> grid)
    {
        Columns = grid.Columns;
        var pageSizeChanged = pageCount != grid.PageSize;
        pageCount = grid.PageSize;
        await SaveGridProfile();

        if (pageSizeChanged)
            await LoadOrgs(0, SortField, IsAsc, OrgList?.Search);
    }

    public async Task OnSearch()
    {
        // Tree mode shows the full hierarchy; searching switches to the flat grid
        // so the term actually filters (GetTreeAsync takes no search argument).
        if (ShowTreeView && !string.IsNullOrEmpty(SearchTerm))
            ShowTreeView = false;

        if (ShowTreeView)
            await LoadTreeData();
        else
            await LoadOrgs(0, OrgList?.SortField(), OrgList?.IsAscending(), string.IsNullOrEmpty(SearchTerm) ? null : SearchTerm);
    }

    public async Task OnClearSearch()
    {
        SearchTerm = string.Empty;
        await LoadOrgs(0, OrgList?.SortField(), OrgList?.IsAscending(), null);
    }

    private async Task OnApplyFilters()
    {
        // The active filter is a grid-only concept; the tree always renders the whole hierarchy.
        if (ShowTreeView && !string.IsNullOrEmpty(ActiveFilter))
            ShowTreeView = false;

        if (ShowTreeView)
            await LoadTreeData();
        else
            await LoadOrgs(0, OrgList?.SortField(), OrgList?.IsAscending(), OrgList?.Search);
    }

    // ---------- Preview ----------

    private Task OnRowClick(OrganizationItem org)
    {
        if (SelectedOrg?.Id == org.Id)
        {
            SelectedOrg = null;
        }
        else
        {
            SelectedOrg = org;
            PreviewExpanded = false;
        }
        return Task.CompletedTask;
    }

    private void ClosePreview()
    {
        SelectedOrg = null;
        PreviewExpanded = false;
    }

    private void ToggleExpand() => PreviewExpanded = !PreviewExpanded;

    private void OnPreviewKeyDown(KeyboardEventArgs e)
    {
        if (e.Key == "Escape") ClosePreview();
    }

    // ---------- Create Modal ----------

    private void ShowCreateModal()
    {
        SelectedParentId = string.Empty;
        EditItem = new OrganizationItem { Type = "Department" };
    }

    private void ShowCreateChildModal(OrganizationItem parent)
    {
        SelectedParentId = parent.Id;
        EditItem = new OrganizationItem { Type = "Department" };
    }

    private void CloseEditModal()
    {
        EditItem = null;
        SelectedParentId = null;
    }

    private async Task OnCreateOrg()
    {
        if (EditItem == null) return;

        await Host.ServiceSubmitAsync(
            async () => await OrgService.CreateAsync(EditItem, string.IsNullOrEmpty(SelectedParentId) ? null : SelectedParentId),
            success: _ =>
            {
                CloseEditModal();
            },
            sucessAsync: _ => RefreshCurrentView());
    }

    // ---------- Toggle Active ----------

    private async Task OnToggleActive(OrganizationItem org)
    {
        await Host.ServiceSubmitAsync(
            async () => await OrgService.ToggleActiveAsync(org.Id),
            success: _ =>
            {
                // The preview holds a stale copy of the row that was just toggled.
                if (SelectedOrg?.Id == org.Id) ClosePreview();
            },
            sucessAsync: _ => RefreshCurrentView());
    }

    // ---------- Move Modal ----------

    private void ShowMoveModal(OrganizationItem org)
    {
        MoveItem = org;
        MoveTargetId = string.Empty;
    }

    private void CloseMoveModal()
    {
        MoveItem = null;
        MoveTargetId = null;
    }

    private async Task OnConfirmMove()
    {
        if (MoveItem == null || string.IsNullOrEmpty(MoveTargetId)) return;

        await Host.ServiceSubmitAsync(
            async () => await OrgService.MoveAsync(MoveItem.Id, MoveTargetId),
            success: _ =>
            {
                CloseMoveModal();
                ClosePreview();
            },
            sucessAsync: _ => RefreshCurrentView());
    }

    // ---------- Helpers ----------

    private async Task RefreshCurrentView()
    {
        // The tree feeds both the create/move parent pickers and the tree view itself,
        // so keep it fresh even while the grid is showing.
        await LoadTreeData();

        if (!ShowTreeView)
            await LoadOrgs(OrgList?.Page ?? 0, OrgList?.SortField(), OrgList?.IsAscending(), OrgList?.Search);
    }
}

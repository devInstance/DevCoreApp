using DevInstance.BlazorToolkit.Components.DataGrid;
using DevInstance.BlazorToolkit.Services;
using DevInstance.DevCoreApp.Client.Desktop.Core.UI.Model.Grid;
using DevInstance.DevCoreApp.Client.Services.Core.GridProfiles;
using DevInstance.DevCoreApp.Client.Services.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.Settings;
using Microsoft.AspNetCore.Components;

namespace DevInstance.DevCoreApp.Client.Desktop.Core.UI.Components;

public partial class ConnectedAppList
{
    /// <summary>Every user's connected apps (needs <c>Admin.AccessTokens.Manage</c>) instead of the user's own.</summary>
    [Parameter] public bool AdminView { get; set; }

    [Inject] private IOAuthGrantService OwnGrants { get; set; } = default!;
    [Inject] private IOAuthGrantAdminService AllGrants { get; set; } = default!;
    [Inject] private IGridProfileService GridProfileService { get; set; } = default!;

    [CascadingParameter] private IServiceExecutionHost Host { get; set; } = default!;

    private PagedList<OAuthGrantItem>? GrantList { get; set; }
    private OAuthGrantItem? RevokingGrant { get; set; }

    private List<ColumnDescriptor<OAuthGrantItem>> Columns { get; set; } = new();

    private string GridName => AdminView ? "AdminConnectedApps" : "UserConnectedApps";
    private int pageCount = 10;
    private string SearchTerm { get; set; } = string.Empty;
    private string SortField { get; set; } = string.Empty;
    private bool IsAsc { get; set; } = true;

    protected override async Task OnInitializedAsync()
    {
        Columns = BuildColumns();
        await Host.ServiceReadAsync(
            async () => await GridProfileService.GetAsync(GridName),
            profile =>
            {
                if (profile != null)
                {
                    pageCount = profile.PageSize;
                    SortField = profile.SortField ?? string.Empty;
                    IsAsc = profile.IsAsc;
                    Columns = Columns.ApplyProfile(profile);
                }
            });
        await LoadAsync(0, SortField, IsAsc, null);
    }

    private List<ColumnDescriptor<OAuthGrantItem>> BuildColumns()
    {
        var columns = new List<ColumnDescriptor<OAuthGrantItem>>
        {
            new() { Label = "App", Field = "client", ValueSelector = g => g.ClientName, Width = "22%" },
        };
        if (AdminView)
        {
            columns.Add(new() { Label = "Owner", Field = "owner", ValueSelector = g => g.OwnerName ?? "", Width = "20%" });
        }
        columns.AddRange(new ColumnDescriptor<OAuthGrantItem>[]
        {
            new() { Label = "Organization", Field = "organization", ValueSelector = g => g.OrganizationName ?? "", IsSortable = false, Width = "18%" },
            new() { Label = "Connected", Field = "createdate", ValueSelector = g => LocalClock.Format(g.CreateDate, "yyyy-MM-dd"), Width = "12%" },
            new() { Label = "Last used", Field = "usedat", ValueSelector = g => LocalClock.Format(g.LastUsedAt, "yyyy-MM-dd", "Never"), Width = "14%" },
            new() { Label = "Status", Field = "status", ValueSelector = g => g.Status, IsSortable = false, Width = "110px" },
            new() { Label = "", Field = "actions", ValueSelector = g => g.Id, IsSortable = false, Width = "70px" },
        });
        return columns;
    }

    private async Task LoadAsync(int page, string? sortField, bool? isAsc, string? search)
    {
        string[]? sortBy = !string.IsNullOrEmpty(sortField) ? new[] { (isAsc == false ? "-" : "") + sortField } : null;
        await Host.ServiceReadAsync(
            async () => AdminView
                ? await AllGrants.GetGrantsAsync(pageCount, page, sortBy, search)
                : await OwnGrants.GetMyGrantsAsync(pageCount, page, sortBy, search),
            result => GrantList = result);
    }

    private async Task SaveGridProfile()
    {
        // Not through Host: it would flip Host.InProgress and flash the grid's loading rows.
        await GridProfileService.SaveAsync(new GridProfileItem
        {
            GridName = GridName,
            ProfileName = "Default",
            PageSize = pageCount,
            SortField = string.IsNullOrEmpty(SortField) ? null : SortField,
            IsAsc = IsAsc,
            Columns = Columns.ToColumnStates()
        });
    }

    private Task OnPageChangedAsync(int page) => LoadAsync(page, GrantList?.SortField(), GrantList?.IsAscending(), GrantList?.Search);

    private async Task OnSortAsync(HSortableHeaderSortArgs args)
    {
        SortField = args.SortBy;
        IsAsc = args.IsAscending;
        await SaveGridProfile();
        await LoadAsync(GrantList?.Page ?? 0, args.SortBy, args.IsAscending, GrantList?.Search);
    }

    private Task OnColumnsChanged() => SaveGridProfile();

    private async Task OnSave(GridSettingsResult<OAuthGrantItem> grid)
    {
        Columns = grid.Columns;
        var pageSizeChanged = pageCount != grid.PageSize;
        pageCount = grid.PageSize;
        await SaveGridProfile();
        if (pageSizeChanged)
        {
            await LoadAsync(0, SortField, IsAsc, null);
        }
    }

    private Task OnSearch() => LoadAsync(0, GrantList?.SortField(), GrantList?.IsAscending(), SearchTerm);

    private Task OnClearSearch()
    {
        SearchTerm = string.Empty;
        return LoadAsync(0, GrantList?.SortField(), GrantList?.IsAscending(), null);
    }

    private async Task ConfirmRevoke()
    {
        if (RevokingGrant == null) return;
        var id = RevokingGrant.Id;
        RevokingGrant = null;
        await Host.ServiceSubmitAsync(async () => AdminView
            ? await AllGrants.RevokeGrantAsync(id)
            : await OwnGrants.RevokeMyGrantAsync(id),
            sucessAsync: _ => LoadAsync(GrantList?.Page ?? 0, GrantList?.SortField(), GrantList?.IsAscending(), GrantList?.Search));
    }
}

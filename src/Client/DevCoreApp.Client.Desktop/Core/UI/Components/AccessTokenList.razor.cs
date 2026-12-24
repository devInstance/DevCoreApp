using DevInstance.BlazorToolkit.Components.DataGrid;
using DevInstance.BlazorToolkit.Services;
using DevInstance.DevCoreApp.Client.Desktop.Core.UI.Model.Grid;
using DevInstance.DevCoreApp.Client.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Client.Services.Core.GridProfiles;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.Settings;
using Microsoft.AspNetCore.Components;

namespace DevInstance.DevCoreApp.Client.Desktop.Core.UI.Components;

public partial class AccessTokenList
{
    /// <summary>Every user's tokens (needs <c>Admin.AccessTokens.Manage</c>) instead of the user's own.</summary>
    [Parameter] public bool AdminView { get; set; }

    /// <summary>Buttons shown above the grid, right-aligned (the "New token" button on the user page).</summary>
    [Parameter] public RenderFragment? Toolbar { get; set; }

    [Inject] private IPersonalAccessTokenService OwnTokens { get; set; } = default!;
    [Inject] private IPersonalAccessTokenAdminService AllTokens { get; set; } = default!;
    [Inject] private IGridProfileService GridProfileService { get; set; } = default!;

    [CascadingParameter] private IServiceExecutionHost Host { get; set; } = default!;

    private PagedList<PersonalAccessTokenItem>? TokenList { get; set; }
    private PersonalAccessTokenItem? RevokingToken { get; set; }

    private List<ColumnDescriptor<PersonalAccessTokenItem>> Columns { get; set; } = new();

    private string GridName => AdminView ? "AdminAccessTokens" : "UserAccessTokens";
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

    /// <summary>Reloads the first page — after the page created a token.</summary>
    public Task ReloadAsync() => LoadAsync(0, TokenList?.SortField() ?? SortField, TokenList?.IsAscending() ?? IsAsc, TokenList?.Search);

    private List<ColumnDescriptor<PersonalAccessTokenItem>> BuildColumns()
    {
        var columns = new List<ColumnDescriptor<PersonalAccessTokenItem>>
        {
            new() { Label = "Name", Field = "name", ValueSelector = t => t.Name, Width = "20%" },
            new() { Label = "Token", Field = "prefix", ValueSelector = t => t.Prefix, IsSortable = false, Width = "14%" },
        };
        if (AdminView)
        {
            columns.Add(new() { Label = "Owner", Field = "owner", ValueSelector = t => t.OwnerName ?? "", Width = "20%" });
        }
        columns.AddRange(new ColumnDescriptor<PersonalAccessTokenItem>[]
        {
            new() { Label = "Created", Field = "createdate", ValueSelector = t => LocalClock.Format(t.CreateDate, "yyyy-MM-dd"), Width = "12%" },
            new() { Label = "Expires", Field = "expiresat", ValueSelector = t => LocalClock.Format(t.ExpiresAt, "yyyy-MM-dd", "Never"), Width = "12%" },
            new() { Label = "Last used", Field = "usedat", ValueSelector = t => LocalClock.Format(t.LastUsedAt, "yyyy-MM-dd", "Never"), Width = "14%" },
            new() { Label = "Status", Field = "status", ValueSelector = t => t.Status, IsSortable = false, Width = "90px" },
            new() { Label = "", Field = "actions", ValueSelector = t => t.Id, IsSortable = false, Width = "70px" },
        });
        return columns;
    }

    private async Task LoadAsync(int page, string? sortField, bool? isAsc, string? search)
    {
        string[]? sortBy = !string.IsNullOrEmpty(sortField) ? new[] { (isAsc == false ? "-" : "") + sortField } : null;
        await Host.ServiceReadAsync(
            async () => AdminView
                ? await AllTokens.GetTokensAsync(pageCount, page, sortBy, search)
                : await OwnTokens.GetMyTokensAsync(pageCount, page, sortBy, search),
            result => TokenList = result);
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

    private Task OnPageChangedAsync(int page) => LoadAsync(page, TokenList?.SortField(), TokenList?.IsAscending(), TokenList?.Search);

    private async Task OnSortAsync(HSortableHeaderSortArgs args)
    {
        SortField = args.SortBy;
        IsAsc = args.IsAscending;
        await SaveGridProfile();
        await LoadAsync(TokenList?.Page ?? 0, args.SortBy, args.IsAscending, TokenList?.Search);
    }

    private Task OnColumnsChanged() => SaveGridProfile();

    private async Task OnSave(GridSettingsResult<PersonalAccessTokenItem> grid)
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

    private Task OnSearch() => LoadAsync(0, TokenList?.SortField(), TokenList?.IsAscending(), SearchTerm);

    private Task OnClearSearch()
    {
        SearchTerm = string.Empty;
        return LoadAsync(0, TokenList?.SortField(), TokenList?.IsAscending(), null);
    }

    private async Task ConfirmRevoke()
    {
        if (RevokingToken == null) return;
        var id = RevokingToken.Id;
        RevokingToken = null;
        await Host.ServiceSubmitAsync(async () => AdminView
            ? await AllTokens.RevokeTokenAsync(id)
            : await OwnTokens.RevokeMyTokenAsync(id),
            sucessAsync: _ => LoadAsync(TokenList?.Page ?? 0, TokenList?.SortField(), TokenList?.IsAscending(), TokenList?.Search));
    }
}

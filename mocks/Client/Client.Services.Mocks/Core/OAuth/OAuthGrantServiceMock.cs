using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Client.Services.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Common.Tools;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Client.Services.Mocks.Core.OAuth;

/// <summary>In-memory connected apps for the Desktop's no-server mode; both the own and the admin view.</summary>
[BlazorServiceMock]
public class OAuthGrantServiceMock : IOAuthGrantService, IOAuthGrantAdminService
{
    private const string MyName = "Demo User";
    private readonly List<OAuthGrantItem> _grants;
    private readonly int delay = 300;

    public OAuthGrantServiceMock()
    {
        var now = DateTime.UtcNow;
        _grants = new List<OAuthGrantItem>
        {
            Make("Claude", "https://claude.ai", "Acme Corp", now.AddDays(-12), now.AddMinutes(-40), MyName),
            Make("MCP Inspector", null, "Acme Corp / East Region", now.AddDays(-3), null, MyName),
            Make("Claude", "https://claude.ai", "Acme Corp", now.AddDays(-30), now.AddDays(-1), "Jane Smith"),
        };
    }

    private static OAuthGrantItem Make(string client, string? uri, string organization, DateTime created, DateTime? used, string owner) => new()
    {
        Id = IdGenerator.New(),
        ClientName = client,
        ClientUri = uri,
        OrganizationName = organization,
        Scope = "mcp",
        CreateDate = created,
        LastUsedAt = used,
        OwnerName = owner,
        OwnerEmail = owner.Replace(' ', '.').ToLowerInvariant() + "@example.com",
    };

    private static PagedList<OAuthGrantItem> Page(IEnumerable<OAuthGrantItem> source, int top, int page, string[]? sortBy, string? search)
    {
        var rows = source.Where(g => string.IsNullOrWhiteSpace(search) || SearchTokens.Matches(search, g.ClientName, g.OwnerName, g.OwnerEmail))
            .OrderByDescending(g => g.CreateDate).ToList();
        return PagedList.Create(rows.Skip(page * top).Take(top).ToArray(), rows.Count, top, page, sortBy, search);
    }

    public async Task<ServiceActionResult<PagedList<OAuthGrantItem>>> GetMyGrantsAsync(int top, int page, string[]? sortBy = null, string? search = null)
    {
        await Task.Delay(delay);
        return ServiceActionResult<PagedList<OAuthGrantItem>>.OK(Page(_grants.Where(g => g.OwnerName == MyName), top, page, sortBy, search));
    }

    public async Task<ServiceActionResult<PagedList<OAuthGrantItem>>> GetGrantsAsync(int top, int page, string[]? sortBy = null, string? search = null)
    {
        await Task.Delay(delay);
        return ServiceActionResult<PagedList<OAuthGrantItem>>.OK(Page(_grants, top, page, sortBy, search));
    }

    public Task<ServiceActionResult<OAuthGrantItem>> RevokeMyGrantAsync(string id) => RevokeGrantAsync(id);

    public async Task<ServiceActionResult<OAuthGrantItem>> RevokeGrantAsync(string id)
    {
        await Task.Delay(delay);
        var grant = _grants.First(g => g.Id == id);
        grant.RevokedAt ??= DateTime.UtcNow;
        grant.Status = OAuthGrantStatus.Revoked;
        return ServiceActionResult<OAuthGrantItem>.OK(grant);
    }
}

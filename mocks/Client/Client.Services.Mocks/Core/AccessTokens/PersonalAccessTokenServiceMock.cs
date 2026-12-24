using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Client.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.WebServiceToolkit.Common.Tools;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Client.Services.Mocks.Core.AccessTokens;

/// <summary>In-memory tokens for the Desktop's no-server mode; both the own and the admin view.</summary>
[BlazorServiceMock]
public class PersonalAccessTokenServiceMock : IPersonalAccessTokenService, IPersonalAccessTokenAdminService
{
    private const string MyName = "Demo User";
    private readonly List<PersonalAccessTokenItem> _tokens;
    private readonly int delay = 300;

    public PersonalAccessTokenServiceMock()
    {
        var now = DateTime.UtcNow;
        _tokens = new List<PersonalAccessTokenItem>
        {
            Make("Claude Desktop", now.AddDays(-20), now.AddDays(70), now.AddMinutes(-15), MyName),
            Make("Cursor", now.AddDays(-90), null, now.AddDays(-3), MyName),
            Make("Old laptop", now.AddDays(-200), now.AddDays(-20), now.AddDays(-25), MyName),
            Make("Reporting agent", now.AddDays(-5), now.AddDays(25), null, "Jane Smith"),
        };
        _tokens[^2].Status = PersonalAccessTokenStatus.Expired;
    }

    private static PersonalAccessTokenItem Make(string name, DateTime created, DateTime? expires, DateTime? used, string owner) => new()
    {
        Id = IdGenerator.New(),
        Name = name,
        Prefix = "pat_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4)),
        CreateDate = created,
        ExpiresAt = expires,
        LastUsedAt = used,
        OwnerName = owner,
        OwnerEmail = owner.Replace(' ', '.').ToLowerInvariant() + "@example.com",
    };

    private static PagedList<PersonalAccessTokenItem> Page(IEnumerable<PersonalAccessTokenItem> source, int top, int page, string[]? sortBy, string? search)
    {
        var rows = source.Where(t => string.IsNullOrWhiteSpace(search) || SearchTokens.Matches(search, t.Name, t.Prefix, t.OwnerName))
            .OrderByDescending(t => t.CreateDate).ToList();
        return PagedList.Create(rows.Skip(page * top).Take(top).ToArray(), rows.Count, top, page, sortBy, search);
    }

    public async Task<ServiceActionResult<PagedList<PersonalAccessTokenItem>>> GetMyTokensAsync(int top, int page, string[]? sortBy = null, string? search = null)
    {
        await Task.Delay(delay);
        return ServiceActionResult<PagedList<PersonalAccessTokenItem>>.OK(Page(_tokens.Where(t => t.OwnerName == MyName), top, page, sortBy, search));
    }

    public async Task<ServiceActionResult<PagedList<PersonalAccessTokenItem>>> GetTokensAsync(int top, int page, string[]? sortBy = null, string? search = null)
    {
        await Task.Delay(delay);
        return ServiceActionResult<PagedList<PersonalAccessTokenItem>>.OK(Page(_tokens, top, page, sortBy, search));
    }

    public async Task<ServiceActionResult<PersonalAccessTokenCreateResult>> CreateMyTokenAsync(PersonalAccessTokenCreateRequest request)
    {
        await Task.Delay(delay);
        var plain = "pat_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var item = Make(request.Name, DateTime.UtcNow, request.ExpiresInDays is int d ? DateTime.UtcNow.AddDays(d) : null, null, MyName);
        item.Prefix = plain[..12];
        _tokens.Add(item);
        return ServiceActionResult<PersonalAccessTokenCreateResult>.OK(new PersonalAccessTokenCreateResult { Token = item, PlainTextToken = plain });
    }

    public Task<ServiceActionResult<PersonalAccessTokenItem>> RevokeMyTokenAsync(string id) => RevokeTokenAsync(id);

    public async Task<ServiceActionResult<PersonalAccessTokenItem>> RevokeTokenAsync(string id)
    {
        await Task.Delay(delay);
        var token = _tokens.First(t => t.Id == id);
        token.RevokedAt ??= DateTime.UtcNow;
        token.Status = PersonalAccessTokenStatus.Revoked;
        return ServiceActionResult<PersonalAccessTokenItem>.OK(token);
    }
}

using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DevInstance.DevCoreApp.Server.Api.Core.Controllers;

/// <summary>
/// The signed-in user's own personal access tokens — the credentials an AI client presents to the
/// MCP endpoint. No permission beyond being signed in: a token can do only what its owner can.
/// </summary>
[Route("api/me/access-tokens")]
[Authorize]
public class MyAccessTokensController : ApiControllerBase
{
    private readonly IPersonalAccessTokenService _service;

    public MyAccessTokensController(IPersonalAccessTokenService service) => _service = service;

    [HttpGet]
    public Task<ActionResult<PagedList<PersonalAccessTokenItem>>> GetListAsync([FromQuery] ListQuery query)
        => HandleServiceAsync(() => _service.GetMyTokensAsync(query.Top, query.Page, query.SortBy, query.Search));

    /// <summary>The plaintext token is only in this response; it is never retrievable again.</summary>
    [HttpPost]
    public Task<ActionResult<PersonalAccessTokenCreateResult>> CreateAsync([FromBody] PersonalAccessTokenCreateRequest request)
        => HandleServiceAsync(() => _service.CreateMyTokenAsync(request));

    [HttpPost("{id}/revoke")]
    public Task<ActionResult<PersonalAccessTokenItem>> RevokeAsync(string id)
        => HandleServiceAsync(() => _service.RevokeMyTokenAsync(id));
}

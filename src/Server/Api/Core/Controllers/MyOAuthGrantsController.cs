using DevInstance.DevCoreApp.Server.Services.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DevInstance.DevCoreApp.Server.Api.Core.Controllers;

/// <summary>The signed-in user's own connected apps (OAuth grants).</summary>
[Route("api/me/oauth-grants")]
[Authorize]
public class MyOAuthGrantsController : ApiControllerBase
{
    private readonly IOAuthGrantService _service;

    public MyOAuthGrantsController(IOAuthGrantService service) => _service = service;

    [HttpGet]
    public Task<ActionResult<PagedList<OAuthGrantItem>>> GetListAsync([FromQuery] ListQuery query)
        => HandleServiceAsync(() => _service.GetMyGrantsAsync(query.Top, query.Page, query.SortBy, query.Search));

    [HttpPost("{id}/revoke")]
    public Task<ActionResult<OAuthGrantItem>> RevokeAsync(string id)
        => HandleServiceAsync(() => _service.RevokeMyGrantAsync(id));
}

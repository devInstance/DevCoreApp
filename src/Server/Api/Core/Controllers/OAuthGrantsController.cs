using DevInstance.DevCoreApp.Server.Services.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DevInstance.DevCoreApp.Server.Api.Core.Controllers;

/// <summary>Every user's connected apps in the administrator's organizations; same permission as access tokens.</summary>
[Route("api/oauth-grants")]
[Authorize(Policy = PermissionDefinitions.Admin.AccessTokens.Manage)]
public class OAuthGrantsController : ApiControllerBase
{
    private readonly IOAuthGrantAdminService _service;

    public OAuthGrantsController(IOAuthGrantAdminService service) => _service = service;

    [HttpGet]
    public Task<ActionResult<PagedList<OAuthGrantItem>>> GetListAsync([FromQuery] ListQuery query)
        => HandleServiceAsync(() => _service.GetGrantsAsync(query.Top, query.Page, query.SortBy, query.Search));

    [HttpPost("{id}/revoke")]
    public Task<ActionResult<OAuthGrantItem>> RevokeAsync(string id)
        => HandleServiceAsync(() => _service.RevokeGrantAsync(id));
}

using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DevInstance.DevCoreApp.Server.Api.Core.Controllers;

/// <summary>Every user's tokens in the organizations the administrator can see.</summary>
[Route("api/access-tokens")]
[Authorize(Policy = PermissionDefinitions.Admin.AccessTokens.Manage)]
public class AccessTokensController : ApiControllerBase
{
    private readonly IPersonalAccessTokenAdminService _service;

    public AccessTokensController(IPersonalAccessTokenAdminService service) => _service = service;

    [HttpGet]
    public Task<ActionResult<PagedList<PersonalAccessTokenItem>>> GetListAsync([FromQuery] ListQuery query)
        => HandleServiceAsync(() => _service.GetTokensAsync(query.Top, query.Page, query.SortBy, query.Search));

    [HttpPost("{id}/revoke")]
    public Task<ActionResult<PersonalAccessTokenItem>> RevokeAsync(string id)
        => HandleServiceAsync(() => _service.RevokeTokenAsync(id));
}

using DevInstance.DevCoreApp.Server.Services.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Model.Core.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DevInstance.DevCoreApp.Server.Api.Core.Controllers;

/// <summary>
/// The Desktop consent page's half of the MCP OAuth flow (docs/mcp-oauth-plan.md §4.5): what a pending
/// authorization request asks for, and the signed-in user's answer. The anonymous protocol endpoints
/// are in <c>Core/OAuth</c>. No permission beyond being signed in: a connection can do only what its
/// owner can.
/// </summary>
[Route("api/oauth/requests")]
[Authorize]
public class OAuthConsentController : ApiControllerBase
{
    private readonly IOAuthAuthorizationService _service;

    public OAuthConsentController(IOAuthAuthorizationService service) => _service = service;

    [HttpGet("{id}")]
    public Task<ActionResult<OAuthConsentItem>> GetAsync(string id)
        => HandleServiceAsync(() => _service.GetConsentAsync(id));

    /// <summary>Returns the client's redirect URL with the authorization code; the page navigates to it.</summary>
    [HttpPost("{id}/approve")]
    public Task<ActionResult<OAuthConsentResult>> ApproveAsync(string id, [FromBody] OAuthConsentApproval approval)
        => HandleServiceAsync(() => _service.ApproveAsync(id, approval));

    [HttpPost("{id}/deny")]
    public Task<ActionResult<OAuthConsentResult>> DenyAsync(string id)
        => HandleServiceAsync(() => _service.DenyAsync(id));
}

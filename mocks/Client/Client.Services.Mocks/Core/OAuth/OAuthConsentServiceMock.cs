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

/// <summary>
/// The consent page with no server: any request id shows a pending request from "Claude". Approve and
/// deny return the page itself as the redirect, so the mock never leaves the app.
/// </summary>
[BlazorServiceMock]
public class OAuthConsentServiceMock : IOAuthConsentService
{
    private readonly int delay = 300;

    public async Task<ServiceActionResult<OAuthConsentItem>> GetConsentAsync(string requestId)
    {
        await Task.Delay(delay);
        return ServiceActionResult<OAuthConsentItem>.OK(new OAuthConsentItem
        {
            RequestId = requestId,
            ClientName = "Claude",
            ClientUri = "https://claude.ai",
            RedirectHost = "claude.ai",
            Scope = "mcp",
            ExpiresAt = DateTime.UtcNow.AddMinutes(10),
            Organizations = new List<OAuthConsentOrganization>
            {
                new() { Id = IdGenerator.New(), Name = "Acme Corp", IsPrimary = true },
                new() { Id = IdGenerator.New(), Name = "Acme Corp / East Region" },
            }
        });
    }

    public async Task<ServiceActionResult<OAuthConsentResult>> ApproveAsync(string requestId, OAuthConsentApproval approval)
    {
        await Task.Delay(delay);
        return ServiceActionResult<OAuthConsentResult>.OK(new OAuthConsentResult { RedirectUrl = "user/access-tokens" });
    }

    public async Task<ServiceActionResult<OAuthConsentResult>> DenyAsync(string requestId)
    {
        await Task.Delay(delay);
        return ServiceActionResult<OAuthConsentResult>.OK(new OAuthConsentResult { RedirectUrl = "" });
    }
}

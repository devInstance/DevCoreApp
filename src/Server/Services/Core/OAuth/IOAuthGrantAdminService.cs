using System.Linq;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Services;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;
using DevInstance.DevCoreApp.Server.Database.Core.Data.Queries;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Database.Queries.Extensions;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>
/// Every user's OAuth connections in the organizations the caller can see
/// (<c>api/oauth-grants</c>, <c>Admin.AccessTokens.Manage</c>). Scoping is the organization query filter.
/// </summary>
public interface IOAuthGrantAdminService
{
    Task<ServiceActionResult<PagedList<OAuthGrantItem>>> GetGrantsAsync(int top, int page, string[]? sortBy = null, string? search = null);

    Task<ServiceActionResult<OAuthGrantItem>> RevokeGrantAsync(string id);
}

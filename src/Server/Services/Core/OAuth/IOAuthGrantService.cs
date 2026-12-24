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

/// <summary>The signed-in user's own OAuth connections — "connected apps" (<c>api/me/oauth-grants</c>).</summary>
public interface IOAuthGrantService
{
    Task<ServiceActionResult<PagedList<OAuthGrantItem>>> GetMyGrantsAsync(int top, int page, string[]? sortBy = null, string? search = null);

    /// <summary>Disconnects one of the current user's apps: every token of the grant stops working at once.</summary>
    Task<ServiceActionResult<OAuthGrantItem>> RevokeMyGrantAsync(string id);
}

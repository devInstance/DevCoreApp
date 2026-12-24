using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>Who a valid OAuth access token authenticates as.</summary>
public sealed record OAuthAccessTokenIdentity(
    Guid ApplicationUserId,
    string UserName,
    IReadOnlyList<string> Roles,
    string GrantId,
    Guid OrganizationId,
    string ClientName);

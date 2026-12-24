using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;

/// <summary>Who a valid personal access token authenticates as.</summary>
public sealed record PersonalAccessTokenIdentity(
    Guid ApplicationUserId,
    string UserName,
    IReadOnlyList<string> Roles,
    string TokenId,
    Guid OrganizationId);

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

/// <summary>Turns a presented OAuth access token (<c>oat_…</c>) into the identity it authenticates as.</summary>
public interface IOAuthAccessTokenValidator
{
    Task<OAuthAccessTokenValidationResult> ValidateAsync(string token);
}

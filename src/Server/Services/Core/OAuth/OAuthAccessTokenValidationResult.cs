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

public sealed record OAuthAccessTokenValidationResult(OAuthAccessTokenIdentity? Identity, string? FailureReason)
{
    public bool Succeeded => Identity != null;
    public static OAuthAccessTokenValidationResult Fail(string reason) => new(null, reason);
}

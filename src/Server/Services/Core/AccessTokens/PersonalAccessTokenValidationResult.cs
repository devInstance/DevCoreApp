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

public sealed record PersonalAccessTokenValidationResult(PersonalAccessTokenIdentity? Identity, string? FailureReason)
{
    public bool Succeeded => Identity != null;
    public static PersonalAccessTokenValidationResult Fail(string reason) => new(null, reason);
}

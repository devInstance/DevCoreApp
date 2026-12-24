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

/// <summary>
/// Turns a presented personal access token into the identity it authenticates as. Used by the
/// authentication handler, before there is a signed-in user.
/// </summary>
public interface IPersonalAccessTokenValidator
{
    Task<PersonalAccessTokenValidationResult> ValidateAsync(string token);
}

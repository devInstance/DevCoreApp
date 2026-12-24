using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using Microsoft.AspNetCore.Identity;

namespace DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;

/// <summary>
/// The checks every token bound to a user and an organization must pass on each use, whatever kind
/// of token it is (personal access token, OAuth access token): the owner exists, is not locked out,
/// and can still see the token's organization — so removing a user from an organization disables
/// their tokens for it without anyone revoking them.
/// </summary>
public interface ITokenOwnerVerifier
{
    Task<TokenOwnerVerification> VerifyAsync(Guid applicationUserId, Guid organizationId);
}

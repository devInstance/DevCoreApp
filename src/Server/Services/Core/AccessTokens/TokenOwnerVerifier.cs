using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using Microsoft.AspNetCore.Identity;

namespace DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;

[BlazorService]
public class TokenOwnerVerifier : ITokenOwnerVerifier
{
    private readonly UserManager<ApplicationUser> userManager;
    private readonly IOrganizationContextResolver organizationResolver;

    public TokenOwnerVerifier(UserManager<ApplicationUser> userManager, IOrganizationContextResolver organizationResolver)
    {
        this.userManager = userManager;
        this.organizationResolver = organizationResolver;
    }

    public async Task<TokenOwnerVerification> VerifyAsync(Guid applicationUserId, Guid organizationId)
    {
        var user = await userManager.FindByIdAsync(applicationUserId.ToString());
        if (user == null)
        {
            return new(null, "Token owner not found.");
        }
        if (await userManager.IsLockedOutAsync(user))
        {
            return new(null, "Token owner is locked out.");
        }

        var organizations = await organizationResolver.ResolveAsync(user.Id);
        if (!organizations.VisibleOrganizationIds.Contains(organizationId))
        {
            return new(null, "Token owner no longer has access to its organization.");
        }

        var roles = await userManager.GetRolesAsync(user);
        return new(new TokenOwner(user.Id, user.Email ?? user.UserName ?? string.Empty, roles.ToList()), null);
    }
}

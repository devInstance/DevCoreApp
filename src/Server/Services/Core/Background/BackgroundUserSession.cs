using System.Security.Claims;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DevInstance.DevCoreApp.Server.Services.Core.Background;

[BlazorService]
public class BackgroundUserSession : IBackgroundUserSession
{
    private readonly IQueryRepository repository;
    private readonly UserManager<ApplicationUser> userManager;
    private readonly IClaimsTransformation claimsTransformation;
    private readonly BackgroundAuthorizationContext authorizationContext;
    private readonly BackgroundOperationContext operationContext;

    public BackgroundUserSession(IQueryRepository repository,
                                 UserManager<ApplicationUser> userManager,
                                 IClaimsTransformation claimsTransformation,
                                 BackgroundAuthorizationContext authorizationContext,
                                 BackgroundOperationContext operationContext)
    {
        this.repository = repository;
        this.userManager = userManager;
        this.claimsTransformation = claimsTransformation;
        this.authorizationContext = authorizationContext;
        this.operationContext = operationContext;
    }

    public async Task ActAsAsync(Guid userProfileId)
    {
        var profile = await repository.GetUserProfilesQuery(null!).ById(userProfileId).Select().FirstOrDefaultAsync();
        var user = profile == null ? null : await userManager.FindByIdAsync(profile.ApplicationUserId.ToString());
        if (user == null)
            throw new InvalidOperationException("The user who started this task no longer exists.");

        var identity = new ClaimsIdentity("Background");
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()));
        foreach (var role in await userManager.GetRolesAsync(user))
            identity.AddClaim(new Claim(ClaimTypes.Role, role));

        authorizationContext.User = await claimsTransformation.TransformAsync(new ClaimsPrincipal(identity));
        authorizationContext.CurrentProfile = profile!;
        operationContext.UserId = profile!.Id;
    }
}

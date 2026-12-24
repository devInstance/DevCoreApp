using DevInstance.DevCoreApp.Shared.Model.Core.FeatureFlags;
using DevInstance.DevCoreApp.Shared.Model.Core.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace DevInstance.DevCoreApp.Client.Services.Core.Auth;

/// <summary>
/// Client twin of the server's PermissionPolicyProvider: any policy named like a permission key
/// (<c>Module.Entity.Action</c>) requires that <see cref="PermissionClaims.Type"/> claim. No policy
/// registration per permission, on either side. A policy named <c>Feature:&lt;name&gt;</c> requires the
/// <see cref="FeatureClaims.Type"/> claim of that feature flag (client only — the server checks flags itself).
/// </summary>
public sealed class ClientPermissionPolicyProvider : DefaultAuthorizationPolicyProvider
{
    public ClientPermissionPolicyProvider(IOptions<AuthorizationOptions> options) : base(options) { }

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        var policy = await base.GetPolicyAsync(policyName);
        if (policy == null && policyName.StartsWith(FeatureClaims.PolicyPrefix, StringComparison.Ordinal))
        {
            return new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireClaim(FeatureClaims.Type, policyName[FeatureClaims.PolicyPrefix.Length..])
                .Build();
        }

        if (policy != null || !policyName.Contains('.'))
        {
            return policy;
        }

        return new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireClaim(PermissionClaims.Type, policyName)
            .Build();
    }
}

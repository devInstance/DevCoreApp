using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Shared.Model.Core.OAuth;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;

public static class OAuthGrantDecorators
{
    public static OAuthGrantItem ToView(this OAuthGrant grant)
    {
        return new OAuthGrantItem
        {
            Id = grant.PublicId,
            ClientName = grant.OAuthClient?.ClientName ?? string.Empty,
            ClientUri = grant.OAuthClient?.ClientUri,
            OrganizationName = grant.Organization?.Name,
            Scope = grant.Scope,
            CreateDate = grant.CreateDate,
            LastUsedAt = grant.LastUsedAt,
            RevokedAt = grant.RevokedAt,
            Status = grant.RevokedAt.HasValue ? OAuthGrantStatus.Revoked : OAuthGrantStatus.Active,
            OwnerName = grant.UserProfile != null
                ? $"{grant.UserProfile.FirstName} {grant.UserProfile.LastName}".Trim()
                : null,
            OwnerEmail = grant.UserProfile?.Email
        };
    }
}

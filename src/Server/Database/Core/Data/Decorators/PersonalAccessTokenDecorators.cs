using System;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;

namespace DevInstance.DevCoreApp.Server.Database.Core.Data.Decorators;

public static class PersonalAccessTokenDecorators
{
    /// <param name="now">UTC now, to decide <see cref="PersonalAccessTokenItem.Status"/>.</param>
    public static PersonalAccessTokenItem ToView(this PersonalAccessToken token, DateTime now)
    {
        return new PersonalAccessTokenItem
        {
            Id = token.PublicId,
            Name = token.Name,
            Prefix = token.Prefix,
            ExpiresAt = token.ExpiresAt,
            LastUsedAt = token.LastUsedAt,
            CreateDate = token.CreateDate,
            RevokedAt = token.RevokedAt,
            Status = token.RevokedAt.HasValue ? PersonalAccessTokenStatus.Revoked
                : token.ExpiresAt.HasValue && token.ExpiresAt.Value <= now ? PersonalAccessTokenStatus.Expired
                : PersonalAccessTokenStatus.Active,
            OwnerName = token.UserProfile != null
                ? $"{token.UserProfile.FirstName} {token.UserProfile.LastName}".Trim()
                : null,
            OwnerEmail = token.UserProfile?.Email
        };
    }
}

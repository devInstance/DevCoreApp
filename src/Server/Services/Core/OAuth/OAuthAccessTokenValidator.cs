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

/// <summary>
/// The OAuth counterpart of <see cref="PersonalAccessTokenValidator"/>: the token must exist, be an
/// unexpired access token of a grant that is not revoked, from a client that is still registered,
/// and its owner must pass <see cref="ITokenOwnerVerifier"/> for the grant's organization.
///
/// Runs before authentication completes, when no organization is known yet, so it reads in system scope:
/// the lookup by hash spans every organization.
/// </summary>
[BlazorService]
public class OAuthAccessTokenValidator : IOAuthAccessTokenValidator
{
    /// <summary>A grant's <c>LastUsedAt</c> is rewritten at most this often.</summary>
    public static readonly TimeSpan LastUsedResolution = TimeSpan.FromMinutes(1);

    private readonly IQueryRepositoryFactory repositoryFactory;
    private readonly ITokenOwnerVerifier ownerVerifier;
    private readonly ITimeProvider timeProvider;
    private readonly IScopeLog log;

    public OAuthAccessTokenValidator(IQueryRepositoryFactory repositoryFactory,
                                     ITokenOwnerVerifier ownerVerifier,
                                     ITimeProvider timeProvider,
                                     IScopeManager logManager)
    {
        this.repositoryFactory = repositoryFactory;
        this.ownerVerifier = ownerVerifier;
        this.timeProvider = timeProvider;
        log = logManager.CreateLogger(this);
    }

    public async Task<OAuthAccessTokenValidationResult> ValidateAsync(string token)
    {
        using var l = log.TraceScope();

        if (!OAuthTokenFormat.LooksLikeAccessToken(token))
        {
            return OAuthAccessTokenValidationResult.Fail("Malformed access token.");
        }

        await using var repo = repositoryFactory.CreateSystem();
        var record = await repo.GetOAuthTokenQuery(null!).WithGrant().ByTokenHash(OAuthTokenFormat.Hash(token)).Select().FirstOrDefaultAsync();

        var now = timeProvider.CurrentTime;
        var grant = record?.OAuthGrant;
        if (record == null || record.Kind != Database.Core.Models.OAuthTokenKind.Access || grant == null)
        {
            return OAuthAccessTokenValidationResult.Fail("Unknown access token.");
        }
        if (record.ExpiresAt <= now)
        {
            return OAuthAccessTokenValidationResult.Fail("Access token has expired.");
        }
        if (grant.RevokedAt.HasValue || !grant.IsActive)
        {
            return OAuthAccessTokenValidationResult.Fail("The connection has been revoked.");
        }
        if (grant.OAuthClient == null || !grant.OAuthClient.IsActive)
        {
            return OAuthAccessTokenValidationResult.Fail("The client is no longer registered.");
        }
        if (grant.UserProfile == null)
        {
            return OAuthAccessTokenValidationResult.Fail("Access token owner not found.");
        }

        var verification = await ownerVerifier.VerifyAsync(grant.UserProfile.ApplicationUserId, grant.OrganizationId);
        if (!verification.Succeeded)
        {
            return OAuthAccessTokenValidationResult.Fail(verification.FailureReason!);
        }

        // Best effort: a failure to record use must not fail the request.
        try
        {
            await repo.GetOAuthGrantQuery(null!).TouchLastUsedAsync(grant.Id, now, now - LastUsedResolution);
        }
        catch (Exception ex)
        {
            l.W($"Could not record use of OAuth grant {grant.PublicId}: {ex.GetType().Name}");
        }

        var owner = verification.Owner!;
        return new OAuthAccessTokenValidationResult(new OAuthAccessTokenIdentity(
            owner.ApplicationUserId,
            owner.UserName,
            owner.Roles,
            grant.PublicId,
            grant.OrganizationId,
            grant.OAuthClient.ClientName), null);
    }
}

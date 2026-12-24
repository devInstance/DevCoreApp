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
/// A token is accepted only when every one of these still holds: it exists, is not revoked or
/// expired, and its owner passes <see cref="ITokenOwnerVerifier"/> (exists, not locked out, can still
/// see the token's organization).
///
/// Runs before authentication completes, so the organization query filter is not yet in force (no
/// visible organizations ⇒ no filter): the lookup by hash spans every organization, as it must.
/// </summary>
[BlazorService]
public class PersonalAccessTokenValidator : IPersonalAccessTokenValidator
{
    /// <summary><c>LastUsedAt</c> is rewritten at most this often per token.</summary>
    public static readonly TimeSpan LastUsedResolution = TimeSpan.FromMinutes(1);

    private readonly IQueryRepositoryFactory repositoryFactory;
    private readonly ITokenOwnerVerifier ownerVerifier;
    private readonly ITimeProvider timeProvider;
    private readonly IScopeLog log;

    public PersonalAccessTokenValidator(IQueryRepositoryFactory repositoryFactory,
                                        ITokenOwnerVerifier ownerVerifier,
                                        ITimeProvider timeProvider,
                                        IScopeManager logManager)
    {
        this.repositoryFactory = repositoryFactory;
        this.ownerVerifier = ownerVerifier;
        this.timeProvider = timeProvider;
        log = logManager.CreateLogger(this);
    }

    public async Task<PersonalAccessTokenValidationResult> ValidateAsync(string token)
    {
        using var l = log.TraceScope();

        if (!PersonalAccessTokenFormat.LooksLikeToken(token))
        {
            return PersonalAccessTokenValidationResult.Fail("Malformed access token.");
        }

        await using var repo = repositoryFactory.Create();
        var query = repo.GetPersonalAccessTokenQuery(null!);
        var record = await query.Clone().WithOwner().ByTokenHash(PersonalAccessTokenFormat.Hash(token)).Select().FirstOrDefaultAsync();

        var now = timeProvider.CurrentTime;
        if (record == null || !record.IsActive)
        {
            return PersonalAccessTokenValidationResult.Fail("Unknown access token.");
        }
        if (record.RevokedAt.HasValue)
        {
            return PersonalAccessTokenValidationResult.Fail("Access token has been revoked.");
        }
        if (record.ExpiresAt.HasValue && record.ExpiresAt.Value <= now)
        {
            return PersonalAccessTokenValidationResult.Fail("Access token has expired.");
        }
        if (record.UserProfile == null)
        {
            return PersonalAccessTokenValidationResult.Fail("Access token owner not found.");
        }

        var verification = await ownerVerifier.VerifyAsync(record.UserProfile.ApplicationUserId, record.OrganizationId);
        if (!verification.Succeeded)
        {
            return PersonalAccessTokenValidationResult.Fail(verification.FailureReason!);
        }
        var owner = verification.Owner!;

        // Best effort: a failure to record use must not fail the request.
        try
        {
            await query.TouchLastUsedAsync(record.Id, now, now - LastUsedResolution);
        }
        catch (Exception ex)
        {
            l.W($"Could not record use of access token {record.PublicId}: {ex.GetType().Name}");
        }

        return new PersonalAccessTokenValidationResult(new PersonalAccessTokenIdentity(
            owner.ApplicationUserId,
            owner.UserName,
            owner.Roles,
            record.PublicId,
            record.OrganizationId), null);
    }
}

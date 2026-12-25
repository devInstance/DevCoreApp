# Feature flags

A flag turns a feature on or off without a deployment: for everyone, for one organization, for some users, or for a percentage of
users. Manage flags at `/admin/feature-flags`.

## Check a flag

| Where | How |
|---|---|
| Service | `await featureFlags.IsEnabledAsync("Reports")` (`IFeatureFlagService`) |
| Controller or action | `[RequireFeature("Reports")]` |
| Page or markup in a client | `<AuthorizeView Policy="@FeatureClaims.Policy("Reports")">`, or the same policy in `[Authorize]` |

**The client check only hides things.** `api/me` lists the flags that are on for the user, and the client turns them into claims. It
sees a change when it next loads `api/me`. Always protect the endpoint too.

Keep flag names in constants.

## Which value wins

1. No flag with that name: off.
2. The user is in `AllowedUsers` of any record with that name: **on**, even when the flag is off. An entry is the user's public
   id or internal profile id.
3. A record for the user's primary organization: its `IsEnabled`.
4. The global record is off or missing: off.
5. The global record has a `RolloutPercentage` between 1 and 99: on for that share of users. The same user always gets the same
   answer. Without a signed-in user it is off.
6. Otherwise: on, or off when the percentage is 0.

A percentage on an organization's record is ignored.

## Reserved names

`Mcp` is not a record. It is on when `Mcp:Enabled` is set, and a record with that name does not reach the client.

## Permissions

`Admin.FeatureFlags.View`, `.Create`, `.Edit` and `.Delete`. The API checks each one.

Administrators manage the records of their visible organizations. Records without an organization apply to everyone, so they are for
[system administrators](OperationContext.md#administration-scope).

## Caching

Values are cached in memory for five minutes. Changes on the admin page clear the cache of that server at once. With several
servers, the others follow within five minutes. A change made directly in the database also takes up to five minutes.

With server mocks every flag is off.

## Files

| Part | File |
|---|---|
| Evaluation | `src/Server/Services/Core/FeatureFlags/FeatureFlagService.cs` |
| Admin service | `src/Server/Services/Core/FeatureFlags/FeatureFlagAdminService.cs` |
| `[RequireFeature]` | `src/Server/Api/Core/Controllers/RequireFeatureAttribute.cs` |
| Claims and policy name | `src/Shared/Model/Core/FeatureFlags/FeatureClaims.cs` |
| Client policies | `src/Client/Client.Services/Core/Auth/ClientPermissionPolicyProvider.cs` |
| Admin page | `src/Client/DevCoreApp.Client.Desktop/Core/UI/Pages/Admin/FeatureFlagsPage.razor` |

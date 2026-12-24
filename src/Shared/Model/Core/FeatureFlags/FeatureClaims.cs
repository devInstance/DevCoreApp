// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Shared.Model.Core.FeatureFlags;

/// <summary>
/// Feature flags as the WASM clients see them. <c>GET api/me</c> returns the flags that are on for
/// the user (<c>CurrentUserItem.Features</c>); the client adds one claim of <see cref="Type"/> per flag,
/// and a policy named <c>Feature:&lt;name&gt;</c> requires it — so
/// <c>&lt;AuthorizeView Policy="Feature:Reports"&gt;</c> hides UI behind a flag. Hiding only: the
/// server enforces a flag on its own endpoints.
/// </summary>
public static class FeatureClaims
{
    public const string Type = "Feature";

    public const string PolicyPrefix = "Feature:";

    /// <summary>
    /// Not a flag in the table: on when <c>Mcp:Enabled</c> is set on the server, so that the clients show the
    /// access-token pages only where a token can be used.
    /// </summary>
    public const string Mcp = "Mcp";

    /// <summary>The client policy that requires the flag to be on.</summary>
    public static string Policy(string feature) => PolicyPrefix + feature;
}

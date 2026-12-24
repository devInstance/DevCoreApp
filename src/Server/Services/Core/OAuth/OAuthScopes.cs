using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>The single scope this server grants: the owner's own permissions, as a personal access token has.</summary>
public static class OAuthScopes
{
    public const string Mcp = "mcp";
}

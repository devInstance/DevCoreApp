using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

public static class OAuthClientAuthMethods
{
    public const string None = "none";
    public const string ClientSecretPost = "client_secret_post";
    public const string ClientSecretBasic = "client_secret_basic";
}

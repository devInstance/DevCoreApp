using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DevInstance.DevCoreApp.Server.Services.Core.OAuth;

/// <summary>Redirect URI rules for registration and authorization, kept pure so they can be tested directly.</summary>
public static class OAuthRedirectUris
{
    /// <summary>
    /// A redirect URI is accepted when it is absolute, has no fragment, and is either <c>https</c> or
    /// <c>http</c> on a loopback host (native clients such as Claude Code listen on localhost). A
    /// non-loopback host must be in <paramref name="allowedHosts"/> when that list is non-empty.
    /// </summary>
    public static bool IsAcceptable(string? uri, IReadOnlyCollection<string> allowedHosts, out string reason)
    {
        if (string.IsNullOrWhiteSpace(uri) || !Uri.TryCreate(uri, UriKind.Absolute, out var parsed))
        {
            reason = $"\"{uri}\" is not an absolute URI.";
            return false;
        }
        if (!string.IsNullOrEmpty(parsed.Fragment) || uri.Contains('#'))
        {
            reason = $"\"{uri}\" must not contain a fragment.";
            return false;
        }

        var loopback = IsLoopback(parsed);
        if (parsed.Scheme == Uri.UriSchemeHttps)
        {
            if (!loopback && allowedHosts.Count > 0
                && !allowedHosts.Any(h => string.Equals(h, parsed.Host, StringComparison.OrdinalIgnoreCase)))
            {
                reason = $"Redirects to {parsed.Host} are not allowed on this server.";
                return false;
            }
        }
        else if (!(parsed.Scheme == Uri.UriSchemeHttp && loopback))
        {
            reason = $"\"{uri}\" must use https (http is allowed only on localhost).";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public static bool IsLoopback(Uri uri) =>
        uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase);

    /// <summary>Appends query parameters (null values skipped) to a redirect URI that may already have a query.</summary>
    public static string AppendQuery(string redirectUri, params (string Name, string? Value)[] parameters)
    {
        var builder = new StringBuilder(redirectUri);
        var separator = redirectUri.Contains('?') ? '&' : '?';
        foreach (var (name, value) in parameters)
        {
            if (value == null)
            {
                continue;
            }
            builder.Append(separator).Append(Uri.EscapeDataString(name)).Append('=').Append(Uri.EscapeDataString(value));
            separator = '&';
        }
        return builder.ToString();
    }
}

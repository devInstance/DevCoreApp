// Copyright (c) DevInstance LLC. All rights reserved.

using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

/// <summary>
/// Validated view of a <see cref="MailProviderOptions"/> entry for the Graph adapter.
/// <para>
/// Parsing is separate from the provider so a misconfigured entry produces a provider that
/// reports <c>IsAvailable = false</c> with a reason, rather than throwing during startup and
/// taking the host down over one bad appsettings block.
/// </para>
/// </summary>
internal sealed class GraphMailSettings
{
    public const string ProviderTypeName = "MicrosoftGraph";

    /// <summary>
    /// Default delegated scopes. <c>offline_access</c> is what yields a refresh token — without it
    /// the connection dies at the first access-token expiry. Reading stays read-only (<c>Mail.Read</c>):
    /// this integration never modifies or deletes mail. <c>Mail.Send</c> lets a user send from their
    /// own mailbox on an explicit action in the app — it grants no read or write access to existing
    /// mail, which is why it is preferred over the <c>Mail.ReadWrite</c> a draft-then-send flow needs.
    /// </summary>
    public static readonly string[] DefaultScopes =
    {
        "offline_access",
        "https://graph.microsoft.com/User.Read",
        "https://graph.microsoft.com/Mail.Read",

        // Read-only calendar access, so the same connection also captures meetings. Requested on
        // every connect; a mailbox connected before this was added keeps its narrower grant until the
        // user reconnects, which is what the "reconnect to record meetings" prompt drives.
        "https://graph.microsoft.com/Calendars.Read",

        // Sending from the app. Same story as the calendar scope: a mailbox connected before
        // this keeps its narrower grant until the user reconnects.
        "https://graph.microsoft.com/Mail.Send"
    };

    /// <summary>
    /// Scopes added after deployments had already configured their own lists — in appsettings or,
    /// more commonly, in a per-organization MailProviderSettings row that predates the feature. Such
    /// a list would never request them, so a mailbox could never be granted them even on reconnect,
    /// and the connections page would keep prompting to reconnect forever. They are therefore always
    /// requested, whatever the configured list says. Matched by the scope's name, so a configured
    /// entry in either the short or the resource-qualified form counts.
    /// </summary>
    internal static readonly (string Name, string Scope)[] AlwaysRequested =
    {
        ("Calendars.Read", "https://graph.microsoft.com/Calendars.Read"),
        ("Mail.Send", "https://graph.microsoft.com/Mail.Send")
    };

    private GraphMailSettings(string tenantId, string clientId, string clientSecret,
                              string[] scopes, string authority, string baseUrl)
    {
        TenantId = tenantId;
        ClientId = clientId;
        ClientSecret = clientSecret;
        Scopes = scopes;
        Authority = authority;
        BaseUrl = baseUrl;
    }

    public string TenantId { get; }

    public string ClientId { get; }

    public string ClientSecret { get; }

    public string[] Scopes { get; }

    /// <summary>Login host, e.g. <c>https://login.microsoftonline.com</c>. Overridable for sovereign clouds.</summary>
    public string Authority { get; }

    /// <summary>
    /// Graph service root <em>including the version segment</em>, e.g.
    /// <c>https://graph.microsoft.com/v1.0</c>. Overridable for sovereign clouds.
    /// <see cref="Microsoft.Graph.GraphServiceClient"/> expects the version here, not just the host.
    /// </summary>
    public string BaseUrl { get; }

    public string AuthorizeEndpoint => $"{Authority.TrimEnd('/')}/{TenantId}/oauth2/v2.0/authorize";

    public string TokenEndpoint => $"{Authority.TrimEnd('/')}/{TenantId}/oauth2/v2.0/token";

    /// <summary>
    /// Parses and validates. Returns null and sets <paramref name="error"/> when the entry cannot
    /// be used, rather than throwing.
    /// </summary>
    public static GraphMailSettings? TryCreate(MailProviderOptions options, out string? error)
    {
        var missing = new List<string>();

        if (string.IsNullOrWhiteSpace(options.ClientId))
        {
            missing.Add(nameof(options.ClientId));
        }

        if (string.IsNullOrWhiteSpace(options.ClientSecret))
        {
            missing.Add(nameof(options.ClientSecret));
        }

        if (missing.Count > 0)
        {
            error = $"Missing required setting(s) {string.Join(", ", missing)} for mail provider '{options.Key}'. " +
                    $"Configure them under {MailOptions.SectionName}:Providers.";
            return null;
        }

        // "common" lets users from any Entra tenant consent. Correct default for a multi-tenant
        // product; a single-tenant deployment should pin its own tenant id.
        var tenantId = string.IsNullOrWhiteSpace(options.TenantId) ? "common" : options.TenantId!.Trim();

        var configured = options.Scopes.Count > 0 ? options.Scopes.ToList() : DefaultScopes.ToList();

        foreach (var (name, scope) in AlwaysRequested)
        {
            if (!configured.Any(s => s.Contains(name, StringComparison.OrdinalIgnoreCase)))
            {
                configured.Add(scope);
            }
        }

        var scopes = configured.ToArray();

        if (!scopes.Any(s => s.Equals("offline_access", StringComparison.OrdinalIgnoreCase)))
        {
            // Not fatal at startup, but it guarantees the connection breaks at the first token
            // expiry, so it is worth surfacing as a configuration error rather than a mystery later.
            error = $"Scopes for mail provider '{options.Key}' must include 'offline_access', " +
                    "otherwise no refresh token is issued and the mailbox disconnects when the access token expires.";
            return null;
        }

        error = null;
        return new GraphMailSettings(
            tenantId,
            options.ClientId!.Trim(),
            options.ClientSecret!.Trim(),
            scopes,
            string.IsNullOrWhiteSpace(options.Authority) ? "https://login.microsoftonline.com" : options.Authority!.Trim(),
            string.IsNullOrWhiteSpace(options.BaseUrl) ? "https://graph.microsoft.com/v1.0" : options.BaseUrl!.Trim());
    }
}

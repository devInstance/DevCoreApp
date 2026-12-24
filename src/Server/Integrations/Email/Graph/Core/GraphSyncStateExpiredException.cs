// Copyright (c) DevInstance LLC. All rights reserved.

using DevInstance.DevCoreApp.Server.Integrations.Email.Core;

namespace DevInstance.DevCoreApp.Server.Integrations.Email.Graph.Core;

/// <summary>
/// Graph rejected a delta link as no longer valid (HTTP 410 <c>syncStateNotFound</c>).
/// <para>
/// Internal to the adapter: it never reaches a caller. The provider catches it and converts it to
/// <see cref="MailSyncPage.WatermarkExpired"/>, because from the port's point of view this is a
/// normal, expected outcome — delta links expire after a period of inactivity — not a fault.
/// </para>
/// </summary>
internal sealed class GraphSyncStateExpiredException : MailProviderException
{
    public GraphSyncStateExpiredException(Exception? innerException = null)
        : base("The Microsoft Graph delta link has expired.", innerException)
    {
    }
}

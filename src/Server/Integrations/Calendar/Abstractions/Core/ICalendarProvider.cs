// Copyright (c) DevInstance LLC. All rights reserved.

namespace DevInstance.DevCoreApp.Server.Integrations.Calendar.Core;

/// <summary>
/// The vendor-neutral calendar-reading port. One implementation per vendor, each in its own project
/// under <c>src/Server/Integrations/Calendar/{Vendor}</c>, and each the only place that vendor's SDK
/// or wire format appears — including in exceptions and date handling.
/// <para>
/// <b>Reading only.</b> A calendar connection reuses the mailbox's existing OAuth grant (with
/// <c>Calendars.Read</c> added), so this port never performs the OAuth dance or handles refresh
/// tokens — it receives a ready <see cref="CalendarCredential"/> and reads. Token acquisition,
/// refresh and revocation belong to <c>IMailProvider</c> in the sibling mail port.
/// </para>
/// <para>
/// Implementations are constructed from configuration by <see cref="ICalendarProviderFactory"/> and
/// must be thread-safe: the resolver holds one instance per configured key for the process lifetime.
/// </para>
/// </summary>
public interface ICalendarProvider
{
    /// <summary>
    /// Stable identifier from configuration — the same <c>Mail:Providers</c> key a mailbox is
    /// connected under, so an account's provider key resolves both its mail and its calendar reader.
    /// </summary>
    string Key { get; }

    /// <summary>Which implementation backs this entry, e.g. <c>MicrosoftGraph</c>.</summary>
    string ProviderType { get; }

    string DisplayName { get; }

    /// <summary>
    /// What this provider can do. <see cref="CalendarProviderCapabilities.IncrementalSync"/> is
    /// mandatory — <see cref="ListSinceAsync"/> is the forward-sync contract every provider honours.
    /// </summary>
    CalendarProviderCapabilities Capabilities { get; }

    /// <summary>False when the entry is configured but unusable. Stays listed so the UI can explain why.</summary>
    bool IsAvailable { get; }

    /// <summary>Why <see cref="IsAvailable"/> is false. Null when it is true.</summary>
    string? UnavailableReason { get; }

    /// <summary>
    /// Searches historical events involving the given participants, for backfill. Requires
    /// <see cref="CalendarProviderCapabilities.Search"/>. Pass
    /// <see cref="CalendarEventPage.NextPageCursor"/> back as <paramref name="pageCursor"/> to
    /// continue; null to start.
    /// <para>
    /// Returned events carry <see cref="CalendarEvent.BodyPreview"/> but not
    /// <see cref="CalendarEvent.BodyText"/> — see <see cref="GetEventAsync"/>.
    /// </para>
    /// </summary>
    Task<CalendarEventPage> SearchEventsAsync(
        CalendarCredential credential,
        CalendarSearchQuery query,
        string? pageCursor = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches one event in full, including <see cref="CalendarEvent.BodyText"/>. Called only for
    /// events the consumer has already matched to a known contact.
    /// </summary>
    /// <returns>Null when the event no longer exists — it may have been deleted since it was listed.</returns>
    Task<CalendarEvent?> GetEventAsync(
        CalendarCredential credential,
        string providerEventId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists events changed since <paramref name="watermark"/> — the mandatory forward-sync contract.
    /// <para>
    /// Pass <see cref="CalendarWatermark.None"/> for a first sync to establish a resume point. Page
    /// with <paramref name="pageCursor"/>; persist <see cref="CalendarSyncPage.Watermark"/> only when
    /// non-null and only after the page's events are committed.
    /// </para>
    /// </summary>
    Task<CalendarSyncPage> ListSinceAsync(
        CalendarCredential credential,
        CalendarWatermark watermark,
        string? pageCursor = null,
        CancellationToken cancellationToken = default);
}

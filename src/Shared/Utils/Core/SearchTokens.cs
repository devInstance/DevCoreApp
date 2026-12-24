using System;
using System.Collections.Generic;
using System.Linq;

namespace DevInstance.DevCoreApp.Shared.Utils.Core;

/// <summary>
/// The one place a free-text search is split into words. A search matches a record when
/// <b>every</b> word appears in <b>some</b> searched field, so "Yuriy Frankiv" finds the contact
/// whose first and last name sit in separate columns. Server queries chain one <c>Where</c> per
/// token (AND across tokens, OR across columns); client-side filters use <see cref="Matches"/>.
/// WASM-safe: no dependencies beyond the BCL.
/// </summary>
public static class SearchTokens
{
    /// <summary>Upper bound on tokens, so a pasted paragraph cannot build a query with dozens of joins.</summary>
    public const int MaxTokens = 6;

    private static readonly char[] Separators = { ' ', '\t', '\r', '\n', ',', ';' };

    /// <summary>
    /// Lower-cased, de-duplicated words of <paramref name="search"/>, in order, at most
    /// <see cref="MaxTokens"/>. Empty for a null or blank search.
    /// </summary>
    public static string[] Split(string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
            return Array.Empty<string>();

        var tokens = new List<string>();
        foreach (var part in search.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            var token = part.ToLowerInvariant();
            if (tokens.Contains(token))
                continue;
            tokens.Add(token);
            if (tokens.Count == MaxTokens)
                break;
        }
        return tokens.ToArray();
    }

    /// <summary>
    /// In-memory match with the same semantics as the server queries: true when every token of
    /// <paramref name="search"/> occurs (case-insensitively) in at least one of <paramref name="fields"/>.
    /// A blank search matches everything.
    /// </summary>
    public static bool Matches(string? search, params string?[] fields)
    {
        var tokens = Split(search);
        return tokens.Length == 0 || tokens.All(t => fields.Any(f =>
            !string.IsNullOrEmpty(f) && f.Contains(t, StringComparison.OrdinalIgnoreCase)));
    }
}

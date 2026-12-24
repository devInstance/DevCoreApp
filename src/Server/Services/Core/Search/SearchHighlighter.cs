using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Common.Model;

namespace DevInstance.DevCoreApp.Server.Services.Core.Search;

/// <summary>
/// Computes <see cref="PagedList{T}.Highlights"/>: where a search term occurs in the fields a list page
/// shows, as ranges into the view-model values. Markup never goes into the DTO strings — clients
/// render the ranges themselves.
/// </summary>
/// <remarks>
/// The matching here must agree with the query's <c>Search()</c>: highlight a field only if the query
/// searches it, and match the way the query does. Configure it next to the <c>Search()</c> call in the
/// service's list method, so the two are read and changed together. When a query moves to a different
/// matching model (case-insensitive, full-text), its highlighter changes in the same commit.
/// </remarks>
public static class SearchHighlighter
{
    /// <summary>
    /// Adds highlights to <paramref name="list"/> for <paramref name="search"/>; a no-op when there is no
    /// search. Returns the same list for chaining.
    /// </summary>
    public static PagedList<T> WithHighlights<T>(this PagedList<T> list, string? search,
        Action<SearchHighlightBuilder<T>> configure) where T : IModelItem
    {
        if (list?.Items == null || string.IsNullOrEmpty(search))
            return list!;

        var builder = new SearchHighlightBuilder<T>(search);
        configure(builder);

        var highlights = new Dictionary<string, Dictionary<string, HighlightRange[]>>();
        foreach (var item in list.Items)
        {
            if (item?.Id == null)
                continue;

            var fields = builder.Compute(item);
            if (fields.Count > 0)
                highlights[item.Id] = fields;
        }

        list.Highlights = highlights.Count > 0 ? highlights : null;
        return list;
    }

    /// <summary>Every non-overlapping occurrence of <paramref name="term"/> in <paramref name="text"/>.</summary>
    public static HighlightRange[] FindText(string? text, string term, StringComparison comparison = StringComparison.OrdinalIgnoreCase)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(term))
            return Array.Empty<HighlightRange>();

        var ranges = new List<HighlightRange>();
        var index = text.IndexOf(term, 0, comparison);
        while (index >= 0)
        {
            ranges.Add(new HighlightRange(index, term.Length));
            var next = index + term.Length;
            index = next < text.Length ? text.IndexOf(term, next, comparison) : -1;
        }
        return ranges.ToArray();
    }

    /// <summary>
    /// Every occurrence of the digit sequence <paramref name="digits"/> in <paramref name="text"/>,
    /// ignoring everything that is not a digit — "5551234" inside "(555) 123-4567". Each range spans
    /// from the first matched digit to the last, separators included.
    /// </summary>
    public static HighlightRange[] FindDigits(string? text, string digits)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(digits))
            return Array.Empty<HighlightRange>();

        var positions = new List<int>();
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsAsciiDigit(text[i]))
                positions.Add(i);
        }

        var textDigits = string.Concat(positions.Select(p => text[p]));
        var ranges = new List<HighlightRange>();
        var index = textDigits.IndexOf(digits, StringComparison.Ordinal);
        while (index >= 0)
        {
            var start = positions[index];
            var end = positions[index + digits.Length - 1] + 1;
            ranges.Add(new HighlightRange(start, end - start));
            var next = index + digits.Length;
            index = next < textDigits.Length ? textDigits.IndexOf(digits, next, StringComparison.Ordinal) : -1;
        }
        return ranges.ToArray();
    }

    /// <summary>
    /// Sorts <paramref name="ranges"/> and merges overlapping or touching ones, so highlights for
    /// several search words ("an" and "ann" in "Ann") render as one span each.
    /// </summary>
    public static HighlightRange[] Merge(IEnumerable<HighlightRange> ranges)
    {
        var merged = new List<HighlightRange>();
        foreach (var r in ranges.OrderBy(r => r.Start).ThenByDescending(r => r.Length))
        {
            if (merged.Count > 0)
            {
                var last = merged[^1];
                var lastEnd = last.Start + last.Length;
                if (r.Start <= lastEnd)
                {
                    var end = Math.Max(lastEnd, r.Start + r.Length);
                    merged[^1] = new HighlightRange(last.Start, end - last.Start);
                    continue;
                }
            }
            merged.Add(r);
        }
        return merged.ToArray();
    }
}

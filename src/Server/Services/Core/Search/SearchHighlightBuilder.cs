using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.WebServiceToolkit.Common.Model;

namespace DevInstance.DevCoreApp.Server.Services.Core.Search;

/// <summary>Declares which view-model fields a list highlights and how each is matched.</summary>
public sealed class SearchHighlightBuilder<T> where T : IModelItem
{
    private readonly List<(string Field, Func<T, string?> Selector, Func<string, HighlightRange[]> Find)> fields = new();

    internal SearchHighlightBuilder(string search)
    {
        Search = search;
        Tokens = SearchTokens.Split(search);
    }

    /// <summary>The term being highlighted, as the service received it.</summary>
    public string Search { get; }

    /// <summary>
    /// The words of <see cref="Search"/>, split exactly as the queries' <c>Search()</c> splits them
    /// (<see cref="SearchTokens.Split"/>). Each is highlighted wherever it occurs.
    /// </summary>
    public IReadOnlyList<string> Tokens { get; }

    /// <summary>
    /// How <see cref="Text"/> fields compare. Case-insensitive by default, like the queries'
    /// <c>Search()</c> (<c>column.ToLower().Contains(term)</c>); change it only together with the query.
    /// </summary>
    public StringComparison Comparison { get; set; } = StringComparison.OrdinalIgnoreCase;

    /// <summary>Highlights occurrences of each search word in a text field.</summary>
    /// <param name="field">The DTO property name — use <c>nameof</c>.</param>
    public SearchHighlightBuilder<T> Text(string field, Func<T, string?> selector) =>
        Custom(field, selector, value =>
            SearchHighlighter.Merge(Tokens.SelectMany(t => SearchHighlighter.FindText(value, t, Comparison))));

    /// <summary>
    /// Highlights a formatted phone number: each search word as typed, plus its digits ignoring
    /// separators once it has at least <paramref name="minDigits"/> of them (the query's own guard).
    /// </summary>
    public SearchHighlightBuilder<T> Phone(string field, Func<T, string?> selector, int minDigits = 3) =>
        Custom(field, selector, value => SearchHighlighter.Merge(Tokens.SelectMany(t =>
        {
            var text = SearchHighlighter.FindText(value, t, Comparison);
            var digits = t.PhoneDigits();
            // The literal and the digit match are often the same span ("123-45"); Merge reports it once.
            return digits.Length >= minDigits ? text.Concat(SearchHighlighter.FindDigits(value, digits)) : text;
        })));

    /// <summary>Highlights a field with a caller-supplied matcher.</summary>
    public SearchHighlightBuilder<T> Custom(string field, Func<T, string?> selector, Func<string, HighlightRange[]> find)
    {
        fields.Add((field, selector, find));
        return this;
    }

    internal Dictionary<string, HighlightRange[]> Compute(T item)
    {
        var result = new Dictionary<string, HighlightRange[]>();
        foreach (var (field, selector, find) in fields)
        {
            var value = selector(item);
            if (string.IsNullOrEmpty(value))
                continue;

            var ranges = find(value);
            if (ranges.Length > 0)
                result[field] = ranges;
        }
        return result;
    }
}

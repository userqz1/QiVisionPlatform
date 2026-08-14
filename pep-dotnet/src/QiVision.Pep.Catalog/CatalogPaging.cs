using System.Text;
using QiVision.Pep.Contracts.Application;

namespace QiVision.Pep.Catalog;

internal static class CatalogPaging
{
    public const int PageSize = 64;

    public static Page<T> Create<T>(IReadOnlyList<T> sortedItems, Func<T, string> keySelector, string? cursor)
    {
        var afterKey = Decode(cursor);
        var remaining = afterKey is null
            ? sortedItems
            : sortedItems.Where(item => StringComparer.Ordinal.Compare(keySelector(item), afterKey) > 0).ToArray();
        var items = remaining.Take(PageSize).ToArray();
        var nextCursor = remaining.Count > PageSize && items.Length > 0
            ? Encode(keySelector(items[^1]))
            : null;
        return new Page<T>(items, nextCursor);
    }

    private static string Encode(string value) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(value)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string? Decode(string? cursor)
    {
        if (cursor is null)
        {
            return null;
        }

        if (cursor.Length == 0 || cursor.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
        {
            throw new CatalogException(CatalogErrorCodes.InvalidCursor, "The catalog cursor is malformed.");
        }

        try
        {
            var base64 = cursor.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight((base64.Length + 3) / 4 * 4, '=');
            return new UTF8Encoding(false, true).GetString(Convert.FromBase64String(base64));
        }
        catch (Exception exception) when (exception is FormatException or DecoderFallbackException)
        {
            throw new CatalogException(CatalogErrorCodes.InvalidCursor, "The catalog cursor is malformed.", exception);
        }
    }
}

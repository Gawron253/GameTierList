using System.Globalization;

namespace GameTierList.Core;

// These display keys are never destinations or evidence that two stores sell the same edition.
public static class ProductKey
{
    public static bool Valid(LibraryStore store, string? value)
    {
        if (value is not { Length: > 0 and <= 200 }) return false;
        return store switch
        {
            LibraryStore.GOG => value.Length > 4 && value.StartsWith("GOG ", StringComparison.Ordinal) && value[4] != '0' &&
                ulong.TryParse(value.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out _),
            LibraryStore.Epic => value.Split(' ') is ["Epic", var scope, var id] && IsPart(scope) && IsPart(id),
            _ => false
        };
    }

    private static bool IsPart(string part) => part.Length is > 0 and <= 96 &&
        part.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
}

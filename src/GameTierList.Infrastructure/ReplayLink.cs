using System.Globalization;
using System.Text.RegularExpressions;

namespace GameTierList.Infrastructure;

public static partial class ReplayLink
{
    // Match the raw input before Uri normalizes dot segments, escapes or whitespace.
    [GeneratedRegex(@"\Ahttps://(?:store\.steampowered\.com/(?:replay|yearinreview)(?:/[A-Za-z0-9_-]{1,64}(?:/20[0-9]{2}(?:/[A-Za-z0-9_-]+)?)?)?|s\.team/y[0-9]{2}/[A-Za-z0-9_-]+)/?(?:\?[A-Za-z0-9_=&.-]*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex BrowserRoute();

    public static Uri? ForBrowser(string input) =>
        input.Length <= 2048 && BrowserRoute().IsMatch(input) ? new Uri(input) : null;

    // The browser can open generic and signed-in routes. Anonymous requests need a
    // specific year and a public profile or short code, with only a language option.
    [GeneratedRegex(@"\Ahttps://(?:store\.steampowered\.com/(?:replay|yearinreview)/(?![Mm][Yy]/)[A-Za-z0-9_-]{1,64}/20(?<year>[0-9]{2})(?:/[A-Za-z0-9_-]+)?|s\.team/y(?<year>[0-9]{2})/[A-Za-z0-9_-]+)/?(?:\?(?:l=[A-Za-z0-9_-]{1,32})?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex SharedRoute();

    public static int? ImportYear(string input)
    {
        if (input.Length > 2048)
            return null;
        var match = SharedRoute().Match(input);
        if (!match.Success)
            return null;
        int year = 2000 + int.Parse(match.Groups["year"].ValueSpan, CultureInfo.InvariantCulture);
        return year >= 2022 ? year : null;
    }

    internal static Uri? Redirect(Uri current, string location, int year)
    {
        // Only absolute or root-relative paths. Do not normalize untrusted Location text.
        string target = location.StartsWith('/') ? current.GetLeftPart(UriPartial.Authority) + location : location;
        if (ImportYear(target) != year)
            return null;
        var destination = new Uri(target);
        if (destination.Host == "s.team")
            return current.Host == destination.Host && current.AbsolutePath.TrimEnd('/') == destination.AbsolutePath.TrimEnd('/')
                ? destination : null;

        // A short code can expand to a Store profile. Once there, stay on that
        // profile, allowing a vanity name to resolve to a numeric Steam ID.
        if (current.Host == "s.team")
            return destination;
        var profile = current.Segments[2].TrimEnd('/');
        var next = destination.Segments[2].TrimEnd('/');
        if (!string.Equals(profile, next, StringComparison.OrdinalIgnoreCase) &&
            (IsSteamId(profile) || !IsSteamId(next)))
            return null;
        return destination;
    }

    private static bool IsSteamId(string value) => value.Length == 17 && value.All(char.IsAsciiDigit);
}

using System.Text.RegularExpressions;

namespace GameTierList.Infrastructure;

public static partial class ReplayLink
{
    // Match the raw input before Uri normalizes dot segments, escapes or whitespace.
    [GeneratedRegex(@"\Ahttps://(?:store\.steampowered\.com/(?:replay|yearinreview)(?:/[A-Za-z0-9_-]{1,64}(?:/20[0-9]{2}(?:/[A-Za-z0-9_-]+)?)?)?|s\.team/y[0-9]{2}/[A-Za-z0-9_-]+)/?(?:\?[A-Za-z0-9_=&.-]*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex BrowserRoute();

    public static Uri? ForBrowser(string input) =>
        input.Length <= 2048 && BrowserRoute().IsMatch(input) ? new Uri(input) : null;
}

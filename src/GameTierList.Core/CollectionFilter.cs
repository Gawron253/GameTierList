using System.Globalization;

namespace GameTierList.Core;

public enum InclusionFilter { All, Included, Skipped, Pending }

public sealed record CollectionFilter(string Query, bool ShowDemos, bool ShowPlaytests)
{
    public InclusionFilter Inclusion { get; init; }
    public GameKind? Kind { get; init; }
    public string Position { get; init; } = "";
    public string Title { get; init; } = "";
    public string AppId { get; init; } = "";
    public string Sessions { get; init; } = "";
    public string Share { get; init; } = "";

    public bool MatchesAt(CollectionEntry entry, int index) =>
        Matches(entry.Observation, entry.Title, entry.Included, index + 1);

    public bool Matches(ReplayGame game, string title, bool? included, int position)
    {
        if ((game.Kind == GameKind.Demo && !ShowDemos) || (game.Kind == GameKind.Playtest && !ShowPlaytests) ||
            (Kind != null && Kind != game.Kind) ||
            (Inclusion == InclusionFilter.Included && included != true) ||
            (Inclusion == InclusionFilter.Skipped && included != false) ||
            (Inclusion == InclusionFilter.Pending && included != null)) return false;

        string text = Query.Trim();
        string id = game.AppId.ToString(CultureInfo.InvariantCulture);
        return (title.Contains(text, StringComparison.OrdinalIgnoreCase) || id.Contains(text, StringComparison.Ordinal)) &&
            title.Contains(Title.Trim(), StringComparison.OrdinalIgnoreCase) &&
            id.Contains(AppId.Trim(), StringComparison.Ordinal) &&
            NumberMatches(Position, position) && NumberMatches(Sessions, game.TotalSessions) &&
            NumberMatches(Share, game.TotalPlaytimePercentageX100 / 100m);
    }

    private static bool NumberMatches(string expression, decimal? value)
    {
        var text = expression.Trim();
        if (text.Length == 0) return true;
        if (text is "?" or "—") return value == null;
        if (!value.HasValue) return false;
        int prefix = text is ['>' or '<', '=', ..] ? 2 :
            text[0] is '>' or '<' or '=' ? 1 : 0;
        if (!decimal.TryParse(text[prefix..].Trim().TrimEnd('%').Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out decimal threshold)) return false;
        return text[..prefix] switch
        {
            ">=" => value >= threshold,
            "<=" => value <= threshold,
            ">" => value > threshold,
            "<" => value < threshold,
            _ => value == threshold
        };
    }
}

using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace GameTierList.Infrastructure;

internal static partial class ReplayHeadline
{
    // Only the statistics block immediately after the selected annual title can supply a count.
    // Two active titles are ambiguous even if one of their counts is unreadable.
    public static int? ReadCount(IDocument document, int year, CancellationToken cancellationToken)
    {
        string yearText = year.ToString(CultureInfo.InvariantCulture);
        IElement? heading = null;
        foreach (var candidate in document.QuerySelectorAll("div, h1, h2"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsYearTitle(candidate, yearText) || !IsActive(candidate) ||
                candidate.Closest("aside, nav, footer") != null)
                continue;
            if (heading != null)
                return null;
            heading = candidate;
        }

        if (heading?.NextElementSibling is not { LocalName: "div" } block ||
            block.FirstElementChild is not { LocalName: "div" } number ||
            number.NextElementSibling is not { LocalName: "div", ChildElementCount: 0 } label ||
            label.TextContent.Trim() != "Games Played" || !IsActive(label) || !IsActive(number))
            return null;

        for (var sibling = label.NextElementSibling; sibling != null; sibling = sibling.NextElementSibling)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (sibling.ChildElementCount == 0 && sibling.TextContent.Trim() == "Games Played" && IsActive(sibling))
                return null;
        }

        if (number.ChildElementCount != 0 &&
            (number.ChildElementCount != 1 || number.FirstElementChild is not { LocalName: "span", ChildElementCount: 0 } span ||
             !IsActive(span) || number.TextContent.Trim() != span.TextContent.Trim()))
            return null;

        return int.TryParse(number.TextContent.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int count)
            ? count : null;
    }

    private static bool IsYearTitle(IElement element, string year)
    {
        if (element.ChildElementCount == 0)
            return element.TextContent.Trim().Equals($"STEAM REPLAY {year}", StringComparison.OrdinalIgnoreCase);

        // A preceding name can be present in its own element. Never use it to identify the year.
        return element.LastElementChild is { LocalName: "div" or "span", ChildElementCount: 0 } date &&
            date.PreviousSibling is IText title && title.Data.Trim().Equals("STEAM REPLAY", StringComparison.OrdinalIgnoreCase) &&
            date.TextContent.Trim() == year && IsActive(date);
    }

    public static bool IsActive(IElement element)
    {
        for (var node = element; node != null; node = node.ParentElement)
        {
            if (node.LocalName is "noscript" or "template" or "svg" or "head" ||
                (node.LocalName is "dialog" or "details" && !node.HasAttribute("open")) ||
                node.HasAttribute("hidden") || node.HasAttribute("inert") ||
                string.Equals(node.GetAttribute("aria-hidden")?.Trim(), "true", StringComparison.OrdinalIgnoreCase) ||
                node.ClassList.Contains("hidden") ||
                (node.GetAttribute("style") is string style && HiddenStyle().IsMatch(style)))
                return false;
        }
        return true;
    }

    [GeneratedRegex(@"(?:^|;)\s*(?:display\s*:\s*none|(?:content-)?visibility\s*:\s*(?:hidden|collapse)|opacity\s*:\s*0(?:\.0*)?)(?:\s|!|;|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HiddenStyle();
}

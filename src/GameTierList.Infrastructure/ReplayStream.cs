using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace GameTierList.Infrastructure;

internal static partial class ReplayStream
{
    // Steam streams the annual section after its placeholder. Recognize only the
    // observed standalone completion marker as text. Never evaluate page scripts.
    public static HashSet<IElement> FindHeadlineSegments(IDocument document, CancellationToken token)
    {
        var ids = new Dictionary<string, IElement?>(StringComparer.Ordinal);
        var completions = new Dictionary<string, IElement?>(StringComparer.Ordinal);
        foreach (var node in document.QuerySelectorAll("[id], body > script"))
        {
            token.ThrowIfCancellationRequested();
            // A duplicate anywhere in the document invalidates the association.
            if (node.Id is { } id && (id.StartsWith("B:", StringComparison.Ordinal) ||
                id.StartsWith("S:", StringComparison.Ordinal)) && !ids.TryAdd(id, node))
                ids[id] = null;

            if (node is not IHtmlScriptElement || node.ParentElement != document.Body ||
                node.HasAttribute("src") || node.HasAttribute("type") || node.HasAttribute("nomodule") ||
                !ReplayHeadline.IsActive(node))
                continue;

            var marker = Completion().Match(node.TextContent.Trim());
            if (!marker.Success)
                continue;

            string slot = marker.Groups[1].Value;
            if (!ids.ContainsKey(slot) || node.PreviousSibling is not IHtmlDivElement segment ||
                segment.GetAttribute("hidden") != "" || segment.Id != marker.Groups[2].Value ||
                !completions.TryAdd(slot, segment))
                completions[slot] = null;
        }

        var result = new HashSet<IElement>();
        foreach (var (slot, segment) in completions)
        {
            token.ThrowIfCancellationRequested();
            if (segment?.Id is not string id || ids[id] != segment ||
                ids[slot] is not IHtmlTemplateElement
                {
                    ParentElement: { LocalName: "section" } section, Content.HasChildNodes: false,
                    PreviousSibling: IComment { Data: "$?" }, NextSibling: IComment { Data: "/$" }
                } placeholder ||
                !ReplayHeadline.IsActive(section) ||
                placeholder.Closest("aside, nav, footer") != null)
                continue;

            result.Add(segment);
        }
        return result;
    }

    [GeneratedRegex("""\A\$RC\("(B:[0-9a-f]{1,8})","(S:[0-9a-f]{1,8})"\);?\z""", RegexOptions.CultureInvariant)]
    private static partial Regex Completion();
}

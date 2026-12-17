using System.Globalization;

namespace GameTierList.Core;

/// <summary>Compiled column expression. Percentages use displayed units, so 2.5 means 2.5%.</summary>
public readonly record struct NumericFilter
{
    private enum Rule { Any, Missing, Equal, Range, Less, AtMost, Greater, AtLeast, Invalid }
    private readonly Rule _rule;
    private readonly decimal _low;
    private readonly decimal _high;

    private NumericFilter(Rule rule, decimal low = 0, decimal high = 0) =>
        (_rule, _low, _high) = (rule, low, high);

    public bool Valid => _rule != Rule.Invalid;

    public bool Matches(decimal? value) => _rule switch
    {
        Rule.Any => true,
        Rule.Missing => value == null,
        Rule.Equal => value == _low,
        Rule.Range => value >= _low && value <= _high,
        Rule.Less => value < _low,
        Rule.AtMost => value <= _low,
        Rule.Greater => value > _low,
        Rule.AtLeast => value >= _low,
        _ => false
    };

    public static NumericFilter Parse(string expression, bool percent = false)
    {
        bool Read(string part, out decimal number)
        {
            part = part.Trim();
            if (percent && part.EndsWith('%')) part = part[..^1].TrimEnd();
            return decimal.TryParse(part.Replace(',', '.'), percent ? NumberStyles.AllowDecimalPoint : NumberStyles.None,
                CultureInfo.InvariantCulture, out number);
        }

        string text = expression.Trim();
        if (text.Length == 0) return default;
        if (text is "?" or "—") return new(Rule.Missing);
        string[] ends = text.Split(["..", "-"], StringSplitOptions.None);
        if (ends.Length > 1)
            return ends.Length == 2 && Read(ends[0], out decimal low) && Read(ends[1], out decimal high) && low <= high
                ? new(Rule.Range, low, high) : new(Rule.Invalid);

        var (rule, prefix) = text switch
        {
            ['>', '=', ..] => (Rule.AtLeast, 2),
            ['<', '=', ..] => (Rule.AtMost, 2),
            ['>', ..] => (Rule.Greater, 1),
            ['<', ..] => (Rule.Less, 1),
            ['=', ..] => (Rule.Equal, 1),
            _ => (Rule.Equal, 0)
        };
        return Read(text[prefix..], out decimal threshold) ? new(rule, threshold) : new(Rule.Invalid);
    }
}

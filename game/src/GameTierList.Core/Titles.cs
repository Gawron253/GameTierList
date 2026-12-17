namespace GameTierList.Core;

public readonly record struct ResolvedTitle(string Text, TitleSource Source);
public enum TitleSource { UserOverride, SourceDefault, Provider }

public static class TitleResolver
{
    public static ResolvedTitle Resolve(SourceTitles observed, string? userOverride, string? provider = null)
    {
        ArgumentNullException.ThrowIfNull(observed);
        if (!string.IsNullOrWhiteSpace(userOverride)) return new(userOverride, TitleSource.UserOverride);
        return provider == null ? new(observed.Displayed, TitleSource.SourceDefault) : new(provider, TitleSource.Provider);
    }
}

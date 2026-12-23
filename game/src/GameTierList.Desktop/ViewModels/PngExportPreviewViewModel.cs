using System.Collections.ObjectModel;
using System.Globalization;
using GameTierList.Core;
using GameTierList.Infrastructure.Exports;
using CommunityToolkit.Mvvm.ComponentModel;

namespace GameTierList.Desktop.ViewModels;

/// <summary>
/// Pre-flight PNG export options and deterministic layout preview built from the board's current saved revision
/// before the native SaveFileDialog opens.
/// </summary>
public sealed partial class PngExportPreviewViewModel : ObservableObject
{
    private readonly BoardState _board;
    private readonly IReadOnlySet<AssetHash> _intactAssets;
    private readonly IReadOnlyDictionary<AssetHash, AssetRecord> _assets;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExcludeUnranked), nameof(ScopeSummary), nameof(DimensionsText), nameof(HasBlockers), nameof(CanContinue), nameof(BlockerSummary))]
    private bool _includeUnranked;

    /// <summary>Draws the title in place of the art for games that have no cover. Off until the user picks it.</summary>
    [ObservableProperty]
    private bool _useTitleTiles;

    /// <summary>Creates a PNG export preview for <paramref name="board"/> with live dimension and cover checks.</summary>
    public PngExportPreviewViewModel(
        BoardState board,
        IReadOnlyDictionary<AssetHash, AssetRecord> assets,
        IReadOnlySet<AssetHash> intactAssets,
        bool includeUnranked)
    {
        _board = board;
        _assets = assets;
        _intactAssets = intactAssets;
        _includeUnranked = includeUnranked;
        Recompute();
    }

    public string BoardName => _board.Name;

    public int TierCount => _board.Tiers.Length;

    public int RankedCount => _board.Placements.Values.Sum(p => p.Length);

    public int UnrankedCount => _board.Unranked.Length;

    public bool ExcludeUnranked
    {
        get => !IncludeUnranked;
        set
        {
            if (value)
            {
                IncludeUnranked = false;
            }
        }
    }

    public string IncludeUnrankedOptionLabel => UnrankedCount == 1
        ? "All tiers and Unranked section (1 unranked)"
        : $"All tiers and Unranked section ({UnrankedCount} unranked)";

    public string ScopeSummary => IncludeUnranked
        ? $"{TierCount} {(TierCount == 1 ? "tier" : "tiers")} · {RankedCount} ranked + {UnrankedCount} unranked ({RankedCount + UnrankedCount} total games)"
        : $"{TierCount} {(TierCount == 1 ? "tier" : "tiers")} · {RankedCount} ranked {(RankedCount == 1 ? "game" : "games")} (unranked omitted)";

    [ObservableProperty]
    private string _dimensionsText = string.Empty;

    [ObservableProperty]
    private bool _exceedsPixelLimit;

    public ObservableCollection<string> MissingOrBrokenInScope { get; } = [];

    public bool HasBlockers => MissingOrBrokenInScope.Count > 0 || ExceedsPixelLimit;

    /// <summary>Games in scope that never had a cover. Damaged files are not counted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUncovered), nameof(TitleTilesLabel))]
    private int _uncoveredCount;

    public bool HasUncovered => UncoveredCount > 0;

    public string TitleTilesLabel => $"Show a title tile for {UncoveredCount} {(UncoveredCount == 1 ? "game" : "games")} without a cover";

    public bool CanOpenUpdateBoard => HasUncovered || MissingOrBrokenInScope.Count > 0;

    /// <summary>Set when the user chooses the recovery shortcut to open the Board Update dialog from the preview.</summary>
    public bool OpenUpdateBoardRequested { get; private set; }

    public bool CanContinue => !HasBlockers;

    /// <summary>Marks that the user asked to close the PNG preview and open the reviewed Board Update dialog.</summary>
    public void RequestUpdateBoard() => OpenUpdateBoardRequested = true;

    public string BlockerSummary => ExceedsPixelLimit
        ? "This scope exceeds the 40,000,000-pixel PNG safety limit. Export tiers without unranked games, or split the board."
        : MissingOrBrokenInScope.Count > 0
            ? $"{MissingOrBrokenInScope.Count} {(MissingOrBrokenInScope.Count == 1 ? "game in this scope has" : "games in this scope have")} a missing or damaged cover. Use title tiles for games without a cover, repair damaged covers, move affected games to Unranked and choose Tiers only, or update the board before exporting."
            : HasUncovered ? "Ready to export with title tiles." : "All covers in this scope are intact and ready to export.";

    partial void OnIncludeUnrankedChanged(bool value) => Recompute();

    partial void OnUseTitleTilesChanged(bool value) => Recompute();

    private void Recompute()
    {
        var layout = BoardPngExporter.Layout(_board, IncludeUnranked);
        var pixels = (long)layout.Width * layout.Height;
        ExceedsPixelLimit = pixels > BoardPngExporter.MaxPixels;
        DimensionsText = $"{layout.Width.ToString("N0", CultureInfo.InvariantCulture)} × {layout.Height.ToString("N0", CultureInfo.InvariantCulture)} px";

        MissingOrBrokenInScope.Clear();
        UncoveredCount = layout.Cells.Count(c => c.Cover is null);
        foreach (var cell in layout.Cells)
        {
            if (UseTitleTiles && cell.Cover is null)
            {
                continue;
            }

            var label = cell.CopyNumber > 1 ? $"{cell.Title} #{cell.CopyNumber} [{cell.Item}]" : $"{cell.Title} [{cell.Item}]";
            if (cell.Cover is not { } hash || !_assets.ContainsKey(hash))
            {
                MissingOrBrokenInScope.Add($"{label} — no cover");
            }
            else if (!_intactAssets.Contains(hash))
            {
                MissingOrBrokenInScope.Add($"{label} — damaged or missing cover file");
            }
        }

        OnPropertyChanged(nameof(HasBlockers));
        OnPropertyChanged(nameof(CanOpenUpdateBoard));
        OnPropertyChanged(nameof(CanContinue));
        OnPropertyChanged(nameof(BlockerSummary));
    }
}

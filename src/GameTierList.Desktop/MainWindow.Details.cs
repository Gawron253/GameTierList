using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using GameTierList.Core;
using GameTierList.Infrastructure;
using Microsoft.Win32;

namespace GameTierList.Desktop;

public partial class MainWindow
{
    private readonly Func<string?> chooseFolder;
    private readonly Func<string?> chooseCover;
    private ImmutableDictionary<uint, string> portraitNames = ImmutableDictionary<uint, string>.Empty;

    private string? ChooseSteamFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose a Steam folder containing steamapps or appcache", AddToRecent = false
        };
        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }

    private string? ChooseCoverFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a cover · cropped to 2:3", AddToRecent = false,
            Filter = "PNG or JPEG (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg"
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private void ResetDetails()
    {
        HideLookup();
        portraitNames = ImmutableDictionary<uint, string>.Empty;
        DetailTools.Visibility = Visibility.Collapsed;
        DetailStatus.Text = "";
    }

    private void UpdateDetailStatus()
    {
        if (editor == null) return;
        var (names, images) = CountDetails(editor.Entries);
        DetailStatus.Text = $"{Quantity(names, "name")}  ·  {Quantity(images, "cover")}";
    }

    private static (int Names, int Covers) CountDetails(IReadOnlyList<CollectionEntry> entries) =>
        (entries.Count(e => e.TitleOverride != null || e.SourceTitle != null), entries.Count(e => e.Cover != null));

    private void RemoveCoverClick(object sender, RoutedEventArgs e)
    {
        if (Games.SelectedItem is PreviewRow row) ApplyEdit(current => current.SetCover(row.GameId, null));
    }

    private async void SteamFolderClick(object sender, RoutedEventArgs e)
    {
        if (!LookupOpen || activeOperation != null || chooseFolder() is not { } folder) return;
        HideLookup();
        if (!CanEdit) return;
        var source = editor!.Entries;
        var portraits = portraitNames;
        await ReadDetailsAsync(token =>
        {
            var results = SteamLibrary.Read(folder, source, portraits, CoverImages.Decode, token);
            return current => current.FillMissing(results);
        }, "No new details. Try another Steam folder.");
    }

    private async void PickCoverClick(object sender, RoutedEventArgs e)
    {
        if (!CanEdit || sender is not Button { DataContext: PreviewRow row } || chooseCover() is not { } path) return;
        if (row.Cover == null && editor!.Entries.Count(e => e.Cover != null) >= Cover.MaxPerCollection)
        {
            DetailStatus.Text = $"Limit of {Cover.MaxPerCollection} covers. Remove one first.";
            return;
        }
        selectedId = row.GameId;
        await ReadDetailsAsync(token =>
        {
            var image = CoverImages.Decode(SteamLibrary.ReadImage(path, token));
            return current => current.SetCover(row.GameId, image);
        }, "This cover is already selected.");
    }

    private async Task ReadDetailsAsync(Func<CancellationToken, Action<CollectionEditor>> read, string unchanged)
    {
        var current = editor!;
        current.EndTitleEdit();
        using var cancellation = new CancellationTokenSource();
        activeOperation = cancellation;
        SetBusy(true);
        DetailStatus.Text = "Reading local files…";
        try
        {
            var apply = await Task.Run(() => read(cancellation.Token), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (editor != current || activeOperation != cancellation) return;
            activeOperation = null;
            SetBusy(false);
            var before = current.Entries;
            ApplyEdit(apply);
            if (ReferenceEquals(current.Entries, before)) DetailStatus.Text = unchanged;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            DetailStatus.Text = "Cancelled. No changes.";
        }
        catch (Exception ex) when (IsFileError(ex) || ex is NotSupportedException)
        {
            DetailStatus.Text = "Check the folder or try a PNG or JPEG up to 8 MiB.";
        }
        finally
        {
            if (activeOperation == cancellation)
            {
                activeOperation = null;
                SetBusy(false);
            }
        }
    }
}

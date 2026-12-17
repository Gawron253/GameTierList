using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameTierList.Application.Assets;
using GameTierList.Application.Session;
using GameTierList.Core;
using GameTierList.Infrastructure;
using Microsoft.Win32;

namespace GameTierList.Desktop.ViewModels;

public sealed record PortraitOption(Cover Image, string Credit, bool Steam);

public sealed partial class CollectionViewModel
{
    private CollectionEntry? _target;
    private int _galleryVersion;
    [ObservableProperty] private bool _galleryOpen;
    [ObservableProperty] private string _galleryMessage = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(UsingGrids))] private int _galleryProvider;
    public bool UsingGrids => GalleryProvider == 1;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ApplyPortraitCommand))] private bool _galleryBusy;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ApplyPortraitCommand))] private PortraitOption? _choice;
    public ObservableCollection<PortraitOption> Choices { get; } = [];
    public bool CanFindPortraits => _target is { Cover: null, Item.SteamId: not null };
    public bool CanSetAside => _target is { Cover: not null, Original: null, Item.SteamId: not null };
    public bool CanRestore => _target?.Original != null;
    public string RestoreLabel => $"Restore original · {_target?.Original?.Credit}";
    public string GalleryTitle => $"Cover for {SelectedEntry?.Title}";

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ChooseCover()
    {
        if (SelectedEntry == null) return;
        _target = _project.Session.Current.Collection(Id).Entry(SelectedEntry.Item);
        _galleryVersion++;
        Choices.Clear();
        Choice = null;
        GalleryProvider = 0;
        GalleryMessage = CanFindPortraits
            ? $"Only Steam AppID {_target.Item} goes to the selected service. Choose an image before applying."
            : "Add a local image to preview it. No change until you choose Use cover.";
        OnPropertyChanged(nameof(CanFindPortraits));
        OnPropertyChanged(nameof(CanSetAside));
        OnPropertyChanged(nameof(CanRestore));
        OnPropertyChanged(nameof(RestoreLabel));
        OnPropertyChanged(nameof(GalleryTitle));
        GalleryOpen = true;
    }

    [RelayCommand]
    private void CloseGallery()
    {
        _galleryVersion++;
        FindPortraitsCommand.Cancel();
        _target = null;
        GalleryOpen = false;
        Choices.Clear();
        Choice = null;
    }

    private bool CurrentTarget(int version)
    {
        if (version != _galleryVersion || _target == null || _project.Lifetime.IsCancellationRequested) return false;
        if (_project.Content == this && _project.Session.Current.Collections.TryGetValue(Id, out var c)
            && c.IndexOf(_target.Item) >= 0 && c.Entry(_target.Item) == _target) return true;
        GalleryMessage = "Game changed. Close and reopen the cover picker.";
        return false;
    }

    [RelayCommand]
    private async Task FindPortraitsAsync(PasswordBox? keyBox, CancellationToken cancellationToken)
    {
        var key = UsingGrids ? keyBox?.Password : null;
        keyBox?.Clear();
        if (!CanFindPortraits || GalleryBusy || _target?.Item.SteamId is not uint id) return;
        if (_project.IsFetchingDetails) { GalleryMessage = "Another lookup is running. Please wait."; return; }
        int version = _galleryVersion;
        if (!CurrentTarget(version)) return;
        var provider = UsingGrids ? DetailsProvider.SteamGridDb : DetailsProvider.Steam;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_project.Lifetime, cancellationToken);
        _project.IsFetchingDetails = GalleryBusy = true;
        GalleryMessage = "Looking for portrait covers…";
        try
        {
            var result = await _project.App.Details.PortraitsAsync(id, provider, key, linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            if (!CurrentTarget(version)) return;
            foreach (var cover in result.Options.Take(3))
            {
                if (provider == DetailsProvider.SteamGridDb && cover.SteamGridId == null) continue;
                AddChoice(new(cover, provider == DetailsProvider.Steam ? "Steam Store" :
                    $"SteamGridDB · #{cover.SteamGridId}", provider == DetailsProvider.Steam));
            }
            GalleryMessage = result.Issue switch
            {
                LookupIssue.None => "Select a portrait, then choose Use cover. Downloaded images are for private use.",
                LookupIssue.InvalidKey => "Enter a valid SteamGridDB API key.",
                LookupIssue.RateLimited => "Service rate limit reached. Try later.",
                _ => "No more usable covers. Try a local image or another source."
            };
        }
        catch (OperationCanceledException) { if (version == _galleryVersion) GalleryMessage = "Lookup cancelled."; }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException)
        { if (version == _galleryVersion) GalleryMessage = "Unable to load portraits."; }
        finally { _project.IsFetchingDetails = GalleryBusy = false; }
    }

    private void AddChoice(PortraitOption option)
    {
        if (!Choices.Contains(option) && Choices.Count < 12) Choices.Add(option);
        if (Choices.Contains(option)) Choice = option;
        else GalleryMessage = "Close the picker to start a new set of choices.";
    }

    [RelayCommand]
    private async Task LocalPortraitAsync()
    {
        var dialog = new OpenFileDialog { Filter = "Portrait|*.jpg;*.jpeg;*.png", AddToRecent = false };
        if (dialog.ShowDialog() == true) await PreviewFileAsync(dialog.FileName);
    }

    internal async Task PreviewFileAsync(string path)
    {
        int version = _galleryVersion;
        if (GalleryBusy || !CurrentTarget(version)) return;
        GalleryBusy = true;
        try
        {
            var pixels = await Task.Run(() =>
            {
                using var file = File.OpenRead(path);
                if (file.Length > 8 * 1024 * 1024) throw new InvalidDataException();
                var bytes = new byte[file.Length];
                file.ReadExactly(bytes);
                return CoverImages.Decode(bytes);
            }, _project.Lifetime);
            if (!CurrentTarget(version)) return;
            GalleryMessage = "Check the crop, then choose Use cover.";
            AddChoice(new(pixels, "Local image", false));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { if (version == _galleryVersion) GalleryMessage = "Choose a valid PNG or JPEG under 8 MiB."; }
        finally { GalleryBusy = false; }
    }

    private bool HasChoice() => Choice != null && !GalleryBusy;
    [RelayCommand(CanExecute = nameof(HasChoice))]
    private async Task ApplyPortraitAsync()
    {
        int version = _galleryVersion;
        if (GalleryBusy || !CurrentTarget(version) || Choice is not { } choice || !Choices.Contains(choice)) return;
        GalleryBusy = true;
        try
        {
            var asset = await SavePixelsAsync(choice.Image, _project.Lifetime);
            if (!CurrentTarget(version)) return;
            var target = _target!;
            var next = new CoverProvenance(target.AcceptedOccurrence, asset.Hash, choice.Image.SteamGridId, choice.Steam);
            CommitPortrait("Choose cover", target with { Cover = next, Original = target.Original ?? target.Cover }, asset);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        { GalleryMessage = "Cover could not be saved. Check project storage."; }
        finally { GalleryBusy = false; }
    }

    [RelayCommand]
    private async Task RestorePortraitAsync()
    {
        int version = _galleryVersion;
        if (GalleryBusy || !CurrentTarget(version) || _target?.Original is not { } original) return;
        try
        {
            var asset = _project.Session.Current.Assets[original.Asset];
            if (await Services.Assets.CheckAsync(asset, _project.Lifetime) != AssetAvailability.Available)
            {
                GalleryMessage = "The original file is missing or damaged.";
                return;
            }
            if (CurrentTarget(version))
                CommitPortrait("Restore original cover", _target! with { Cover = original, Original = null });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { GalleryMessage = "Cannot read the original cover."; }
    }

    [RelayCommand]
    private void SetAside()
    {
        if (GalleryBusy || !CanSetAside || !CurrentTarget(_galleryVersion)) return;
        if (_project.App.Dialogs?.Confirm("Keep original and clear cover",
            "Save the current image as a backup and clear this collection cover? You can restore it offline. Existing boards keep their images.") == true)
            CommitPortrait("Set aside cover", _target! with { Original = _target.Cover, Cover = null });
    }

    private void CommitPortrait(string label, CollectionEntry replacement, AssetRecord? asset = null)
    {
        if (_project.Execute(label, state =>
        {
            var source = state.Collection(Id);
            int index = source.IndexOf(replacement.Item);
            if (index < 0 || source.Entries[index] != _target) throw new InvalidOperationException("Game changed.");
            if (asset != null) state = state.WithAsset(asset);
            return state.WithCollection(source.WithEntries(source.Entries.SetItem(index, replacement)));
        }) is SessionResult.Accepted)
        {
            CloseGallery();
            Refresh(_project.Session.Current);
        }
        else GalleryMessage = "The change was not applied. Check the project status.";
    }
}

using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GameTierList.Core;
using GameTierList.Infrastructure.Data;
using Microsoft.Win32;

namespace GameTierList.Desktop;

public partial class MainWindow
{
    private Projects? library;
    private readonly Dictionary<Guid, CollectionEditor> editors = [];
    private readonly Func<string, bool> confirmDelete;
    private readonly Func<string?> chooseRoot;
    private Guid? activeId;
    private bool syncing, closingProject, invalidEdit;
    internal ProjectSession? Session { get; private set; }
    private bool Draft => Session != null && activeId == null && baseline != null;
    private bool Busy => NamingBoard || closingProject || activeOperation != null || LookupOpen || Session?.Status == ProjectStatus.Failed;
    private bool Overlay => Shell.ActualWidth < 1155;

    private void PickProject(string root)
    {
        library = new Projects(root);
        ShowImport();
        Start.Visibility = ProjectBar.Visibility = NoCollections.Visibility = Visibility.Collapsed;
        Picker.Visibility = Visibility.Visible;
        AppBar.Visibility = Workspace.Visibility = Visibility.Collapsed;
        Title = "GameTierList";
        RootLabel.Text = "Local storage   ·   " + Path.GetFileName(Path.TrimEndingDirectorySeparator(root)) + "  /  projects";
        RootLabel.ToolTip = library.Folder;
        ProjectName.Clear();
        PickerError.Text = "";
        try
        {
            ProjectList.ItemsSource = library.List();
            CreateProject.IsEnabled = true;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            ProjectList.ItemsSource = null;
            CreateProject.IsEnabled = false;
            PickerError.Text = "This location isn't writable. Choose a data folder for this session.";
        }
        ProjectList.SelectedIndex = ProjectList.Items.Count > 0 ? 0 : -1;
        OpenProject.IsEnabled = ProjectList.Items.Count > 0;
        EmptyProjects.Visibility = ProjectList.Items.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        if (OpenProject.IsEnabled) ProjectList.Focus();
        else ProjectName.Focus();
    }

    private string? ChooseDataFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Choose a data folder for this session", AddToRecent = false };
        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }

    private void ChooseRootClick(object sender, RoutedEventArgs e)
    {
        if (Session == null && chooseRoot() is { } folder) PickProject(folder);
    }

    private void NameKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !CreateProject.IsEnabled) return;
        e.Handled = true;
        OpenProjectClick(CreateProject, e);
    }

    private async void OpenProjectClick(object sender, RoutedEventArgs e)
    {
        if (library == null || !Picker.IsEnabled || Session != null) return;
        bool create = sender == CreateProject;
        string? name = create ? ProjectName.Text.Trim() : (ProjectList.SelectedItem as ProjectInfo)?.Name;
        if (name == null) return;
        Picker.IsEnabled = false;
        PickerError.Text = create ? "Creating…" : "Opening…";
        try
        {
            Session = await Task.Run(() => create ? library.Create(name) : library.Open(name));
        }
        catch (Exception ex) when (IsFileError(ex) || ex is JsonException or FormatException or InvalidCastException or OverflowException or InvalidOperationException)
        {
            PickerError.Text = create
                ? "Choose an unused project name without links or file path characters, and check folder access."
                : "This project is locked, damaged or unavailable. Close any other copy and try again.";
            return;
        }
        finally { Picker.IsEnabled = true; }

        Session.Changed += ProjectChanged;
        Title = name + " — GameTierList";
        ActiveProject.Text = name;
        ActiveProject.ToolTip = name;
        Picker.Visibility = Brand.Visibility = Visibility.Collapsed;
        Workspace.Visibility = AppBar.Visibility = ProjectBar.Visibility = Visibility.Visible;
        LegacyTitle.Text = "Import a collection";
        LegacyHelp.Text = "Preview an older .gamerank file. Your original stays unchanged.";
        OpenCollection.Content = "Import _collection…";
        ImportHeading.Text = "New collection";
        ImportSubheading.Text = "Review the games before adding them to your project.";
        Back.Content = "Cancel";
        Activate(Session.Current.Collections.FirstOrDefault()?.Id);
        Sidebar.Visibility = Overlay ? Visibility.Collapsed : Visibility.Visible;
        LayoutSidebar();
    }

    private void ToggleSidebar(object sender, RoutedEventArgs e)
    {
        if (Busy || Session == null) return;
        Sidebar.Visibility = Sidebar.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        LayoutSidebar();
    }

    private void ShellSizeChanged(object sender, SizeChangedEventArgs e)
    {
        LayoutSidebar();
        FitInspector();
    }

    private void LayoutSidebar()
    {
        bool expanded = Sidebar.Visibility == Visibility.Visible;
        bool overlay = expanded && Overlay;
        Shade.Visibility = overlay ? Visibility.Visible : Visibility.Collapsed;
        Workspace.Margin = new Thickness(expanded && !overlay ? 266 : 18, 0, 18, 12);
        Workspace.IsEnabled = !NamingBoard && !overlay && Session?.Status != ProjectStatus.Failed;
        DetailStatus.MaxWidth = Session == null ? 270 : Shell.ActualWidth < 1040 ? 128 : 180;
        if (Session != null) DetailStatus.Visibility = Shell.ActualWidth < 1040 && RemoveCover.Visibility == Visibility.Visible
            ? Visibility.Collapsed : Visibility.Visible;
    }

    private void HideOverlay()
    {
        if (Overlay) Sidebar.Visibility = Visibility.Collapsed;
        LayoutSidebar();
    }

    private void RefreshSidebar()
    {
        syncing = true;
        Collections.ItemsSource = Session!.Current.Collections;
        Collections.SelectedItem = activeId is Guid id ? Session.Current.Get(id) : null;
        var boards = Session.Current.Boards;
        Boards.ItemsSource = boards;
        Boards.SelectedItem = boardId is Guid bid ? Session.Current.Board(bid) : null;
        EmptyBoards.Visibility = boards.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        NewBoard.Visibility = activeId == null ? Visibility.Collapsed : Visibility.Visible;
        SidebarNewBoard.IsEnabled = (activeId != null || boardId != null) && !invalidEdit;
        var list = boardId == null ? Collections : Boards;
        string kind = boardId == null ? "collection" : "board";
        System.Windows.Automation.AutomationProperties.SetName(RenameInput, kind + " name");
        System.Windows.Automation.AutomationProperties.SetName(Earlier, "Move " + kind + " up");
        System.Windows.Automation.AutomationProperties.SetName(Later, "Move " + kind + " down");
        RenameInput.Text = (Collections.SelectedItem as CollectionItem)?.Name ?? (Boards.SelectedItem as RankingBoard)?.Name ?? "";
        RenameWarning.Text = "";
        Organize.Visibility = list.SelectedIndex < 0 ? Visibility.Collapsed : Visibility.Visible;
        Earlier.IsEnabled = list.SelectedIndex > 0;
        Later.IsEnabled = list.SelectedIndex < list.Items.Count - 1;
        if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
        syncing = false;
    }

    private void Activate(Guid? id)
    {
        editor?.EndTitleEdit();
        Ranking.ClearBoard();
        boardId = null;
        activeId = id;
        invalidEdit = false;
        ShowImport();
        Link.Clear();
        Count.Clear();
        FileOptions.IsExpanded = CountOptions.IsExpanded = false;
        Start.Visibility = CollectionName.Visibility = Visibility.Collapsed;
        NoCollections.Visibility = id == null ? Visibility.Visible : Visibility.Collapsed;
        HideOverlay();
        if (id is Guid key)
        {
            var item = Session!.Current.Get(key);
            var data = item.Snapshot;
            if (!editors.ContainsKey(key)) editors[key] = new CollectionEditor(data);
            ShowPreview(Preview(data), data);
            Heading.Text = item.Name;
            Heading.ToolTip = item.Name;
            Summary.Text = $"{data.Year}   ·   " + Summary.Text;
            Discard.Visibility = Back.Visibility = SaveCollection.Visibility = CountReview.Visibility = Notice.Visibility = Visibility.Collapsed;
            ModeLabel.Text = "Collection";
        }
        RefreshSidebar();
        ProjectChanged();
    }

    private static ReplayPreview Preview(CollectionSnapshot snapshot) =>
        new(snapshot.Year, snapshot.Entries.Select(e => e.Observation), snapshot.GamesPlayed)
        { IsManualCountOnly = snapshot.IsManualCountOnly };

    private bool LeaveEditor()
    {
        if (Busy || Session == null) return false;
        if ((invalidEdit || Draft) && !confirmDiscard()) return false;
        editor?.EndTitleEdit();
        if (invalidEdit && activeId is Guid id) editors.Remove(id);
        return true;
    }

    private void SwitchCollection(object sender, SelectionChangedEventArgs e)
    {
        if (syncing || Collections.SelectedItem is not CollectionItem item) return;
        if (LeaveEditor()) Activate(item.Id);
        else RefreshSidebar();
    }

    private void NewCollectionClick(object sender, RoutedEventArgs e)
    {
        if (!LeaveEditor()) return;
        Activate(null);
        NoCollections.Visibility = Visibility.Collapsed;
        Start.Visibility = Back.Visibility = Visibility.Visible;
        Link.Focus();
    }

    private void RenameClick(object sender, RoutedEventArgs e)
    {
        if (Busy || (boardId ?? activeId) is not Guid id) return;
        try
        {
            if (boardId != null)
            {
                Session!.RenameBoard(id, RenameInput.Text);
                Ranking.RefreshHeading();
                RefreshSidebar();
                return;
            }
            Session!.Rename(id, RenameInput.Text);
            Heading.Text = Session.Current.Get(id).Name;
            Heading.ToolTip = Heading.Text;
            RefreshSidebar();
        }
        catch (ArgumentException) { RenameWarning.Text = "Enter a unique name without links."; }
    }

    private void MoveCollectionClick(object sender, RoutedEventArgs e)
    {
        if (Busy) return;
        int direction = sender == Earlier ? -1 : 1;
        if (boardId is Guid board) Session!.MoveBoard(board, direction);
        else if (activeId is Guid id) Session!.Move(id, direction);
        RefreshSidebar();
    }

    private void DeleteClick(object sender, RoutedEventArgs e)
    {
        if (Busy || Session == null) return;
        if (boardId is Guid key)
        {
            var board = Session.Current.Board(key);
            if (!confirmDelete(board.Name) || Busy) return;
            Session.DeleteBoard(key);
            Activate(board.CollectionId);
            return;
        }
        if (activeId is not Guid id) return;
        if (Session.Current.Boards.Any(b => b.CollectionId == id))
        {
            RenameWarning.Text = "Delete this collection’s boards first.";
            return;
        }
        if (!confirmDelete(Session.Current.Get(id).Name) || Busy) return;
        Session.Delete(id);
        editors.Remove(id);
        Activate(Session.Current.Collections.FirstOrDefault()?.Id);
    }

    private void PrepareDraft(int year, bool legacy)
    {
        HideOverlay();
        Heading.ToolTip = null;
        NoCollections.Visibility = Visibility.Collapsed;
        CollectionName.Visibility = Visibility.Visible;
        SaveCollection.Content = "_Create collection";
        Discard.Visibility = Visibility.Collapsed;
        string name = (legacy ? "Imported " : "Steam Replay ") + year;
        int n = 2;
        string suggestion = name;
        while (Session!.Current.Collections.Any(c => c.Name.Equals(suggestion, StringComparison.OrdinalIgnoreCase)))
            suggestion = $"{name} ({n++})";
        CollectionName.Text = suggestion;
        if (legacy)
            SetNotice("Import a separate collection. Game IDs belong to this collection only. Your original file stays unchanged.", NoticeKind.Info);
        UpdateSaveState();
        RefreshSidebar();
        ProjectChanged();
    }

    private void CollectionNameChanged(object sender, TextChangedEventArgs e) => UpdateSaveState();

    private void CreateDraft()
    {
        if (!Draft || Busy || !SaveCollection.IsEnabled) return;
        try
        {
            var data = editor!.Snapshot(CountReview.IsChecked == true);
            var id = Session!.Add(CollectionName.Text, data);
            Activate(id);
        }
        catch (ArgumentException) { Feedback.Text = "Choose a different collection name."; }
        catch (InvalidDataException) { Feedback.Text = "Check your titles and collection choices."; }
    }

    private void Autosave()
    {
        if (activeId is not Guid id || Session == null || editor == null || Session.Status == ProjectStatus.Failed || closingProject) return;
        invalidEdit = !SaveCollection.IsEnabled;
        if (!invalidEdit)
        {
            try
            {
                var snapshot = editor.Snapshot(baseline!.CountReviewed);
                if (!Session.Current.Get(id).Snapshot.Entries.SequenceEqual(snapshot.Entries)) Session.Edit(id, snapshot);
            }
            catch (InvalidDataException) { invalidEdit = true; }
        }
        ProjectChanged();
    }

    private void ProjectChanged()
    {
        if (Session == null) return;
        var state = Session.Status;
        bool failed = state == ProjectStatus.Failed;
        SaveStatus.Text = failed ? "Save failed" : invalidEdit ? "Unsaved" : state == ProjectStatus.Saving ? "Saving…" : Draft ? "Draft" : "Saved";
        SaveStatus.Foreground = (System.Windows.Media.Brush)Resources[invalidEdit || failed || Draft ? "WarningText" : "SuccessText"];
        SaveStatus.ToolTip = $"Saved revision {Session.Committed.Revision} of {Session.Current.Revision}";
        Recovery.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
        if (failed) BoardPrompt.Visibility = Visibility.Collapsed;
        AppBar.IsEnabled = Sidebar.IsEnabled = NoCollections.IsEnabled = !failed && !NamingBoard;
        NewBoard.IsEnabled = !invalidEdit;
        SidebarNewBoard.IsEnabled = (activeId != null || boardId != null) && !invalidEdit;
        Ranking.IsEnabled = !failed;
        LayoutSidebar();
        if (failed)
        {
            activeOperation?.Cancel();
            FailureMessage.Text = $"Revision {Session.Committed.Revision} is safe. Check free space and folder access. Retry to keep your changes or discard everything since that save.";
            RetryProject.Focus();
        }
    }

    private async void RetryClick(object sender, RoutedEventArgs e)
    {
        if (!closingProject && Session?.Status == ProjectStatus.Failed) await Session.RetryAsync();
    }

    private void DiscardProjectClick(object sender, RoutedEventArgs e)
    {
        if (closingProject || Session?.Status != ProjectStatus.Failed || !confirmDiscard()) return;
        Session.Discard();
        editors.Clear();
        if (boardId is Guid key && Session.Current.Boards.Any(b => b.Id == key))
        {
            ActivateBoard(key);
            return;
        }
        Activate(Session.Current.Collections.Any(c => c.Id == activeId) ? activeId : Session.Current.Collections.FirstOrDefault()?.Id);
    }

    private async void CloseProjectClick(object sender, RoutedEventArgs e) => await CloseCurrentAsync();

    internal async Task<bool> CloseCurrentAsync()
    {
        if (!LeaveEditor()) return false;
        closingProject = true;
        Shell.IsEnabled = false;
        var current = Session!;
        try
        {
            if (!await current.TryCloseAsync()) return false;
            current.Changed -= ProjectChanged;
            Ranking.ClearBoard();
            boardId = null;
            Boards.ItemsSource = null;
            Session = null;
            activeId = null;
            invalidEdit = false;
            editors.Clear();
            Sidebar.Visibility = CollectionName.Visibility = Visibility.Collapsed;
            LayoutSidebar();
            ApiKey.Clear();
            Link.Clear();
            Count.Clear();
            PickProject(Path.GetDirectoryName(library!.Folder)!);
            return true;
        }
        finally
        {
            Shell.IsEnabled = true;
            closingProject = false;
            ProjectChanged();
        }
    }

    private async void CloseProjectWindow(CancelEventArgs e)
    {
        e.Cancel = true;
        if (closingProject || Session == null) return;
        if (activeOperation != null) { activeOperation.Cancel(); return; }
        HideLookup();
        BoardPrompt.Visibility = Visibility.Collapsed;
        if (await CloseCurrentAsync()) _ = Dispatcher.BeginInvoke(new Action(Close));
    }
}

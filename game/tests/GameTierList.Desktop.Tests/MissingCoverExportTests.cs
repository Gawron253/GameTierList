using System.IO;
using System.Windows;
using System.Windows.Controls;
using GameTierList.Desktop.ViewModels;
using GameTierList.Desktop.Views;

namespace GameTierList.Desktop.Tests;

public sealed partial class GameFlowTests
{
    [Fact]
    public Task MissingCoversNeedAChoiceBeforeExport() => Ui.RunAsync(async () =>
    {
        await using var harness = await DesktopHarness.CreateAsync();
        var project = harness.Project;
        var dialogs = harness.Dialogs;
        var collection = await harness.CreateCollectionAsync(excludeAll: false);
        var folder = harness.ExportFolder;
        dialogs.Folder = folder;

        // Nothing has a cover yet, so there is nothing to offer.
        await collection.ExportCoversCommand.ExecuteAsync(null);
        Assert.Contains("None of the included games", project.Status + string.Concat(dialogs.Messages), StringComparison.Ordinal);
        Assert.Empty(dialogs.Questions);
        Assert.Empty(Directory.GetDirectories(folder));

        var image = Path.Combine(folder, "local.jpg");
        await File.WriteAllBytesAsync(image, DesktopHarness.Jpeg(90));
        collection.SelectedEntry = collection.Entries[0];
        collection.ChooseCoverCommand.Execute(null);
        await collection.PreviewFileAsync(image);
        await collection.ApplyPortraitCommand.ExecuteAsync(null);

        await collection.ExportCoversCommand.ExecuteAsync(null);
        Assert.Single(dialogs.Questions);
        Assert.Empty(Directory.GetDirectories(folder));
        dialogs.Answer = true;
        await collection.ExportCoversCommand.ExecuteAsync(null);
        Assert.Equal(2, Directory.GetFiles(Assert.Single(Directory.GetDirectories(folder))).Length);
        Assert.Contains("11 without a cover left out", project.Status, StringComparison.Ordinal);

        collection.NewBoardName = "Tiles";
        await collection.CreateBoardCommand.ExecuteAsync(null);
        var board = Assert.IsType<BoardViewModel>(project.Content);
        board.IncludeUnrankedInPng = true;
        dialogs.SaveFile = Path.Combine(folder, "board.png");
        await board.ExportPngCommand.ExecuteAsync(null);
        Assert.False(File.Exists(dialogs.SaveFile));

        dialogs.ReviewPng = preview =>
        {
            Assert.False(preview.UseTitleTiles);
            Assert.False(preview.CanContinue);
            Assert.Equal(11, preview.UncoveredCount);
            preview.UseTitleTiles = true;
            Assert.True(preview.CanContinue);
            Assert.Empty(preview.MissingOrBrokenInScope);
            Assert.True(preview.CanOpenUpdateBoard);
            preview.IncludeUnranked = false;
            Assert.False(preview.HasUncovered);
            preview.IncludeUnranked = true;

            var dialog = new PngExportDialog { DataContext = preview };
            var root = (FrameworkElement)dialog.Content;
            root.Measure(new Size(560, 600));
            root.Arrange(new Rect(0, 0, 560, 600));
            root.UpdateLayout();
            var box = Assert.Single(FindChildren<CheckBox>(root));
            Assert.Equal(Visibility.Visible, box.Visibility);
            Assert.True(box.IsChecked);
            Assert.Equal("Show a title tile for 11 games without a cover", box.Content);
            dialog.Close();
        };
        await board.ExportPngCommand.ExecuteAsync(null);
        Assert.True(File.Exists(dialogs.SaveFile), project.Status);
    });
}

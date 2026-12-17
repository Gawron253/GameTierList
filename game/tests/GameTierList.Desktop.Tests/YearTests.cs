using System.Globalization;
using System.IO;
using GameTierList.Application.Session;
using GameTierList.Core;
using GameTierList.Desktop.Services;
using GameTierList.Desktop.ViewModels;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Archives;
using GameTierList.Infrastructure.Storage;

namespace GameTierList.Desktop.Tests;

public sealed partial class GameFlowTests
{
    [Theory]
    [InlineData(904, 530)]
    [InlineData(1240, 820)]
    public Task CombinedYearsKeepIndependentRecords(int width, int height) => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-years-");
        var dialogs = new FakeDialogs { Answer = true };
        var catalog = new Catalog();
        var app = new AppServices(root.FullName, new ReplayImporter(() => throw new InvalidOperationException(), TimeSpan.FromSeconds(5)), catalog)
            { Dialogs = dialogs };
        var shell = new ShellViewModel(app) { NewProjectName = "Library" };
        var window = new MainWindow { Width = width, Height = height, DataContext = shell };
        try
        {
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            var acq = project.Acquisition;
            async Task<CollectionViewModel> Annual(string name, int year, int extra, int? sessions, int? share)
            {
                project.NewCollectionCommand.Execute(null);
                acq.YearText = year.ToString(CultureInfo.InvariantCulture);
                var games = new object[]
                {
                    new { appid = 501, demo = false, playtest = false, total_sessions = sessions,
                        total_playtime_percentagex100 = share, played_controller = sessions.HasValue ? (bool?)(sessions > 0) : null },
                    new { appid = extra, demo = false, playtest = false, total_sessions = 4, total_playtime_percentagex100 = 1300 }
                };
                var path = Path.Combine(root.FullName, "sample.html");
                await File.WriteAllTextAsync(path, DesktopHarness.AnnualPage(new { game_summary = games }, 2, year: year));
                await acq.ReadAsync(path, CancellationToken.None);
                Assert.True(acq.HasPreview, acq.Failure);
                acq.CollectionName = name;
                acq.CreateCommand.Execute(null);
                var vm = Assert.IsType<CollectionViewModel>(project.Content);
                vm.SelectedEntry = vm.Entries[1];
                vm.TitleOverrideText = "Twin Moons";
                vm.SetTitleOverrideCommand.Execute(null);
                vm.Entries[0].Status = GameStatus.Completed;
                return vm;
            }

            var first = await Annual("Original run", 2024, 702, 22, 4250);
            var info = new GameInfo(new("Night flight", "Harbour Works", new(2022, 1, 1), new(2026, 1, 1)),
                new("Adventure", "Moon", Support.Yes, Support.Unknown, new(2026, 2, 1)));
            Assert.IsType<SessionResult.Accepted>(project.Session.Execute("Add game information", state =>
            {
                var source = state.Collection(first.Id);
                return state.WithCollection(source.WithEntries(source.Entries.SetItem(0, source.Entries[0] with { Info = info })));
            }));
            await first.FetchDetailsCommand.ExecuteAsync(null);
            await Ui.UntilAsync(() => first.Entries[0].HasCover, "looked up");
            first.Entries[0].Included = false;
            Assert.True(first.MoveEntryTo(first.Entries[1], 0));
            first.NewBoardName = "2024 picks";
            await first.CreateBoardCommand.ExecuteAsync(null);
            var board = Assert.IsType<BoardViewModel>(project.Content);
            var second = await Annual("Return visits", 2025, 703, null, null);
            var third = await Annual("Second snapshot", 2025, 704, 0, 0);
            third.Entries[1].Included = false;
            var omitted = await Annual("Unselected", 2026, 705, 5, 250);
            var prior = project.Session.Current;
            project.NewCollectionCommand.Execute(null);
            acq.PickYearsCommand.Execute(null);
            acq.Sources[0].Chosen = true;
            acq.CombineCommand.Execute(null);
            Assert.Same(prior, project.Session.Current);
            acq.CancelCombineCommand.Execute(null);
            Assert.Same(prior, project.Session.Current);
            acq.PickYearsCommand.Execute(null);
            foreach (var choice in acq.Sources.Take(3)) choice.Chosen = true;
            acq.CombinedName = "My returning games";
            await RenderAsync(window, "choose-years", width, height);
            acq.CombineCommand.Execute(null);
            var combined = Assert.IsType<CollectionViewModel>(project.Content);
            Assert.True(combined.IsCombined);
            var id = combined.Id;
            var sourceIds = new[] { first.Id, second.Id, third.Id, omitted.Id };
            var snapshot = project.Session.Current.Collection(id);
            var all = snapshot.Entries;
            Assert.Equal<uint?>([702, 501, 703, 704], all.Select(e => e.Item.SteamId));
            Assert.Equal<bool>([true, true, true, false], all.Select(e => e.Included));
            Assert.Equal(3, combined.Entries.Count(e => e.Title == "Twin Moons"));
            Assert.True(combined.Entries[1].HasCover);
            Assert.Equal(info, all[1].Info);
            Assert.Contains("2022", combined.Entries[1].ReleaseLabel, StringComparison.Ordinal);
            Assert.Equal(GameStatus.Unset, combined.Entries[1].Status);
            Assert.Equal<long?>([null, 4, 26], combined.YearSummaries.Select(x => x.Sessions));
            var years = combined.Entries[1].Facts.Years;
            Assert.Equal<int>([2025, 2025, 2024], years.Select(y => y.Year));
            Assert.Equal<int?>([null, 0, 4250], years.Select(y => y.Play.TotalPlaytimePercentageX100));
            Assert.Equal<bool?>([null, false, true], years.Select(y => y.Play.PlayedController));
            Assert.Null(combined.Entries[1].Facts.Annual);
            combined.PlayedYear = "2024";
            Assert.Equal<uint?>([702, 501], combined.View.Cast<EntryViewModel>().Select(e => e.Item.SteamId));
            combined.PlayedYear = "2025";
            Assert.Equal<uint?>([501, 703, 704], combined.View.Cast<EntryViewModel>().Select(e => e.Item.SteamId));
            combined.ClearFiltersCommand.Execute(null);
            combined.SelectedEntry = combined.Entries[1];
            combined.ViewMode = CollectionViewMode.List;
            combined.InspectorOpen = width > 1000;
            await RenderAsync(window, "year-stats", width, height);
            foreach (var key in sourceIds) Assert.Same(prior.Collection(key), project.Session.Current.Collection(key));
            Assert.Same(prior.Board(board.Id), project.Session.Current.Board(board.Id));
            Assert.IsType<SessionResult.Accepted>(project.Session.Undo());
            Assert.False(project.Session.Current.Collections.ContainsKey(id));
            Assert.IsType<SessionResult.Accepted>(project.Session.Redo());
            project.ShowCollection(id);
            dialogs.SaveFile = Path.Combine(root.FullName, "combined.gamerankx");
            await project.ExportProjectCommand.ExecuteAsync(null);
            var clone = Path.Combine(root.FullName, "clone");
            await ProjectArchiveImporter.ImportAsync(dialogs.SaveFile, clone, ArchiveLimits.Default, CancellationToken.None);
            void Check(ProjectState state)
            {
                Assert.Equal(all.ToArray(), state.Collection(id).Entries.ToArray());
                Assert.Equal(years.ToArray(), state.Observation(state.Collection(id).Entries[1].AcceptedOccurrence).Years.ToArray());
                foreach (var key in sourceIds)
                    Assert.Equal(prior.Collection(key).Entries.ToArray(), state.Collection(key).Entries.ToArray());
            }
            await using (var store = await SqliteProjectStore.OpenAsync(clone, CancellationToken.None))
                Check(ProjectState.FromData(await store.LoadAsync(CancellationToken.None)));
            Assert.True(await shell.CloseProjectAsync());
            await shell.OpenProjectCommand.ExecuteAsync("Library");
            Check(Assert.IsType<ProjectViewModel>(shell.Project).Session.Current);
            Assert.Equal(1, catalog.Calls);
        }
        finally
        {
            if (shell.Project != null) await shell.CloseProjectAsync();
            window.DataContext = null;
            window.Close();
            app.Dispose();
            root.Delete(true);
        }
    });
}

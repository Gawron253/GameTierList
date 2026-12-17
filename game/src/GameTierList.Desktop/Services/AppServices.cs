using System.IO;
using System.Reflection;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Assets;
using GameTierList.Infrastructure.Portable;

namespace GameTierList.Desktop.Services;

/// <summary>Application-lifetime services, created once at the composition root.</summary>
public sealed class AppServices : IDisposable
{
    public AppServices(string dataRoot, ReplayImporter? importer = null, IOnlineDetails? details = null)
    {
        DataRoot = dataRoot;
        ProjectsFolder = PortableDataRoot.ProjectsFolder(dataRoot);
        Directory.CreateDirectory(ProjectsFolder);
        Version = typeof(AppServices).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0] ?? "dev";

        Importer = importer ?? new ReplayImporter();
        Details = details ?? new OnlineDetails(CoverImages.DecodeOnline, CoverImages.DecodeSteam);
        Preferences = new UiPreferencesService(dataRoot);
    }

    public string DataRoot { get; }

    public string ProjectsFolder { get; }

    public string Version { get; }

    public ReplayImporter Importer { get; }
    public IOnlineDetails Details { get; }

    /// <summary>Portable UI settings persisted inside <see cref="DataRoot"/>.</summary>
    public UiPreferencesService Preferences { get; }

    /// <summary>Runtime theme manager wired by the composition root.</summary>
    public ThemeManager? Themes { get; set; }


    /// <summary>Set by the composition root once the main window exists.</summary>
    public IDialogService? Dialogs { get; set; }

    public static ProjectServices ForProject(string projectDirectory)
    {
        var assets = new AssetStore(projectDirectory);
        return new ProjectServices(assets, new ThumbnailLoader(new ThumbnailCache(projectDirectory, assets)));
    }

    public void Dispose()
    {
        Preferences.Dispose();
        Themes?.Dispose();

    }
}

/// <summary>Services bound to one open project folder.</summary>
public sealed record ProjectServices(AssetStore Assets, ThumbnailLoader Thumbnails);

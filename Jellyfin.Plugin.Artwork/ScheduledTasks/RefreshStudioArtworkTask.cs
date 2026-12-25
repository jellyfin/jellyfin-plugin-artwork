using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Artwork.Providers;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Artwork.ScheduledTasks;

/// <summary>
/// Scheduled task that keeps the local artwork bundle in sync with the latest jellyfin-artwork release.
/// </summary>
public class RefreshStudioArtworkTask : IScheduledTask
{
    private readonly IStudioArtworkManager _artworkManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IProviderManager _providerManager;
    private readonly IFileSystem _fileSystem;
    private readonly IServerConfigurationManager _configurationManager;
    private readonly ILogger<RefreshStudioArtworkTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RefreshStudioArtworkTask"/> class.
    /// </summary>
    /// <param name="artworkManager">Instance of the <see cref="IStudioArtworkManager"/> interface.</param>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    /// <param name="providerManager">Instance of the <see cref="IProviderManager"/> interface.</param>
    /// <param name="fileSystem">Instance of the <see cref="IFileSystem"/> interface.</param>
    /// <param name="configurationManager">Instance of the <see cref="IServerConfigurationManager"/> interface.</param>
    /// <param name="logger">Instance of the <see cref="ILogger{RefreshStudioArtworkTask}"/> interface.</param>
    public RefreshStudioArtworkTask(
        IStudioArtworkManager artworkManager,
        ILibraryManager libraryManager,
        IProviderManager providerManager,
        IFileSystem fileSystem,
        IServerConfigurationManager configurationManager,
        ILogger<RefreshStudioArtworkTask> logger)
    {
        _artworkManager = artworkManager;
        _libraryManager = libraryManager;
        _providerManager = providerManager;
        _fileSystem = fileSystem;
        _configurationManager = configurationManager;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Refresh studio artwork";

    /// <inheritdoc />
    public string Key => "RefreshStudioArtwork";

    /// <inheritdoc />
    public string Description => "Downloads the latest jellyfin-artwork release and refreshes all studio images when it changed.";

    /// <inheritdoc />
    public string Category => "Library";

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
        => new[]
        {
            new TaskTriggerInfo { Type = TaskTriggerInfoType.StartupTrigger },
            new TaskTriggerInfo { Type = TaskTriggerInfoType.IntervalTrigger, IntervalTicks = TimeSpan.FromHours(24).Ticks }
        };

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var plugin = ArtworkPlugin.Instance!;
        try
        {
            if (await _artworkManager.EnsureUpToDateAsync(cancellationToken).ConfigureAwait(false))
            {
                // Persisted, so an interrupted refresh is picked up again by the next run.
                plugin.Configuration.ReplaceAllImagesOnNextRun = true;
                plugin.SaveConfiguration();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to update the artwork bundle");
            return;
        }

        // The download is a tiny share of the runtime, leave the progress bar to the studios.
        progress.Report(5);

        if (!plugin.Configuration.ReplaceAllImagesOnNextRun)
        {
            return;
        }

        await RefreshStudioImagesAsync(progress, cancellationToken).ConfigureAwait(false);

        plugin.Configuration.ReplaceAllImagesOnNextRun = false;
        plugin.SaveConfiguration();
    }

    private async Task RefreshStudioImagesAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var studios = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = new[] { BaseItemKind.Studio }
        });

        // Shared, so directory listings are cached between studios.
        var directoryService = new DirectoryService(_fileSystem);
        var total = studios.Count;
        var processed = 0;

        await Parallel.ForEachAsync(
            studios,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = GetParallelism(),
                CancellationToken = cancellationToken
            },
            async (item, ct) =>
            {
                try
                {
                    // Studios without a persisted entity have no id yet, looking them up by name creates it.
                    var studio = item.Id.Equals(Guid.Empty) ? _libraryManager.GetStudio(item.Name) : item;

                    // Not shared: the server drops the image types a studio has custom images for from the options.
                    var options = new MetadataRefreshOptions(directoryService)
                    {
                        ImageRefreshMode = MetadataRefreshMode.FullRefresh,
                        ReplaceImages = ArtworkProviderHelper.BundledImages
                    };

                    await _providerManager.RefreshSingleItem(studio, options, ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    _logger.LogWarning(ex, "Failed to refresh the images of studio {Name}", item.Name);
                }

                progress.Report(5 + (Interlocked.Increment(ref processed) * 95.0 / total));
            }).ConfigureAwait(false);
    }

    // Same rule as the server's library scan.
    private int GetParallelism()
    {
        var fanout = _configurationManager.Configuration.LibraryScanFanoutConcurrency;
        return fanout > 0 ? fanout : Math.Max(1, Environment.ProcessorCount - 3);
    }
}

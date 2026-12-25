using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Artwork.Providers;

/// <summary>
/// Provides studio images from the local jellyfin-artwork bundle.
/// </summary>
public class StudioBundleProvider : IDynamicImageProvider, IHasOrder
{
    private readonly IStudioArtworkManager _studioArtworkManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="StudioBundleProvider"/> class.
    /// </summary>
    /// <param name="studioArtworkManager">Instance of the <see cref="IStudioArtworkManager"/> interface.</param>
    public StudioBundleProvider(IStudioArtworkManager studioArtworkManager)
    {
        _studioArtworkManager = studioArtworkManager;
    }

    /// <inheritdoc />
    public string Name
        => "Studio Artwork Bundle";

    /// <inheritdoc />
    /// <remarks>Goes before the server's own studio provider, which only has the legacy thumbs.</remarks>
    public int Order
        => 1;

    /// <inheritdoc />
    public bool Supports(BaseItem item)
        => item is Studio;

    /// <inheritdoc />
    public IEnumerable<ImageType> GetSupportedImages(BaseItem item)
        => ArtworkProviderHelper.BundledImages;

    /// <inheritdoc />
    public Task<DynamicImageResponse> GetImage(BaseItem item, ImageType type, CancellationToken cancellationToken)
        => Task.FromResult(ArtworkProviderHelper.GetBundledImageResponse(_studioArtworkManager.GetStudioImage(item, type)));
}

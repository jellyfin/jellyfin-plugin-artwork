using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Artwork.Providers;

/// <summary>
/// Provides generic placeholder images for studios no other provider has artwork for.
/// </summary>
public class StudioPlaceholderProvider : IDynamicImageProvider, IHasOrder
{
    private readonly IStudioArtworkManager _studioArtworkManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="StudioPlaceholderProvider"/> class.
    /// </summary>
    /// <param name="studioArtworkManager">Instance of the <see cref="IStudioArtworkManager"/> interface.</param>
    public StudioPlaceholderProvider(IStudioArtworkManager studioArtworkManager)
    {
        _studioArtworkManager = studioArtworkManager;
    }

    /// <inheritdoc />
    public string Name
        => "Studio Artwork Placeholder";

    /// <inheritdoc />
    /// <remarks>Goes after all other studio providers.</remarks>
    public int Order
        => 100;

    /// <inheritdoc />
    public bool Supports(BaseItem item)
        => item is Studio;

    /// <inheritdoc />
    public IEnumerable<ImageType> GetSupportedImages(BaseItem item)
        => ArtworkProviderHelper.BundledImages;

    /// <inheritdoc />
    public Task<DynamicImageResponse> GetImage(BaseItem item, ImageType type, CancellationToken cancellationToken)
        => Task.FromResult(ArtworkProviderHelper.GetBundledImageResponse(_studioArtworkManager.GetPlaceholderImage(item, type)));
}

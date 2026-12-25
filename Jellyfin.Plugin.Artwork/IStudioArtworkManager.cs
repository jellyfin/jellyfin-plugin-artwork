using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Artwork;

/// <summary>
/// Maintains a local copy of the jellyfin-artwork release bundle and answers studio image lookups against it.
/// </summary>
public interface IStudioArtworkManager
{
    /// <summary>
    /// Gets the bundled image for a studio.
    /// </summary>
    /// <param name="studio">The studio.</param>
    /// <param name="imageType">The image type.</param>
    /// <returns>The path of the studio's own copy of the image, or <c>null</c> if the bundle has none.</returns>
    string? GetStudioImage(BaseItem studio, ImageType imageType);

    /// <summary>
    /// Gets the bundle's generic placeholder image for a studio.
    /// </summary>
    /// <param name="studio">The studio.</param>
    /// <param name="imageType">The image type.</param>
    /// <returns>The path of the studio's own copy of the placeholder, or <c>null</c> if the bundle has none.</returns>
    string? GetPlaceholderImage(BaseItem studio, ImageType imageType);

    /// <summary>
    /// Downloads the latest jellyfin-artwork release bundle if it differs from the local copy.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>true</c> when a new bundle was applied; <c>false</c> when the local copy was already up to date.</returns>
    Task<bool> EnsureUpToDateAsync(CancellationToken cancellationToken);
}

using System.Collections.Generic;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;

namespace Jellyfin.Plugin.Artwork.Providers
{
    /// <summary>
    /// The artwork provider helper.
    /// </summary>
    public static class ArtworkProviderHelper
    {
        private static readonly IReadOnlyList<ImageType> SupportedImages = new[]
        {
            ImageType.Primary,
            ImageType.Thumb,
            ImageType.Logo,
            ImageType.Backdrop
        };

        /// <summary>
        /// Gets the supported image types.
        /// </summary>
        /// <returns>The supported image types.</returns>
        public static IEnumerable<ImageType> GetSupportedImages => SupportedImages;

        /// <summary>
        /// Gets the image types the artwork bundle ships.
        /// </summary>
        public static IReadOnlyList<ImageType> BundledImages { get; } = new[]
        {
            ImageType.Primary,
            ImageType.Thumb,
            ImageType.Logo
        };

        /// <summary>
        /// Gets the response for a bundled image.
        /// </summary>
        /// <param name="path">The local path of the image, or <c>null</c> if there is none.</param>
        /// <returns>The response.</returns>
        public static DynamicImageResponse GetBundledImageResponse(string? path)
            => new ()
            {
                HasImage = path is not null,
                Path = path,

                // Makes the server use the path as it is. With File it moves the image to the studio's metadata folder,
                // where it counts as the user's own image and is never replaced by newer artwork.
                Protocol = MediaProtocol.Http
            };
    }
}
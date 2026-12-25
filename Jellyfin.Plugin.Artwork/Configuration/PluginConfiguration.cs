using System;
using System.Diagnostics.CodeAnalysis;
using Jellyfin.Plugin.Artwork.Models;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Artwork.Configuration
{
    /// <summary>
    /// Artwork plugin configuration.
    /// </summary>
    public class PluginConfiguration : BasePluginConfiguration
    {
        /// <summary>
        /// Gets or sets the list of artwork repos.
        /// </summary>
        [SuppressMessage(category: "Performance", checkId: "CA1819", Target = "ArtworkRepos", Justification = "Xml Serializer doesn't support IReadOnlyList")]
        public ArtworkRepo[] ArtworkRepos { get; set; } = Array.Empty<ArtworkRepo>();

        /// <summary>
        /// Gets or sets a value indicating whether the next run of the studio artwork task refreshes all studio images,
        /// even if the local artwork bundle is already up to date. Cleared once the refresh is done.
        /// </summary>
        public bool ReplaceAllImagesOnNextRun { get; set; }
    }
}
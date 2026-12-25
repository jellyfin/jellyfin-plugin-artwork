using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Extensions;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Artwork;

/// <inheritdoc />
public class StudioArtworkManager : IStudioArtworkManager
{
    private const string ReleaseAssetUrl = "https://github.com/jellyfin/jellyfin-artwork/releases/download/latest/release.zip";

    // Raster first: the server can't resize or convert SVG, so .svg is only used
    // for studios where the bundle ships nothing else.
    private static readonly string[] _imageExtensions = { ".webp", ".png", ".jpg", ".svg" };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<StudioArtworkManager> _logger;
    private readonly Lock _manifestLock = new ();

    private volatile ManifestIndex? _manifest;

    /// <summary>
    /// Initializes a new instance of the <see cref="StudioArtworkManager"/> class.
    /// </summary>
    /// <param name="httpClientFactory">Instance of the <see cref="IHttpClientFactory"/> interface.</param>
    /// <param name="logger">Instance of the <see cref="ILogger{StudioArtworkManager}"/> interface.</param>
    public StudioArtworkManager(IHttpClientFactory httpClientFactory, ILogger<StudioArtworkManager> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    private static string DataPath => ArtworkPlugin.Instance!.DataFolderPath;

    private static string BundlePath => Path.Combine(DataPath, "artwork");

    private static string ManifestPath => Path.Combine(BundlePath, "studios.json");

    private static string ReleaseTagPath => Path.Combine(DataPath, "release.tag");

    /// <inheritdoc />
    public string? GetStudioImage(BaseItem studio, ImageType imageType)
    {
        var slug = ResolveSlug(studio);
        if (string.IsNullOrEmpty(slug))
        {
            return null;
        }

        // The bundle shards studios by the first character of the slug, e.g. studios/a/abema/.
        var kind = GetImageKind(imageType);
        return CopyForStudio(studio, kind, FindImage(Path.Combine(BundlePath, "studios", slug[..1], slug), kind));
    }

    /// <inheritdoc />
    public string? GetPlaceholderImage(BaseItem studio, ImageType imageType)
    {
        // There is no logo placeholder, the primary one stands in for it.
        var placeholder = imageType == ImageType.Thumb ? "placeholder-thumb" : "placeholder-primary";
        return CopyForStudio(studio, GetImageKind(imageType), FindImage(BundlePath, placeholder));
    }

    /// <inheritdoc />
    public async Task<bool> EnsureUpToDateAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ReleaseAssetUrl);
        if (Directory.Exists(BundlePath) && File.Exists(ReleaseTagPath))
        {
            var currentTag = await File.ReadAllTextAsync(ReleaseTagPath, cancellationToken).ConfigureAwait(false);
            request.Headers.IfNoneMatch.TryParseAdd(currentTag);
        }

        using var response = await _httpClientFactory
            .CreateClient(NamedClient.Default)
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotModified)
        {
            _logger.LogDebug("The local artwork bundle is up to date");
            return false;
        }

        response.EnsureSuccessStatusCode();

        _logger.LogInformation("Downloading new artwork bundle");
        await ReplaceBundleAsync(response, cancellationToken).ConfigureAwait(false);
        _manifest = null;
        await File.WriteAllTextAsync(ReleaseTagPath, response.Headers.ETag?.ToString(), cancellationToken).ConfigureAwait(false);

        return true;
    }

    private static async Task ReplaceBundleAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var downloadPath = Path.Combine(DataPath, "release.zip");
        var stagingPath = BundlePath + ".new";
        var backupPath = BundlePath + ".old";

        Directory.CreateDirectory(DataPath);
        DeleteDirectory(stagingPath);

        try
        {
            var download = File.Create(downloadPath);
            await using (download.ConfigureAwait(false))
            {
                await response.Content.CopyToAsync(download, cancellationToken).ConfigureAwait(false);
            }

            await ZipFile.ExtractToDirectoryAsync(downloadPath, stagingPath, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(downloadPath);
        }

        DeleteDirectory(backupPath);
        if (Directory.Exists(BundlePath))
        {
            Directory.Move(BundlePath, backupPath);
        }

        Directory.Move(stagingPath, BundlePath);
        DeleteDirectory(backupPath);
    }

    private static void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    private static string GetImageKind(ImageType imageType)
        => imageType.ToString().ToLowerInvariant();

    private static string? FindImage(string directory, string fileName)
        => _imageExtensions
            .Select(extension => Path.Combine(directory, fileName + extension))
            .FirstOrDefault(File.Exists);

    /// <summary>
    /// Copies a bundled image to a file that belongs to the studio alone.
    /// </summary>
    /// <remarks>
    /// The server stores the returned path as the studio's image and deletes that file when the image is removed or
    /// replaced. Handing out the bundle's own file would remove it for every other studio that uses it.
    /// </remarks>
    private static string? CopyForStudio(BaseItem studio, string kind, string? sourcePath)
    {
        if (sourcePath is null)
        {
            return null;
        }

        var directory = Path.Combine(DataPath, "studios", studio.Id.ToString("N", CultureInfo.InvariantCulture));
        var targetPath = Path.Combine(directory, kind + Path.GetExtension(sourcePath));

        // Leave an identical file alone, its modification time is part of the image's cache tag.
        var image = File.ReadAllBytes(sourcePath);
        if (File.Exists(targetPath) && image.AsSpan().SequenceEqual(File.ReadAllBytes(targetPath)))
        {
            return targetPath;
        }

        // Move into place so a request for the current image never sees a partial file.
        Directory.CreateDirectory(directory);
        var tempPath = Path.Combine(directory, Path.GetRandomFileName());
        File.WriteAllBytes(tempPath, image);
        File.Move(tempPath, targetPath, overwrite: true);

        return targetPath;
    }

    private string ResolveSlug(BaseItem studio)
    {
        var manifest = GetManifest();
        foreach (var (provider, id) in studio.ProviderIds)
        {
            if (manifest.ByProviderId.TryGetValue(GetProviderKey(provider, id), out var providerSlug))
            {
                return providerSlug;
            }
        }

        if (string.IsNullOrEmpty(studio.Name))
        {
            return string.Empty;
        }

        return manifest.ByName.TryGetValue(studio.Name, out var nameSlug)
            ? nameSlug
            : Slugify(studio.Name);
    }

    private static string GetProviderKey(string provider, string id)
        => provider + ":" + id;

    private ManifestIndex GetManifest()
    {
        if (_manifest is { } manifest)
        {
            return manifest;
        }

        // The manifest is large, don't let every parallel studio refresh parse it.
        lock (_manifestLock)
        {
            return _manifest ??= LoadManifest();
        }
    }

    private ManifestIndex LoadManifest()
    {
        var index = new ManifestIndex();
        if (!File.Exists(ManifestPath))
        {
            return index;
        }

        List<ManifestEntry> entries;
        try
        {
            using var stream = File.OpenRead(ManifestPath);
            entries = JsonSerializer.Deserialize<List<ManifestEntry>>(stream) ?? new List<ManifestEntry>();
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            _logger.LogWarning(ex, "Failed to load the studio manifest at {Path}", ManifestPath);
            return index;
        }

        // Placeholder entries have no artwork in the bundle. They are nearly all of the manifest,
        // and some share their name with a studio that does have artwork.
        var studios = entries
            .Where(e => !e.Placeholder && !string.IsNullOrEmpty(e.Name) && !string.IsNullOrEmpty(e.Slug))
            .ToList();

        foreach (var studio in studios)
        {
            index.ByName.TryAdd(studio.Name!, studio.Slug!);
            foreach (var provider in studio.Providers ?? Array.Empty<ManifestProvider>())
            {
                if (!string.IsNullOrEmpty(provider.Name) && !string.IsNullOrEmpty(provider.Id))
                {
                    index.ByProviderId.TryAdd(GetProviderKey(provider.Name, provider.Id), studio.Slug!);
                }
            }
        }

        // After all names, so an alias never hides another studio's name.
        foreach (var studio in studios)
        {
            foreach (var alias in studio.Aliases ?? Array.Empty<string>())
            {
                index.ByName.TryAdd(alias, studio.Slug!);
            }
        }

        return index;
    }

    /// <summary>
    /// Converts a display name to the kebab-case folder name used by the bundle, for names the manifest doesn't list.
    /// </summary>
    private static string Slugify(string name)
    {
        var slug = SlugifyLatin(name);

        // Names written entirely in non-Latin scripts have nothing left at this point.
        return slug.Length > 0 ? slug : SlugifyLatin(name.Transliterated());
    }

    private static string SlugifyLatin(string name)
    {
        // Compatibility decomposition splits off the accents (é -> e) and expands ligatures and superscripts (² -> 2).
        var builder = new StringBuilder(name.Length);
        foreach (var c in name.Normalize(NormalizationForm.FormKD))
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
            }
            else if (builder.Length > 0
                && builder[^1] != '-'
                && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append('-');
            }
        }

        return builder.ToString().TrimEnd('-');
    }

    private sealed class ManifestIndex
    {
        public Dictionary<string, string> ByProviderId { get; } = new (StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> ByName { get; } = new (StringComparer.OrdinalIgnoreCase);
    }

    private sealed class ManifestEntry
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("slug")]
        public string? Slug { get; set; }

        [JsonPropertyName("aka")]
        public IReadOnlyList<string>? Aliases { get; set; }

        [JsonPropertyName("placeholder")]
        public bool Placeholder { get; set; }

        [JsonPropertyName("providers")]
        public IReadOnlyList<ManifestProvider>? Providers { get; set; }
    }

    private sealed class ManifestProvider
    {
        [JsonPropertyName("provider_name")]
        public string? Name { get; set; }

        [JsonPropertyName("id")]
        public string? Id { get; set; }
    }
}

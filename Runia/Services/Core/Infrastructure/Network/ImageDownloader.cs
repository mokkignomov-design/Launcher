using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Runia.Services.Core.Infrastructure.Network
{
    public interface IImageDownloader
    {
        /// <summary>
        /// Returns local path to cached image or null if failed.
        /// </summary>
        Task<string?> GetLocalPathAsync(string url, CancellationToken ct = default);
    }

    public sealed class ImageDownloader(IHttpClientFactory httpFactory, ILogger<ImageDownloader> logger) : IImageDownloader
    {
        private readonly IHttpClientFactory _httpFactory = httpFactory ?? throw new ArgumentNullException(nameof(httpFactory));
        private readonly ILogger<ImageDownloader> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        private readonly string _cacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Runia", "Cache", "Images");

        public async Task<string?> GetLocalPathAsync(string url, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;

            Directory.CreateDirectory(_cacheDir);
            var fileName = $"{GetMd5Hash(url)}{GetExtension(url)}";
            var localPath = Path.Combine(_cacheDir, fileName);

            if (File.Exists(localPath)) return localPath;

            try
            {
                using var client = _httpFactory.CreateClient("ImageClient");
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.UserAgent.ParseAdd("Runia-Launcher/1.0");
                request.Headers.Accept.ParseAdd("image/avif,image/webp,image/apng,image/svg+xml,image/*,*/*;q=0.8");

                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Image request returned {StatusCode} for {Url}", response.StatusCode, url);
                    return null;
                }

                var mediaType = response.Content.Headers.ContentType?.MediaType;
                if (mediaType is not null &&
                    !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(mediaType, "application/octet-stream", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("Image request returned unexpected content type {ContentType} for {Url}", mediaType, url);
                    return null;
                }

                var data = await response.Content.ReadAsByteArrayAsync(ct);
                await File.WriteAllBytesAsync(localPath, data, ct);
                return localPath;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to download image: {Url}", url);
                return null;
            }
        }

        private static string GetMd5Hash(string input) =>
            Convert.ToHexString(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(input)));

        private static string GetExtension(string url) =>
            Path.GetExtension(url.Split('?')[0]) is { Length: > 0 } ext ? ext : ".png";
    }
}

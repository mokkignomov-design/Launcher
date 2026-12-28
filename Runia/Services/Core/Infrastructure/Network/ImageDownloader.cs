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

    public sealed class ImageDownloader(IHttpClientFactory httpFactory, ILogger<ImageDownloader> logger, string? cacheDirectory = null) : IImageDownloader
    {
        private const long MaximumImageSizeBytes = 20 * 1024 * 1024;
        private readonly IHttpClientFactory _httpFactory = httpFactory ?? throw new ArgumentNullException(nameof(httpFactory));
        private readonly ILogger<ImageDownloader> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        private readonly string _cacheDir = cacheDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Runia", "Cache", "Images");

        public async Task<string?> GetLocalPathAsync(string url, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;

            Directory.CreateDirectory(_cacheDir);
            var fileName = $"{GetMd5Hash(url)}{GetExtension(url)}";
            var localPath = Path.Combine(_cacheDir, fileName);

            if (File.Exists(localPath)) return localPath;

            var temporaryPath = Path.Combine(_cacheDir, $"{Guid.NewGuid():N}.tmp");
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

                if (response.Content.Headers.ContentLength is > MaximumImageSizeBytes)
                {
                    _logger.LogWarning("Image response exceeds the {MaximumBytes}-byte cache limit: {Url}", MaximumImageSizeBytes, url);
                    return null;
                }

                await using (var input = await response.Content.ReadAsStreamAsync(ct))
                await using (var output = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    var buffer = new byte[81920];
                    long totalBytes = 0;
                    int bytesRead;
                    while ((bytesRead = await input.ReadAsync(buffer.AsMemory(), ct)) > 0)
                    {
                        totalBytes += bytesRead;
                        if (totalBytes > MaximumImageSizeBytes)
                        {
                            _logger.LogWarning("Image stream exceeds the {MaximumBytes}-byte cache limit: {Url}", MaximumImageSizeBytes, url);
                            return null;
                        }

                        await output.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                    }
                }

                try
                {
                    File.Move(temporaryPath, localPath);
                }
                catch (IOException) when (File.Exists(localPath))
                {
                    // Another request finished caching the same URL first.
                }
                return localPath;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to download image: {Url}", url);
                return null;
            }
            finally
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (IOException ex)
                {
                    _logger.LogWarning(ex, "Failed to remove temporary image file {Path}", temporaryPath);
                }
                catch (UnauthorizedAccessException ex)
                {
                    _logger.LogWarning(ex, "Failed to remove temporary image file {Path}", temporaryPath);
                }
            }
        }

        private static string GetMd5Hash(string input) =>
            Convert.ToHexString(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(input)));

        private static string GetExtension(string url) =>
            Path.GetExtension(url.Split('?')[0]) is { Length: > 0 } ext ? ext : ".png";
    }
}

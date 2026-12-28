using Microsoft.Extensions.Logging;
using System;
using System.Buffers;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Runia.Services.Core.Infrastructure.Network
{
    public interface IImageDownloader
    {
        /// <summary>
        /// Returns the local cached image path or null when the download cannot be used.
        /// Caller-requested cancellation is propagated.
        /// </summary>
        Task<string?> GetLocalPathAsync(string url, CancellationToken ct = default);
    }

    public sealed class ImageDownloader : IImageDownloader
    {
        private const long MaximumImageSizeBytes = 20 * 1024 * 1024;
        private const int CopyBufferSize = 81920;

        private readonly IHttpClientFactory _httpFactory;
        private readonly ILogger<ImageDownloader> _logger;
        private readonly string _cacheDir;

        public ImageDownloader(IHttpClientFactory httpFactory, ILogger<ImageDownloader> logger)
            : this(httpFactory, logger, Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Runia", "Cache", "Images"))
        {
        }

        public ImageDownloader(IHttpClientFactory httpFactory, ILogger<ImageDownloader> logger, string cacheDir)
        {
            _httpFactory = httpFactory ?? throw new ArgumentNullException(nameof(httpFactory));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            ArgumentException.ThrowIfNullOrWhiteSpace(cacheDir);
            _cacheDir = cacheDir;
        }

        public async Task<string?> GetLocalPathAsync(string url, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(url))
                return null;

            var fileName = $"{GetMd5Hash(url)}{GetExtension(url)}";
            var localPath = Path.Combine(_cacheDir, fileName);
            if (File.Exists(localPath))
                return localPath;

            string? temporaryPath = null;
            try
            {
                Directory.CreateDirectory(_cacheDir);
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

                if (response.Content.Headers.ContentLength > MaximumImageSizeBytes)
                {
                    _logger.LogWarning("Image response exceeds the {MaximumBytes}-byte limit for {Url}", MaximumImageSizeBytes, url);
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

                temporaryPath = Path.Combine(_cacheDir, $"{fileName}.{Guid.NewGuid():N}.tmp");
                await using (var output = new FileStream(
                    temporaryPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    CopyBufferSize,
                    FileOptions.Asynchronous | FileOptions.SequentialScan))
                await using (var input = await response.Content.ReadAsStreamAsync(ct))
                {
                    var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
                    try
                    {
                        long totalBytes = 0;
                        int bytesRead;
                        while ((bytesRead = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
                        {
                            totalBytes += bytesRead;
                            if (totalBytes > MaximumImageSizeBytes)
                            {
                                _logger.LogWarning("Image stream exceeds the {MaximumBytes}-byte limit for {Url}", MaximumImageSizeBytes, url);
                                return null;
                            }

                            await output.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                        }

                        await output.FlushAsync(ct);
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(buffer);
                    }
                }

                ct.ThrowIfCancellationRequested();
                try
                {
                    File.Move(temporaryPath, localPath);
                    temporaryPath = null;
                }
                catch (IOException) when (File.Exists(localPath))
                {
                    return localPath;
                }

                return localPath;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Failed to download image: {Url}", url);
                return null;
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogWarning(ex, "Image request timed out: {Url}", url);
                return null;
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "Failed to cache downloaded image: {Url}", url);
                return null;
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogWarning(ex, "No permission to cache downloaded image: {Url}", url);
                return null;
            }
            finally
            {
                DeleteTemporaryFile(temporaryPath);
            }
        }

        private void DeleteTemporaryFile(string? path)
        {
            if (path is null)
                return;

            try
            {
                File.Delete(path);
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "Failed to remove temporary image file {Path}", path);
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogWarning(ex, "No permission to remove temporary image file {Path}", path);
            }
        }

        private static string GetMd5Hash(string input) =>
            Convert.ToHexString(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(input)));

        private static string GetExtension(string url) =>
            Path.GetExtension(url.Split('?')[0]) is { Length: > 0 } ext ? ext : ".png";
    }
}

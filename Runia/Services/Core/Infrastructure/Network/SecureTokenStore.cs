using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Runia.Services.Core.Infrastructure.Network
{
   
    public class SecureTokenStore : ITokenStore
    {
        private readonly string _filePath;
        private readonly ILogger<SecureTokenStore> _logger;

        public SecureTokenStore(string directory, ILogger<SecureTokenStore> logger)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentNullException(nameof(directory));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            Directory.CreateDirectory(directory);
            _filePath = Path.Combine(directory, "tokens.sec");
        }

        public Task ClearAsync()
        {
            File.Delete(_filePath);
            return Task.CompletedTask;
        }

        public async Task<(string? AccessToken, string? RefreshToken, string? Username)> GetTokensAsync()
        {
            try
            {
                if (!File.Exists(_filePath)) return (null, null, null);

                if (!OperatingSystem.IsWindows())
                    throw new PlatformNotSupportedException("Remembered credentials require Windows DPAPI.");

                var bytes = await File.ReadAllBytesAsync(_filePath);
                var decryptedBytes = ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);
                var json = Encoding.UTF8.GetString(decryptedBytes);

                var doc = JsonSerializer.Deserialize<TokenDto>(json);
                if (doc == null) return (null, null, null);
                if (!doc.Remember)
                {
                    await ClearAsync();
                    return (null, null, null);
                }

                return (doc.AccessToken, doc.RefreshToken, doc.Username);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
            {
                _logger.LogWarning(ex, "Could not read remembered credentials from the token store.");
                return (null, null, null);
            }
        }

        public async Task SaveTokensAsync(string? accessToken, string? refreshToken, bool remember, string? username = null)
        {
            if (!remember)
            {
                await ClearAsync();
                return;
            }

            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("Remembered credentials require Windows DPAPI.");

            try
            {
                var dto = new TokenDto { AccessToken = accessToken, RefreshToken = refreshToken, Remember = true, Username = username };
                var json = JsonSerializer.Serialize(dto);
                var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(json), null, DataProtectionScope.CurrentUser);
                await File.WriteAllBytesAsync(_filePath, bytes);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
            {
                _logger.LogError(ex, "Could not persist remembered credentials to the token store.");
                throw;
            }
        }

        private class TokenDto { public string? AccessToken { get; set; } public string? RefreshToken { get; set; } public bool Remember { get; set; } public string? Username { get; set; } }
    }
}

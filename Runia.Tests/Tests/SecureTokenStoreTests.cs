using Microsoft.Extensions.Logging.Abstractions;
using Runia.Services.Core.Infrastructure.Network;
using Xunit;

namespace Runia.Tests;

public class SecureTokenStoreTests
{
    [Fact]
    public async Task RememberedCredentials_UseWindowsProtectionOrReportUnsupportedPlatform()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"Runia.Tests-{Guid.NewGuid():N}");
        var tokenPath = Path.Combine(directory, "tokens.sec");
        try
        {
            var store = new SecureTokenStore(directory, NullLogger<SecureTokenStore>.Instance);
            Assert.Equal((null, null, null), await store.GetTokensAsync());

            if (OperatingSystem.IsWindows())
            {
                await store.SaveTokensAsync("access", "refresh", true, "user");
                Assert.Equal(("access", "refresh", "user"), await store.GetTokensAsync());
            }
            else
            {
                await Assert.ThrowsAsync<PlatformNotSupportedException>(() => store.SaveTokensAsync("access", "refresh", true, "user"));
                await File.WriteAllBytesAsync(tokenPath, [1], TestContext.Current.CancellationToken);
                await Assert.ThrowsAsync<PlatformNotSupportedException>(() => store.GetTokensAsync());
            }

            await store.SaveTokensAsync(null, null, false);
            Assert.False(File.Exists(tokenPath));
            Assert.Equal((null, null, null), await store.GetTokensAsync());
        }
        finally
        {
            File.Delete(tokenPath);
            if (Directory.Exists(directory))
                Directory.Delete(directory);
        }
    }
}

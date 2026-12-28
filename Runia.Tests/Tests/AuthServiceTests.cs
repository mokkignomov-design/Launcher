using System.Net;
using Runia.Domain.Models;
using Runia.Services.Auth;
using Runia.Services.Core.Infrastructure.Network;
using Runia.Tests.Fakes;
using Xunit;

namespace Runia.Tests;

public class AuthServiceTests
{
    private const string TokenPair = """{"accessToken":"new-access","refreshToken":"new-refresh"}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task LoginAsync_Success_SetsTokensAndUserWithoutPersisting()
    {
        var store = new InMemoryTokenStore();
        var auth = TestServices.Auth(StubHttpMessageHandler.Returns(HttpStatusCode.OK, TokenPair), store);

        var result = await auth.LoginAsync("steve", "secret", Token);

        Assert.Equal(AuthResult.Success, result);
        Assert.Equal("new-access", auth.AccessToken);
        Assert.Equal("new-refresh", auth.RefreshToken);
        Assert.Equal("steve", auth.CurrentUser?.Name);
        Assert.Equal(0, store.SaveCount);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, AuthResult.InvalidCredentials)]
    [InlineData(HttpStatusCode.InternalServerError, AuthResult.ServerError)]
    public async Task LoginAsync_ErrorStatus_MapsToAuthResult(HttpStatusCode status, AuthResult expected)
    {
        var auth = TestServices.Auth(StubHttpMessageHandler.Returns(status), new InMemoryTokenStore());

        var result = await auth.LoginAsync("steve", "wrong", Token);

        Assert.Equal(expected, result);
        Assert.Null(auth.AccessToken);
        Assert.Null(auth.CurrentUser);
    }

    [Fact]
    public async Task LoginAsync_OfflineWithStoredToken_ReturnsOfflineSuccess()
    {
        var store = new InMemoryTokenStore { AccessToken = "stored-access", Username = "alex" };
        var auth = TestServices.Auth(StubHttpMessageHandler.Throws(new HttpRequestException()), store);

        var result = await auth.LoginAsync("steve", "secret", Token);

        Assert.Equal(AuthResult.OfflineSuccess, result);
        Assert.Equal("stored-access", auth.AccessToken);
        Assert.Equal("alex", auth.CurrentUser?.Name);
    }

    [Fact]
    public async Task LoginAsync_OfflineWithoutStoredToken_ReturnsNetworkError()
    {
        var auth = TestServices.Auth(StubHttpMessageHandler.Throws(new HttpRequestException()), new InMemoryTokenStore());

        var result = await auth.LoginAsync("steve", "secret", Token);

        Assert.Equal(AuthResult.NetworkError, result);
        Assert.Null(auth.CurrentUser);
    }

    [Fact]
    public async Task LoadAndRefreshTokensAsync_NothingStored_ReturnsNotRemembered()
    {
        var auth = TestServices.Auth(StubHttpMessageHandler.Returns(HttpStatusCode.OK), new InMemoryTokenStore());

        Assert.Equal(AuthResult.NotRemembered, await auth.LoadAndRefreshTokensAsync(Token));
    }

    [Fact]
    public async Task RefreshTokenAsync_NoRefreshToken_FailsWithoutCallingApi()
    {
        var handler = StubHttpMessageHandler.Returns(HttpStatusCode.OK, TokenPair);
        var auth = TestServices.Auth(handler, new InMemoryTokenStore());

        Assert.False(await auth.RefreshTokenAsync(Token));
        Assert.Equal(NetworkError.Unauthorized, auth.LastRefreshError);
        Assert.Empty(handler.RequestedPaths);
    }

    [Fact]
    public async Task RefreshTokenAsync_RememberedSession_PersistsNewTokens()
    {
        var store = new InMemoryTokenStore { RefreshToken = "old-refresh", Username = "alex" };
        var handler = StubHttpMessageHandler.Returns(HttpStatusCode.OK, TokenPair);
        var auth = TestServices.Auth(handler, store);

        Assert.True(await auth.RefreshTokenAsync(Token));

        Assert.Equal("/api/auth/refresh", Assert.Single(handler.RequestedPaths));
        Assert.Equal("new-access", store.AccessToken);
        Assert.Equal("new-refresh", store.RefreshToken);
        Assert.Equal("alex", store.Username);
    }

    [Fact]
    public async Task ReplaceTokensAsync_IncompletePair_ThrowsAndDoesNotPersist()
    {
        var store = new InMemoryTokenStore();
        var auth = TestServices.Auth(StubHttpMessageHandler.Returns(HttpStatusCode.OK), store);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => auth.ReplaceTokensAsync(new AuthResponse { AccessToken = "only-access" }));

        Assert.Null(auth.AccessToken);
        Assert.Equal(0, store.SaveCount);
    }

    [Fact]
    public async Task LogoutAsync_ClearsSessionAndStore()
    {
        var store = new InMemoryTokenStore();
        var auth = TestServices.Auth(StubHttpMessageHandler.Returns(HttpStatusCode.OK, TokenPair), store);
        await auth.LoginAsync("steve", "secret", Token);

        await auth.LogoutAsync();

        Assert.Null(auth.AccessToken);
        Assert.Null(auth.RefreshToken);
        Assert.Null(auth.CurrentUser);
        Assert.Equal(1, store.ClearCount);
    }
}

using System.Net;
using Runia.Services.Core.Infrastructure.Network.Clients;
using Runia.Tests.Fakes;
using Xunit;

namespace Runia.Tests;

public class UserClientTests
{
    [Fact]
    public async Task CurrentProfile_MeSuccess_DoesNotTryFallback()
    {
        var store = new InMemoryTokenStore { Username = "stored" };
        var handler = StubHttpMessageHandler.Returns(HttpStatusCode.OK, "{\"username\":\"alex\",\"balance\":42}");
        var client = CreateClient(handler, store);

        var result = await client.GetCurrentUserProfileAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal("alex", result.Data?.Username);
        Assert.Equal(42m, result.Data?.Balance);
        Assert.Equal("/api/auth/me", Assert.Single(handler.RequestedPaths));
    }

    [Fact]
    public async Task CurrentProfile_MeFails_UsesStoredUsername()
    {
        var store = new InMemoryTokenStore { Username = "alex" };
        var handler = new StubHttpMessageHandler((request, _) => Task.FromResult(
            request.RequestUri!.AbsolutePath == "/api/auth/me"
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"username\":\"alex\"}") }));
        var client = CreateClient(handler, store);

        var result = await client.GetCurrentUserProfileAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal("alex", result.Data?.Username);
        Assert.Equal(new[] { "/api/auth/me", "/api/users/alex" }, handler.RequestedPaths);
    }

    [Fact]
    public async Task CurrentProfile_MeFailsAndNoUsername_ReturnsErrorWithoutSecondRequest()
    {
        var handler = StubHttpMessageHandler.Returns(HttpStatusCode.Unauthorized);
        var result = await CreateClient(handler, new InMemoryTokenStore()).GetCurrentUserProfileAsync(TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Equal("Username not available", result.ErrorMessage);
        Assert.Equal("/api/auth/me", Assert.Single(handler.RequestedPaths));
    }

    [Theory]
    [InlineData(0, 0, "?page=1&pageSize=20")]
    [InlineData(2, 101, "?page=2&pageSize=20")]
    [InlineData(3, 100, "?page=3&pageSize=100")]
    public async Task Activity_UsesStoredUsernameAndNormalizesPagination(int page, int pageSize, string query)
    {
        string? actualQuery = null;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            actualQuery = request.RequestUri!.Query;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[{\"id\":\"event-1\",\"type\":\"join\"}]")
            });
        });
        var client = CreateClient(handler, new InMemoryTokenStore { Username = "alex" });

        var result = await client.GetUserActivityAsync(page: page, pageSize: pageSize, ct: TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal("event-1", Assert.Single(result.Data!).Id);
        Assert.Equal("/api/users/alex/activities", Assert.Single(handler.RequestedPaths));
        Assert.Equal(query, actualQuery);
    }

    [Fact]
    public async Task Activity_WithoutUsername_ReturnsErrorWithoutRequest()
    {
        var handler = StubHttpMessageHandler.Returns(HttpStatusCode.OK, "[]");
        var result = await CreateClient(handler, new InMemoryTokenStore()).GetUserActivityAsync(ct: TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Equal("Username not available", result.ErrorMessage);
        Assert.Empty(handler.RequestedPaths);
    }

    private static UserClient CreateClient(StubHttpMessageHandler handler, InMemoryTokenStore store) =>
        new(TestServices.Api(handler), store, TestServices.Auth(StubHttpMessageHandler.Returns(HttpStatusCode.OK), store));
}

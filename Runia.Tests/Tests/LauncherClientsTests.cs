using System.Net;
using Runia.Domain.Models;
using Runia.Services.Core.Infrastructure;
using Runia.Services.Core.Infrastructure.Network.Clients;
using Runia.Tests.Fakes;
using Xunit;

namespace Runia.Tests;

public class LauncherClientsTests
{
    [Fact]
    public async Task Servers_Response_DeserializesList()
    {
        var handler = StubHttpMessageHandler.Returns(HttpStatusCode.OK, "{\"servers\":[{\"id\":\"survival\",\"title\":\"Survival\",\"online\":12}]}");
        var result = await new ServerClient(TestServices.Api(handler)).GetServersAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        var server = Assert.Single(result.Data!);
        Assert.Equal("survival", server.Id);
        Assert.Equal("Survival", server.Title);
        Assert.Equal(12, server.Online);
        Assert.Equal("/api/launcher/servers", Assert.Single(handler.RequestedPaths));
    }

    [Fact]
    public async Task ServerById_EmptyId_DoesNotCallApi()
    {
        var handler = StubHttpMessageHandler.Returns(HttpStatusCode.OK);
        var result = await new ServerClient(TestServices.Api(handler)).GetServerByIdAsync(" ", TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Empty(handler.RequestedPaths);
    }

    [Fact]
    public async Task CreateSession_Response_ContainsTemporaryKeyAndExpiration()
    {
        var handler = StubHttpMessageHandler.Returns(HttpStatusCode.OK, "{\"username\":\"alex\",\"temporaryKey\":\"key\",\"expiresInSeconds\":60}");
        var result = await new SessionClient(TestServices.Api(handler)).CreateTemporarySessionAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal("alex", result.Data?.Username);
        Assert.Equal("key", result.Data?.TemporaryKey);
        Assert.Equal(60, result.Data?.ExpiresInSeconds);
        Assert.Equal("/api/session/create", Assert.Single(handler.RequestedPaths));
    }

    [Fact]
    public async Task LatestNews_OnFirstPageNetworkFailure_UsesCachedItems()
    {
        var cache = new NewsCache { Items = [new NewsItem()] };
        var handler = StubHttpMessageHandler.Throws(new HttpRequestException());
        var result = await new NewsClient(TestServices.Api(handler), cache).GetLatestNewsAsync(ct: TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Same(cache.Items[0], Assert.Single(result.Data!.Items));
        Assert.Equal(1, result.Data.TotalCount);
        Assert.Equal(1, result.Data.PageNumber);
        Assert.Equal(10, result.Data.PageSize);
        Assert.Equal("news.json", cache.LoadedPath);
    }

    [Fact]
    public async Task LatestNews_OfflineFallback_RespectsRequestedPageSize()
    {
        var cache = new NewsCache
        {
            Items = [new NewsItem { Title = "First" }, new NewsItem { Title = "Second" }, new NewsItem { Title = "Third" }]
        };
        var client = new NewsClient(TestServices.Api(StubHttpMessageHandler.Throws(new HttpRequestException())), cache);

        var result = await client.GetLatestNewsAsync(pageSize: 2, ct: TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "First", "Second" }, result.Data!.Items.Select(item => item.Title));
        Assert.Equal(3, result.Data.TotalCount);
        Assert.Equal(2, result.Data.PageSize);
        Assert.Equal(2, result.Data.TotalPages);
    }

    [Fact]
    public async Task LatestNews_LaterPageDoesNotReplaceFirstPageUsedOffline()
    {
        var cache = new NewsCache();
        var online = true;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            if (!online)
                throw new HttpRequestException();

            var title = request.RequestUri!.Query.Contains("page=2") ? "Older" : "Latest";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"{{\"news\":[{{\"title\":\"{title}\"}}]}}")
            });
        });
        var client = new NewsClient(TestServices.Api(handler), cache);

        var firstPage = await client.GetLatestNewsAsync(page: 1, ct: TestContext.Current.CancellationToken);
        var secondPage = await client.GetLatestNewsAsync(page: 2, ct: TestContext.Current.CancellationToken);
        online = false;
        var offline = await client.GetLatestNewsAsync(page: 1, ct: TestContext.Current.CancellationToken);

        Assert.True(firstPage.IsSuccess);
        Assert.True(secondPage.IsSuccess);
        Assert.Equal("Older", Assert.Single(secondPage.Data!.Items).Title);
        Assert.True(offline.IsSuccess);
        Assert.Equal("Latest", Assert.Single(offline.Data!.Items).Title);
        Assert.Equal("Latest", Assert.Single(cache.Items!).Title);
    }

    [Fact]
    public async Task LatestNews_OnLaterPageNetworkFailure_DoesNotUseCache()
    {
        var cache = new NewsCache { Items = [new NewsItem()] };
        var result = await new NewsClient(TestServices.Api(StubHttpMessageHandler.Throws(new HttpRequestException())), cache)
            .GetLatestNewsAsync(page: 2, ct: TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Null(cache.LoadedPath);
    }

    [Theory]
    [InlineData(0, 0, "?page=1&pageSize=10", 1, 10)]
    [InlineData(3, 101, "?page=3&pageSize=10", 3, 10)]
    [InlineData(2, 100, "?page=2&pageSize=100", 2, 100)]
    public async Task LatestNews_NormalizesPaginationAndCachesOnlyFirstPage(int page, int pageSize, string query, int expectedPage, int expectedSize)
    {
        string? actualQuery = null;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            actualQuery = request.RequestUri!.Query;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"news\":[{\"title\":\"Update\"}]}")
            });
        });
        var cache = new NewsCache();
        var result = await new NewsClient(TestServices.Api(handler), cache).GetLatestNewsAsync(page, pageSize, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(query, actualQuery);
        Assert.Equal(expectedPage, result.Data!.PageNumber);
        Assert.Equal(expectedSize, result.Data.PageSize);
        Assert.Equal(1, result.Data.TotalCount);
        Assert.Single(result.Data.Items);
        if (expectedPage == 1)
        {
            Assert.Equal("news.json", cache.SavedPath);
            Assert.Single(cache.Items!);
        }
        else
        {
            Assert.Null(cache.SavedPath);
            Assert.Null(cache.Items);
        }
    }

    private sealed class NewsCache : ILocalDataService
    {
        public List<NewsItem>? Items { get; set; }
        public string? LoadedPath { get; private set; }
        public string? SavedPath { get; private set; }

        public Task<T?> LoadFromJsonAsync<T>(string relativePath) where T : class
        {
            LoadedPath = relativePath;
            return Task.FromResult(Items as T);
        }

        public Task SaveJsonAsync<T>(string relativePath, T obj)
        {
            SavedPath = relativePath;
            Items = obj as List<NewsItem>;
            return Task.CompletedTask;
        }
    }
}

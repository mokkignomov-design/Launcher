using System.Net;
using Runia.Services.Core.Infrastructure.Network;
using Runia.Tests.Fakes;
using Xunit;

namespace Runia.Tests;

public class BaseApiServiceTests
{
    private sealed record Payload(string Name, int Online);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetAsync_SuccessfulResponse_DeserializesCaseInsensitively()
    {
        var api = TestServices.Api(StubHttpMessageHandler.Returns(HttpStatusCode.OK, """{"NAME":"Alpha","online":7}"""));

        var result = await api.GetAsync<Payload>("api/servers", Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(new Payload("Alpha", 7), result.Data);
        Assert.Equal(NetworkError.None, result.Error);
    }

    [Fact]
    public async Task GetAsync_Unauthorized_ReturnsUnauthorizedError()
    {
        var api = TestServices.Api(StubHttpMessageHandler.Returns(HttpStatusCode.Unauthorized));

        var result = await api.GetAsync<Payload>("api/user", Token);

        Assert.False(result.IsSuccess);
        Assert.Equal(NetworkError.Unauthorized, result.Error);
    }

    [Theory]
    [InlineData("User already exists", "User already exists")]
    [InlineData("", "Empty response")]
    public async Task GetAsync_ErrorStatus_ReturnsResponseBodyAsMessage(string body, string expectedMessage)
    {
        var api = TestServices.Api(StubHttpMessageHandler.Returns(HttpStatusCode.Conflict, body));

        var result = await api.GetAsync<Payload>("api/user", Token);

        Assert.Equal(NetworkError.HttpError, result.Error);
        Assert.Equal(expectedMessage, result.ErrorMessage);
    }

    [Fact]
    public async Task GetAsync_OversizedErrorBody_IsTruncated()
    {
        var api = TestServices.Api(StubHttpMessageHandler.Returns(HttpStatusCode.InternalServerError, new string('x', 5000)));

        var result = await api.GetAsync<Payload>("api/user", Token);

        Assert.Equal(new string('x', 4096) + "... [Truncated]", result.ErrorMessage);
    }

    [Fact]
    public async Task GetAsync_MalformedJson_ReturnsDeserializationError()
    {
        var api = TestServices.Api(StubHttpMessageHandler.Returns(HttpStatusCode.OK, "{not json"));

        var result = await api.GetAsync<Payload>("api/servers", Token);

        Assert.Equal(NetworkError.DeserializationError, result.Error);
    }

    [Fact]
    public async Task GetAsync_ConnectionFailure_ReturnsNetworkUnavailable()
    {
        var api = TestServices.Api(StubHttpMessageHandler.Throws(new HttpRequestException("refused")));

        var result = await api.GetAsync<Payload>("api/servers", Token);

        Assert.Equal(NetworkError.NetworkUnavailable, result.Error);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    [InlineData("POST_NO_RESPONSE")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Request_Timeout_ReturnsUserFriendlyMessage(string method)
    {
        var api = TestServices.Api(StubHttpMessageHandler.Throws(new TaskCanceledException("Request timed out")));

        var (error, message) = await SendAsync(api, method, Token);

        Assert.Equal(NetworkError.Timeout, error);
        Assert.Equal("Запрос не успел завершиться. Проверьте подключение к интернету и попробуйте ещё раз.", message);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    [InlineData("POST_NO_RESPONSE")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Request_CancelledByCaller_Throws(string method)
    {
        var api = TestServices.Api(StubHttpMessageHandler.Returns(HttpStatusCode.OK, "{}"));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SendAsync(api, method, cancellation.Token));
    }

    private static async Task<(NetworkError Error, string? Message)> SendAsync(BaseApiService api, string method, CancellationToken ct)
    {
        const string url = "api/test";
        switch (method)
        {
            case "GET":
                var get = await api.GetAsync<object>(url, ct);
                return (get.Error, get.ErrorMessage);
            case "POST":
                var post = await api.PostAsync<object, object>(url, new { }, ct);
                return (post.Error, post.ErrorMessage);
            case "POST_NO_RESPONSE":
                var command = await api.PostAsync<object>(url, new { }, ct);
                return (command.Error, command.ErrorMessage);
            case "PUT":
                var put = await api.PutAsync<object, object>(url, new { }, ct);
                return (put.Error, put.ErrorMessage);
            case "DELETE":
                var delete = await api.DeleteAsync(url, ct);
                return (delete.Error, delete.ErrorMessage);
            default:
                throw new ArgumentOutOfRangeException(nameof(method), method, null);
        }
    }
}

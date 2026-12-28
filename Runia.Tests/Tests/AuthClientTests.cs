using System.Net;
using System.Text.Json;
using Runia.Services.Core.Infrastructure.Network.Clients;
using Runia.Tests.Fakes;
using Xunit;

namespace  Runia.Tests.Tests;

public class AuthClientTests
{
    [Fact]
    public async Task RequestEmailChange_TrimsEmailAndSendsPassword()
    {
        string? body = null;
        HttpMethod? method = null;
        var handler = new StubHttpMessageHandler(async (request, ct) =>
        {
            method = request.Method;
            body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"message\":\"sent\"}") };
        });
        var client = new AuthClient(TestServices.Api(handler));

        var result = await client.RequestEmailChangeAsync("  alex@example.com  ", " secret ", TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal("sent", result.Data?.Message);
        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("/api/auth/change-email", Assert.Single(handler.RequestedPaths));
        using var json = JsonDocument.Parse(body!);
        Assert.Equal("alex@example.com", json.RootElement.GetProperty("newEmail").GetString());
        Assert.Equal(" secret ", json.RootElement.GetProperty("currentPassword").GetString());
    }

    [Theory]
    [InlineData("", "password")]
    [InlineData("user@example.com", " ")]
    public async Task RequestEmailChange_InvalidInput_DoesNotCallApi(string email, string password)
    {
        var handler = StubHttpMessageHandler.Returns(HttpStatusCode.OK);
        var result = await new AuthClient(TestServices.Api(handler)).RequestEmailChangeAsync(email, password, TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.NotEmpty(result.ErrorMessage!);
        Assert.Empty(handler.RequestedPaths);
    }

    [Theory]
    [InlineData("{\"message\":\"Already used\"}", "Already used")]
    [InlineData("{\"errors\":{\"Email\":[\"Invalid email\",\"Already used\"]}}", "Invalid email Already used")]
    [InlineData("{\"title\":\"Bad request\"}", "Bad request")]
    [InlineData("plain error", "plain error")]
    public async Task RequestEmailChange_ServerErrors_AreReported(string body, string expected)
    {
        var client = new AuthClient(TestServices.Api(StubHttpMessageHandler.Returns(HttpStatusCode.BadRequest, body)));

        var result = await client.RequestEmailChangeAsync("alex@example.com", "password", TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Equal(expected, result.ErrorMessage);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"accessToken\":\"access\"}")]
    [InlineData("{\"refreshToken\":\"refresh\"}")]
    [InlineData("null")]
    public async Task ConfirmEmailChange_IncompleteTokens_AreRejected(string response)
    {
        var client = new AuthClient(TestServices.Api(StubHttpMessageHandler.Returns(HttpStatusCode.OK, response)));

        var result = await client.ConfirmEmailChangeAsync("123456", TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.NotEmpty(result.ErrorMessage!);
    }

    [Fact]
    public async Task ConfirmEmailChange_ValidTokens_ReturnedAndCodeTrimmed()
    {
        string? body = null;
        var handler = new StubHttpMessageHandler(async (request, ct) =>
        {
            body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"accessToken\":\"access\",\"refreshToken\":\"refresh\"}")
            };
        });

        var result = await new AuthClient(TestServices.Api(handler)).ConfirmEmailChangeAsync(" 123456 ", TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal("access", result.Data?.AccessToken);
        Assert.Equal("refresh", result.Data?.RefreshToken);
        Assert.Equal("/api/auth/confirm-email-change", Assert.Single(handler.RequestedPaths));
        using var json = JsonDocument.Parse(body!);
        Assert.Equal("123456", json.RootElement.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task RevokeSession_InvalidId_DoesNotCallApi(int id)
    {
        var handler = StubHttpMessageHandler.Returns(HttpStatusCode.NoContent);
        var result = await new AuthClient(TestServices.Api(handler)).RevokeSessionAsync(id, TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Empty(handler.RequestedPaths);
    }

    [Fact]
    public async Task RevokeSession_ValidId_SendsDelete()
    {
        HttpMethod? method = null;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            method = request.Method;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        });
        var result = await new AuthClient(TestServices.Api(handler)).RevokeSessionAsync(42, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.True(result.Data);
        Assert.Equal(HttpMethod.Delete, method);
        Assert.Equal("/api/auth/sessions/42", Assert.Single(handler.RequestedPaths));
    }
}

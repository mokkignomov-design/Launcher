using System.Net;
using System.Text;
using Avalonia.Controls;
using Microsoft.Extensions.Logging.Abstractions;
using Runia.Services.Auth;
using Runia.Services.Common;
using Runia.Services.Core.Infrastructure.Network;
using Runia.Services.Core.Navigation;

namespace Runia.Tests.Fakes;

internal sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    public List<string> RequestedPaths { get; } = [];

    public static StubHttpMessageHandler Returns(HttpStatusCode status, string body = "") =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        }));

    public static StubHttpMessageHandler Throws(Exception exception) =>
        new((_, _) => Task.FromException<HttpResponseMessage>(exception));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestedPaths.Add(request.RequestUri!.AbsolutePath);
        cancellationToken.ThrowIfCancellationRequested();
        return respond(request, cancellationToken);
    }
}

internal static class TestServices
{
    public static BaseApiService Api(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") }, NullLogger<BaseApiService>.Instance);

    // AuthService does not read IAppConfig, so no configuration fake is required.
    public static AuthService Auth(HttpMessageHandler handler, ITokenStore store) =>
        new(null!, Api(handler), store, NullLogger<AuthService>.Instance);
}

internal sealed class InMemoryTokenStore : ITokenStore
{
    public string? AccessToken { get; set; }
    public string? RefreshToken { get; set; }
    public string? Username { get; set; }
    public int SaveCount { get; private set; }
    public int ClearCount { get; private set; }
    public bool? LastRemember { get; private set; }

    public Task<(string? AccessToken, string? RefreshToken, string? Username)> GetTokensAsync() =>
        Task.FromResult((AccessToken, RefreshToken, Username));

    public Task SaveTokensAsync(string? accessToken, string? refreshToken, bool remember, string? username = null)
    {
        SaveCount++;
        LastRemember = remember;
        (AccessToken, RefreshToken, Username) = (accessToken, refreshToken, username);
        return Task.CompletedTask;
    }

    public Task ClearAsync()
    {
        ClearCount++;
        (AccessToken, RefreshToken, Username) = (null, null, null);
        return Task.CompletedTask;
    }
}

internal sealed class RecordingDialogService : IDialogService
{
    public List<string> Messages { get; } = [];
    public List<string> Errors { get; } = [];
    public int MainWindowCount { get; private set; }

    public void ShowMessage(string message, string title = "Сообщение") => Messages.Add(message);
    public void ShowError(string message, string title = "Ошибка") => Errors.Add(message);
    public Task<bool> ShowConfirmationAsync(string message, string title = "Подтверждение") => Task.FromResult(false);
    public void ShowMainWindow() => MainWindowCount++;
    public void ShowLoginWindow() { }
    public void CloseLoginWindow() { }
    public void CloseMainWindow() { }
}

internal sealed class RecordingNavigationService : INavigationService
{
    public List<(Type ViewModel, object? Parameter)> Navigations { get; } = [];
    public object? CurrentViewModel => null;

    public void SetHost(object? host) { }
    public void RegisterMapping<TViewModel, TView>() where TView : Control { }
    public void ClearCache() { }
    public void NavigateTo(object? viewModel) => Navigations.Add((viewModel?.GetType() ?? typeof(object), null));
    public void NavigateTo<TViewModel>() where TViewModel : class => Navigations.Add((typeof(TViewModel), null));
    public void NavigateTo<T>(object? parameter) where T : class => Navigations.Add((typeof(T), parameter));
}

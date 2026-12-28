using System.Net;
using System.Text.Json;
using Runia.Tests.Fakes;
using Runia.ViewModels.Auth;
using Xunit;

namespace Runia.Tests;

public class AuthWorkflowTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Login_Success_SavesRememberChoiceAndOpensMainWindow(bool remember)
    {
        var store = new InMemoryTokenStore();
        var auth = TestServices.Auth(StubHttpMessageHandler.Returns(HttpStatusCode.OK, "{\"accessToken\":\"access\",\"refreshToken\":\"refresh\"}"), store);
        var dialog = new RecordingDialogService();
        var vm = new LoginViewModel(auth, dialog, new RecordingNavigationService())
        {
            Username = "alex", Password = "password", RememberMe = remember
        };

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal(1, store.SaveCount);
        Assert.Equal(remember, store.LastRemember);
        Assert.Equal("alex", store.Username);
        Assert.Equal("access", store.AccessToken);
        Assert.Equal(1, dialog.MainWindowCount);
        Assert.Empty(dialog.Errors);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task Login_InvalidCredentials_ShowsErrorWithoutOpeningWindowOrSaving()
    {
        var store = new InMemoryTokenStore();
        var dialog = new RecordingDialogService();
        var vm = new LoginViewModel(TestServices.Auth(StubHttpMessageHandler.Returns(HttpStatusCode.Unauthorized), store), dialog, new RecordingNavigationService())
        {
            Username = "alex", Password = "wrong"
        };

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal("Неверный логин или пароль", Assert.Single(dialog.Errors));
        Assert.Equal(0, store.SaveCount);
        Assert.Equal(0, dialog.MainWindowCount);
        Assert.False(vm.IsLoading);
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid-email")]
    public async Task ForgotPassword_InvalidEmail_ShowsErrorWithoutCallingApi(string email)
    {
        var handler = StubHttpMessageHandler.Returns(HttpStatusCode.OK, "{}");
        var dialog = new RecordingDialogService();
        var nav = new RecordingNavigationService();
        var vm = new ForgotPasswordViewModel(TestServices.Auth(handler, new InMemoryTokenStore()), dialog, nav) { Email = email };

        await vm.ResetPasswordCommand.ExecuteAsync(null);

        Assert.Single(dialog.Errors);
        Assert.Empty(handler.RequestedPaths);
        Assert.Empty(nav.Navigations);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task PasswordReset_FullFlow_UsesRequestedEmailAndCode()
    {
        var requests = new List<(string Path, string Body)>();
        var handler = new StubHttpMessageHandler(async (request, ct) =>
        {
            requests.Add((request.RequestUri!.AbsolutePath, await request.Content!.ReadAsStringAsync(ct)));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
        });
        var auth = TestServices.Auth(handler, new InMemoryTokenStore());
        var dialog = new RecordingDialogService();
        var nav = new RecordingNavigationService();
        var forgot = new ForgotPasswordViewModel(auth, dialog, nav) { Email = "alex@example.com" };

        await forgot.ResetPasswordCommand.ExecuteAsync(null);
        var reset = new ResetPasswordViewModel(auth, dialog, nav) { Code = "123456", NewPassword = "new-password", ConfirmPassword = "new-password" };
        await reset.ConfirmResetCommand.ExecuteAsync(null);

        Assert.Equal(typeof(ResetPasswordViewModel), Assert.Single(nav.Navigations).ViewModel);
        Assert.Equal(2, requests.Count);
        Assert.Equal("/api/auth/request-password-reset", requests[0].Path);
        Assert.Equal("/api/auth/reset-password", requests[1].Path);
        using var request = JsonDocument.Parse(requests[1].Body);
        Assert.Equal("alex@example.com", request.RootElement.GetProperty("email").GetString());
        Assert.Equal("123456", request.RootElement.GetProperty("code").GetString());
        Assert.Equal("new-password", request.RootElement.GetProperty("newPassword").GetString());
        Assert.Equal(2, dialog.Messages.Count);
        Assert.Empty(dialog.Errors);
        Assert.False(forgot.IsLoading);
        Assert.False(reset.IsLoading);
    }

    [Fact]
    public async Task PasswordReset_MismatchedPasswords_DoesNotCallApi()
    {
        var handler = StubHttpMessageHandler.Returns(HttpStatusCode.OK, "{}");
        var dialog = new RecordingDialogService();
        var vm = new ResetPasswordViewModel(TestServices.Auth(handler, new InMemoryTokenStore()), dialog, new RecordingNavigationService())
        {
            Code = "123456", NewPassword = "first", ConfirmPassword = "second"
        };

        await vm.ConfirmResetCommand.ExecuteAsync(null);

        Assert.Equal("Пароли не совпадают", Assert.Single(dialog.Errors));
        Assert.Empty(handler.RequestedPaths);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task ConfirmEmail_Success_NavigatesToLogin()
    {
        var handler = StubHttpMessageHandler.Returns(HttpStatusCode.OK, "{}");
        var dialog = new RecordingDialogService();
        var nav = new RecordingNavigationService();
        var vm = new ConfirmEmailViewModel(TestServices.Auth(handler, new InMemoryTokenStore()), dialog, nav, "alex@example.com") { Code = "123456" };

        await vm.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("/api/auth/confirm-email", Assert.Single(handler.RequestedPaths));
        Assert.Equal(typeof(LoginViewModel), Assert.Single(nav.Navigations).ViewModel);
        Assert.Single(dialog.Messages);
        Assert.Empty(dialog.Errors);
        Assert.False(vm.IsLoading);
    }
}

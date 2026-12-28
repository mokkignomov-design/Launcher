using System.Net;
using Runia.Tests.Fakes;
using Runia.ViewModels.Auth;
using Xunit;

namespace Runia.Tests;

public class RegisterViewModelTests
{
    private readonly RecordingDialogService _dialog = new();
    private readonly RecordingNavigationService _navigation = new();

    private RegisterViewModel CreateViewModel(HttpStatusCode status = HttpStatusCode.OK) =>
        new(TestServices.Auth(StubHttpMessageHandler.Returns(status, "{}"), new InMemoryTokenStore()), _dialog, _navigation);

    [Theory]
    [InlineData("steve", "steve@example.com", "123456", true)]
    [InlineData("steve", "steve@example.com", "12345", false)]
    [InlineData("steve", "steve.example.com", "123456", false)]
    [InlineData("   ", "steve@example.com", "123456", false)]
    [InlineData("steve", "", "123456", false)]
    public void RegisterCommand_CanExecute_RequiresValidInput(string username, string email, string password, bool expected)
    {
        var viewModel = CreateViewModel();

        viewModel.Username = username;
        viewModel.Email = email;
        viewModel.Password = password;

        Assert.Equal(expected, viewModel.RegisterCommand.CanExecute(null));
    }

    [Fact]
    public async Task Register_Success_NavigatesToEmailConfirmation()
    {
        var viewModel = CreateViewModel();
        viewModel.Username = "steve";
        viewModel.Email = "steve@example.com";
        viewModel.Password = "123456";

        await viewModel.RegisterCommand.ExecuteAsync(null);

        var navigation = Assert.Single(_navigation.Navigations);
        Assert.Equal(typeof(ConfirmEmailViewModel), navigation.ViewModel);
        Assert.Equal("steve@example.com", navigation.Parameter);
        Assert.Empty(_dialog.Errors);
        Assert.False(viewModel.IsLoading);
    }

    [Fact]
    public async Task Register_ServerRejects_ShowsErrorAndStaysOnPage()
    {
        var viewModel = CreateViewModel(HttpStatusCode.BadRequest);
        viewModel.Username = "steve";
        viewModel.Email = "steve@example.com";
        viewModel.Password = "123456";

        await viewModel.RegisterCommand.ExecuteAsync(null);

        Assert.Single(_dialog.Errors);
        Assert.Empty(_navigation.Navigations);
        Assert.False(viewModel.IsLoading);
    }
}

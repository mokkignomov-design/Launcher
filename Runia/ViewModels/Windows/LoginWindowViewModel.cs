using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runia.Services.Auth;
using Runia.Services.Common;
using Runia.Services.Core.Navigation;
using Runia.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Avalonia.Controls;
using System.Diagnostics;



namespace Runia.ViewModels.Windows
{
    public partial class LoginWindowViewModel : ObservableObject
    {
        private readonly AuthService _auth;
        private readonly IDialogService _dialog;
        private readonly INavigationService _nav;
        private readonly ILogger<LoginWindowViewModel> _logger;
        private bool _initialized;

        public LoginWindowViewModel(
            AuthService auth,
            IDialogService dialog,
            INavigationService nav,
            ILogger<LoginWindowViewModel> logger)
        {
            _auth = auth ?? throw new ArgumentNullException(nameof(auth));
            _dialog = dialog ?? throw new ArgumentNullException(nameof(dialog));
            _nav = nav ?? throw new ArgumentNullException(nameof(nav));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            Debug.WriteLine("[LoginWindowViewModel] Constructor called");
        }

        [RelayCommand]
        private static void DragMove()
        {
            Debug.WriteLine("[LoginWindowViewModel.DragMove] Requested");
        }

        [RelayCommand]
        private void Close()
        {
            Debug.WriteLine("[LoginWindowViewModel.Close] Requested");
            _dialog.CloseLoginWindow();
        }

        [RelayCommand]
        private void ShowMain()
        {
            Debug.WriteLine("[LoginWindowViewModel.ShowMain] Requested");
            _dialog.ShowMainWindow();
        }


        [RelayCommand]
        private async Task Initialize(ContentControl hostControl)
        {
            ArgumentNullException.ThrowIfNull(hostControl);
            if (_initialized)
                return;

            try
            {
                var services = App.Services ?? throw new InvalidOperationException("Application services are not initialized.");
                _nav.SetHost(hostControl);
                _nav.RegisterMapping<Runia.ViewModels.Auth.LoginViewModel, Runia.Ui.PagesUser.LoginPage>();
                _nav.RegisterMapping<Runia.ViewModels.Auth.RegisterViewModel, Runia.Ui.PagesUser.RegisterPage>();
                _nav.RegisterMapping<Runia.ViewModels.Auth.ForgotPasswordViewModel, Runia.Ui.PagesUser.ForgotPasswordPage>();
                _nav.RegisterMapping<Runia.ViewModels.Auth.ResetPasswordViewModel, Runia.Ui.PagesUser.ResetPasswordPage>();
                _nav.RegisterMapping<Runia.ViewModels.Auth.ConfirmEmailViewModel, Runia.Ui.PagesUser.ConfirmEmailPage>();

                var loginViewModel = services.GetRequiredService<Runia.ViewModels.Auth.LoginViewModel>();
                _nav.NavigateTo(loginViewModel);
                if (hostControl.Content is null)
                    throw new InvalidOperationException("Login navigation did not populate the content host.");

                _initialized = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to initialize the login window content.");
                hostControl.Content = new TextBlock { Text = LocalizationService.Instance.GetString("Login_FormLoadError") };
                return;
            }

            try
            {
                var result = await _auth.LoadAndRefreshTokensAsync();
                if (result == Runia.Services.Auth.AuthResult.Success)
                {
                    Debug.WriteLine("[LoginWindowViewModel.Initialize] Auto-login success - switching windows");
                    _dialog.ShowMainWindow();
                }

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to check the stored login session; keeping the login form available.");
            }
        }
    }
}

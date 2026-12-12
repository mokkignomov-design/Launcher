using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Runia.Ui.Windows;
using Runia.ViewModels.Windows;
using System.Diagnostics;

namespace Runia.Services.Common
{
    /// </summary>
    /// Сервис для отображения диалогов и управления окнами приложения.
    /// </summary>
    public class DialogService : IDialogService
    {
        private static IClassicDesktopStyleApplicationLifetime? Desktop =>
            Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;

        public void ShowMessage(string message, string title = "Сообщение") => ShowMessageWindow(message, title);

        public void ShowError(string message, string title = "Ошибка") => ShowMessageWindow(message, title);

        public Task<bool> ShowConfirmationAsync(string message, string title = "Подтверждение")
        {
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    var owner = Desktop?.MainWindow
                        ?? throw new InvalidOperationException("A window must be open before showing a confirmation dialog.");
                    var dialog = new ConfirmationWindow(message, title);
                    completion.SetResult(await dialog.ShowDialog<bool>(owner));
                }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                }
            });
            return completion.Task;
        }

        public void CloseMainWindow() => RunOnUiThread(() =>
        {
            var mainWindow = Desktop?.Windows.OfType<Ui.Windows.MainWindow>().FirstOrDefault();
            mainWindow?.Close();
        });

        public void ShowMainWindow() => RunOnUiThread(() =>
        {
            var desktop = Desktop ?? throw new InvalidOperationException("The desktop application lifetime is unavailable.");
            var existing = desktop.Windows.OfType<Ui.Windows.MainWindow>().FirstOrDefault();
            existing?.Close();

            var mainWindow = App.Services?.GetService<Ui.Windows.MainWindow>() ?? new Ui.Windows.MainWindow();
            var viewModel = App.Services?.GetService<MainWindowViewModel>();
            if (viewModel is not null)
                mainWindow.DataContext = viewModel;

            desktop.MainWindow = mainWindow;
            mainWindow.Show();
            CloseLoginWindow();
        });

        public void CloseLoginWindow() => RunOnUiThread(() =>
        {
            var loginWindow = Desktop?.Windows.OfType<Ui.Windows.LoginWindow>().FirstOrDefault();
            loginWindow?.Close();
        });

        public void ShowLoginWindow() => RunOnUiThread(() =>
        {
            var desktop = Desktop ?? throw new InvalidOperationException("The desktop application lifetime is unavailable.");
            var loginWindow = App.Services?.GetService<Ui.Windows.LoginWindow>() ?? new Ui.Windows.LoginWindow();
            var viewModel = App.Services?.GetService<LoginWindowViewModel>();
            if (viewModel is not null)
                loginWindow.DataContext = viewModel;

            desktop.MainWindow = loginWindow;
            loginWindow.Show();

            var navigation = App.Services?.GetService<Runia.Services.Core.Navigation.INavigationService>();
            var host = loginWindow.FindControl<ContentControl>("LoginContentHost");
            if (navigation is not null && host is not null)
                navigation.SetHost(host);

            CloseMainWindow();
        });

        private static void ShowMessageWindow(string message, string title) => RunOnUiThread(() =>
        {
            Debug.WriteLine($"[DialogService] {title}: {message}");
            var window = new MessageWindow(message, title);
            if (Desktop?.MainWindow is { } owner)
                _ = window.ShowDialog(owner);
            else
                window.Show();
        });

        private static void RunOnUiThread(Action action)
        {
            if (Dispatcher.UIThread.CheckAccess())
                action();
            else
                Dispatcher.UIThread.Post(action);
        }
    }
}

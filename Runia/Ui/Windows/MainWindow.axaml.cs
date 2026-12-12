using Avalonia.Controls;
using Avalonia.Input;
using Runia.Services.Core.Navigation;
using Runia.Ui.PagesMain;
using Runia.ViewModels.Main;
using Runia.ViewModels.Windows;
using System.Diagnostics;

namespace Runia.Ui.Windows
{
    public partial class MainWindow : Window
    {
        private SideBarPage? _sidebarPage;

        public MainWindow()
        {
            InitializeComponent();
            Opened += OnWindowOpened;
            Activated += OnWindowActivated;
            Closed += OnWindowClosed;

            if (App.Services?.GetService(typeof(MainWindowViewModel)) is MainWindowViewModel mainViewModel)
                DataContext = mainViewModel;
        }

        private void OnWindowActivated(object? sender, EventArgs e)
        {
            if (App.Services?.GetService(typeof(INavigationService)) is NavigationService navigation)
                navigation.SetHost(MainContentHost);
        }

        private void Window_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        }

        private void OnWindowOpened(object? sender, EventArgs e)
        {
            if (App.Services?.GetService(typeof(INavigationService)) is NavigationService navigation)
            {
                navigation.SetHost(MainContentHost);
                RegisterNavigationMaps(navigation);
                if (navigation.CurrentViewModel is null)
                    navigation.NavigateTo<HomeViewModel>();
            }

            InitializeSidebar();
        }

        private void OnWindowClosed(object? sender, EventArgs e)
        {
            if (App.Services?.GetService(typeof(INavigationService)) is NavigationService navigation &&
                navigation.Host == MainContentHost)
                navigation.SetHost(null);

            SidebarHost.Content = null;
            _sidebarPage = null;
        }

        private static void RegisterNavigationMaps(NavigationService navigation)
        {
            navigation.RegisterMapping<HomeViewModel, HomePage>();
            navigation.RegisterMapping<SettingsViewModel, SettingsPage>();
            navigation.RegisterMapping<UserViewModel, UserPage>();
            navigation.RegisterMapping<ServerViewModel, ServerPage>();
            navigation.RegisterMapping<ServerDetailsViewModel, ServerDetailsPage>();
            navigation.RegisterMapping<NewsDetailsViewModel, NewsDetailsPage>();
        }

        private void InitializeSidebar()
        {
            var services = App.Services;
            if (services is null)
                return;

            _sidebarPage = services.GetService(typeof(SideBarPage)) as SideBarPage ?? new SideBarPage();
            if (services.GetService(typeof(SidebarViewModel)) is SidebarViewModel sidebarViewModel)
                _sidebarPage.DataContext = sidebarViewModel;

            SidebarHost.Content = _sidebarPage;
        }
    }
}
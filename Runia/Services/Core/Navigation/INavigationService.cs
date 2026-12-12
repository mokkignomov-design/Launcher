using Avalonia.Controls;

namespace Runia.Services.Core.Navigation
{
    public interface INavigationService
    {
        object? CurrentViewModel { get; }

        void SetHost(object? host);
        void RegisterMapping<TViewModel, TView>() where TView : Control;
        void ClearCache();
        void NavigateTo(object? viewModel);
        void NavigateTo<TViewModel>() where TViewModel : class;
        void NavigateTo<T>(object? parameter) where T : class;
    }
}

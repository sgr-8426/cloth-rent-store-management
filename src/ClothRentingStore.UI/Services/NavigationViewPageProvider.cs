using Wpf.Ui.Abstractions;

namespace ClothRentingStore.UI.Services;

/// <summary>
/// Resolves WPF-UI navigation pages through the application dependency injection container.
/// </summary>
public sealed class NavigationViewPageProvider(IServiceProvider serviceProvider) : INavigationViewPageProvider
{
    private readonly IServiceProvider _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));

    public object? GetPage(Type pageType)
    {
        ArgumentNullException.ThrowIfNull(pageType);
        return _serviceProvider.GetService(pageType);
    }
}

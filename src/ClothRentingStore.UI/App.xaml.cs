using System.IO;
using System.Windows;
using ClothRentingStore.Data;
using ClothRentingStore.Services;
using ClothRentingStore.UI.Services;
using ClothRentingStore.UI.ViewModels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Wpf.Ui;
using Wpf.Ui.Abstractions;

namespace ClothRentingStore.UI;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    private readonly IHost _host;

    /// <summary>
    /// Gets the application's configured dependency injection service provider.
    /// </summary>
    public IServiceProvider Services => _host.Services;

    /// <summary>
    /// Gets the current <see cref="App"/> instance.
    /// </summary>
    public new static App Current => (App)Application.Current;

    public App()
    {
        _host = CreateHostBuilder().Build();
    }

    /// <summary>
    /// Creates and configures the generic host builder for the desktop application.
    /// </summary>
    public static IHostBuilder CreateHostBuilder(string[]? args = null)
    {
        return Host.CreateDefaultBuilder(args)
            .UseContentRoot(AppContext.BaseDirectory)
            .UseDefaultServiceProvider((_, options) =>
            {
                options.ValidateScopes = true;
                options.ValidateOnBuild = true;
            })
            .ConfigureServices((context, services) =>
            {
                ConfigureServices(context.Configuration, services);
            });
    }

    /// <summary>
    /// Registers data, domain, UI framework, ViewModel, and window services in the DI container.
    /// </summary>
    public static void ConfigureServices(IConfiguration configuration, IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(services);

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            var dbPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ClothRentingStore",
                "ClothRentingStore.db");
            connectionString = $"Data Source={dbPath}";
        }

        services.AddDataServices(connectionString);
        services.AddApplicationServices();
        AddPresentationServices(services);
    }

    private static void AddPresentationServices(IServiceCollection services)
    {
        // WPF-UI framework services
        services.AddSingleton<INavigationViewPageProvider, NavigationViewPageProvider>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IContentDialogService, ContentDialogService>();
        services.AddSingleton<ISnackbarService, SnackbarService>();
        services.AddSingleton<IThemeService, ThemeService>();

        // ViewModels and Windows
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        await _host.StartAsync();

        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            Task.Run(async () => await _host.StopAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false))
                .GetAwaiter()
                .GetResult();
        }
        finally
        {
            _host.Dispose();
            base.OnExit(e);
        }
    }
}

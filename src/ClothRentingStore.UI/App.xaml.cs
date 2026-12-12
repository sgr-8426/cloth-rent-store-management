using System.IO;
using System.Windows;
using ClothRentingStore.Data;
using ClothRentingStore.Services;
using ClothRentingStore.UI.Services;
using ClothRentingStore.UI.ViewModels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Extensions.Logging;
using Wpf.Ui;
using Wpf.Ui.Abstractions;

namespace ClothRentingStore.UI;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    private readonly IHost? _host;
    private readonly GlobalExceptionHandler? _exceptionHandler;
    private bool _startupFailed;

    /// <summary>
    /// Gets the application's configured dependency injection service provider.
    /// </summary>
    public IServiceProvider Services => _host?.Services
        ?? throw new InvalidOperationException("Application host is not initialized.");

    /// <summary>
    /// Gets the current <see cref="App"/> instance.
    /// </summary>
    public new static App Current => (App)Application.Current;

    public App()
    {
        try
        {
            _host = CreateHostBuilder().Build();
            // Eagerly resolve ILoggerFactory so UseSerilog configures Log.Logger before any startup logic runs.
            _ = _host.Services.GetRequiredService<ILoggerFactory>();

            _exceptionHandler = _host.Services.GetRequiredService<GlobalExceptionHandler>();
            _exceptionHandler.Attach(this);
        }
        catch (Exception ex)
        {
            _startupFailed = true;
            HandlePreHostStartupFailure(ex);
        }
    }

    /// <summary>
    /// Creates and configures the generic host builder for the desktop application.
    /// </summary>
    public static IHostBuilder CreateHostBuilder(string[]? args = null)
    {
        return Host.CreateDefaultBuilder(args)
            .UseContentRoot(AppContext.BaseDirectory)
            .UseSerilog((context, _, loggerConfiguration) =>
                LoggingConfiguration.Configure(loggerConfiguration, context.Configuration))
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
        // Application diagnostics & global exception handling
        services.AddSingleton<GlobalExceptionHandler>();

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

        if (_startupFailed || _host is null)
        {
            Shutdown(-1);
            return;
        }

        try
        {
            var logger = _host.Services.GetRequiredService<ILogger<App>>();
            logger.LogInformation("Application starting up.");

            await _host.StartAsync();

            var mainWindow = _host.Services.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            mainWindow.Show();

            logger.LogInformation("Main window displayed.");
        }
        catch (Exception ex)
        {
            _startupFailed = true;
            _exceptionHandler?.HandleStartupException(ex);
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            if (_host is not null)
            {
                if (!_startupFailed)
                {
                    var logger = _host.Services.GetService<ILogger<App>>();
                    logger?.LogInformation("Application shutting down with exit code {ExitCode}.", e.ApplicationExitCode);
                }

                Task.Run(async () => await _host.StopAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false))
                    .GetAwaiter()
                    .GetResult();
            }
        }
        finally
        {
            _exceptionHandler?.Dispose();
            _host?.Dispose();
            Log.CloseAndFlush();
            base.OnExit(e);
        }
    }

    private static void HandlePreHostStartupFailure(Exception exception)
    {
        var logDirectory = LoggingConfiguration.GetLogDirectory();
        try
        {
            using var fallbackLogger = LoggingConfiguration.CreateLogger(logDirectoryOverride: logDirectory);
            using var loggerFactory = new SerilogLoggerFactory(fallbackLogger, dispose: false);
            var fallbackHandler = new GlobalExceptionHandler(
                loggerFactory.CreateLogger<GlobalExceptionHandler>(),
                logDirectory);
            fallbackHandler.HandleStartupException(exception);
        }
        catch
        {
            System.Windows.MessageBox.Show(
                $"The application failed to initialize.\n\nDetails: {exception.Message}",
                "Cloth Renting Store - Startup Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}

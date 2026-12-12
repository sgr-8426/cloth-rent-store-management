using System.IO;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace ClothRentingStore.UI.Services;

/// <summary>
/// Provides centralized Serilog file logging configuration for the desktop application.
/// </summary>
public static class LoggingConfiguration
{
    public const string LogDirectoryConfigKey = "Logging:LogDirectory";
    public const string LogFileNamePattern = "cloth-renting-store-.log";
    private const long MaxLogFileSizeBytes = 10 * 1024 * 1024;
    private const int RetainedLogFileCountLimit = 30;
    private const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}";

    /// <summary>
    /// Gets the default directory where rolling application log files are stored.
    /// </summary>
    public static string GetDefaultLogDirectory()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClothRentingStore",
            "Logs");
    }

    /// <summary>
    /// Resolves the active log directory from an explicit override, configuration, or the default path.
    /// </summary>
    public static string GetLogDirectory(IConfiguration? configuration = null, string? logDirectoryOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(logDirectoryOverride))
        {
            return logDirectoryOverride;
        }

        var configuredDirectory = configuration?[LogDirectoryConfigKey];
        if (!string.IsNullOrWhiteSpace(configuredDirectory))
        {
            return configuredDirectory;
        }

        return GetDefaultLogDirectory();
    }

    /// <summary>
    /// Configures a <see cref="LoggerConfiguration"/> with rolling daily file logging and framework log filtering.
    /// </summary>
    public static LoggerConfiguration Configure(
        LoggerConfiguration loggerConfiguration,
        IConfiguration? configuration = null,
        string? logDirectoryOverride = null)
    {
        ArgumentNullException.ThrowIfNull(loggerConfiguration);

        var logDirectory = GetLogDirectory(configuration, logDirectoryOverride);
        Directory.CreateDirectory(logDirectory);

        var logFilePath = Path.Combine(logDirectory, LogFileNamePattern);

        return loggerConfiguration
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
            .MinimumLevel.Override("System", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.File(
                path: logFilePath,
                rollingInterval: RollingInterval.Day,
                rollOnFileSizeLimit: true,
                fileSizeLimitBytes: MaxLogFileSizeBytes,
                retainedFileCountLimit: RetainedLogFileCountLimit,
                shared: true,
                outputTemplate: OutputTemplate);
    }

    /// <summary>
    /// Builds a standalone Serilog <see cref="Logger"/> instance using the standard file logging configuration.
    /// </summary>
    public static Logger CreateLogger(IConfiguration? configuration = null, string? logDirectoryOverride = null)
    {
        var loggerConfiguration = new LoggerConfiguration();
        Configure(loggerConfiguration, configuration, logDirectoryOverride);
        return loggerConfiguration.CreateLogger();
    }
}

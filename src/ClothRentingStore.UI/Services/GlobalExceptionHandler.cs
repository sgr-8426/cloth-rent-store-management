using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;

namespace ClothRentingStore.UI.Services;

/// <summary>
/// Centralizes unhandled exception capture across the WPF dispatcher, AppDomain, and TaskScheduler,
/// logging diagnostics via Serilog-backed logging and surfacing safe user notifications.
/// </summary>
public sealed class GlobalExceptionHandler : IDisposable
{
    private const string RecoverableErrorTitle = "Cloth Renting Store - Unexpected Error";
    private const string CriticalErrorTitle = "Cloth Renting Store - Critical Error";

    private readonly ILogger<GlobalExceptionHandler> _logger;
    private readonly string _logDirectory;
    private readonly Action<string, string, bool> _notifyUser;
    private readonly Action _flushLogs;
    private readonly Action<int> _shutdownApplication;
    private readonly Lock _reportSync = new();

    private Application? _attachedApplication;
    private WeakReference<Exception>? _lastReportedException;
    private int _isHandlingDispatcherException;
    private bool _disposed;

    [ActivatorUtilitiesConstructor]
    public GlobalExceptionHandler(
        ILogger<GlobalExceptionHandler> logger,
        IConfiguration configuration)
        : this(
            logger,
            LoggingConfiguration.GetLogDirectory(configuration))
    {
    }

    public GlobalExceptionHandler(
        ILogger<GlobalExceptionHandler> logger,
        string logDirectory,
        Action<string, string, bool>? notifyUser = null,
        Action? flushLogs = null,
        Action<int>? shutdownApplication = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);

        _logDirectory = logDirectory;
        _notifyUser = notifyUser ?? DefaultNotifyUser;
        _flushLogs = flushLogs ?? Log.CloseAndFlush;
        _shutdownApplication = shutdownApplication ?? DefaultShutdownApplication;
    }

    /// <summary>
    /// Subscribes to WPF dispatcher, AppDomain, and TaskScheduler unhandled exception events.
    /// </summary>
    public void Attach(Application application)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(application);

        if (_attachedApplication is not null)
        {
            throw new InvalidOperationException("GlobalExceptionHandler is already attached to an application instance.");
        }

        _attachedApplication = application;
        _attachedApplication.DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    /// <summary>
    /// Handles an exception raised on the WPF UI dispatcher thread.
    /// Returns <see langword="true"/> when the exception should be marked handled.
    /// </summary>
    public bool HandleDispatcherException(Exception exception, bool canContinue = true)
    {
        ArgumentNullException.ThrowIfNull(exception);

        if (Interlocked.CompareExchange(ref _isHandlingDispatcherException, 1, 0) != 0)
        {
            _logger.LogWarning(
                exception,
                "Suppressed re-entrant unhandled UI dispatcher exception while another error dialog is active.");
            return true;
        }

        try
        {
            var isFatal = !canContinue || ContainsFatalException(exception);
            MarkExceptionReported(exception);

            if (isFatal)
            {
                _logger.LogCritical(exception, "Fatal unhandled UI dispatcher exception occurred.");
                TryFlushLogs();
                TryNotifyUser(isFatal: true, exception);
                TryShutdownApplication(-1);
                return true;
            }

            _logger.LogError(exception, "Unhandled UI dispatcher exception occurred.");
            TryNotifyUser(isFatal: false, exception);
            return true;
        }
        finally
        {
            Volatile.Write(ref _isHandlingDispatcherException, 0);
        }
    }

    /// <summary>
    /// Handles an unhandled exception raised on an AppDomain thread.
    /// </summary>
    public void HandleAppDomainException(object? exceptionObject, bool isTerminating)
    {
        var exception = exceptionObject as Exception;
        if (exception is not null && WasRecentlyReported(exception))
        {
            if (isTerminating)
            {
                TryFlushLogs();
            }

            return;
        }

        if (exception is not null)
        {
            MarkExceptionReported(exception);

            if (isTerminating)
            {
                _logger.LogCritical(exception, "Fatal unhandled AppDomain exception occurred. Process is terminating.");
            }
            else
            {
                _logger.LogError(exception, "Unhandled AppDomain exception occurred.");
            }
        }
        else
        {
            _logger.LogCritical(
                "Unhandled non-Exception error occurred in AppDomain: {ExceptionObject} (IsTerminating={IsTerminating})",
                exceptionObject,
                isTerminating);
        }

        if (isTerminating)
        {
            TryFlushLogs();
            TryNotifyUser(isFatal: true, exception);
        }
    }

    /// <summary>
    /// Logs an unobserved exception from a faulted background task.
    /// </summary>
    public void HandleUnobservedTaskException(AggregateException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        _logger.LogError(exception, "Unobserved background task exception occurred.");
    }

    /// <summary>
    /// Logs and reports a fatal failure occurring during application startup.
    /// </summary>
    public void HandleStartupException(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        MarkExceptionReported(exception);
        _logger.LogCritical(exception, "Application failed during startup.");
        TryFlushLogs();
        TryNotifyUser(isFatal: true, exception);
    }

    /// <summary>
    /// Determines whether the exception or any inner exception represents an unrecoverable runtime failure.
    /// </summary>
    public static bool ContainsFatalException(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var visited = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<Exception>();
        pending.Push(exception);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (!visited.Add(current))
            {
                continue;
            }

            if (current is OutOfMemoryException
                or StackOverflowException
                or AccessViolationException
                or AppDomainUnloadedException
                or BadImageFormatException
                or InvalidProgramException)
            {
                return true;
            }

            if (current is AggregateException aggregateException)
            {
                foreach (var inner in aggregateException.InnerExceptions)
                {
                    pending.Push(inner);
                }
            }
            else if (current.InnerException is not null)
            {
                pending.Push(current.InnerException);
            }
        }

        return false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_attachedApplication is not null)
        {
            _attachedApplication.DispatcherUnhandledException -= OnDispatcherUnhandledException;
            _attachedApplication = null;
        }

        AppDomain.CurrentDomain.UnhandledException -= OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var canContinue = _attachedApplication?.MainWindow is not null
            && !e.Dispatcher.HasShutdownStarted
            && !e.Dispatcher.HasShutdownFinished;

        e.Handled = HandleDispatcherException(e.Exception, canContinue);
    }

    private void OnAppDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        HandleAppDomainException(e.ExceptionObject, e.IsTerminating);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        try
        {
            HandleUnobservedTaskException(e.Exception);
        }
        finally
        {
            e.SetObserved();
        }
    }

    private void MarkExceptionReported(Exception exception)
    {
        lock (_reportSync)
        {
            _lastReportedException = new WeakReference<Exception>(exception);
        }
    }

    private bool WasRecentlyReported(Exception exception)
    {
        lock (_reportSync)
        {
            return _lastReportedException is not null
                && _lastReportedException.TryGetTarget(out var last)
                && ReferenceEquals(last, exception);
        }
    }

    private void TryFlushLogs()
    {
        try
        {
            _flushLogs();
        }
        catch
        {
            // Never allow log flushing failure to mask the primary exception.
        }
    }

    private void TryNotifyUser(bool isFatal, Exception? exception)
    {
        var title = isFatal ? CriticalErrorTitle : RecoverableErrorTitle;
        var details = string.IsNullOrWhiteSpace(exception?.Message)
            ? "An unknown error occurred."
            : exception.Message;

        var message = isFatal
            ? $"A critical error occurred and the application must close.\n\nDetails: {details}\n\nDiagnostic logs have been saved to:\n{_logDirectory}"
            : $"An unexpected error occurred. You may continue working, or restart the application if the issue persists.\n\nDetails: {details}\n\nDiagnostic logs have been saved to:\n{_logDirectory}";

        try
        {
            _notifyUser(title, message, isFatal);
        }
        catch
        {
            // Never let UI notification failures cascade inside an exception handler.
        }
    }

    private void TryShutdownApplication(int exitCode)
    {
        try
        {
            _shutdownApplication(exitCode);
        }
        catch
        {
            // Ignore shutdown errors when already terminating.
        }
    }

    private static void DefaultNotifyUser(string title, string message, bool isFatal)
    {
        System.Windows.MessageBox.Show(
            message,
            title,
            MessageBoxButton.OK,
            isFatal ? MessageBoxImage.Error : MessageBoxImage.Warning);
    }

    private static void DefaultShutdownApplication(int exitCode)
    {
        var app = Application.Current;
        if (app is null || app.Dispatcher.HasShutdownStarted || app.Dispatcher.HasShutdownFinished)
        {
            return;
        }

        if (app.Dispatcher.CheckAccess())
        {
            app.Shutdown(exitCode);
        }
        else
        {
            app.Dispatcher.BeginInvoke(() => app.Shutdown(exitCode));
        }
    }
}

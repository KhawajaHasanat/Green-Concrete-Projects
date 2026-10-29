using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MeedScraper.Services;

public class FileLoggerProvider : ILoggerProvider
{
    private readonly string _logDirectory;
    private readonly string? _devLogFile;
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new();
    private readonly BlockingCollection<string> _messageQueue = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _processQueueTask;

    public FileLoggerProvider(string logDirectory = "Logs")
    {
        _logDirectory = Path.IsPathRooted(logDirectory) 
            ? logDirectory 
            : Path.Combine(AppContext.BaseDirectory, logDirectory);

        if (!Directory.Exists(_logDirectory))
        {
            Directory.CreateDirectory(_logDirectory);
        }

        // Optional mirror for local dev environment
        var devLogsDir = @"d:\ERP\Multi Soruce Lead\MeedScraper\Logs";
        if (Directory.Exists(devLogsDir))
        {
            _devLogFile = Path.Combine(devLogsDir, "scraper.log");
        }

        _processQueueTask = Task.Run(ProcessQueueAsync);
    }

    public ILogger CreateLogger(string categoryName)
    {
        return _loggers.GetOrAdd(categoryName, name => new FileLogger(name, this));
    }

    internal void EnqueueMessage(string message)
    {
        if (!_messageQueue.IsAddingCompleted)
        {
            try
            {
                _messageQueue.Add(message);
            }
            catch { }
        }
    }

    private async Task ProcessQueueAsync()
    {
        var mainLogFile = Path.Combine(_logDirectory, "scraper.log");

        while (!_cts.Token.IsCancellationRequested)
        {
            try
            {
                if (_messageQueue.TryTake(out var message, 1000, _cts.Token))
                {
                    var bytes = Encoding.UTF8.GetBytes(message + Environment.NewLine);

                    // Write to the single unified scraper.log
                    await using var stream = new FileStream(mainLogFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    await stream.WriteAsync(bytes, 0, bytes.Length);

                    // Also mirror to dev folder if developing locally
                    if (_devLogFile != null && _devLogFile != mainLogFile)
                    {
                        try
                        {
                            await using var devStream = new FileStream(_devLogFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                            await devStream.WriteAsync(bytes, 0, bytes.Length);
                        }
                        catch { }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                await Task.Delay(200);
            }
        }
    }

    public void Dispose()
    {
        _messageQueue.CompleteAdding();
        _cts.Cancel();
        try
        {
            _processQueueTask.Wait(2000);
        }
        catch { }
        _cts.Dispose();
        _messageQueue.Dispose();
    }
}

public class FileLogger : ILogger
{
    private readonly string _categoryName;
    private readonly FileLoggerProvider _provider;

    public FileLogger(string categoryName, FileLoggerProvider provider)
    {
        _categoryName = categoryName;
        _provider = provider;
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => default;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel)) return;

        var message = formatter(state, exception);
        if (string.IsNullOrEmpty(message) && exception == null) return;

        // Suppress verbose browser DevTools / CDP chatter from the clean business log
        if (message.StartsWith("CDP In:") || message.StartsWith("CDP Out:")) return;

        var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        
        string line;
        // If message is a divider line or summary block, preserve verbatim layout
        if (message.StartsWith("===") || message.StartsWith("---") || message.StartsWith("📅") || message.StartsWith("🏁"))
        {
            line = message;
        }
        else
        {
            // If already formatted with worker or page tag, prepend timestamp
            if (message.StartsWith("[WORKER") || message.StartsWith("[PAGE") || message.StartsWith("[HEALING") || message.StartsWith("[SCHEDULER"))
            {
                line = $"[{timestamp}] {message}";
            }
            else
            {
                var levelTag = logLevel switch
                {
                    LogLevel.Warning => "[WARN] ",
                    LogLevel.Error => "[ERROR] ",
                    LogLevel.Critical => "[FATAL] ",
                    _ => ""
                };

                line = $"[{timestamp}] {levelTag}{message}";
            }
        }

        if (exception != null)
        {
            line += $"{Environment.NewLine}Exception: {exception.Message}";
        }

        _provider.EnqueueMessage(line);
    }
}

using System;
using System.IO;

namespace FalconSync.Core
{
    /// <summary>
    /// Thread-safe single-file logger. All events across the sync system
    /// are written into one clean, human-readable master log file.
    /// </summary>
    public class SingleFileLogger
    {
        private readonly string _logFilePath;
        private static readonly object _fileLock = new object();

        public SingleFileLogger(string logFilePath)
        {
            _logFilePath = logFilePath;
            EnsureDirectoryExists();
        }

        private void EnsureDirectoryExists()
        {
            try
            {
                var dir = Path.GetDirectoryName(_logFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
            }
            catch { }
        }

        public void Log(string component, string action, string message, ConsoleColor color = ConsoleColor.White)
        {
            var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            var formattedLine = $"[{timestamp}] [{component,-8}] [{action,-9}] {message}";

            // Console output
            Console.ForegroundColor = color;
            Console.WriteLine(formattedLine);
            Console.ResetColor();

            // File output
            try
            {
                lock (_fileLock)
                {
                    EnsureDirectoryExists();
                    File.AppendAllText(_logFilePath, formattedLine + Environment.NewLine);
                }
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"[LOG-ERROR] Failed to write log: {ex.Message}");
                Console.ResetColor();
            }
        }

        public void Info(string component, string message) => Log(component, "INFO", message, ConsoleColor.Gray);
        public void Success(string component, string message) => Log(component, "SUCCESS", message, ConsoleColor.Green);
        public void Warning(string component, string message) => Log(component, "WARN", message, ConsoleColor.Yellow);
        public void Error(string component, string message) => Log(component, "ERROR", message, ConsoleColor.Red);
    }
}

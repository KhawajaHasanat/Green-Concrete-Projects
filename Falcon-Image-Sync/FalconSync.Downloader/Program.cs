using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FalconSync.Core;

namespace FalconSync.Downloader
{
    internal class Program
    {
        private static SyncConfig _config = new SyncConfig();
        private static SingleFileLogger _logger = null!;
        private static CloudStorageService _storage = null!;

        static async Task Main(string[] args)
        {
            Console.Title = "Falcon AI - Central Image Sync Downloader (HP Laptop)";
            LoadConfiguration();

            // Central single-file logger on your laptop
            _logger = new SingleFileLogger(_config.LogFilePath);

            _logger.Info("LAPTOP", "==================================================");
            _logger.Info("LAPTOP", "Falcon Central Image Downloader Started");
            _logger.Info("LAPTOP", $"Target Local Directory: {_config.TargetDirectory}");
            _logger.Info("LAPTOP", $"Master Log File: {_config.LogFilePath}");
            _logger.Info("LAPTOP", $"Polling Interval: {_config.ScanIntervalSeconds}s");
            _logger.Info("LAPTOP", "==================================================");

            if (!Directory.Exists(_config.TargetDirectory))
            {
                try { Directory.CreateDirectory(_config.TargetDirectory); } catch { }
            }

            try
            {
                _storage = new CloudStorageService(_config);
            }
            catch (Exception ex)
            {
                _logger.Error("LAPTOP", $"Failed to connect to Cloud Storage: {ex.Message}");
                Console.WriteLine("Press any key to exit...");
                Console.ReadKey();
                return;
            }

            var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (s, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
                _logger.Info("LAPTOP", "Shutdown signal received. Stopping downloader...");
            };

            // Main Download Loop
            while (!cts.Token.IsCancellationRequested)
            {
                try
                {
                    await CheckAndDownloadImagesAsync(cts.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.Error("LAPTOP", $"Sync cycle error: {ex.Message}");
                }

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(_config.ScanIntervalSeconds), cts.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            _logger.Info("LAPTOP", "Downloader service stopped.");
        }

        private static async Task CheckAndDownloadImagesAsync(CancellationToken ct)
        {
            var objects = await _storage.ListImagesAsync("falcon-images/", ct);
            if (objects == null || objects.Count == 0)
            {
                return;
            }

            int downloadedThisCycle = 0;

            foreach (var s3Obj in objects)
            {
                if (ct.IsCancellationRequested) break;

                // Expected key pattern: falcon-images/{ServerCode}/{RelativePath}
                var key = s3Obj.Key;
                var parts = key.Split('/', 3);
                if (parts.Length < 3) continue;

                var serverCode = parts[1]; // NOFA, ALAMARIA, UAE
                var relativePath = parts[2].Replace('/', Path.DirectorySeparatorChar);

                // Local destination path: D:\CentralImageStorage\{ServerCode}\{RelativePath}
                var destinationPath = Path.Combine(_config.TargetDirectory, serverCode, relativePath);

                var objectSize = s3Obj.Size ?? 0;

                // Check if file already exists with same size
                if (File.Exists(destinationPath))
                {
                    var localInfo = new FileInfo(destinationPath);
                    if (localInfo.Length == objectSize)
                    {
                        // Already downloaded and verified
                        continue;
                    }
                }

                var sizeMb = (objectSize / (1024.0 * 1024.0)).ToString("0.00");

                try
                {
                    _logger.Info("LAPTOP", $"Downloading [{serverCode}]: {relativePath} ({sizeMb} MB)...");
                    var success = await _storage.DownloadImageAsync(key, destinationPath, ct);

                    if (success)
                    {
                        downloadedThisCycle++;
                        _logger.Success(serverCode, $"[SAVED] {relativePath} ({sizeMb} MB) -> {destinationPath}");

                        // Optional auto-delete from cloud after verified download
                        if (_config.DeleteFromCloudAfterDownload)
                        {
                            await _storage.DeleteImageAsync(key, ct);
                            _logger.Info("CLOUD", $"[PURGED] Cloud copy removed to keep free tier clean: {key}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Error("LAPTOP", $"Failed to download [{serverCode}] {relativePath}: {ex.Message}");
                }
            }

            if (downloadedThisCycle > 0)
            {
                _logger.Info("LAPTOP", $"Sync cycle completed. {downloadedThisCycle} new image(s) saved.");
            }
        }

        private static void LoadConfiguration()
        {
            var configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
            if (File.Exists(configPath))
            {
                try
                {
                    var json = File.ReadAllText(configPath);
                    var loaded = JsonSerializer.Deserialize<SyncConfig>(json);
                    if (loaded != null) _config = loaded;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error loading config: {ex.Message}. Using defaults.");
                }
            }
            else
            {
                var json = JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(configPath, json);
            }
        }
    }
}

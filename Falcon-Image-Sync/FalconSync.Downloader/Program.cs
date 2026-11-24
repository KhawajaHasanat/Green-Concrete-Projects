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

            _logger = new SingleFileLogger(_config.LogFilePath);

            _logger.Info("LAPTOP", "==================================================");
            _logger.Info("LAPTOP", "Falcon Central Image Downloader Started");
            _logger.Info("LAPTOP", $"Cloud Endpoint: {_config.ServiceUrl}/{_config.BucketName}");
            _logger.Info("LAPTOP", $"Master Log File: {_config.LogFilePath}");
            _logger.Info("LAPTOP", "Target Folders:");
            foreach (var mapping in _config.ServerTargetDirectories)
            {
                _logger.Info("LAPTOP", $"  -> [{mapping.Key}]: {mapping.Value}");
            }
            _logger.Info("LAPTOP", $"Auto-Purge Cloud After Download: {(_config.DeleteFromCloudAfterDownload ? "ENABLED (Keeps cloud 100% free)" : "DISABLED")}");
            _logger.Info("LAPTOP", "==================================================");

            EnsureTargetDirectories();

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
                    if (HasSufficientDiskSpace())
                    {
                        await CheckAndDownloadImagesAsync(cts.Token);
                    }
                    else
                    {
                        _logger.Warning("LAPTOP", $"Low disk space on D: drive! Pausing downloads until space is freed (Requires {_config.MinFreeDiskSpaceMb} MB).");
                    }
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

                var serverCode = parts[1].ToUpperInvariant(); // KSA, UAE, NOFA
                var relativePath = parts[2].Replace('/', Path.DirectorySeparatorChar);

                // Determine target directory for this server
                string serverTargetFolder;
                if (_config.ServerTargetDirectories.TryGetValue(serverCode, out var mappedFolder))
                {
                    serverTargetFolder = mappedFolder;
                }
                else
                {
                    serverTargetFolder = Path.Combine(_config.TargetDirectory, $"{serverCode}-A");
                }

                var destinationPath = Path.Combine(serverTargetFolder, relativePath);
                var objectSize = s3Obj.Size ?? 0;

                // Check if file already exists locally with same size
                if (File.Exists(destinationPath))
                {
                    var localInfo = new FileInfo(destinationPath);
                    if (localInfo.Length == objectSize)
                    {
                        // If configured to delete from cloud, clean up already downloaded cloud duplicate
                        if (_config.DeleteFromCloudAfterDownload)
                        {
                            await _storage.DeleteImageAsync(key, ct);
                        }
                        continue;
                    }
                }

                var sizeKb = (objectSize / 1024.0).ToString("0.0");

                try
                {
                    _logger.Info("LAPTOP", $"Downloading [{serverCode}]: {relativePath} ({sizeKb} KB)...");
                    var success = await _storage.DownloadImageAsync(key, destinationPath, ct);

                    if (success)
                    {
                        downloadedThisCycle++;
                        _logger.Success(serverCode, $"[SAVED] {relativePath} ({sizeKb} KB) -> {destinationPath}");

                        // Auto-delete from cloud after verified download to keep Cloudflare R2 completely free
                        if (_config.DeleteFromCloudAfterDownload)
                        {
                            await _storage.DeleteImageAsync(key, ct);
                            _logger.Info("CLOUD", $"[PURGED] Cloud copy removed: {key}");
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

        private static bool HasSufficientDiskSpace()
        {
            try
            {
                var targetDir = _config.TargetDirectory;
                var root = Path.GetPathRoot(Path.GetFullPath(targetDir));
                if (string.IsNullOrEmpty(root)) return true;

                var driveInfo = new DriveInfo(root);
                var freeMb = driveInfo.AvailableFreeSpace / (1024 * 1024);
                return freeMb >= _config.MinFreeDiskSpaceMb;
            }
            catch
            {
                return true;
            }
        }

        private static void EnsureTargetDirectories()
        {
            foreach (var kvp in _config.ServerTargetDirectories)
            {
                try
                {
                    if (!Directory.Exists(kvp.Value))
                    {
                        Directory.CreateDirectory(kvp.Value);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Error("LAPTOP", $"Could not create folder '{kvp.Value}': {ex.Message}");
                }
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

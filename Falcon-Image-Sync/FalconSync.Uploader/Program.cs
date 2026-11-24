using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FalconSync.Core;

namespace FalconSync.Uploader
{
    internal class Program
    {
        private static SyncConfig _config = new SyncConfig();
        private static SingleFileLogger _logger = null!;
        private static LocalStateTracker _tracker = null!;
        private static CloudStorageService _storage = null!;

        static async Task Main(string[] args)
        {
            Console.Title = "Falcon AI - Remote Image Uploader";
            LoadConfiguration();

            var localLogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, $"uploader_{_config.ServerCode.ToLower()}.log");
            _logger = new SingleFileLogger(localLogPath);
            _tracker = new LocalStateTracker(AppDomain.CurrentDomain.BaseDirectory, _config.ServerCode);

            _logger.Info("UPLOADER", $"==================================================");
            _logger.Info("UPLOADER", $"Falcon Image Uploader Starting for Server: {_config.ServerCode}");
            _logger.Info("UPLOADER", $"Source Directory: {_config.SourceDirectory}");
            _logger.Info("UPLOADER", $"Cloud Target Bucket: {_config.BucketName}");
            _logger.Info("UPLOADER", $"Previously Synced Files: {_tracker.TotalUploadedCount}");
            _logger.Info("UPLOADER", $"==================================================");

            if (!Directory.Exists(_config.SourceDirectory))
            {
                _logger.Warning("UPLOADER", $"Source directory does not exist yet: {_config.SourceDirectory}. Creating it...");
                try { Directory.CreateDirectory(_config.SourceDirectory); } catch { }
            }

            try
            {
                _storage = new CloudStorageService(_config);
            }
            catch (Exception ex)
            {
                _logger.Error("UPLOADER", $"Failed to initialize Cloud Storage client: {ex.Message}");
                Console.WriteLine("Press any key to exit...");
                Console.ReadKey();
                return;
            }

            var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (s, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
                _logger.Info("UPLOADER", "Shutdown signal received. Stopping uploader...");
            };

            // Main Upload Loop
            while (!cts.Token.IsCancellationRequested)
            {
                try
                {
                    await ScanAndUploadAsync(cts.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.Error("UPLOADER", $"Unexpected error during scan cycle: {ex.Message}");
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

            _logger.Info("UPLOADER", "Uploader service gracefully terminated.");
        }

        private static async Task ScanAndUploadAsync(CancellationToken ct)
        {
            if (!Directory.Exists(_config.SourceDirectory)) return;

            var supportedExts = new HashSet<string>(_config.SupportedExtensions, StringComparer.OrdinalIgnoreCase);
            var files = Directory.EnumerateFiles(_config.SourceDirectory, "*.*", SearchOption.AllDirectories)
                .Where(f => supportedExts.Contains(Path.GetExtension(f)))
                .ToList();

            int uploadedInThisCycle = 0;

            foreach (var filePath in files)
            {
                if (ct.IsCancellationRequested) break;

                // Relative path preserved, e.g. "2026-11-24\IMG_001.jpg"
                var relativePath = Path.GetRelativePath(_config.SourceDirectory, filePath);
                var normalizedKey = relativePath.Replace('\\', '/');

                if (_tracker.IsAlreadyUploaded(normalizedKey))
                {
                    continue; // Skip already uploaded image
                }

                // Check if file is completely written (not locked by camera/detection writer)
                if (!IsFileReady(filePath))
                {
                    continue;
                }

                var fileInfo = new FileInfo(filePath);
                var sizeMb = (fileInfo.Length / (1024.0 * 1024.0)).ToString("0.00");
                var remoteKey = $"falcon-images/{_config.ServerCode}/{normalizedKey}";

                try
                {
                    _logger.Info("UPLOADER", $"Uploading: {normalizedKey} ({sizeMb} MB) -> {remoteKey}");
                    var success = await _storage.UploadImageAsync(filePath, remoteKey, ct);

                    if (success)
                    {
                        _tracker.MarkAsUploaded(normalizedKey);
                        uploadedInThisCycle++;
                        _logger.Success("UPLOADER", $"[UPLOADED] {normalizedKey} ({sizeMb} MB) successfully transferred.");
                    }
                }
                catch (Exception ex)
                {
                    _logger.Error("UPLOADER", $"Failed to upload {normalizedKey}: {ex.Message}");
                }
            }

            if (uploadedInThisCycle > 0)
            {
                _logger.Info("UPLOADER", $"Cycle summary: {uploadedInThisCycle} new images uploaded. Total synced: {_tracker.TotalUploadedCount}");
            }
        }

        private static bool IsFileReady(string filename)
        {
            try
            {
                using (FileStream inputStream = File.Open(filename, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    return inputStream.Length > 0;
                }
            }
            catch (IOException)
            {
                return false; // Still being written by YOLO or camera process
            }
            catch
            {
                return false;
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

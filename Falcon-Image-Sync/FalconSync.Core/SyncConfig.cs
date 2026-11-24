using System;
using System.IO;

namespace FalconSync.Core
{
    public class SyncConfig
    {
        // Cloudflare R2 / AWS S3 Settings
        public string ServiceUrl { get; set; } = "https://<account-id>.r2.cloudflarestorage.com";
        public string BucketName { get; set; } = "falcon-aviary-images";
        public string AccessKeyId { get; set; } = "YOUR_ACCESS_KEY_ID";
        public string SecretAccessKey { get; set; } = "YOUR_SECRET_ACCESS_KEY";

        // Server Identity (Used by Uploader)
        // Options: NOFA, ALAMARIA, UAE
        public string ServerCode { get; set; } = "NOFA";
        public string SourceDirectory { get; set; } = @"D:\Falcon Project\Dashboard Images\NOFA";

        // Laptop Storage Settings (Used by Downloader)
        public string TargetDirectory { get; set; } = @"D:\CentralImageStorage";
        public string LogFilePath { get; set; } = @"D:\CentralImageStorage\sync_master.log";

        // Sync Behavior
        public int ScanIntervalSeconds { get; set; } = 30;
        public bool DeleteFromCloudAfterDownload { get; set; } = false;
        public string[] SupportedExtensions { get; set; } = new[] { ".jpg", ".jpeg", ".png", ".bmp", ".webp" };
    }
}

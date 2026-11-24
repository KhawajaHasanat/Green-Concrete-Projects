using System;
using System.Collections.Generic;

namespace FalconSync.Core
{
    public class SyncConfig
    {
        // Cloudflare R2 / AWS S3 Settings
        public string ServiceUrl { get; set; } = "https://d04dd71cbaabb0552f10ee29f29b5878.r2.cloudflarestorage.com";
        public string BucketName { get; set; } = "falcon-aviary-images";
        public string AccessKeyId { get; set; } = "58e3b14646c450331d14c5e0d75a18be";
        public string SecretAccessKey { get; set; } = "59a70bf3ffb868590f447b1cb0363e2216de13c7a9e5426f380132ca0f6a6526";

        // Server Identity (Used by Uploader on remote servers)
        // Options: KSA, UAE, NOFA
        public string ServerCode { get; set; } = "NOFA";
        public string SourceDirectory { get; set; } = @"C:\Users\GCC\Documents\Falcon_AI_Monitoring_Deployment_NOFA\test_output\All Room Detection";

        // Laptop Storage Settings (Used by Downloader)
        public string TargetDirectory { get; set; } = @"D:\A";
        public string LogFilePath { get; set; } = @"D:\A\sync_master.log";

        // Explicit folder mappings per server on laptop
        public Dictionary<string, string> ServerTargetDirectories { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "KSA", @"D:\A\KSA-A" },
            { "UAE", @"D:\A\UAE-A" },
            { "NOFA", @"D:\A\NOFA-A" }
        };

        // Sync & Retention Settings
        public int ScanIntervalSeconds { get; set; } = 30;

        // TRUE: Deletes from cloud once downloaded to laptop.
        // Keeps cloud storage buffer under 1.5 GB so it stays 100% FREE forever!
        public bool DeleteFromCloudAfterDownload { get; set; } = true;

        // Minimum free space in MB required on laptop drive before pausing downloads (Safeguard)
        public long MinFreeDiskSpaceMb { get; set; } = 1000;

        public string[] SupportedExtensions { get; set; } = new[] { ".jpg", ".jpeg", ".png", ".bmp", ".webp" };
    }
}

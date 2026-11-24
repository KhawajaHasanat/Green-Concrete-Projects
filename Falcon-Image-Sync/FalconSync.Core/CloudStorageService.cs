using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

namespace FalconSync.Core
{
    public class CloudStorageService : IDisposable
    {
        private readonly AmazonS3Client _s3Client;
        private readonly string _bucketName;

        public CloudStorageService(SyncConfig config)
        {
            _bucketName = config.BucketName;

            var credentials = new BasicAWSCredentials(config.AccessKeyId, config.SecretAccessKey);
            var s3Config = new AmazonS3Config
            {
                ServiceURL = config.ServiceUrl,
                ForcePathStyle = true, // Required for Cloudflare R2 and MinIO
                UseHttp = config.ServiceUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            };

            _s3Client = new AmazonS3Client(credentials, s3Config);
        }

        /// <summary>
        /// Uploads an image file to the cloud bucket with content-type and metadata.
        /// </summary>
        public async Task<bool> UploadImageAsync(string localFilePath, string remoteKey, CancellationToken ct = default)
        {
            try
            {
                var fileInfo = new FileInfo(localFilePath);
                var putRequest = new PutObjectRequest
                {
                    BucketName = _bucketName,
                    Key = remoteKey.Replace('\\', '/'),
                    FilePath = localFilePath,
                    ContentType = GetContentType(localFilePath),
                    DisablePayloadSigning = true,          // Required for Cloudflare R2 compatibility
                    DisableDefaultChecksumValidation = true // Required for Cloudflare R2 compatibility
                };

                putRequest.Metadata.Add("x-amz-meta-original-name", Path.GetFileName(localFilePath));
                putRequest.Metadata.Add("x-amz-meta-file-size", fileInfo.Length.ToString());
                putRequest.Metadata.Add("x-amz-meta-uploaded-at", DateTime.UtcNow.ToString("O"));

                var response = await _s3Client.PutObjectAsync(putRequest, ct);
                return response.HttpStatusCode == System.Net.HttpStatusCode.OK;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Cloud upload failed for '{remoteKey}': {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Lists all image objects matching a prefix (e.g. "falcon-images/NOFA/").
        /// </summary>
        public async Task<List<S3Object>> ListImagesAsync(string prefix = "falcon-images/", CancellationToken ct = default)
        {
            var results = new List<S3Object>();
            var request = new ListObjectsV2Request
            {
                BucketName = _bucketName,
                Prefix = prefix.Replace('\\', '/')
            };

            ListObjectsV2Response response;
            do
            {
                response = await _s3Client.ListObjectsV2Async(request, ct);
                if (response.S3Objects != null && response.S3Objects.Count > 0)
                {
                    results.AddRange(response.S3Objects);
                }
                request.ContinuationToken = response.NextContinuationToken;
            } while (response.IsTruncated == true);

            return results;
        }

        /// <summary>
        /// Downloads an image object from the cloud bucket to a local path.
        /// </summary>
        public async Task<bool> DownloadImageAsync(string remoteKey, string localDestinationPath, CancellationToken ct = default)
        {
            try
            {
                var dir = Path.GetDirectoryName(localDestinationPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var tempFile = localDestinationPath + ".tmp";
                var getRequest = new GetObjectRequest
                {
                    BucketName = _bucketName,
                    Key = remoteKey.Replace('\\', '/')
                };

                using (var response = await _s3Client.GetObjectAsync(getRequest, ct))
                using (var responseStream = response.ResponseStream)
                using (var fileStream = File.Create(tempFile))
                {
                    await responseStream.CopyToAsync(fileStream, ct);
                }

                if (File.Exists(localDestinationPath))
                {
                    File.Delete(localDestinationPath);
                }
                File.Move(tempFile, localDestinationPath);

                return true;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Cloud download failed for '{remoteKey}': {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Deletes an object from the cloud bucket (used when auto-purging downloaded images).
        /// </summary>
        public async Task<bool> DeleteImageAsync(string remoteKey, CancellationToken ct = default)
        {
            try
            {
                var request = new DeleteObjectRequest
                {
                    BucketName = _bucketName,
                    Key = remoteKey.Replace('\\', '/')
                };
                var response = await _s3Client.DeleteObjectAsync(request, ct);
                return response.HttpStatusCode == System.Net.HttpStatusCode.NoContent || response.HttpStatusCode == System.Net.HttpStatusCode.OK;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Cloud delete failed for '{remoteKey}': {ex.Message}", ex);
            }
        }

        private static string GetContentType(string filePath)
        {
            var ext = Path.GetExtension(filePath).ToLowerInvariant();
            return ext switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".bmp" => "image/bmp",
                ".webp" => "image/webp",
                ".tiff" => "image/tiff",
                _ => "application/octet-stream"
            };
        }

        public void Dispose()
        {
            _s3Client?.Dispose();
        }
    }
}

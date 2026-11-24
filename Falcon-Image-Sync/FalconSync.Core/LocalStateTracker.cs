using System;
using System.Collections.Generic;
using System.IO;

namespace FalconSync.Core
{
    /// <summary>
    /// Lightweight file manifest tracker.
    /// Stores the list of already-uploaded files in a simple text file
    /// so the server never re-uploads an existing image. Zero database needed!
    /// </summary>
    public class LocalStateTracker
    {
        private readonly string _stateFilePath;
        private readonly HashSet<string> _uploadedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _stateLock = new object();

        public LocalStateTracker(string baseDirectory, string serverCode)
        {
            _stateFilePath = Path.Combine(baseDirectory, $".sync_manifest_{serverCode.ToLower()}.txt");
            LoadState();
        }

        private void LoadState()
        {
            lock (_stateLock)
            {
                if (File.Exists(_stateFilePath))
                {
                    var lines = File.ReadAllLines(_stateFilePath);
                    foreach (var line in lines)
                    {
                        var trimmed = line.Trim();
                        if (!string.IsNullOrEmpty(trimmed) && !trimmed.StartsWith("#"))
                        {
                            _uploadedFiles.Add(trimmed);
                        }
                    }
                }
            }
        }

        public bool IsAlreadyUploaded(string relativeOrUniqueKey)
        {
            lock (_stateLock)
            {
                return _uploadedFiles.Contains(relativeOrUniqueKey);
            }
        }

        public void MarkAsUploaded(string relativeOrUniqueKey)
        {
            lock (_stateLock)
            {
                if (_uploadedFiles.Add(relativeOrUniqueKey))
                {
                    try
                    {
                        File.AppendAllText(_stateFilePath, relativeOrUniqueKey + Environment.NewLine);
                    }
                    catch { }
                }
            }
        }

        public int TotalUploadedCount
        {
            get
            {
                lock (_stateLock)
                {
                    return _uploadedFiles.Count;
                }
            }
        }
    }
}

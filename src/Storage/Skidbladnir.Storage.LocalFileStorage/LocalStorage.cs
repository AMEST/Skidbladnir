using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Skidbladnir.Storage.Abstractions;
using FileInfo = Skidbladnir.Storage.Abstractions.FileInfo;

namespace Skidbladnir.Storage.LocalFileStorage
{
    internal class LocalStorage<TStorageInfo> : IStorage<TStorageInfo> where TStorageInfo : LocalStorageInfo
    {
        private readonly TStorageInfo _storageInfo;
        private readonly string _rootPath;

        public LocalStorage(TStorageInfo storageInfo)
        {
            _storageInfo = storageInfo ?? throw new ArgumentNullException(nameof(storageInfo));
            if (string.IsNullOrWhiteSpace(storageInfo.StoragePath))
                throw new ArgumentException("Storage path is required", nameof(storageInfo));

            _rootPath = Path.GetFullPath(storageInfo.StoragePath);
            if (!Directory.Exists(_rootPath))
                Directory.CreateDirectory(_rootPath);
        }

        public Task<FileInfo[]> GetFilesAsync(string path, CancellationToken cancellationToken = default)
        {
            if (path == null)
                throw new ArgumentNullException(nameof(path), "Can't be null");
            cancellationToken.ThrowIfCancellationRequested();

            var fullPath = ResolvePath(path);
            if (!Directory.Exists(fullPath))
                return Task.FromResult(Array.Empty<FileInfo>());

            var fileNames = Directory.GetFiles(fullPath, "*", SearchOption.AllDirectories);
            var fileInfoList = new List<FileInfo>(fileNames.Length);
            foreach (var fileName in fileNames)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var localFileInfo = new System.IO.FileInfo(fileName);
                fileInfoList.Add(localFileInfo.ToFileInfo(_storageInfo));
            }

            return Task.FromResult(fileInfoList.ToArray());
        }

        public Task<FileInfo> GetFileAsync(string pathToFile, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(pathToFile))
                throw new ArgumentNullException(nameof(pathToFile), "Can't be null or empty");
            cancellationToken.ThrowIfCancellationRequested();

            var fullPath = ResolvePath(pathToFile);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("File not found", fullPath);

            var file = new System.IO.FileInfo(fullPath);
            var fileInfo = file.ToFileInfo(_storageInfo);
            return Task.FromResult(fileInfo);
        }

        public Task CopyAsync(string srcPath, string destPath, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(srcPath))
                throw new ArgumentNullException(nameof(srcPath), "Can't be null or empty");

            if (string.IsNullOrWhiteSpace(destPath))
                throw new ArgumentNullException(nameof(destPath), "Can't be null or empty");
            cancellationToken.ThrowIfCancellationRequested();

            var srcFullPath = ResolvePath(srcPath);
            var destFullPath = ResolvePath(destPath);
            if (!File.Exists(srcFullPath))
                throw new FileNotFoundException("File not found", srcFullPath);

            var destDirectory = Path.GetDirectoryName(destFullPath);
            if (!string.IsNullOrEmpty(destDirectory) && !Directory.Exists(destDirectory))
                Directory.CreateDirectory(destDirectory);

            File.Copy(srcFullPath, destFullPath, true);

            return Task.CompletedTask;
        }

        public Task MoveAsync(string srcPath, string destPath, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(srcPath))
                throw new ArgumentNullException(nameof(srcPath), "Can't be null or empty");

            if (string.IsNullOrWhiteSpace(destPath))
                throw new ArgumentNullException(nameof(destPath), "Can't be null or empty");
            cancellationToken.ThrowIfCancellationRequested();

            var srcFullPath = ResolvePath(srcPath);
            var destFullPath = ResolvePath(destPath);
            if (!File.Exists(srcFullPath))
                throw new FileNotFoundException("File not found", srcFullPath);

            var destDirectory = Path.GetDirectoryName(destFullPath);
            if (!string.IsNullOrEmpty(destDirectory) && !Directory.Exists(destDirectory))
                Directory.CreateDirectory(destDirectory);

            File.Move(srcFullPath, destFullPath, true);

            return Task.CompletedTask;
        }

        public Task DeleteAsync(string pathToFile, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(pathToFile))
                throw new ArgumentNullException(nameof(pathToFile), "Can't be null or empty");
            cancellationToken.ThrowIfCancellationRequested();

            var fullPath = ResolvePath(pathToFile);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("File not found", fullPath);

            File.Delete(fullPath);

            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(string path, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentNullException(nameof(path), "Can't be null or empty");
            cancellationToken.ThrowIfCancellationRequested();

            var fullPath = ResolvePath(path);

            return Task.FromResult(File.Exists(fullPath));
        }

        public async Task<FileInfo> UploadFileAsync(Stream stream, string pathToFile,
            CancellationToken cancellationToken = default)
        {
            if (stream == null)
                throw new ArgumentNullException(nameof(stream), "Can't be null");

            if (string.IsNullOrWhiteSpace(pathToFile))
                throw new ArgumentNullException(nameof(pathToFile), "Can't be null or empty");
            cancellationToken.ThrowIfCancellationRequested();

            var fullPath = ResolvePath(pathToFile);

            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            await using (var fileStream = new FileStream(fullPath, FileMode.Create, FileAccess.Write,
                             FileShare.None, 4096, useAsync: true))
            {
                await stream.CopyToAsync(fileStream, cancellationToken).ConfigureAwait(false);
            }

            var localFileInfo = new System.IO.FileInfo(fullPath);
            return localFileInfo.ToFileInfo(_storageInfo);
        }

        public Task<DownloadResult> DownloadFileAsync(string pathToFile,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(pathToFile))
                throw new ArgumentNullException(nameof(pathToFile), "Can't be null or empty");
            cancellationToken.ThrowIfCancellationRequested();

            var fullPath = ResolvePath(pathToFile);

            if (!File.Exists(fullPath))
                throw new FileNotFoundException("File not found", fullPath);

            var localFileInfo = new System.IO.FileInfo(fullPath);
            var fileInfo = localFileInfo.ToFileInfo(_storageInfo);
            return Task.FromResult(new DownloadResult(fileInfo,
                new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read)));
        }

        private string ResolvePath(string path)
        {
            var root = _rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (root.Length == 0)
                root = Path.DirectorySeparatorChar.ToString();

            var prefix = root == Path.DirectorySeparatorChar.ToString()
                ? root
                : root + Path.DirectorySeparatorChar;
            var resolved = Path.GetFullPath(Path.Combine(_rootPath, path.EscapePath() ?? string.Empty));
            var comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            if (!string.Equals(resolved, root, comparison) &&
                !resolved.StartsWith(prefix, comparison))
                throw new UnauthorizedAccessException($"Path `{path}` is outside the storage root");

            return resolved;
        }
    }
}

using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Skidbladnir.Storage.Abstractions
{
    /// <summary>
    /// File storage abstraction
    /// </summary>
    public interface IStorage
    {
        /// <summary>
        /// Get all files in path
        /// </summary>
        Task<FileInfo[]> GetFilesAsync(string path, CancellationToken cancellationToken = default);

        /// <summary>
        /// Get file info by path
        /// </summary>
        Task<FileInfo> GetFileAsync(string pathToFile, CancellationToken cancellationToken = default);

        /// <summary>
        /// Copy file
        /// </summary>
        Task CopyAsync(string srcPath, string destPath, CancellationToken cancellationToken = default);

        /// <summary>
        /// Move file
        /// </summary>
        Task MoveAsync(string srcPath, string destPath, CancellationToken cancellationToken = default);

        /// <summary>
        /// Delete file
        /// </summary>
        Task DeleteAsync(string pathToFile, CancellationToken cancellationToken = default);

        /// <summary>
        /// Check file exists
        /// </summary>
        Task<bool> ExistsAsync(string path, CancellationToken cancellationToken = default);

        /// <summary>
        /// Upload file
        /// </summary>
        Task<FileInfo> UploadFileAsync(
            Stream stream,
            string pathToFile,
            CancellationToken cancellationToken = default
        );

        /// <summary>
        /// Download file
        /// </summary>
        Task<DownloadResult> DownloadFileAsync(string pathToFile, CancellationToken cancellationToken = default);
    }

    public interface IStorage<TStorageInfo> : IStorage where TStorageInfo : IStorageInfo
    {
    }
}

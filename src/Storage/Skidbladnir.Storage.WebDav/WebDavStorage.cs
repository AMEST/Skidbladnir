using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Skidbladnir.Storage.Abstractions;
using WebDav;

namespace Skidbladnir.Storage.WebDav
{
    public class WebDavStorage<TStorageInfo> : IStorage<TStorageInfo> where TStorageInfo : WebDavStorageInfo
    {
        private readonly TStorageInfo _storageInfo;

        public WebDavStorage(TStorageInfo storageInfo)
        {
            _storageInfo = storageInfo;
            var clientParams = new WebDavClientParams
            {
                BaseAddress = new Uri(storageInfo.Configuration.Address),
                Credentials = new NetworkCredential(
                    storageInfo.Configuration.Username,
                    storageInfo.Configuration.Password
                )
            };

            Client = new WebDavClient(clientParams);
        }

        protected WebDavClient Client { get; }

        public async Task CopyAsync(string srcPath, string destPath, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await MakeDirStructure(destPath.GetPathWithoutFileName(), cancellationToken);
            await Client.Copy(srcPath, destPath, new CopyParameters { CancellationToken = cancellationToken });
        }

        public async Task DeleteAsync(string pathToFile, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await MakeDirStructure(pathToFile.GetPathWithoutFileName(), cancellationToken);
            await Client.Delete(pathToFile, new DeleteParameters { CancellationToken = cancellationToken });
        }

        public async Task<DownloadResult> DownloadFileAsync(string pathToFile,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fileInfo = await GetFileAsync(pathToFile, cancellationToken);
            var fileContent = await Client.GetRawFile(pathToFile,
                new GetFileParameters { CancellationToken = cancellationToken });
            return new DownloadResult(fileInfo, fileContent.Stream);
        }

        public async Task<bool> ExistsAsync(string path, CancellationToken cancellationToken = default)
        {
            return (await GetFileAsync(path, cancellationToken)) != null;
        }

        public async Task<Abstractions.FileInfo> GetFileAsync(string pathToFile,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directoryFiles = await Client.Propfind(pathToFile,
                new PropfindParameters { CancellationToken = cancellationToken });
            var fileInfo = directoryFiles.Resources.FirstOrDefault();
            return fileInfo?.ToFileInfo(pathToFile);
        }

        public async Task<Abstractions.FileInfo[]> GetFilesAsync(string path,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directoryFiles = await Client.Propfind(path,
                new PropfindParameters { CancellationToken = cancellationToken });
            return directoryFiles?.Resources?
                .Where(x => !x.IsCollection)
                .Select(x => x.ToFileInfo(Path.Combine(path, Path.GetFileName(x.Uri))))
                .ToArray();
        }

        public async Task MoveAsync(string srcPath, string destPath, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await MakeDirStructure(destPath.GetPathWithoutFileName(), cancellationToken);
            await Client.Move(srcPath, destPath, new MoveParameters { CancellationToken = cancellationToken });
        }

        public async Task<Abstractions.FileInfo> UploadFileAsync(Stream stream, string pathToFile,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await MakeDirStructure(pathToFile.GetPathWithoutFileName(), cancellationToken);
            await Client.PutFile(pathToFile, stream, new PutFileParameters { CancellationToken = cancellationToken });
            return await GetFileAsync(pathToFile, cancellationToken);
        }

        private async Task MakeDirStructure(string destDir, CancellationToken cancellationToken)
        {
            var allSubDirectories = destDir.Split('/');
            var subDirectory = string.Empty;
            foreach (var dir in allSubDirectories)
            {
                cancellationToken.ThrowIfCancellationRequested();
                subDirectory += string.IsNullOrEmpty(subDirectory)
                    ? dir
                    : $"/{dir}";
                await Client.Mkcol(subDirectory, new MkColParameters { CancellationToken = cancellationToken });
            }
        }
    }
}

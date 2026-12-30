using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.GridFS;
using Skidbladnir.Storage.Abstractions;
using FileInfo = Skidbladnir.Storage.Abstractions.FileInfo;

namespace Skidbladnir.Storage.GridFS
{
    internal class GridFsStorage<TStorageInfo> : IStorage<TStorageInfo> where TStorageInfo : GridFsStorageInfo
    {
        private readonly Lazy<IGridFSBucket> _gridFsBucket;

        public GridFsStorage(BucketFactory<TStorageInfo> bucketFactory)
        {
            _gridFsBucket = new Lazy<IGridFSBucket>(bucketFactory.Create);
        }

        public async Task<FileInfo[]> GetFilesAsync(string path, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filter =
                Builders<GridFSFileInfo>.Filter.Regex(f => f.Filename,
                    new BsonRegularExpression($"^{path.NormilizePath()}.*"));
            var cursor = await FindAsync(filter, cancellationToken).ConfigureAwait(false);
            var results = await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);

            return results.Select(Extensions.ToFileInfo).ToArray();
        }

        public async Task<FileInfo> GetFileAsync(string pathToFile, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filter = Builders<GridFSFileInfo>.Filter.Eq(f => f.Filename, pathToFile.NormilizePath());
            var results = await FindAsync(filter, cancellationToken).ConfigureAwait(false);
            var info = await results.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            return info?.ToFileInfo();
        }

        public async Task CopyAsync(string srcPath, string destPath, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filter = Builders<GridFSFileInfo>.Filter.Eq(f => f.Filename, srcPath.NormilizePath());
            var cursor = await FindAsync(filter, cancellationToken).ConfigureAwait(false);
            var results = await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);

            if (!results.Any())
                throw new FileNotFoundException("File not found", srcPath);

            if (await ExistsAsync(destPath.NormilizePath(), cancellationToken).ConfigureAwait(false))
                await DeleteAsync(destPath, cancellationToken).ConfigureAwait(false);

            using (var fileStream = _gridFsBucket.Value.OpenDownloadStream(results.First().Id,
                       cancellationToken: cancellationToken))
            {
                await _gridFsBucket.Value.UploadFromStreamAsync(destPath.NormilizePath(), fileStream,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task MoveAsync(string srcPath, string destPath, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filter = Builders<GridFSFileInfo>.Filter.Eq(f => f.Filename, srcPath.NormilizePath());
            var cursor = await FindAsync(filter, cancellationToken).ConfigureAwait(false);
            var results = await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);

            if (!results.Any())
                return;

            if (await ExistsAsync(destPath.NormilizePath(), cancellationToken).ConfigureAwait(false))
                await DeleteAsync(destPath, cancellationToken).ConfigureAwait(false);

            await _gridFsBucket.Value.RenameAsync(results.First().Id, destPath.NormilizePath(), cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task DeleteAsync(string pathToFile, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filter = Builders<GridFSFileInfo>.Filter.Eq(f => f.Filename, pathToFile.NormilizePath());
            var cursor = await FindAsync(filter, cancellationToken).ConfigureAwait(false);
            var results = await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);

            if (!results.Any())
                return;

            await _gridFsBucket.Value.DeleteAsync(results.First().Id, cancellationToken).ConfigureAwait(false);
        }

        public async Task<bool> ExistsAsync(string path, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filter = Builders<GridFSFileInfo>.Filter.Eq(x => x.Filename, path.NormilizePath());
            var results = await FindAsync(filter, cancellationToken).ConfigureAwait(false);
            return await results.AnyAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<FileInfo> UploadFileAsync(Stream stream, string pathToFile,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await ExistsAsync(pathToFile.NormilizePath(), cancellationToken).ConfigureAwait(false))
                await DeleteAsync(pathToFile, cancellationToken).ConfigureAwait(false);

            await _gridFsBucket.Value.UploadFromStreamAsync(pathToFile.NormilizePath(), stream,
                cancellationToken: cancellationToken).ConfigureAwait(false);

            return await GetFileAsync(pathToFile, cancellationToken).ConfigureAwait(false);
        }

        public async Task<DownloadResult> DownloadFileAsync(string pathToFile,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var info = await GetFileAsync(pathToFile, cancellationToken).ConfigureAwait(false);
            if (info == null)
                throw new FileNotFoundException("File not found", pathToFile.NormilizePath());

            var downloadStream = await _gridFsBucket.Value
                .OpenDownloadStreamByNameAsync(pathToFile.NormilizePath(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return new DownloadResult(info, downloadStream);
        }

        private Task<IAsyncCursor<GridFSFileInfo>> FindAsync(FilterDefinition<GridFSFileInfo> filter,
            CancellationToken cancellationToken)
        {
            return _gridFsBucket.Value.FindAsync(filter, cancellationToken: cancellationToken);
        }
    }
}

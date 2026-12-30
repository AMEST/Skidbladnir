using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Amazon.S3;
using Amazon.S3.Model;
using Skidbladnir.Storage.Abstractions;

namespace Skidbladnir.Storage.S3
{
    public class S3Storage<TStorageInfo> : IStorage<TStorageInfo> where TStorageInfo : S3StorageInfo
    {
        private readonly AmazonS3Client _client;
        private readonly TStorageInfo _storageInfo;

        public S3Storage(TStorageInfo storageInfo)
        {
            var config = new AmazonS3Config()
            {
                ServiceURL = storageInfo.ServiceUrl
            };
            _client = new AmazonS3Client(
                storageInfo.AccessKey, storageInfo.SecretKey,
                config
            );
            _storageInfo = storageInfo;
        }

        public async Task CopyAsync(string srcPath, string destPath, CancellationToken cancellationToken = default)
        {
            await EnsureBucketCreated(cancellationToken);
            var request = new CopyObjectRequest()
            {
                SourceBucket = _storageInfo.Bucket,
                DestinationBucket = _storageInfo.Bucket,
                SourceKey = srcPath.NormalizePath(),
                DestinationKey = destPath.NormalizePath()
            };
            await _client.CopyObjectAsync(request, cancellationToken);
        }

        public async Task DeleteAsync(string pathToFile, CancellationToken cancellationToken = default)
        {
            await EnsureBucketCreated(cancellationToken);
            var request = new DeleteObjectRequest()
            {
                BucketName = _storageInfo.Bucket,
                Key = pathToFile.NormalizePath()
            };
            await _client.DeleteObjectAsync(request, cancellationToken);
        }

        public async Task<DownloadResult> DownloadFileAsync(string pathToFile,
            CancellationToken cancellationToken = default)
        {
            await EnsureBucketCreated(cancellationToken);
            var request = new GetObjectRequest()
            {
                BucketName = _storageInfo.Bucket,
                Key = pathToFile.NormalizePath()
            };
            var result = await _client.GetObjectAsync(request, cancellationToken);
            var fileInfo = new Abstractions.FileInfo(pathToFile.NormalizePath(), result.ContentLength, result.LastModified.GetValueOrDefault());
            return new DownloadResult(fileInfo, result.ResponseStream);
        }

        public async Task<bool> ExistsAsync(string path, CancellationToken cancellationToken = default)
        {
            await EnsureBucketCreated(cancellationToken);
            var request = new GetObjectMetadataRequest()
            {
                BucketName = _storageInfo.Bucket,
                Key = path.NormalizePath()
            };
            try
            {
                await _client.GetObjectMetadataAsync(request, cancellationToken);
                return true;
            }
            catch (AmazonS3Exception)
            {
                return false;
            }
        }

        public async Task<Abstractions.FileInfo> GetFileAsync(string pathToFile,
            CancellationToken cancellationToken = default)
        {
            await EnsureBucketCreated(cancellationToken);
            var request = new GetObjectMetadataRequest()
            {
                BucketName = _storageInfo.Bucket,
                Key = pathToFile.NormalizePath()
            };
            var result = await _client.GetObjectMetadataAsync(request, cancellationToken);
            return new Abstractions.FileInfo(pathToFile.NormalizePath(), result.ContentLength, result.LastModified.GetValueOrDefault());
        }

        public async Task<Abstractions.FileInfo[]> GetFilesAsync(string path,
            CancellationToken cancellationToken = default)
        {
            await EnsureBucketCreated(cancellationToken);
            var request = new ListObjectsRequest()
            {
                BucketName = _storageInfo.Bucket,
                Prefix = path.NormalizePath()
            };
            var result = await _client.ListObjectsAsync(request, cancellationToken);
            return result.S3Objects
                ?.Select(o => new Abstractions.FileInfo(o.Key, o.Size.GetValueOrDefault(), o.LastModified.GetValueOrDefault()))
                .ToArray() ?? Array.Empty<Abstractions.FileInfo>();
        }

        public async Task MoveAsync(string srcPath, string destPath, CancellationToken cancellationToken = default)
        {
            await CopyAsync(srcPath, destPath, cancellationToken);
            await DeleteAsync(srcPath, cancellationToken);
        }

        public async Task<Abstractions.FileInfo> UploadFileAsync(Stream stream, string pathToFile,
            CancellationToken cancellationToken = default)
        {
            await EnsureBucketCreated(cancellationToken);
            var request = new PutObjectRequest()
            {
                BucketName = _storageInfo.Bucket,
                Key = pathToFile.NormalizePath(),
                InputStream = stream
            };
            await _client.PutObjectAsync(request, cancellationToken);
            return await GetFileAsync(pathToFile, cancellationToken);
        }

        private async Task EnsureBucketCreated(CancellationToken cancellationToken)
        {
            var bucketSearchRequest = new ListBucketsRequest();
            var buckets = await _client.ListBucketsAsync(bucketSearchRequest, cancellationToken);
            if (buckets.Buckets?.Any(x => x.BucketName == _storageInfo.Bucket) == true)
                return;

            var bucketCreateRequest = new PutBucketRequest()
            {
                BucketName = _storageInfo.Bucket
            };
            await _client.PutBucketAsync(bucketCreateRequest, cancellationToken);
        }
    }
}

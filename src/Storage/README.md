# [Skidbladnir Home](../../README.md)

## Storage

### Description

This direction of the Skidbladnir library set will contain implementations of the File Storage Subsystem (`IStorage`) for data access.

The file storage subsystem is necessary to abstract from the implementation of access and storage of files, which allows you to change the storage, use different storages for different types of files with minimal changes to the source code and the ability to simultaneously use several storages (for example, local for the cache, GridFs for images, webdav and s3 for archives that are rarely requested).

### IStorage abstraction methods

1. `Task<FileInfo[]> GetFilesAsync(string path, CancellationToken cancellationToken = default);` - get all files from path in storage
1. `Task<FileInfo> GetFileAsync(string pathToFile, CancellationToken cancellationToken = default);` - get info about file in storage
1. `Task CopyAsync(string srcPath, string destPath, CancellationToken cancellationToken = default);` - copy file in storage
1. `Task MoveAsync(string srcPath, string destPath, CancellationToken cancellationToken = default);` - move file in storage
1. `Task DeleteAsync(string pathToFile, CancellationToken cancellationToken = default);` - delete file from storage
1. `Task<bool> ExistsAsync(string path, CancellationToken cancellationToken = default);` - check if file exists in storage
1. `Task<FileInfo> UploadFileAsync(Stream stream, string pathToFile, CancellationToken cancellationToken = default);` - upload file to storage
1. `Task<DownloadResult> DownloadFileAsync(string pathToFile, CancellationToken cancellationToken = default);` - download file from storage

Paths are normalized before use, and local storage rejects paths that resolve outside the storage root.
See [Examples](../../docs/Examples.md), the [Migration guide](../../docs/Migration-v2-to-v3.md#storage)
and the [Storage samples](../../samples/Storage).

### Repository implementation

1. [GirdFS](Skidbladnir.Storage.GridFS/README.md) - Implementation of file storage abstraction based on GridFS (file storage in mongodb)
2. [LocalFs](Skidbladnir.Storage.LocalFileStorage/README.md) - Implementing a file storage abstraction on the file system of the host that the application is running on
3. [WebDav](Skidbladnir.Storage.WebDav/README.md) - Implementing a file storage abstraction based on WebDav protocol
4. [WebDav](Skidbladnir.Storage.S3/README.md) - Implementing a file storage abstraction based on S3 protocol

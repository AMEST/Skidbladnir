using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Skidbladnir.Storage.Abstractions;
using Skidbladnir.Storage.LocalFileStorage;
using Xunit;

namespace Skidbladnir.Storage.Tests
{
    public class LocalStorageTests
    {
        [Fact]
        public async Task UploadDownloadCopyMoveDeleteAndList()
        {
            using var temp = new TempDirectory();
            using var provider = new ServiceCollection()
                .AddLocalFsStorage(new LocalFsStorageConfiguration { Path = temp.Path })
                .BuildServiceProvider();
            var storage = provider.GetRequiredService<IStorage<LocalStorageInfo>>();

            var uploaded = await storage.UploadFileAsync(ToStream("hello"), "folder/file.txt");
            Assert.Equal("folder/file.txt", uploaded.FilePath);
            Assert.Equal("file.txt", uploaded.FileName);
            Assert.Equal(5, uploaded.Size);
            Assert.True(await storage.ExistsAsync("folder/file.txt"));

            var fileInfo = await storage.GetFileAsync("folder/file.txt");
            Assert.Equal(5, fileInfo.Size);

            using (var download = await storage.DownloadFileAsync("folder/file.txt"))
            using (var reader = new StreamReader(download.Content))
            {
                Assert.Equal("hello", await reader.ReadToEndAsync());
            }

            var files = await storage.GetFilesAsync("");
            Assert.Single(files);
            Assert.Equal("folder/file.txt", files[0].FilePath);

            var folderFiles = await storage.GetFilesAsync("folder");
            Assert.Single(folderFiles);

            await storage.CopyAsync("folder/file.txt", "copy/other.txt");
            Assert.True(await storage.ExistsAsync("copy/other.txt"));

            await storage.MoveAsync("copy/other.txt", "moved/final.txt");
            Assert.False(await storage.ExistsAsync("copy/other.txt"));
            Assert.True(await storage.ExistsAsync("moved/final.txt"));

            await storage.DeleteAsync("moved/final.txt");
            Assert.False(await storage.ExistsAsync("moved/final.txt"));
            await Assert.ThrowsAsync<FileNotFoundException>(() => storage.GetFileAsync("moved/final.txt"));
            await Assert.ThrowsAsync<FileNotFoundException>(() => storage.DeleteAsync("moved/final.txt"));
            await Assert.ThrowsAsync<FileNotFoundException>(() => storage.CopyAsync("missing", "dest"));
            await Assert.ThrowsAsync<FileNotFoundException>(() => storage.MoveAsync("missing", "dest"));
        }

        [Fact]
        public async Task UploadOverwritesFileAndReportsActualSize()
        {
            using var temp = new TempDirectory();
            using var provider = new ServiceCollection()
                .AddLocalFsStorage(new LocalFsStorageConfiguration { Path = temp.Path })
                .BuildServiceProvider();
            var storage = provider.GetRequiredService<IStorage<LocalStorageInfo>>();

            await storage.UploadFileAsync(ToStream("old"), "file.txt");
            var result = await storage.UploadFileAsync(ToStream("new content"), "file.txt");

            Assert.Equal(11, result.Size);
            using var download = await storage.DownloadFileAsync("file.txt");
            using var reader = new StreamReader(download.Content);
            Assert.Equal("new content", await reader.ReadToEndAsync());
        }

        [Fact]
        public async Task PathTraversalCannotEscapeStorageRoot()
        {
            using var temp = new TempDirectory();
            var storageRoot = Path.Combine(temp.Path, "root");
            using var provider = new ServiceCollection()
                .AddLocalFsStorage(new LocalFsStorageConfiguration { Path = storageRoot })
                .BuildServiceProvider();
            var storage = provider.GetRequiredService<IStorage<LocalStorageInfo>>();
            var outsideSecret = Path.Combine(temp.Path, "secret.txt");
            await File.WriteAllTextAsync(outsideSecret, "secret");

            await storage.UploadFileAsync(ToStream("inside"), "../inside.txt");

            Assert.False(File.Exists(Path.Combine(temp.Path, "inside.txt")));
            Assert.True(File.Exists(Path.Combine(storageRoot, "inside.txt")));
            Assert.False(await storage.ExistsAsync("../secret.txt"));
            await Assert.ThrowsAsync<FileNotFoundException>(() => storage.GetFileAsync("../secret.txt"));
            await storage.UploadFileAsync(ToStream("safe"), Path.Combine(temp.Path, "absolute.txt"));
            Assert.False(File.Exists(Path.Combine(temp.Path, "absolute.txt")));
        }

        [Fact]
        public async Task OperationsHonorCancelledToken()
        {
            using var temp = new TempDirectory();
            using var provider = new ServiceCollection()
                .AddLocalFsStorage(new LocalFsStorageConfiguration { Path = temp.Path })
                .BuildServiceProvider();
            var storage = provider.GetRequiredService<IStorage<LocalStorageInfo>>();
            await storage.UploadFileAsync(ToStream("data"), "file.txt");
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => storage.GetFilesAsync("", cts.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => storage.GetFileAsync("file.txt", cts.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => storage.ExistsAsync("file.txt", cts.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => storage.UploadFileAsync(ToStream("x"), "x.txt", cts.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => storage.DownloadFileAsync("file.txt", cts.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => storage.CopyAsync("file.txt", "copy.txt", cts.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => storage.MoveAsync("file.txt", "move.txt", cts.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => storage.DeleteAsync("file.txt", cts.Token));
        }

        [Fact]
        public async Task GetFilesAsyncReturnsEmptyWhenDirectoryMissing()
        {
            using var temp = new TempDirectory();
            using var provider = new ServiceCollection()
                .AddLocalFsStorage(new LocalFsStorageConfiguration { Path = temp.Path })
                .BuildServiceProvider();
            var storage = provider.GetRequiredService<IStorage<LocalStorageInfo>>();

            var files = await storage.GetFilesAsync("missing");

            Assert.Empty(files);
        }

        private static MemoryStream ToStream(string content) =>
            new(Encoding.UTF8.GetBytes(content));

        private sealed class TempDirectory : IDisposable
        {
            public TempDirectory()
            {
                Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                    $"skidbladnir-storage-tests-{Guid.NewGuid():N}");
                Directory.CreateDirectory(Path);
            }

            public string Path { get; }

            public void Dispose()
            {
                try
                {
                    if (Directory.Exists(Path))
                        Directory.Delete(Path, recursive: true);
                }
                catch
                {
                    // Best-effort cleanup for temp files.
                }
            }
        }
    }
}

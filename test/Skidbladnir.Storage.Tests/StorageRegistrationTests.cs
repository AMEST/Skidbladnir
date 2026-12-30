using System;
using Microsoft.Extensions.DependencyInjection;
using Skidbladnir.Storage.Abstractions;
using Skidbladnir.Storage.GridFS;
using Skidbladnir.Storage.LocalFileStorage;
using Skidbladnir.Storage.S3;
using Skidbladnir.Storage.WebDav;
using Xunit;

namespace Skidbladnir.Storage.Tests
{
    public class StorageRegistrationTests
    {
        [Fact]
        public void AddImplementationsRegistersStorages()
        {
            var services = new ServiceCollection();
            services.AddGridFsStorage(new GridFsStorageConfiguration { ConnectionString = "mongodb://localhost:27017/db" });
            services.AddS3Storage(new S3StorageConfiguration
            {
                ServiceUrl = "http://localhost:9000",
                AccessKey = "key",
                SecretKey = "secret",
                Bucket = "bucket"
            });
            services.AddWebDavStorage(new WebDavStorageConfiguration
            {
                Address = "http://localhost:8080/dav",
                Username = "user",
                Password = "password"
            });
            using var provider = services.BuildServiceProvider();

            Assert.IsAssignableFrom<IStorage<GridFsStorageInfo>>(provider.GetRequiredService<IStorage<GridFsStorageInfo>>());
            Assert.IsAssignableFrom<IStorage<S3StorageInfo>>(provider.GetRequiredService<IStorage<S3StorageInfo>>());
            Assert.IsAssignableFrom<IStorage<WebDavStorageInfo>>(provider.GetRequiredService<IStorage<WebDavStorageInfo>>());
        }
    }
}

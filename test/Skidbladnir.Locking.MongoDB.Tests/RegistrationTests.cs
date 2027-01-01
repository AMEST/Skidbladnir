using System;
using Microsoft.Extensions.DependencyInjection;
using Skidbladnir.Locking.Abstractions;
using Skidbladnir.Modules;
using Xunit;

namespace Skidbladnir.Locking.MongoDB.Tests
{
    public class RegistrationTests
    {
        [Fact]
        public void AddMongoDbLockRegistersServicesWithoutConnecting()
        {
            var services = new ServiceCollection();
            services.AddMongoDbLock("mongodb://localhost:1/locking");
            services.AddMongoDbLock("mongodb://localhost:1/locking");
            using var provider = services.BuildServiceProvider(validateScopes: true);

            Assert.Single(provider.GetServices<IDistributedLockService>());
            Assert.IsType<MongoDbDistributedLockService>(provider.GetRequiredService<IDistributedLockService>());
            Assert.IsType<DefaultLockService>(provider.GetRequiredService<ILockService>());
        }

        [Fact]
        public void ModuleRegistrationRegistersServices()
        {
            var services = new ServiceCollection();
            var configuration = new MongoDbLockModuleConfiguration
            {
                ConnectionString = "mongodb://localhost:1/locking"
            };
            services.AddSkidbladnirModules<MongoDbLockModule>(modules => modules.Add(configuration));
            using var provider = services.BuildServiceProvider();

            Assert.IsType<MongoDbDistributedLockService>(provider.GetRequiredService<IDistributedLockService>());
            Assert.IsType<DefaultLockService>(provider.GetRequiredService<ILockService>());
        }

        [Fact]
        public void AddMongoDbLockValidatesConfiguration()
        {
            var services = new ServiceCollection();

            Assert.Throws<ArgumentNullException>(() => services.AddMongoDbLock((MongoDbLockModuleConfiguration)null));
            Assert.Throws<ArgumentException>(() => services.AddMongoDbLock(" "));
            Assert.Throws<ArgumentException>(() =>
                services.AddMongoDbLock(new MongoDbLockModuleConfiguration()));
            Assert.Throws<ArgumentException>(() => services.AddMongoDbLock(
                new MongoDbLockModuleConfiguration
                {
                    ConnectionString = "mongodb://localhost:1/locking",
                    CollectionName = " "
                }));
            Assert.Throws<ArgumentOutOfRangeException>(() => services.AddMongoDbLock(
                new MongoDbLockModuleConfiguration
                {
                    ConnectionString = "mongodb://localhost:1/locking",
                    LockExpiry = TimeSpan.Zero
                }));
            Assert.Throws<ArgumentOutOfRangeException>(() => services.AddMongoDbLock(
                new MongoDbLockModuleConfiguration
                {
                    ConnectionString = "mongodb://localhost:1/locking",
                    RetryDelay = TimeSpan.Zero
                }));
        }
    }
}

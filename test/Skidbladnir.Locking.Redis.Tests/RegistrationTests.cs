using System;
using Microsoft.Extensions.DependencyInjection;
using Skidbladnir.Locking.Abstractions;
using Skidbladnir.Modules;
using Xunit;

namespace Skidbladnir.Locking.Redis.Tests
{
    public class RegistrationTests
    {
        [Fact]
        public void AddRedisLockRegistersServicesWithoutOpeningConnection()
        {
            var services = new ServiceCollection();
            services.AddRedisLock("localhost:1");
            services.AddRedisLock("localhost:1");
            using var provider = services.BuildServiceProvider(validateScopes: true);

            Assert.Single(provider.GetServices<IDistributedLockService>());
            Assert.IsType<RedisDistributedLockService>(provider.GetRequiredService<IDistributedLockService>());
            Assert.IsType<DefaultLockService>(provider.GetRequiredService<ILockService>());
        }

        [Fact]
        public void ModuleRegistrationRegistersServices()
        {
            var services = new ServiceCollection();
            var configuration = new RedisLockModuleConfiguration { ConnectionString = "localhost:1" };
            services.AddSkidbladnirModules<RedisLockModule>(modules => modules.Add(configuration));
            using var provider = services.BuildServiceProvider();

            Assert.IsType<RedisDistributedLockService>(provider.GetRequiredService<IDistributedLockService>());
            Assert.IsType<DefaultLockService>(provider.GetRequiredService<ILockService>());
        }

        [Fact]
        public void AddRedisLockValidatesConfiguration()
        {
            var services = new ServiceCollection();

            Assert.Throws<ArgumentNullException>(() => services.AddRedisLock((RedisLockModuleConfiguration)null));
            Assert.Throws<ArgumentException>(() => services.AddRedisLock(" "));
            Assert.Throws<ArgumentException>(() =>
                services.AddRedisLock(new RedisLockModuleConfiguration()));
            Assert.Throws<ArgumentOutOfRangeException>(() => services.AddRedisLock(
                new RedisLockModuleConfiguration
                {
                    ConnectionString = "localhost:1",
                    LockExpiry = TimeSpan.Zero
                }));
            Assert.Throws<ArgumentException>(() => services.AddRedisLock(
                new RedisLockModuleConfiguration
                {
                    ConnectionString = "localhost:1",
                    KeyFormat = "lock"
                }));
        }
    }
}

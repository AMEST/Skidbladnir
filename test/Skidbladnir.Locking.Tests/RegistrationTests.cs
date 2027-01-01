using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Skidbladnir.Locking.Abstractions;
using Xunit;

namespace Skidbladnir.Locking.Tests
{
    public class RegistrationTests
    {
        [Fact]
        public async Task AddInMemoryLockServiceRegistersDefaultAndInMemoryServices()
        {
            var services = new ServiceCollection();
            services.AddInMemoryLockService();
            services.AddInMemoryLockService();
            using var provider = services.BuildServiceProvider(validateScopes: true);

            Assert.Single(provider.GetServices<IInMemoryLockService>());
            Assert.Single(provider.GetServices<ILockService>());
            Assert.IsType<InMemoryLockService>(provider.GetRequiredService<IInMemoryLockService>());
            var defaultService = Assert.IsType<DefaultLockService>(provider.GetRequiredService<ILockService>());
            Assert.Same(defaultService, provider.GetRequiredService<DefaultLockService>());

            await using var @lock = await defaultService.AcquireLockAsync("key");
            Assert.False(@lock.IsReleased);
        }

        [Fact]
        public async Task AddDefaultLockServiceRegistersServiceWithoutImplementations()
        {
            var services = new ServiceCollection();
            services.AddDefaultLockService();
            using var provider = services.BuildServiceProvider(validateScopes: true);

            var lockService = Assert.IsType<DefaultLockService>(provider.GetRequiredService<ILockService>());
            await Assert.ThrowsAsync<InvalidOperationException>(() => lockService.AcquireLockAsync("key"));
        }

        [Fact]
        public void AddLockingRegistersInMemoryImplementation()
        {
            var services = new ServiceCollection();
            services.AddLocking();
            using var provider = services.BuildServiceProvider();

            Assert.IsType<InMemoryLockService>(provider.GetRequiredService<IInMemoryLockService>());
            Assert.IsType<DefaultLockService>(provider.GetRequiredService<ILockService>());
        }
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using Skidbladnir.Locking.Abstractions;
using Xunit;

namespace Skidbladnir.Locking.Tests
{
    public class LockingTests
    {
        [Fact]
        public async Task InMemoryLockIsExclusiveAndReleasesOnDispose()
        {
            await using var service = new InMemoryLockService();
            var first = await service.AcquireLockAsync("key");

            await Assert.ThrowsAsync<AcquireLockException>(
                () => service.AcquireLockAsync("key", TimeSpan.FromMilliseconds(50)));
            Assert.False(first.IsReleased);

            await first.DisposeAsync();
            Assert.True(first.IsReleased);

            await using var next = await service.AcquireLockAsync("key", TimeSpan.FromSeconds(1));
            Assert.False(next.IsReleased);
        }

        [Fact]
        public async Task WaiterAcquiresAfterRelease()
        {
            await using var service = new InMemoryLockService();
            var first = await service.AcquireLockAsync("key");
            var waiter = service.AcquireLockAsync("key", TimeSpan.FromSeconds(5));

            await Task.Delay(50, TestContext.Current.CancellationToken);
            Assert.False(waiter.IsCompleted);

            first.Release();
            await using var acquired = await waiter.WaitAsync(
                TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.False(acquired.IsReleased);
        }

        [Fact]
        public async Task DifferentKeysDoNotBlockEachOther()
        {
            await using var service = new InMemoryLockService();
            await using var first = await service.AcquireLockAsync("one");
            await using var second = await service.AcquireLockAsync("two", TimeSpan.FromMilliseconds(100));
            Assert.False(second.IsReleased);
        }

        [Fact]
        public async Task LockInfiniteTimeoutWaitsUntilRelease()
        {
            await using var service = new InMemoryLockService();
            var first = await service.AcquireLockAsync("key");
            var waiter = service.AcquireLockAsync("key", Timeout.InfiniteTimeSpan);

            await Task.Delay(50, TestContext.Current.CancellationToken);
            Assert.False(waiter.IsCompleted);

            await first.DisposeAsync();
            await using var acquired = await waiter.WaitAsync(
                TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.False(acquired.IsReleased);
        }

        [Fact]
        public async Task TryAcquireReturnsNullAfterTimeout()
        {
            await using var service = new InMemoryLockService();
            await using var first = await service.AcquireLockAsync("key");

            var result = await service.TryAcquireLockAsync("key", TimeSpan.FromMilliseconds(50));

            Assert.Null(result);
        }

        [Fact]
        public async Task AcquireLockHonorsCancellationToken()
        {
            await using var service = new InMemoryLockService();
            await using var first = await service.AcquireLockAsync("key");
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => service.AcquireLockAsync("key", Timeout.InfiniteTimeSpan, cancellation.Token));
        }

        [Fact]
        public async Task InMemoryLockUsesConfiguredDefaultTimeout()
        {
            await using var service = new InMemoryLockService(TimeSpan.FromMilliseconds(50));
            await using var first = await service.AcquireLockAsync("key");

            var started = DateTime.UtcNow;
            await Assert.ThrowsAsync<AcquireLockException>(() => service.AcquireLockAsync("key"));
            Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
        }

        [Fact]
        public async Task LockObjectReleasesOnce()
        {
            var lockObject = new LockObject();
            var notifications = 0;
            lockObject.ReleaseToken.Register(() => Interlocked.Increment(ref notifications));

            lockObject.Release();
            lockObject.Release();
            await lockObject.DisposeAsync();

            Assert.True(lockObject.IsReleased);
            Assert.Equal(1, notifications);
        }

        [Fact]
        public async Task DefaultLockServiceRequiresRegisteredImplementation()
        {
            var service = new DefaultLockService();

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.AcquireLockAsync("key"));
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.AcquireLockAsync("key", LockScope.Distributed));
        }

        [Fact]
        public async Task DefaultLockServiceForwardsToSelectedImplementation()
        {
            var inMemory = new StubInMemoryLockService();
            var distributed = new StubDistributedLockService();
            var service = new DefaultLockService(inMemory, distributed);
            var timeout = TimeSpan.FromSeconds(7);

            await using (await service.AcquireLockAsync("local", timeout: timeout))
            {
                Assert.Equal("local", inMemory.Key);
                Assert.Equal(timeout, inMemory.Timeout);
                Assert.Null(distributed.Key);
            }

            await using (await service.AcquireLockAsync("shared", LockScope.Distributed, timeout))
            {
                Assert.Equal("shared", distributed.Key);
                Assert.Equal(timeout, distributed.Timeout);
                Assert.Equal("local", inMemory.Key);
            }
        }

        [Fact]
        public async Task DefaultLockServiceRejectsUnknownScope()
        {
            var service = new DefaultLockService(new StubInMemoryLockService());

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => service.AcquireLockAsync("key", (LockScope)42));
        }

        [Fact]
        public async Task DefaultLockServiceForwardsTryAcquireAndCancellationToken()
        {
            var inMemory = new StubInMemoryLockService();
            var service = new DefaultLockService(inMemory);
            using var cts = new CancellationTokenSource();

            await using var @lock = await service.TryAcquireLockAsync("key", LockScope.InMemory,
                TimeSpan.FromSeconds(3), cts.Token);

            Assert.NotNull(@lock);
            Assert.Equal("key", inMemory.Key);
            Assert.Equal(TimeSpan.FromSeconds(3), inMemory.Timeout);
            Assert.Equal(cts.Token, inMemory.CancellationToken);
        }

        private sealed class StubInMemoryLockService : IInMemoryLockService
        {
            public string Key { get; private set; }

            public TimeSpan? Timeout { get; private set; }

            public CancellationToken CancellationToken { get; private set; }

            public Task<LockObject> AcquireLockAsync(string key, TimeSpan? timeout = null,
                CancellationToken cancellationToken = default)
            {
                Key = key;
                Timeout = timeout;
                CancellationToken = cancellationToken;
                return Task.FromResult(new LockObject());
            }

            public Task<LockObject> TryAcquireLockAsync(string key, TimeSpan? timeout = null,
                CancellationToken cancellationToken = default)
            {
                return AcquireLockAsync(key, timeout, cancellationToken);
            }
        }

        private sealed class StubDistributedLockService : IDistributedLockService
        {
            public string Key { get; private set; }

            public TimeSpan? Timeout { get; private set; }

            public Task<LockObject> AcquireLockAsync(string key, TimeSpan? timeout = null,
                CancellationToken cancellationToken = default)
            {
                Key = key;
                Timeout = timeout;
                return Task.FromResult(new LockObject());
            }

            public Task<LockObject> TryAcquireLockAsync(string key, TimeSpan? timeout = null,
                CancellationToken cancellationToken = default)
            {
                return AcquireLockAsync(key, timeout, cancellationToken);
            }
        }
    }
}

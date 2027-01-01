using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Skidbladnir.Utility.Common.Tests
{
    public class RetryTests
    {
        [Fact]
        public async Task DoRetriesUntilActionSucceeds()
        {
            var attempts = 0;

            var result = await Retry.Do(() =>
            {
                attempts++;
                if (attempts < 3)
                    throw new InvalidOperationException("temporary failure");
                return Task.FromResult(42);
            });

            Assert.Equal(42, result);
            Assert.Equal(3, attempts);
        }

        [Fact]
        public async Task DoCatchesAnyExceptionTypeUntilLastAttempt()
        {
            var attempts = 0;

            var exception = await Assert.ThrowsAsync<ArgumentException>(() => Retry.Do<int>(() =>
            {
                attempts++;
                return Task.FromException<int>(new ArgumentException("failure"));
            }, retryCount: 2));

            Assert.Equal("failure", exception.Message);
            Assert.Equal(3, attempts);
        }

        [Fact]
        public async Task DoVoidRetriesAndCompletes()
        {
            var attempts = 0;

            await Retry.Do(() =>
            {
                attempts++;
                if (attempts < 2)
                    throw new Exception("temporary");
                return Task.CompletedTask;
            }, retryCount: 2);

            Assert.Equal(2, attempts);
        }

        [Fact]
        public async Task DoRejectsNegativeRetryCount()
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => Retry.Do(() => Task.CompletedTask, retryCount: -1));
        }

        [Fact]
        public async Task DoHonorsCancellationToken()
        {
            using var cts = new CancellationTokenSource();
            var attempts = 0;

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Retry.Do(() =>
            {
                attempts++;
                cts.Cancel();
                throw new Exception("temporary");
            }, retryCount: 5, cancellationToken: cts.Token));

            Assert.Equal(1, attempts);
        }

        [Fact]
        public async Task DoHonorsCancellationTokenDuringDelay()
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
            var attempts = 0;

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Retry.Do(() =>
            {
                attempts++;
                throw new Exception("temporary");
            }, retryCount: 5, delay: TimeSpan.FromSeconds(10), cancellationToken: cts.Token));

            Assert.Equal(1, attempts);
        }
    }
}

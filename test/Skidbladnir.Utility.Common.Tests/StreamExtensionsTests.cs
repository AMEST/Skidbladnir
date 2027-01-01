using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Skidbladnir.Utility.Common.Tests
{
    public class StreamExtensionsTests
    {
        [Fact]
        public void ReadAllBytesReturnsOnlyWrittenBytesFromMemoryStreamWithExtraCapacity()
        {
            using var stream = new MemoryStream(256);
            var data = Encoding.UTF8.GetBytes("hello");
            stream.Write(data, 0, data.Length);
            stream.Position = 0;

            var result = stream.ReadAllBytes();

            Assert.Equal(data, result);
        }

        [Fact]
        public async Task ReadAllBytesAsyncReturnsOnlyWrittenBytesFromMemoryStreamWithExtraCapacity()
        {
            using var stream = new MemoryStream(256);
            var data = Encoding.UTF8.GetBytes("hello async");
            stream.Write(data, 0, data.Length);
            stream.Position = 0;

            var result = await stream.ReadAllBytesAsync();

            Assert.Equal(data, result);
        }

        [Fact]
        public async Task ReadAllBytesAsyncReadsNonMemoryStream()
        {
            using var inner = new MemoryStream(Encoding.UTF8.GetBytes("buffered"));
            using var stream = new BufferedStream(inner);

            var result = await stream.ReadAllBytesAsync();

            Assert.Equal("buffered", Encoding.UTF8.GetString(result));
        }

        [Fact]
        public async Task ReadAllBytesAsyncHonorsCancellationToken()
        {
            using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => stream.ReadAllBytesAsync(cts.Token));
        }

        [Fact]
        public void ReadAllBytesThrowsForNullAndNonReadableStream()
        {
            Assert.Throws<ArgumentNullException>(() => ((Stream)null).ReadAllBytes());
            using var unreadable = new UnreadableStream();
            Assert.Throws<ArgumentException>(() => unreadable.ReadAllBytes());
        }

        private sealed class UnreadableStream : Stream
        {
            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => 0;
            public override long Position { get => 0; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}

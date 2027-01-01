using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Skidbladnir.Utility.Common
{
    /// <summary>
    ///     Extensions methods for Streams
    /// </summary>
    public static class StreamExtentions
    {
        /// <summary>
        ///     Read all bytes from stream to memory
        /// </summary>
        /// <param name="input">Stream</param>
        public static byte[] ReadAllBytes(this Stream input)
        {
            ArgumentNullException.ThrowIfNull(input);
            if (!input.CanRead)
                throw new ArgumentException("Stream is not readable", nameof(input));

            if (input is MemoryStream memoryStream)
            {
                if (memoryStream.TryGetBuffer(out var buffer))
                    return buffer.AsSpan().ToArray();

                return memoryStream.ToArray();
            }

            using var result = new MemoryStream(TryGetStreamLength(input));
            input.CopyTo(result);
            return result.ToArray();
        }

        /// <summary>
        ///     Read all bytes from stream to memory
        /// </summary>
        /// <param name="input">Stream</param>
        /// <param name="cancellationToken">Cancellation token</param>
        public static async Task<byte[]> ReadAllBytesAsync(this Stream input,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(input);
            if (!input.CanRead)
                throw new ArgumentException("Stream is not readable", nameof(input));
            cancellationToken.ThrowIfCancellationRequested();

            if (input is MemoryStream memoryStream)
            {
                if (memoryStream.TryGetBuffer(out var buffer))
                    return buffer.AsSpan().ToArray();

                return memoryStream.ToArray();
            }

            using var result = new MemoryStream(TryGetStreamLength(input));
            await input.CopyToAsync(result, cancellationToken).ConfigureAwait(false);
            return result.ToArray();
        }

        private static int TryGetStreamLength(Stream input)
        {
            try
            {
                var length = input.Length;
                return length > int.MaxValue ? int.MaxValue : (int)length;
            }
            catch (NotSupportedException)
            {
                return 0;
            }
        }
    }
}

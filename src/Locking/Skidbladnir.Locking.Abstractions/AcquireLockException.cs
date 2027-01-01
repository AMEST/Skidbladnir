using System;

namespace Skidbladnir.Locking.Abstractions
{
    /// <summary>
    ///     Thrown when a lock could not be acquired within the specified timeout.
    /// </summary>
    public class AcquireLockException : Exception
    {
        /// <summary>
        ///     Creates a new exception.
        /// </summary>
        public AcquireLockException(string message) : base(message)
        {
        }

        /// <summary>
        ///     Creates a new exception with an inner exception.
        /// </summary>
        public AcquireLockException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }
}

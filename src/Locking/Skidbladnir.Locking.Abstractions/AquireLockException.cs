using System;

namespace Skidbladnir.Locking.Abstractions
{
    /// <summary>
    ///     Thrown when a lock could not be acquired within the specified timeout.
    /// </summary>
    public class AquireLockException : Exception
    {
        /// <summary>
        ///     Creates a new exception.
        /// </summary>
        public AquireLockException(string message) : base(message)
        {
        }

        /// <summary>
        ///     Creates a new exception with an inner exception.
        /// </summary>
        public AquireLockException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }
}

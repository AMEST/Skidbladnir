namespace Skidbladnir.Locking.Abstractions
{
    /// <summary>
    ///     Scope of the lock.
    /// </summary>
    public enum LockScope
    {
        /// <summary>
        ///     Lock within the current process.
        /// </summary>
        InMemory = 0,

        /// <summary>
        ///     Lock shared between processes using a distributed store.
        /// </summary>
        Distributed = 1
    }
}

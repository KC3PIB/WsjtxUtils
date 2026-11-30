using System;

namespace WsjtxUtils.WsjtxUdpServer
{
    /// <summary>
    /// Configures socket buffering and ordered UDP message dispatch.
    /// </summary>
    public sealed class WsjtxUdpReceiveOptions
    {
        /// <summary>The default requested OS receive buffer in bytes.</summary>
        public const int DefaultSocketReceiveBufferSize = 1024 * 1024;

        /// <summary>The default number of queued messages shared across clients.</summary>
        public const int DefaultDispatchQueueCapacity = 2048;

        /// <summary>The default maximum number of concurrently running handlers.</summary>
        public const int DefaultMaxConcurrentHandlers = 4;

        /// <summary>
        /// Creates receive settings for a UDP server.
        /// </summary>
        /// <param name="socketReceiveBufferSize">The minimum requested OS receive buffer in bytes. Zero preserves the system default.</param>
        /// <param name="dispatchQueueCapacity">
        /// The maximum number of queued messages across all clients.
        /// When full, the receive loop waits for space.
        /// </param>
        /// <param name="maxConcurrentHandlers">
        /// The maximum number of active handlers. One preserves global receive order.
        /// Higher values preserve order within each sender endpoint and client ID.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException">The socket buffer is negative, or the queue capacity or handler limit is below one.</exception>
        public WsjtxUdpReceiveOptions(int socketReceiveBufferSize = DefaultSocketReceiveBufferSize,
            int dispatchQueueCapacity = DefaultDispatchQueueCapacity, int maxConcurrentHandlers = DefaultMaxConcurrentHandlers)
        {
            if (socketReceiveBufferSize < 0)
                throw new ArgumentOutOfRangeException(nameof(socketReceiveBufferSize));

            if (dispatchQueueCapacity < 1)
                throw new ArgumentOutOfRangeException(nameof(dispatchQueueCapacity));

            if (maxConcurrentHandlers < 1)
                throw new ArgumentOutOfRangeException(nameof(maxConcurrentHandlers));

            MaxConcurrentHandlers = maxConcurrentHandlers;
            SocketReceiveBufferSize = socketReceiveBufferSize;
            DispatchQueueCapacity = dispatchQueueCapacity;
        }

        /// <summary>
        /// The requested OS receive buffer size in bytes, or zero for the system default.
        /// </summary>
        public int SocketReceiveBufferSize { get; }

        /// <summary>
        /// The shared dispatch queue capacity across all clients.
        /// </summary>
        public int DispatchQueueCapacity { get; }

        /// <summary>
        /// The maximum number of handlers the queue can run concurrently.
        /// </summary>
        public int MaxConcurrentHandlers { get; }
    }
}

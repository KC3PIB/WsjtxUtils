using System;
using System.Buffers;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WsjtxUtils.WsjtxMessages;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxUdpServer
{
    /// <summary>
    /// Receives UDP messages from WSJT-X clients and dispatches them through a bounded queue.
    /// </summary>
    /// <remarks>
    /// Messages from the same sender endpoint and client ID are handled in receive order.
    /// Handlers for different clients may run concurrently.
    /// </remarks>
    public class WsjtxUdpServer : IDisposable
    {
        /// <summary>
        /// The default datagram buffer size in bytes.
        /// </summary>
        public const int DefaultMtu = 1500;

        /// <summary>
        /// Size of the datagram buffers in bytes
        /// </summary>
        private readonly int _datagramBufferSize;
        private readonly int _socketReceiveBufferSize;
        private readonly int _dispatchQueueCapacity;
        private readonly int _maxConcurrentHandlers;

        /// <summary>
        /// The socket used for communications
        /// </summary>
        private Socket _socket;
        private readonly object _lifecycleLock = new();
        private Task? _stopTask;
        private volatile bool _isRunning;
        private volatile bool _isDisposed;
#if NETFRAMEWORK
        private readonly IPAddress _bindAddress;
        private bool _socketClosedForStop;
#endif

        /// <summary>
        /// The target handler for WSJT-X messages
        /// </summary>
        private readonly IWsjtxUdpMessageHandler _messageHandler;

        /// <summary>
        /// The target logger for messages
        /// </summary>
        private readonly ILogger<WsjtxUdpServer> _logger;

        /// <summary>
        /// Source for cancellation tokens
        /// </summary>
        private CancellationTokenSource? _cancellationTokenSource;

        /// <summary>
        /// The datagram handling task
        /// </summary>
        private Task? _handleDatagramsTask;

        // Set before Start and read after StopAsync.
        internal UdpReceiveDiagnostics? ReceiveDiagnostics { get; set; }

        /// <summary>
        /// Get whether this object has been disposed.
        /// </summary>
        public bool IsDisposed => _isDisposed;

        /// <summary>
        /// Is the specified address multicast
        /// </summary>
        public bool IsMulticast { get; private set; }

        /// <summary>
        /// The effective socket receive buffer in bytes after the operating system applies its limits.
        /// </summary>
        public int SocketReceiveBufferSize { get; private set; }

        /// <summary>
        /// Is the server currently running
        /// </summary>
        public bool IsRunning => _isRunning;

        /// <summary>
        /// The endpoint the server is bound to
        /// </summary>
        public IPEndPoint LocalEndpoint { get; private set; }

        /// <summary>
        /// Optionally selects the status layout by source endpoint. Return true for JTDX or false for WSJT-X.
        /// Configure before starting the server. When unset, ambiguous status extensions are left undecoded.
        /// </summary>
        public Func<EndPoint, bool>? IsJtdxPeer { get; set; }

        /// <summary>Creates a new WSJT-X UDP server.</summary>
        /// <param name="wsjtxUdpMessageHandler">The handler invoked for each decoded message.</param>
        /// <param name="address">The local address to bind (use a multicast address to auto-subscribe).</param>
        /// <param name="port">UDP port to listen on. Defaults to 2237.</param>
        /// <param name="datagramBufferSize">Maximum accepted UDP datagram size in bytes.</param>
        /// <param name="logger">Optional logger; if null, a no-op logger is used.</param>
        public WsjtxUdpServer(IWsjtxUdpMessageHandler wsjtxUdpMessageHandler, IPAddress address, int port = 2237,
            int datagramBufferSize = DefaultMtu, ILogger<WsjtxUdpServer>? logger = null)
            : this(new WsjtxUdpReceiveOptions(), wsjtxUdpMessageHandler, address, port, datagramBufferSize, logger)
        {
        }

        /// <summary>Creates a UDP server with explicit receive options.</summary>
        /// <param name="receiveOptions">The receive settings for the lifetime of the server.</param>
        /// <param name="wsjtxUdpMessageHandler">The handler invoked for decoded messages.</param>
        /// <param name="address">The local address or multicast group.</param>
        /// <param name="port">The local UDP port.</param>
        /// <param name="datagramBufferSize">Maximum accepted UDP datagram size in bytes.</param>
        /// <param name="logger">The optional logger.</param>
        public WsjtxUdpServer(WsjtxUdpReceiveOptions receiveOptions, IWsjtxUdpMessageHandler wsjtxUdpMessageHandler,
            IPAddress address, int port = 2237, int datagramBufferSize = DefaultMtu,
            ILogger<WsjtxUdpServer>? logger = null)
        {
            if (receiveOptions is null)
                throw new ArgumentNullException(nameof(receiveOptions));
            if (wsjtxUdpMessageHandler is null)
                throw new ArgumentNullException(nameof(wsjtxUdpMessageHandler));
            if (address is null)
                throw new ArgumentNullException(nameof(address));
            if (datagramBufferSize < 1)
                throw new ArgumentOutOfRangeException(nameof(datagramBufferSize));

            _socketReceiveBufferSize = receiveOptions.SocketReceiveBufferSize;
            _dispatchQueueCapacity = receiveOptions.DispatchQueueCapacity;
            _maxConcurrentHandlers = receiveOptions.MaxConcurrentHandlers;
            _messageHandler = wsjtxUdpMessageHandler;

            _datagramBufferSize = datagramBufferSize;

            _logger = logger ?? NullLogger<WsjtxUdpServer>.Instance;

            IsMulticast = IsAddressMulticast(address);
            var isIPv4 = address.AddressFamily == AddressFamily.InterNetwork;
            var bindAddress = IsMulticast ? (isIPv4 ? IPAddress.Any : IPAddress.IPv6Any) : address;
            LocalEndpoint = new IPEndPoint(bindAddress, port);

            _socket = CreateBoundSocket(address);
#if NETFRAMEWORK
            _bindAddress = address;
#endif
        }

        /// <summary>
        /// Starts receiving and dispatching UDP datagrams.
        /// </summary>
        /// <param name="cancellationTokenSource">An optional cancellation source. The server disposes the source it holds when disposed.</param>
        public void Start(CancellationTokenSource? cancellationTokenSource = null)
        {
            _logger.LogInformation("Starting WSJT-X UDP server on {Endpoint} (multicast={IsMulticast})", LocalEndpoint,
                IsMulticast);

            lock (_lifecycleLock)
            {
                if (IsDisposed)
                    throw new ObjectDisposedException(nameof(WsjtxUdpServer));
                if (IsRunning)
                    throw new InvalidOperationException("The server is already running or stopping.");

                var suppliedToken = cancellationTokenSource?.Token;
#if NETFRAMEWORK
                if (_socketClosedForStop)
                {
                    _socket = CreateBoundSocket(_bindAddress);
                    _socketClosedForStop = false;
                }
#endif
                if (!ReferenceEquals(_cancellationTokenSource, cancellationTokenSource))
                    _cancellationTokenSource?.Dispose();

                _cancellationTokenSource = cancellationTokenSource ?? new CancellationTokenSource();
                _stopTask = null;
                _isRunning = true;
                var socket = _socket;
                var token = suppliedToken ?? _cancellationTokenSource.Token;
                _handleDatagramsTask = Task.Run(() => RunReceiveAsync(socket, token));
            }
        }

        /// <summary>
        /// Requests shutdown and waits for up to one second. Use <see cref="StopAsync"/> to await completion.
        /// </summary>
        public void Stop()
        {
            Task shutdown;
            lock (_lifecycleLock)
            {
                if (!IsRunning)
                    throw new InvalidOperationException("The server is not running.");

                shutdown = StopAsync();
            }

            shutdown.Wait(TimeSpan.FromSeconds(1));
        }

        /// <summary>
        /// Stops receiving datagrams and waits for accepted messages and their handlers to finish.
        /// Concurrent callers share the same shutdown. Restart after shutdown completes.
        /// </summary>
        /// <remarks>
        /// Queued messages are passed to handlers with cancellation already requested. Handlers should return promptly.
        /// Await shutdown outside message handlers so shutdown can wait for them. On .NET Framework 4.8, shutdown closes
        /// the socket to interrupt an idle receive. <see cref="Start"/> binds a new socket when restarting.
        /// </remarks>
        /// <returns>A task that completes after the receive loop and dispatched handlers finish.</returns>
        public Task StopAsync()
        {
            lock (_lifecycleLock)
            {
                if (_stopTask is not null)
                    return _stopTask;
                if (!IsRunning)
                    return Task.CompletedTask;

                // Run cancellation outside the lifecycle lock. Token callbacks can call back into the server.
                var source = _cancellationTokenSource!;
                var receiveTask = _handleDatagramsTask!;
                return _stopTask = Task.Run(() => StopCoreAsync(source, receiveTask));
            }
        }

        private async Task StopCoreAsync(CancellationTokenSource source, Task receiveTask)
        {
            try
            {
                source.Cancel();
            }
            finally
            {
#if NETFRAMEWORK
                lock (_lifecycleLock)
                {
                    _socketClosedForStop = true;
                    _socket.Dispose();
                }
#endif
                try
                {
                    await receiveTask.ConfigureAwait(false);
                }
                finally
                {
                    lock (_lifecycleLock)
                    {
                        _isRunning = false;
                        _handleDatagramsTask = null;
                        if (IsDisposed)
                            source.Dispose();
                    }
                }
            }
        }

        /// <summary>
        /// Send a WSJT-X message to the specified endpoint
        /// </summary>
        /// <typeparam name="T">The type of message accepted by a WSJT-X client.</typeparam>
        /// <param name="remoteEndpoint">The destination UDP endpoint.</param>
        /// <param name="message">The message to serialize and send to the client.</param>
        /// <returns>The number of bytes sent</returns>
        public int SendMessageTo<T>(EndPoint remoteEndpoint, T message) where T : WsjtxMessage, IWsjtxDirectionIn
        {
            if (string.IsNullOrEmpty(message.Id))
                throw new ArgumentException($"The client id can not be null or empty when sending {typeof(T).Name}.",
                    nameof(message));

            var datagramBuffer = ArrayPool<byte>.Shared.Rent(_datagramBufferSize);
            try
            {
                var bytesWritten = message.WriteMessageTo(datagramBuffer);
                return _socket.SendTo(datagramBuffer, bytesWritten, SocketFlags.None, remoteEndpoint);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(datagramBuffer);
            }
        }

        /// <summary>
        /// Send a WSJT-X message to the specified endpoint
        /// </summary>
        /// <typeparam name="T">The type of message accepted by a WSJT-X client.</typeparam>
        /// <param name="remoteEndpoint">The destination UDP endpoint.</param>
        /// <param name="message">The message to serialize and send to the client.</param>
        /// <param name="cancellationToken">A token that cancels the send. On .NET Framework 4.8 it is checked before submitting the send.</param>
        /// <returns>The number of bytes sent.</returns>
        public async ValueTask<int> SendMessageToAsync<T>(EndPoint remoteEndpoint, T message,
            CancellationToken cancellationToken = default) where T : WsjtxMessage, IWsjtxDirectionIn
        {
            if (string.IsNullOrEmpty(message.Id))
                throw new ArgumentException($"The client id can not be null or empty when sending {typeof(T).Name}.",
                    nameof(message));

            cancellationToken.ThrowIfCancellationRequested();

            var datagramBuffer = ArrayPool<byte>.Shared.Rent(_datagramBufferSize);
            try
            {
                var bytesWritten = message.WriteMessageTo(datagramBuffer);
#if NETFRAMEWORK
                cancellationToken.ThrowIfCancellationRequested();
                return await _socket.SendToAsync(new ArraySegment<byte>(datagramBuffer, 0, bytesWritten),
                    SocketFlags.None, remoteEndpoint).ConfigureAwait(false);
#else
                return await _socket.SendToAsync(datagramBuffer.AsMemory(0, bytesWritten),
                    SocketFlags.None, remoteEndpoint, cancellationToken).ConfigureAwait(false);
#endif
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(datagramBuffer);
            }
        }

        /// <summary>
        /// Releases the socket and requests cancellation. Await <see cref="StopAsync"/> before disposing
        /// when dispatched handlers must finish before the socket closes.
        /// </summary>
        public void Dispose()
        {
            lock (_lifecycleLock)
            {
                if (IsDisposed)
                    return;

                _isDisposed = true;
                if (IsRunning)
                    _ = StopAsync();
                else
                    _cancellationTokenSource?.Dispose();

                _socket.Dispose();
            }
        }

        #region Private Methods

        private Socket CreateBoundSocket(IPAddress address)
        {
            var isIPv4 = address.AddressFamily == AddressFamily.InterNetwork;
            // Group membership uses the group's native address family.
            var useNativeAddressFamily = IsMulticast;
#if NET6_0
            // The .NET 6 socket runtime on macOS rejects ReceiveFromAsync on dual-mode sockets.
            useNativeAddressFamily |= OperatingSystem.IsMacOS();
#endif
            var socket = useNativeAddressFamily
                ? new Socket(address.AddressFamily, SocketType.Dgram, ProtocolType.Udp)
                : new Socket(SocketType.Dgram, ProtocolType.Udp);
            try
            {
                socket.ExclusiveAddressUse = false;
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                if (_socketReceiveBufferSize > 0 && _socketReceiveBufferSize > socket.ReceiveBufferSize)
                    RequestReceiveBuffer(socket);

                socket.Bind(LocalEndpoint);

                if (IsMulticast && isIPv4)
                    socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(address));
                else if (IsMulticast)
                    socket.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.AddMembership,
                        new IPv6MulticastOption(address, address.ScopeId));
                SocketReceiveBufferSize = socket.ReceiveBufferSize;
                return socket;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        private void RequestReceiveBuffer(Socket socket)
        {
            try
            {
                socket.ReceiveBufferSize = _socketReceiveBufferSize;
            }
            catch (SocketException exception) when (exception.SocketErrorCode is SocketError.NoBufferSpaceAvailable
                                                         or SocketError.InvalidArgument or SocketError.ProtocolOption
                                                         or SocketError.OperationNotSupported or SocketError.AccessDenied)
            {
                _logger.LogWarning(exception,
                    "The OS rejected the requested UDP receive buffer of {RequestedBytes} bytes; using {EffectiveBytes} bytes.",
                    _socketReceiveBufferSize, socket.ReceiveBufferSize);
            }
        }

        private async Task RunReceiveAsync(Socket socket, CancellationToken cancellationToken)
        {
            var diagnostics = ReceiveDiagnostics;
            using var queue = new OrderedUdpDispatchQueue(_dispatchQueueCapacity, _maxConcurrentHandlers, diagnostics);
            Func<WsjtxMessage, EndPoint, Task> dispatch = (message, endpoint) =>
                DispatchQueuedMessageAsync(message, endpoint, diagnostics, cancellationToken);
            var workers = new Task[_maxConcurrentHandlers];
            for (var index = 0; index < workers.Length; index++)
                workers[index] = queue.DrainAsync(dispatch);

            try
            {
                await HandleDatagramLoopAsync(socket, diagnostics, queue, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                queue.Complete();
                await Task.WhenAll(workers).ConfigureAwait(false);
            }
        }

        private async Task HandleDatagramLoopAsync(Socket socket, UdpReceiveDiagnostics? diagnostics,
            OrderedUdpDispatchQueue queue, CancellationToken cancellationToken)
        {
            // A sentinel byte distinguishes a packet at the limit from an oversized packet on sockets that truncate.
            var receiveLimit = Math.Min(_datagramBufferSize, ushort.MaxValue);
            var datagramBuffer = new byte[receiveLimit + 1];
            var reportedQueueSaturation = false;
            if (diagnostics is not null)
                diagnostics.SocketReceiveBufferBytes = SocketReceiveBufferSize;

            while (!IsDisposed && !cancellationToken.IsCancellationRequested)
            {
                var processingDatagram = false;
                try
                {
#if NETFRAMEWORK
                    var result = await socket.ReceiveFromAsync(new ArraySegment<byte>(datagramBuffer),
                        SocketFlags.None, LocalEndpoint).ConfigureAwait(false);
#else
                    var result = await socket.ReceiveFromAsync(datagramBuffer, SocketFlags.None, LocalEndpoint,
                        cancellationToken).ConfigureAwait(false);
#endif

                    if (IsDisposed || cancellationToken.IsCancellationRequested)
                        break;

                    processingDatagram = true;
                    if (diagnostics is not null)
                        diagnostics.Received++;
                    if (result.ReceivedBytes <= 0)
                    {
                        if (diagnostics is not null)
                            diagnostics.Rejected++;
                        _logger.LogWarning("No data was read from socket for endpoint {RemoteEndpoint}, skipping.",
                            result.RemoteEndPoint);
                        continue;
                    }

                    if (result.ReceivedBytes > receiveLimit)
                    {
                        if (diagnostics is not null)
                        {
                            diagnostics.Rejected++;
                            diagnostics.OversizedDatagrams++;
                        }

                        _logger.LogWarning("UDP datagram from {RemoteEndpoint} exceeds the {ReceiveLimit}-byte receive limit.",
                            result.RemoteEndPoint, receiveLimit);
                        continue;
                    }

                    var receivedAt = diagnostics?.DatagramDecoded is null ? 0 : Stopwatch.GetTimestamp();
                    var frame = datagramBuffer.AsMemory(0, result.ReceivedBytes);
                    var peerSelector = IsJtdxPeer;
                    var message = peerSelector is null
                        ? frame.DeserializeWsjtxMessage()
                        : frame.DeserializeWsjtxMessage(peerSelector(result.RemoteEndPoint));
                    if (message is null)
                    {
                        if (diagnostics is not null)
                            diagnostics.Rejected++;
                        _logger.LogWarning("Received invalid or null WSJT-X frame from {RemoteEndpoint}, skipping.",
                            result.RemoteEndPoint);
                        continue;
                    }

                    diagnostics?.DatagramDecoded?.Invoke(message, receivedAt);
                    var endpoint = (IPEndPoint)result.RemoteEndPoint;
                    if (!queue.TryEnqueue(message, endpoint))
                    {
                        if (!reportedQueueSaturation)
                        {
                            reportedQueueSaturation = true;
                            _logger.LogWarning("UDP dispatch queue reached capacity {DispatchQueueCapacity}; waiting for space.",
                                _dispatchQueueCapacity);
                        }

                        if (diagnostics is not null)
                            diagnostics.QueueSaturations++;

                        // Finish admitting the datagram already read when shutdown is requested.
                        await queue.EnqueueAsync(message, endpoint).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (ObjectDisposedException) when (IsDisposed || cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (SocketException) when (IsDisposed || cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (SocketException socketException)
                {
                    if (diagnostics is not null)
                    {
                        if (processingDatagram)
                            diagnostics.Rejected++;
                        else if (socketException.SocketErrorCode == SocketError.MessageSize)
                            diagnostics.OversizedReceiveErrors++;
                        else
                            diagnostics.OtherReceiveErrors++;
                    }

                    _logger.LogWarning(socketException, "UDP receive failed with socket error {SocketError}.",
                        socketException.SocketErrorCode);
                }
                catch (Exception exception)
                {
                    if (diagnostics is not null)
                    {
                        if (processingDatagram)
                            diagnostics.Rejected++;
                        else
                            diagnostics.OtherReceiveErrors++;
                    }

                    _logger.LogError(exception, "Unexpected error in receive loop");
                }
            }
        }

        private async Task DispatchQueuedMessageAsync(WsjtxMessage message, EndPoint endpoint,
            UdpReceiveDiagnostics? diagnostics, CancellationToken cancellationToken)
        {
            Task? handler;
            try
            {
                handler = DispatchMessage(message, endpoint, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                if (diagnostics is not null)
                    Interlocked.Increment(ref diagnostics.DispatchFailures);
                return;
            }
            catch (Exception exception)
            {
                if (diagnostics is not null)
                    Interlocked.Increment(ref diagnostics.DispatchFailures);
                _logger.LogError(exception, "Handler for {MessageType} threw an exception", message.MessageType);
                return;
            }

            if (handler is null)
            {
                if (diagnostics is not null)
                    Interlocked.Increment(ref diagnostics.Unsupported);
                return;
            }

            if (diagnostics is not null)
                Interlocked.Increment(ref diagnostics.Dispatched);
            if (handler.Status != TaskStatus.RanToCompletion)
                await ObserveHandlerAsync(handler, message.MessageType).ConfigureAwait(false);
        }

        private Task? DispatchMessage(WsjtxMessage message, EndPoint remoteEndpoint, CancellationToken cancellationToken) =>
            message.MessageType switch
            {
                MessageType.Clear => _messageHandler.HandleClearMessageAsync(this, (Clear)message,
                    remoteEndpoint, cancellationToken),
                MessageType.Close => _messageHandler.HandleClosedMessageAsync(this, (Close)message,
                    remoteEndpoint, cancellationToken),
                MessageType.Decode => _messageHandler.HandleDecodeMessageAsync(this, (Decode)message,
                    remoteEndpoint, cancellationToken),
                MessageType.Heartbeat => _messageHandler.HandleHeartbeatMessageAsync(this, (Heartbeat)message,
                    remoteEndpoint, cancellationToken),
                MessageType.LoggedADIF => _messageHandler.HandleLoggedAdifMessageAsync(this,
                    (LoggedAdif)message,
                    remoteEndpoint, cancellationToken),
                MessageType.QSOLogged => _messageHandler.HandleQsoLoggedMessageAsync(this, (QsoLogged)message,
                    remoteEndpoint, cancellationToken),
                MessageType.Status => _messageHandler.HandleStatusMessageAsync(this, (Status)message,
                    remoteEndpoint, cancellationToken),
                MessageType.WSPRDecode => _messageHandler.HandleWSPRDecodeMessageAsync(this,
                    (WSPRDecode)message,
                    remoteEndpoint, cancellationToken),
                _ => null // no handler for unsupported messages
            };

        private async Task ObserveHandlerAsync(Task handler, MessageType messageType)
        {
            try
            {
                await handler.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (handler.IsCanceled)
            {
                // A canceled handler has finished and does not need to be reported as a fault.
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Handler for {MessageType} threw an exception", messageType);
            }
        }

        #endregion

        #region Static Methods

        /// <summary>
        /// Checks whether an IP address is multicast.
        /// </summary>
        /// <param name="address">The IP address to examine.</param>
        /// <returns>Whether the address belongs to an IPv4 or IPv6 multicast range.</returns>
        public static bool IsAddressMulticast(IPAddress address)
        {
            if (address.IsIPv6Multicast)
                return true;

            var addressBytes = address.GetAddressBytes();
            if (addressBytes.Length == 4)
                return addressBytes[0] >= 224 && addressBytes[0] <= 239;

            return false;
        }

        #endregion
    }
}

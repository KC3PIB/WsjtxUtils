#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxUdpServer
{
    /// <summary>
    /// A base WSJT-X UDP server message handler that tracks the client id and remote
    /// endpoint of WSJT-X clients that have recently communicated with the server
    /// </summary>
    public abstract class WsjtxUdpServerBaseAsyncMessageHandler : IWsjtxUdpMessageHandler
    {
        private readonly object _clientTrackingLock = new();
        private long _nextExpiryScan;

        /// <summary>
        /// An asynchronous callback awaited when a client is first tracked.
        /// </summary>
        public virtual Func<WsjtxConnectedClient, Task>? ClientConnectedCallback { get; set; }

        /// <summary>
        /// An asynchronous callback awaited when a Close message removes a tracked client.
        /// </summary>
        public virtual Func<WsjtxConnectedClient, Task>? ClientClosedCallback { get; set; }

        /// <summary>
        /// An asynchronous callback awaited after a client exceeds <see cref="ConnectedClientExpiryInSeconds"/>
        /// and is removed during a tracking update.
        /// </summary>
        public virtual Func<WsjtxConnectedClient, Task>? ClientExpiredCallback { get; set; }

        /// <summary>
        /// Clients indexed by the identifier in their UDP messages.
        /// The first tracked endpoint owns an identifier until its record is closed or expires.
        /// </summary>
        /// <remarks>
        /// Treat the dictionary and its entries as read-only while the server runs.
        /// Direct modifications bypass the handler's tracking lock.
        /// </remarks>
        public ConcurrentDictionary<string, WsjtxConnectedClient> ConnectedClients { get; protected set; }
            = new ConcurrentDictionary<string, WsjtxConnectedClient>();

        /// <summary>
        /// Idle time in seconds after which a client is eligible for removal.
        /// Incoming messages trigger expiry checks at most once per second for positive thresholds.
        /// </summary>
        public virtual int ConnectedClientExpiryInSeconds { get; set; } = 300;

        #region Message Handlers
        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes client tracking.</remarks>
        public virtual Task HandleHeartbeatMessageAsync(WsjtxUdpServer server, Heartbeat message, EndPoint endPoint, CancellationToken cancellationToken = default) =>
            AddUpdateOrExpireClient(message.Id, endPoint);

        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes the client record and stores the received status.</remarks>
        public virtual Task HandleStatusMessageAsync(WsjtxUdpServer server, Status message, EndPoint endPoint, CancellationToken cancellationToken = default) =>
            AddUpdateOrExpireClient(message.Id, endPoint, message);

        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes client tracking.</remarks>
        public virtual Task HandleDecodeMessageAsync(WsjtxUdpServer server, Decode message, EndPoint endPoint, CancellationToken cancellationToken = default) =>
            AddUpdateOrExpireClient(message.Id, endPoint);

        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes client tracking.</remarks>
        public virtual Task HandleClearMessageAsync(WsjtxUdpServer server, Clear message, EndPoint endPoint, CancellationToken cancellationToken = default) =>
            AddUpdateOrExpireClient(message.Id, endPoint);

        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes client tracking.</remarks>
        public virtual Task HandleQsoLoggedMessageAsync(WsjtxUdpServer server, QsoLogged message, EndPoint endPoint, CancellationToken cancellationToken = default) =>
            AddUpdateOrExpireClient(message.Id, endPoint);

        /// <inheritdoc/>
        /// <remarks>The default implementation removes the client and invokes the close callback when the sender matches the tracked endpoint.</remarks>
        public virtual Task HandleClosedMessageAsync(WsjtxUdpServer server, Close message, EndPoint endPoint, CancellationToken cancellationToken = default)
        {
            WsjtxConnectedClient client;
            lock (_clientTrackingLock)
            {
                var clients = ConnectedClients;
                if (!clients.TryGetValue(message.Id, out var tracked) || !tracked.Endpoint.Equals(endPoint) ||
                    !((ICollection<KeyValuePair<string, WsjtxConnectedClient>>)clients).Remove(new(message.Id, tracked)))
                    return Task.CompletedTask;

                client = tracked;
            }

            return ClientClosedCallback?.Invoke(client) ?? Task.CompletedTask;
        }

        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes client tracking.</remarks>
        public virtual Task HandleWSPRDecodeMessageAsync(WsjtxUdpServer server, WSPRDecode message, EndPoint endPoint, CancellationToken cancellationToken = default) =>
            AddUpdateOrExpireClient(message.Id, endPoint);

        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes client tracking.</remarks>
        public virtual Task HandleLoggedAdifMessageAsync(WsjtxUdpServer server, LoggedAdif message, EndPoint endPoint, CancellationToken cancellationToken = default) =>
            AddUpdateOrExpireClient(message.Id, endPoint);

        /// <summary>
        /// Refreshes client tracking after an annotation message.
        /// </summary>
        /// <param name="server">The UDP server that received the message.</param>
        /// <param name="message">The decoded message received from the client.</param>
        /// <param name="endPoint">The sender’s UDP endpoint.</param>
        /// <param name="cancellationToken">The token that signals cancellation of message handling.</param>
        /// <returns>A task that represents message handling.</returns>
        public virtual Task HandleAnnotationInfoMessageAsync(WsjtxUdpServer server, AnnotationInfo message, EndPoint endPoint, CancellationToken cancellationToken = default) =>
            AddUpdateOrExpireClient(message.Id, endPoint);
        #endregion

        #region Private Methods
        /// <summary>
        /// Refreshes the sender and removes stale clients. Callback tasks are part of handler completion.
        /// </summary>
        /// <param name="clientId">The identifier carried in the client’s UDP messages.</param>
        /// <param name="endpoint">The client’s UDP endpoint.</param>
        /// <param name="status">The client’s latest status, when available.</param>
        private async Task AddUpdateOrExpireClient(string clientId, EndPoint endpoint, Status? status = null)
        {
            var clients = ConnectedClients;
            WsjtxConnectedClient? added = null;
            lock (_clientTrackingLock)
            {
                while (true)
                {
                    if (clients.TryGetValue(clientId, out var client))
                    {
                        if (client.Endpoint.Equals(endpoint))
                        {
                            client.Status = status ?? client.Status;
                            client.LastCommunications = DateTime.UtcNow;
                        }

                        break;
                    }

                    client = new WsjtxConnectedClient(clientId, endpoint, status);
                    if (clients.TryAdd(clientId, client))
                    {
                        added = client;
                        break;
                    }
                }
            }

            if (added is not null && ClientConnectedCallback is { } connected)
                await connected(added).ConfigureAwait(false);

            var expiryInSeconds = ConnectedClientExpiryInSeconds;
            if (expiryInSeconds > 0)
            {
                var timestamp = Stopwatch.GetTimestamp();
                var nextScan = Volatile.Read(ref _nextExpiryScan);
                if (timestamp < nextScan ||
                    Interlocked.CompareExchange(ref _nextExpiryScan, timestamp + Stopwatch.Frequency, nextScan) != nextScan)
                    return;
            }

            var now = DateTime.UtcNow;
            foreach (var entry in clients)
            {
                lock (_clientTrackingLock)
                {
                    // Check freshness and remove under the same lock used to refresh the record.
                    if ((now - entry.Value.LastCommunications).TotalSeconds <= expiryInSeconds ||
                        !((ICollection<KeyValuePair<string, WsjtxConnectedClient>>)clients).Remove(entry))
                        continue;
                }

                if (ClientExpiredCallback is { } expired)
                    await expired(entry.Value).ConfigureAwait(false);
            }
        }
        #endregion
    }
}

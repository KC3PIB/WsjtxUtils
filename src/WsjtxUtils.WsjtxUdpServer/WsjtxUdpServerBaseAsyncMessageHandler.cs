#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
        /// <summary>
        /// A function to be executed when a WSJT-X client connects for the first time
        /// </summary>
        public virtual Func<WsjtxConnectedClient, Task>? ClientConnectedCallback { get; set; }

        /// <summary>
        /// Called when a Close message removes a tracked client.
        /// </summary>
        public virtual Func<WsjtxConnectedClient, Task>? ClientClosedCallback { get; set; }

        /// <summary>
        /// A function to be executed when a WSJT-X client is expired for a lack of communication which
        /// exceeds the <see cref="ConnectedClientExpiryInSeconds"/> period
        /// </summary>
        public virtual Func<WsjtxConnectedClient, Task>? ClientExpiredCallback { get; set; }

        /// <summary>
        /// List of connected WSJT-X clients
        /// </summary>
        public ConcurrentDictionary<string, WsjtxConnectedClient> ConnectedClients { get; protected set; }
            = new ConcurrentDictionary<string, WsjtxConnectedClient>();

        /// <summary>
        /// Idle time in seconds after which a client is eligible for removal.
        /// Expiry is checked when an incoming message updates client tracking.
        /// </summary>
        public virtual int ConnectedClientExpiryInSeconds { get; set; } = 300; // default 5 mins

        #region Message Handlers
        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes client tracking.</remarks>
        public virtual Task HandleHeartbeatMessageAsync(WsjtxUdpServer server, Heartbeat message, EndPoint endPoint, CancellationToken cancellationToken = default)
        {
            AddUpdateOrExpireClient(message.Id, endPoint);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes the client record and stores the received status.</remarks>
        public virtual Task HandleStatusMessageAsync(WsjtxUdpServer server, Status message, EndPoint endPoint, CancellationToken cancellationToken = default)
        {
            AddUpdateOrExpireClient(message.Id, endPoint, message);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes client tracking.</remarks>
        public virtual Task HandleDecodeMessageAsync(WsjtxUdpServer server, Decode message, EndPoint endPoint, CancellationToken cancellationToken = default)
        {
            AddUpdateOrExpireClient(message.Id, endPoint);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes client tracking.</remarks>
        public virtual Task HandleClearMessageAsync(WsjtxUdpServer server, Clear message, EndPoint endPoint, CancellationToken cancellationToken = default)
        {
            AddUpdateOrExpireClient(message.Id, endPoint);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes client tracking.</remarks>
        public virtual Task HandleQsoLoggedMessageAsync(WsjtxUdpServer server, QsoLogged message, EndPoint endPoint, CancellationToken cancellationToken = default)
        {
            AddUpdateOrExpireClient(message.Id, endPoint);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        /// <remarks>The default implementation removes the client and invokes the close callback if the client was tracked.</remarks>
        public virtual Task HandleClosedMessageAsync(WsjtxUdpServer server, Close message, EndPoint endPoint, CancellationToken cancellationToken = default)
        {
            if (ConnectedClients.TryRemove(message.Id, out WsjtxConnectedClient? target))
                ClientClosedCallback?.Invoke(target);

            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes client tracking.</remarks>
        public virtual Task HandleWSPRDecodeMessageAsync(WsjtxUdpServer server, WSPRDecode message, EndPoint endPoint, CancellationToken cancellationToken = default)
        {
            AddUpdateOrExpireClient(message.Id, endPoint);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        /// <remarks>The default implementation refreshes client tracking.</remarks>
        public virtual Task HandleLoggedAdifMessageAsync(WsjtxUdpServer server, LoggedAdif message, EndPoint endPoint, CancellationToken cancellationToken = default)
        {
            AddUpdateOrExpireClient(message.Id, endPoint);
            return Task.CompletedTask;
        }

        /// <summary>
        /// Refreshes client tracking after an annotation message.
        /// </summary>
        /// <param name="server">The UDP server that received the message.</param>
        /// <param name="message">The decoded message received from the client.</param>
        /// <param name="endPoint">The sender’s UDP endpoint.</param>
        /// <param name="cancellationToken">The token that signals cancellation of message handling.</param>
        /// <returns>A task that represents message handling.</returns>
        public virtual Task HandleAnnotationInfoMessageAsync(WsjtxUdpServer server, AnnotationInfo message, EndPoint endPoint, CancellationToken cancellationToken = default)
        {
            AddUpdateOrExpireClient(message.Id, endPoint);
            return Task.CompletedTask;
        }
        #endregion

        #region Private Methods
        /// <summary>
        /// Adds or updates a client to the list of communicating clients
        /// </summary>
        /// <param name="clientId">The identifier carried in the client’s UDP messages.</param>
        /// <param name="endpoint">The client’s UDP endpoint.</param>
        /// <param name="status">The client’s latest status, when available.</param>
        private void AddUpdateOrExpireClient(string clientId, EndPoint endpoint, Status? status = null)
        {
            var clients = ConnectedClients;
            while (true)
            {
                if (clients.TryGetValue(clientId, out var client))
                {
                    client.Status = status ?? client.Status;
                    client.LastCommunications = DateTime.UtcNow;
                    break;
                }

                client = new WsjtxConnectedClient(clientId, endpoint, status);
                if (clients.TryAdd(clientId, client))
                {
                    ClientConnectedCallback?.Invoke(client);
                    break;
                }
            }

            // Enumerate live entries to avoid a snapshot on every packet. Remove only the entry observed.
            var now = DateTime.UtcNow;
            foreach (var entry in clients)
            {
                if ((now - entry.Value.LastCommunications).TotalSeconds > ConnectedClientExpiryInSeconds &&
                    ((ICollection<KeyValuePair<string, WsjtxConnectedClient>>)clients).Remove(entry))
                {
                    ClientExpiredCallback?.Invoke(entry.Value);
                }
            }
        }
        #endregion
    }
}

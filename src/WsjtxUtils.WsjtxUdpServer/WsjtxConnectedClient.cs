#nullable enable

using System;
using System.Net;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxUdpServer
{
    /// <summary>
    /// State tracked for a client that has communicated with the UDP server.
    /// </summary>
    public class WsjtxConnectedClient
    {
        /// <summary>
        /// Constructs a connected client tracking object
        /// </summary>
        /// <param name="clientId">The identifier carried in the client’s UDP messages.</param>
        /// <param name="endpoint">The client’s UDP endpoint.</param>
        /// <param name="status">The client’s latest status, when available.</param>
        public WsjtxConnectedClient(string clientId, EndPoint endpoint, Status? status = null)
        {
            ClientId = clientId;
            Endpoint = endpoint;
            Status = status;
            LastCommunications = DateTime.UtcNow;
        }

        /// <summary>
        /// The unique id for the connected client
        /// </summary>
        public string ClientId { get; set; }

        /// <summary>
        /// The client’s UDP endpoint.
        /// </summary>
        public EndPoint Endpoint { get; set; }

        /// <summary>
        /// The last status message from the connected client
        /// </summary>
        /// <remarks>Null if the status is unknown</remarks>
        public Status? Status { get; set; }

        /// <summary>
        /// The last recorded communication time in UTC.
        /// </summary>
        public DateTime LastCommunications { get; set; }
    }
}

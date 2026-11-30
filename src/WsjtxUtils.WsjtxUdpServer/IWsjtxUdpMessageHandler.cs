using System.Net;
using System.Threading;
using System.Threading.Tasks;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxUdpServer
{
    /// <summary>
    /// Interface describing WSJT-X UDP Message Handler
    /// </summary>
    public interface IWsjtxUdpMessageHandler
    {
        /// <summary>
        /// Handles a received WSJT-X <see cref="Heartbeat"/> message.
        /// </summary>
        /// <param name="server">The UDP server that received the message.</param>
        /// <param name="message">The decoded message received from the client.</param>
        /// <param name="endPoint">The sender’s UDP endpoint.</param>
        /// <param name="cancellationToken">The token that signals cancellation of message handling.</param>
        /// <returns>A task that represents message handling.</returns>
        Task HandleHeartbeatMessageAsync(WsjtxUdpServer server, Heartbeat message, EndPoint endPoint,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Handles a received WSJT-X <see cref="Status"/> message.
        /// </summary>
        /// <param name="server">The UDP server that received the message.</param>
        /// <param name="message">The decoded message received from the client.</param>
        /// <param name="endPoint">The sender’s UDP endpoint.</param>
        /// <param name="cancellationToken">The token that signals cancellation of message handling.</param>
        /// <returns>A task that represents message handling.</returns>
        Task HandleStatusMessageAsync(WsjtxUdpServer server, Status message, EndPoint endPoint,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Handles a received WSJT-X <see cref="Decode"/> message.
        /// </summary>
        /// <param name="server">The UDP server that received the message.</param>
        /// <param name="message">The decoded message received from the client.</param>
        /// <param name="endPoint">The sender’s UDP endpoint.</param>
        /// <param name="cancellationToken">The token that signals cancellation of message handling.</param>
        /// <returns>A task that represents message handling.</returns>
        Task HandleDecodeMessageAsync(WsjtxUdpServer server, Decode message, EndPoint endPoint,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Handles a received WSJT-X <see cref="Clear"/> message.
        /// </summary>
        /// <param name="server">The UDP server that received the message.</param>
        /// <param name="message">The decoded message received from the client.</param>
        /// <param name="endPoint">The sender’s UDP endpoint.</param>
        /// <param name="cancellationToken">The token that signals cancellation of message handling.</param>
        /// <returns>A task that represents message handling.</returns>
        Task HandleClearMessageAsync(WsjtxUdpServer server, Clear message, EndPoint endPoint,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Handles a received WSJT-X <see cref="QsoLogged"/> message.
        /// </summary>
        /// <param name="server">The UDP server that received the message.</param>
        /// <param name="message">The decoded message received from the client.</param>
        /// <param name="endPoint">The sender’s UDP endpoint.</param>
        /// <param name="cancellationToken">The token that signals cancellation of message handling.</param>
        /// <returns>A task that represents message handling.</returns>
        Task HandleQsoLoggedMessageAsync(WsjtxUdpServer server, QsoLogged message, EndPoint endPoint,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Handles a received WSJT-X <see cref="Close"/> message.
        /// </summary>
        /// <param name="server">The UDP server that received the message.</param>
        /// <param name="message">The decoded message received from the client.</param>
        /// <param name="endPoint">The sender’s UDP endpoint.</param>
        /// <param name="cancellationToken">The token that signals cancellation of message handling.</param>
        /// <returns>A task that represents message handling.</returns>
        Task HandleClosedMessageAsync(WsjtxUdpServer server, Close message, EndPoint endPoint,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Handles a received WSJT-X <see cref="WSPRDecode"/> message.
        /// </summary>
        /// <param name="server">The UDP server that received the message.</param>
        /// <param name="message">The decoded message received from the client.</param>
        /// <param name="endPoint">The sender’s UDP endpoint.</param>
        /// <param name="cancellationToken">The token that signals cancellation of message handling.</param>
        /// <returns>A task that represents message handling.</returns>
        Task HandleWSPRDecodeMessageAsync(WsjtxUdpServer server, WSPRDecode message, EndPoint endPoint,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Handles a received WSJT-X <see cref="LoggedAdif"/> message.
        /// </summary>
        /// <param name="server">The UDP server that received the message.</param>
        /// <param name="message">The decoded message received from the client.</param>
        /// <param name="endPoint">The sender’s UDP endpoint.</param>
        /// <param name="cancellationToken">The token that signals cancellation of message handling.</param>
        /// <returns>A task that represents message handling.</returns>
        Task HandleLoggedAdifMessageAsync(WsjtxUdpServer server, LoggedAdif message, EndPoint endPoint,
            CancellationToken cancellationToken = default);
    }
}

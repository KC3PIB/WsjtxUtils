using System;
using System.Buffers.Binary;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxMessages
{
    /// <summary>
    /// Extension methods used to create and write WSJT-X messages
    /// </summary>
    public static class WsjtxMessageExtensions
    {
        /// <summary>
        /// Create a default message for the given WSJT-X message type
        /// </summary>
        /// <param name="messageType">The type of WSJT-X message</param>
        /// <exception cref="ArgumentException">Exception thrown if the <see cref="MessageType"/> is an unknown message type</exception>
        /// <returns>A default WSJT-X message</returns>
        public static WsjtxMessage? CreateDefaultMessage(this MessageType messageType) =>
            CreateKnownMessage(messageType) ??
            throw new ArgumentException($"The type {messageType} is an unknown WSJT-X message type.");

        private static WsjtxMessage? CreateKnownMessage(MessageType messageType) => messageType switch
        {
            MessageType.AnnotationInfo => new AnnotationInfo(),
            MessageType.Clear => new Clear(),
            MessageType.Close => new Close(),
            MessageType.Configure => new Configure(),
            MessageType.Decode => new Decode(),
            MessageType.FreeText => new FreeText(),
            MessageType.HaltTx => new HaltTx(),
            MessageType.Heartbeat => new Heartbeat(),
            MessageType.HighlightCallsign => new HighlightCallsign(),
            MessageType.Location => new Location(),
            MessageType.LoggedADIF => new LoggedAdif(),
            MessageType.QSOLogged => new QsoLogged(),
            MessageType.Replay => new Replay(),
            MessageType.Reply => new Reply(),
            MessageType.SetTxDeltaFreq => new SetTxDeltaFreq(),
            MessageType.Status => new Status(),
            MessageType.SwitchConfiguration => new SwitchConfiguration(),
            MessageType.WSPRDecode => new WSPRDecode(),
            _ => null
        };

        /// <summary>
        /// Deserializes a datagram without assuming a peer type for status messages.
        /// </summary>
        /// <param name="source">The complete UDP datagram.</param>
        /// <returns>The decoded message.</returns>
        /// <exception cref="ArgumentException">The datagram header is invalid or the message type is unknown.</exception>
        /// <exception cref="NotImplementedException">The message type is a server-to-client command.</exception>
        public static WsjtxMessage? DeserializeWsjtxMessage(this Memory<byte> source) =>
            DeserializeWsjtxMessage(source, null);

        /// <summary>
        /// Deserializes a datagram using the status layout of a known peer.
        /// </summary>
        /// <param name="source">The complete UDP datagram.</param>
        /// <param name="isJtdx">Whether to use the JTDX layout when decoding a <see cref="Status"/> message.</param>
        /// <returns>The decoded message.</returns>
        /// <exception cref="ArgumentException">The datagram header is invalid or the message type is unknown.</exception>
        /// <exception cref="NotImplementedException">The message type is a server-to-client command.</exception>
        public static WsjtxMessage? DeserializeWsjtxMessage(this Memory<byte> source, bool isJtdx)
            => DeserializeWsjtxMessage(source, (bool?)isJtdx);

        private static WsjtxMessage? DeserializeWsjtxMessage(Memory<byte> source, bool? isJtdx)
        {
            var reader = new WsjtxMessageReader(source);
            MessageType messageType = reader.PeekMessageType();
            var result = messageType.CreateDefaultMessage();

            if (result is null)
                return result;

            if (result is not IWsjtxDirectionOut)
                throw new NotImplementedException(
                    $"The message type {messageType} does not implement IWsjtxDirectionOut");

            ReadPayload(reader, result, isJtdx);
            return result;
        }

        internal static DatagramDecodeResult DecodeDatagram(Memory<byte> source, bool? isJtdx, out WsjtxMessage? message)
        {
            message = null;
            var span = source.Span;
            if (span.Length < WsjtxConstants.MessageTypePosition + sizeof(uint) ||
                BinaryPrimitives.ReadUInt32BigEndian(span) != WsjtxConstants.MagicNumber)
                return DatagramDecodeResult.Malformed;

            var type = (MessageType)BinaryPrimitives.ReadUInt32BigEndian(span.Slice(WsjtxConstants.MessageTypePosition));
            var candidate = CreateKnownMessage(type);
            if (candidate is not IWsjtxDirectionOut)
                return DatagramDecodeResult.Unsupported;

            try
            {
                ReadPayload(new WsjtxMessageReader(source), candidate, isJtdx);
                message = candidate;
                return DatagramDecodeResult.Decoded;
            }
            catch (Exception exception) when (exception is ArgumentException or IndexOutOfRangeException or
                InsufficientMemoryException or OverflowException or NotImplementedException)
            {
                // Field readers use exceptions for truncated or unsupported field encodings.
                return DatagramDecodeResult.Malformed;
            }
        }

        private static void ReadPayload(WsjtxMessageReader reader, WsjtxMessage message, bool? isJtdx)
        {
            if (isJtdx.HasValue && message is Status status)
                status.ReadMessage(reader, isJtdx);
            else
                message.ReadMessage(reader);
        }

        /// <summary>
        /// Write a WSJT-X message to the destination memory
        /// </summary>
        /// <typeparam name="T">Type of WSJT-X message</typeparam>
        /// <param name="message">The target WSJT-X message</param>
        /// <param name="dest">The target memory</param>
        /// <returns>The number of bytes written</returns>
        public static int WriteMessageTo<T>(this T message, Memory<byte> dest) where T : WsjtxMessage, IWsjtxDirectionIn
        {
            WsjtxMessageWriter writer = new(dest);
            message.WriteMessage(writer);
            return writer.Position;
        }
    }

    internal enum DatagramDecodeResult
    {
        Decoded,
        Malformed,
        Unsupported
    }
}

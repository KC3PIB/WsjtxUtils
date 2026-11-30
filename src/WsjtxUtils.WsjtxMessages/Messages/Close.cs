namespace WsjtxUtils.WsjtxMessages.Messages
{
    /// <summary>
    /// WSJT-X Close message
    /// </summary>
    /// <remarks>
    /// A client sends this before a graceful shutdown. A server can send it
    /// to request a graceful shutdown from WSJT-X.
    /// </remarks>
    public class Close : WsjtxMessage, IWsjtxDirectionOut, IWsjtxDirectionIn
    {
        /// <summary>
        /// Constructs a default WSJT-X Close message
        /// </summary>
        public Close() : this(string.Empty)
        {
        }

        /// <summary>
        /// WSJT-X Close message
        /// </summary>
        /// <param name="id">The client identifier used to correlate protocol messages.</param>
        public Close(string id) : base(id, MessageType.Close)
        {
        }

        #region IWsjtxDirectionOut
        /// <inheritdoc/>
        /// <param name="messageReader">The reader positioned at the start of the datagram.</param>
        public override void ReadMessage(WsjtxMessageReader messageReader)
        {
            base.ReadMessage(messageReader);
        }
        #endregion

        #region IWsjtxDirectionIn
        /// <inheritdoc/>
        /// <param name="messageWriter">The writer positioned where the datagram will be serialized.</param>
        public override void WriteMessage(WsjtxMessageWriter messageWriter)
        {
            base.WriteMessage(messageWriter);
        }
        #endregion
    }
}

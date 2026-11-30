namespace WsjtxUtils.WsjtxMessages.Messages
{
    /// <summary>
    /// WSJT-X HaltTx message
    /// </summary>
    /// <remarks>
    /// The server may stop a client from transmitting messages either
    /// immediately or at the end of the current transmission period
    /// using this message.
    /// </remarks>
    public class HaltTx : WsjtxMessage, IWsjtxDirectionIn
    {
        /// <summary>
        /// Constructs a default WSJT-X HaltTx message
        /// </summary>
        public HaltTx() : this(string.Empty)
        {
        }

        /// <summary>
        /// Constructs a default WSJT-X HaltTx message
        /// </summary>
        /// <param name="id">The client identifier used to correlate protocol messages.</param>
        /// <param name="autoTxOnly">Whether to disable automatic transmission only. If false, the client halts any transmission.</param>
        public HaltTx(string id, bool autoTxOnly = false) : base(id, MessageType.HaltTx)
        {
            AutoTxOnly = autoTxOnly;
        }

        /// <summary>
        /// Whether to stop automatic transmission only.
        /// </summary>
        public bool AutoTxOnly { get; set; }

        #region IWsjtxDirectionIn
        /// <inheritdoc/>
        /// <param name="messageWriter">The writer positioned where the datagram will be serialized.</param>
        public override void WriteMessage(WsjtxMessageWriter messageWriter)
        {
            base.WriteMessage(messageWriter);

            messageWriter.WriteBool(AutoTxOnly);
        }
        #endregion
    }
}

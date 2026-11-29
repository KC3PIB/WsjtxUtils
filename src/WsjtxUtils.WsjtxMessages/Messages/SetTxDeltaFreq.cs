namespace WsjtxUtils.WsjtxMessages.Messages
{
    /// <summary>
    /// Sets the JTDX transmit frequency offset.
    /// </summary>
    public sealed class SetTxDeltaFreq : WsjtxMessage, IWsjtxDirectionIn
    {
        /// <summary>
        /// Creates a default message.
        /// </summary>
        public SetTxDeltaFreq() : this(string.Empty)
        {
        }

        /// <summary>
        /// Creates a message for the specified client.
        /// </summary>
        /// <param name="id">The target JTDX client identifier.</param>
        /// <param name="txDeltaFrequencyHz">The transmit frequency offset in hertz.</param>
        public SetTxDeltaFreq(string id, uint txDeltaFrequencyHz = 0)
            : base(id, MessageType.SetTxDeltaFreq)
        {
            TxDeltaFrequencyHz = txDeltaFrequencyHz;
        }

        /// <summary>
        /// Transmit frequency offset in hertz.
        /// </summary>
        public uint TxDeltaFrequencyHz { get; set; }

        /// <inheritdoc />
        public override void WriteMessage(WsjtxMessageWriter messageWriter)
        {
            base.WriteMessage(messageWriter);
            messageWriter.WriteUInt32(TxDeltaFrequencyHz);
        }
    }
}

namespace WsjtxUtils.WsjtxMessages.Messages
{
    /// <summary>
    /// Writeable WSJT-X messages
    /// </summary>
    /// <remarks>
    /// Messages in the WSJT-X docs with the direction 'In'
    /// </remarks>
    public interface IWsjtxDirectionIn
    {
        /// <summary>
        /// Serializes the message to the destination buffer.
        /// </summary>
        /// <param name="writer">The writer positioned where the message will be serialized.</param>
        void WriteMessage(WsjtxMessageWriter writer);
    }
}

namespace WsjtxUtils.WsjtxMessages.Messages
{
    /// <summary>
    /// Readable WSJT-X messages
    /// </summary>
    /// <remarks>
    /// Messages in the WSJT-X docs with the direction 'Out'
    /// </remarks>
    public interface IWsjtxDirectionOut
    {
        /// <summary>
        /// Reads the message fields from the datagram.
        /// </summary>
        /// <param name="reader">The reader positioned at the start of the message.</param>
        void ReadMessage(WsjtxMessageReader reader);
    }
}

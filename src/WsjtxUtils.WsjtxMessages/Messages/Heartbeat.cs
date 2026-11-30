namespace WsjtxUtils.WsjtxMessages.Messages
{
    /// <summary>
    /// WSJT-X Heartbeat message
    /// </summary>
    /// <remarks>
    /// Message sent on a periodic basis to detect the presence 
    /// of a client and also the unexpected disappearance of a client
    /// and by clients to learn the schema negotiated by the server
    /// after it receives the initial heartbeat message from a client.
    /// </remarks>
    public class Heartbeat : WsjtxMessage, IWsjtxDirectionIn, IWsjtxDirectionOut
    {
        /// <summary>
        /// Constructs a default WSJT-X Heartbeat message
        /// </summary>
        public Heartbeat() : this(string.Empty, string.Empty, string.Empty)
        {
        }

        /// <summary>
        /// Constructs a default WSJT-X Heartbeat message
        /// </summary>
        /// <param name="id">The client identifier used to correlate protocol messages.</param>
        /// <param name="version">The sender’s application version.</param>
        /// <param name="revision">The sender’s application revision.</param>
        /// <param name="maximumSchemaNumber">The highest UDP schema the sender accepts.</param>
        public Heartbeat(string id, string version, string revision, SchemaVersion maximumSchemaNumber = SchemaVersion.Version3) : base(id, MessageType.Heartbeat)
        {
            Version = version;
            Revision = revision;
            MaximumSchemaNumber = maximumSchemaNumber;
        }

        /// <summary>
        /// Highest wire schema the sender accepts. The message header carries the schema used for this datagram.
        /// </summary>
        public SchemaVersion MaximumSchemaNumber { get; set; }

        /// <summary>
        /// Application version
        /// </summary>
        public string Version { get; set; }

        /// <summary>
        /// Application revision
        /// </summary>
        public string Revision { get; set; }

        #region IWsjtxDirectionOut
        /// <inheritdoc/>
        /// <param name="messageReader">The reader positioned at the start of the datagram.</param>
        public override void ReadMessage(WsjtxMessageReader messageReader)
        {
            base.ReadMessage(messageReader);

            // Note: the "Maximum schema number" field was introduced at the same time as
            // schema 3, therefore servers and clients must assume schema 2 is the highest
            // schema number supported if the Heartbeat message does not contain the
            // "Maximum schema number" field.
            MaximumSchemaNumber = messageReader.IsDataAvailable()
                ? messageReader.ReadSchemaVersion() : SchemaVersion.Version2;

            if (messageReader.IsDataAvailable())
                Version = messageReader.ReadString();

            if (messageReader.IsDataAvailable())
                Revision = messageReader.ReadString();
        }
        #endregion

        #region IWsjtxDirectionIn
        /// <inheritdoc/>
        /// <param name="messageWriter">The writer positioned where the datagram will be serialized.</param>
        public override void WriteMessage(WsjtxMessageWriter messageWriter)
        {
            base.WriteMessage(messageWriter);

            messageWriter.WriteUInt32((uint)MaximumSchemaNumber);
            messageWriter.WriteString(Version);
            messageWriter.WriteString(Revision);
        }
        #endregion
    }
}
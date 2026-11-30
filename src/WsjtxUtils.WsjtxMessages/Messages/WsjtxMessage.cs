namespace WsjtxUtils.WsjtxMessages.Messages
{
    /// <summary>
    /// A base class of common elements related to all WSJT-X messages
    /// </summary>
    public abstract class WsjtxMessage
    {
        /// <summary>
        /// Constructor for base WSJT-X message
        /// </summary>
        /// <param name="id">The client identifier used to correlate protocol messages.</param>
        /// <param name="messageType">The message type to encode in the header.</param>
        /// <param name="schemaVersion">The schema version to encode in the header.</param>
        protected WsjtxMessage(string id, MessageType messageType, SchemaVersion schemaVersion = SchemaVersion.Version2)
        {
            MessageType = messageType;
            SchemaVersion = schemaVersion;
            Id = id;
        }

        /// <summary>
        /// The magic number that delineates messages
        /// </summary>
        /// <remarks>
        /// For valid packets, this should be the 32-bit unsigned integer 0xadbccbda
        /// </remarks>
        public uint MagicNumber { get; set; } = 0xadbccbda;

        /// <summary>
        /// The QDataStream version used to encode the message values
        /// </summary>
        /// <remarks>
        /// http://doc.qt.io/qt-5/datastreamformat.html
        /// </remarks>
        public SchemaVersion SchemaVersion { get; set; }

        /// <summary>
        /// The type of WSJT-X message
        /// </summary>
        public MessageType MessageType { get; private set; }

        /// <summary>
        /// The unique id for the client
        /// </summary>
        public string Id { get; set; }

        #region IWsjtxDirectionOut
        /// <summary>
        /// Reads the common header and client identifier.
        /// </summary>
        /// <param name="reader">The reader positioned at the start of the datagram.</param>
        public virtual void ReadMessage(WsjtxMessageReader reader)
        {
            MagicNumber = reader.ReadUInt32();
            SchemaVersion = reader.ReadSchemaVersion();
            MessageType = reader.ReadMessageType();
            Id = reader.ReadString();
        }
        #endregion

        #region IWsjtxDirectionIn
        /// <summary>
        /// Writes the common header and client identifier.
        /// </summary>
        /// <param name="writer">The writer positioned where the message header will be serialized.</param>
        public virtual void WriteMessage(WsjtxMessageWriter writer)
        {
            writer.WriteUInt32(MagicNumber);
            writer.WriteUInt32((uint)SchemaVersion);
            writer.WriteUInt32((uint)MessageType);
            writer.WriteString(Id);
        }
        #endregion
    }
}

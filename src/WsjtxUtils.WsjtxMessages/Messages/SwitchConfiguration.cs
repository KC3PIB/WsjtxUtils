namespace WsjtxUtils.WsjtxMessages.Messages
{
    /// <summary>
    /// WSJT-X SwitchConfiguration message
    /// </summary>
    /// <remarks>
    /// The server may send this message at any time. The message
    /// specifies the name of the configuration to switch to.
    /// </remarks>
    public class SwitchConfiguration : WsjtxMessage, IWsjtxDirectionIn
    {
        /// <summary>
        /// Constructs a default WSJT-X SwitchConfiguration message
        /// </summary>
        public SwitchConfiguration() : this(string.Empty, string.Empty)
        {
        }

        /// <summary>
        /// Constructs a WSJT-X SwitchConfiguration message
        /// </summary>
        /// <param name="id">The client identifier used to correlate protocol messages.</param>
        /// <param name="configurationName">The name of the client configuration to activate.</param>
        public SwitchConfiguration(string id, string configurationName) : base(id, MessageType.SwitchConfiguration)
        {
            ConfigurationName = configurationName;
        }

        /// <summary>
        /// Selected configuration
        /// </summary>
        /// <remarks>
        /// The new configuration must exist.
        /// </remarks>
        public string ConfigurationName { get; set; }

        #region IWsjtxDirectionIn
        /// <inheritdoc/>
        /// <param name="messageWriter">The writer positioned where the datagram will be serialized.</param>
        public override void WriteMessage(WsjtxMessageWriter messageWriter)
        {
            base.WriteMessage(messageWriter);

            messageWriter.WriteString(ConfigurationName);
        }
        #endregion
    }
}

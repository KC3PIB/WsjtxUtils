namespace WsjtxUtils.WsjtxMessages.Messages
{
    /// <summary>
    /// Operating status reported by a WSJT-X or JTDX client.
    /// </summary>
    /// <remarks>
    /// WSJT-X sends this status message when various internal state
    /// changes to allow the server to track the relevant state of each
    /// client without the need for polling commands.
    /// </remarks>
    public class Status : WsjtxMessage, IWsjtxDirectionOut
    {
        /// <summary>
        /// Constructs a default WSJT-X Status message
        /// </summary>
        public Status() : base(string.Empty, MessageType.Status)
        {
            Mode = string.Empty;
            DXCall = string.Empty;
            Report = string.Empty;
            TXMode = string.Empty;
            DECall = string.Empty;
            DEGrid = string.Empty;
            DXGrid = string.Empty;
            SubMode = string.Empty;
            ConfigurationName = string.Empty;
            TXMessage = string.Empty;
        }

        /// <summary>
        /// Dial Frequency (Hz)
        /// </summary>
        public ulong DialFrequencyInHz { get; set; }

        /// <summary>
        /// WSJT-X Operating mode
        /// </summary>
        public string Mode { get; set; }

        /// <summary>
        /// Value of the DX Call field
        /// </summary>
        public string DXCall { get; set; }

        /// <summary>
        /// Signal report
        /// </summary>
        public string Report { get; set; }

        /// <summary>
        /// Transmitting mode
        /// </summary>
        public string TXMode { get; set; }

        /// <summary>
        /// Is transmit enabled
        /// </summary>
        public bool TXEnabled { get; set; }

        /// <summary>
        /// Is WSJT-X currently transmitting
        /// </summary>
        public bool Transmitting { get; set; }

        /// <summary>
        /// Is WSJT-X currently decoding
        /// </summary>
        public bool Decoding { get; set; }

        /// <summary>
        /// Receive offset in hertz as an unsigned wire value.
        /// For JTDX, use <see cref="JtdxRxOffsetFrequencyHz"/> for the signed interpretation.
        /// </summary>
        public uint RXOffsetFrequencyHz { get; set; }

        /// <summary>
        /// Transmit offset in hertz as an unsigned wire value.
        /// For JTDX, use <see cref="JtdxTxOffsetFrequencyHz"/> for the signed interpretation.
        /// </summary>
        public uint TXOffsetFrequencyHz { get; set; }

        /// <summary>
        /// Local call sign
        /// </summary>
        public string DECall { get; set; }

        /// <summary>
        /// Local grid square
        /// </summary>
        public string DEGrid { get; set; }

        /// <summary>
        /// Remote grid square
        /// </summary>
        public string DXGrid { get; set; }

        /// <summary>
        /// Has the watchdog timer been hit
        /// </summary>
        public bool TXWatchdog { get; set; }

        /// <summary>
        /// Which WSJT-X submode is in use
        /// </summary>
        public string SubMode { get; set; }

        /// <summary>
        /// Is WSJT-X using a fast mode
        /// </summary>
        /// <remarks>
        /// The fast modes in WSJT-X send their message frames repeatedly, as many times as will fit into the Tx sequence length.
        /// “Slow” in this sense implies message frames being sent only once per transmission.
        /// </remarks>
        public bool FastMode { get; set; }

        /// <summary>
        /// Special operation mode
        /// </summary>
        /// <remarks>
        /// The Special operation mode is an enumeration that indicates the
        /// setting selected in the WSJT-X "Settings->Advanced->Special
        /// operating activity" panel. For possible values see <see cref="SpecialOperationMode"/>.
        /// </remarks>
        public SpecialOperationMode SpecialOperationMode { get; set; }

        /// <summary>
        /// Indicates whether the datagram provided an unambiguous WSJT-X special operation mode.
        /// </summary>
        public bool HasSpecialOperationMode { get; private set; }

        /// <summary>
        /// Frequency tolerance range over which decoding is attempted, centered on the Rx frequency.
        /// </summary>
        /// <remarks>
        /// May have a value of <see cref="uint.MaxValue"/> which implies the field is not applicable
        /// </remarks>
        public uint FrequencyTolerance { get; set; }

        /// <summary>
        /// The transmit/receive period
        /// </summary>
        /// <remarks>
        /// May have a value of <see cref="uint.MaxValue"/> which implies the field is not applicable
        /// </remarks>
        public uint TRPeriod { get; set; }

        /// <summary>
        /// Configuration name in use
        /// </summary>
        public string ConfigurationName { get; set; }

        /// <summary>
        /// The message being transmitted
        /// </summary>
        public string TXMessage { get; set; }

        /// <summary>
        /// Signed receive offset in hertz, or <see langword="null"/> when decoded as WSJT-X.
        /// </summary>
        public int? JtdxRxOffsetFrequencyHz { get; private set; }

        /// <summary>
        /// Signed transmit offset in hertz, or <see langword="null"/> when decoded as WSJT-X.
        /// </summary>
        public int? JtdxTxOffsetFrequencyHz { get; private set; }

        /// <summary>
        /// JTDX transmit-first flag, or <see langword="null"/> when unavailable.
        /// </summary>
        public bool? JtdxTxFirst { get; private set; }

        #region IWsjtxDirectionOut
        /// <summary>
        /// Reads the shared status fields and any unambiguous WSJT-X extensions.
        /// </summary>
        /// <param name="reader">The reader positioned at the start of the datagram.</param>
        public override void ReadMessage(WsjtxMessageReader reader) => ReadMessage(reader, null);

        internal void ReadMessage(WsjtxMessageReader reader, bool? isJtdx)
        {
            base.ReadMessage(reader);

            DialFrequencyInHz = reader.ReadUInt64();
            Mode = reader.ReadString();
            DXCall = reader.ReadString();
            Report = reader.ReadString();
            TXMode = reader.ReadString();
            TXEnabled = reader.ReadBool();
            Transmitting = reader.ReadBool();
            Decoding = reader.ReadBool();
            RXOffsetFrequencyHz = reader.ReadUInt32();
            TXOffsetFrequencyHz = reader.ReadUInt32();
            DECall = reader.ReadString();
            DEGrid = reader.ReadString();
            DXGrid = reader.ReadString();
            TXWatchdog = reader.ReadBool();
            SubMode = reader.ReadString();
            FastMode = reader.ReadBool();
            // A short WSJT-X status and a JTDX status can have identical wire layouts.
            // Use the caller's peer information to interpret the final byte.
            JtdxRxOffsetFrequencyHz = isJtdx == true ? unchecked((int)RXOffsetFrequencyHz) : null;
            JtdxTxOffsetFrequencyHz = isJtdx == true ? unchecked((int)TXOffsetFrequencyHz) : null;
            JtdxTxFirst = null;
            SpecialOperationMode = SpecialOperationMode.NONE;
            HasSpecialOperationMode = false;
            FrequencyTolerance = uint.MaxValue;
            TRPeriod = uint.MaxValue;
            ConfigurationName = string.Empty;
            TXMessage = string.Empty;

            if (isJtdx == true)
            {
                if (reader.IsDataAvailable())
                    JtdxTxFirst = reader.ReadBool();

                return;
            }

            if (reader.IsDataAvailable())
            {
                var mode = reader.ReadSpecialOperationMode();
                // A lone 0 or 1 can also be the JTDX transmit-first flag.
                if (isJtdx is null && !reader.IsDataAvailable() && (byte)mode <= 1)
                    return;

                SpecialOperationMode = mode;
                HasSpecialOperationMode = true;
            }
            if (reader.IsDataAvailable())
                FrequencyTolerance = reader.ReadUInt32();
            if (reader.IsDataAvailable())
                TRPeriod = reader.ReadUInt32();
            if (reader.IsDataAvailable())
                ConfigurationName = reader.ReadString();
            if (reader.IsDataAvailable())
                TXMessage = reader.ReadString();
        }
        #endregion
    }
}

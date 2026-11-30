using System.Drawing;

namespace WsjtxUtils.WsjtxMessages.Messages;

/// <summary>
///     WSJT-X HighlightCallsign message
/// </summary>
/// <remarks>
///     The server may send this message at any time. The message
///     specifies the background and foreground color that will be
///     used to highlight the specified callsign in the decoded
///     messages printed in the Band Activity panel. The  WSJT-X
///     clients maintain a list of such instructions and apply them to
///     all decoded messages in the  band activity window. To clear
///     and cancel highlighting send an invalid QColor value for
///     either or both of the background and foreground fields.
///     When using this mode the total number of callsign highlighting
///     requests should be limited otherwise the performance of WSJT-X
///     decoding may be impacted. A rough rule of thumb might be too
///     limit the number of active highlighting requests to no more
///     than 100.
///     Using a callsign of "CLEARALL!" and anything for the color values will clear the internal highlighting data. It
///     will NOT remove the highlighting on the screen, however. The exclamation symbol is used to avoid accidental
///     clearing of all highlighting data via a decoded callsign, since an exclamation symbol is not a valid character in a
///     callsign.
/// </remarks>
public class HighlightCallsign : WsjtxMessage, IWsjtxDirectionIn
{
    /// <summary>
    ///     Constructs a default WSJT-X HighlightCallsign message
    /// </summary>
    public HighlightCallsign() : this(string.Empty, string.Empty, QColors.ClearColor, QColors.ClearColor)
    {
    }

    /// <summary>
    ///     Constructs a WSJT-X HighlightCallsign message
    /// </summary>
    /// <param name="id">The client identifier used to correlate protocol messages.</param>
    /// <param name="callsign">The callsign to highlight in decoded messages.</param>
    /// <param name="backgroundColor">The background color for the highlight.</param>
    /// <param name="foregroundColor">The text color for the highlight.</param>
    /// <param name="highlightLast">Whether to highlight only the most recent decode period.</param>
    public HighlightCallsign(string id, string callsign, Color backgroundColor, Color foregroundColor,
        bool highlightLast = false) : this(id, callsign, QColor.FromSystemDrawingColor(backgroundColor),
        QColor.FromSystemDrawingColor(foregroundColor), highlightLast)
    {
    }

    /// <summary>
    ///     Constructs a WSJT-X HighlightCallsign message
    /// </summary>
    /// <param name="id">The client identifier used to correlate protocol messages.</param>
    /// <param name="callsign">The callsign to highlight in decoded messages.</param>
    /// <param name="backgroundColor">The background color for the highlight.</param>
    /// <param name="foregroundColor">The text color for the highlight.</param>
    /// <param name="highlightLast">Whether to highlight only the most recent decode period.</param>
    public HighlightCallsign(string id, string callsign, QColor backgroundColor, QColor foregroundColor,
        bool highlightLast = false) : base(id, MessageType.HighlightCallsign)
    {
        Callsign = callsign;
        BackgroundColor = backgroundColor;
        ForegroundColor = foregroundColor;
        HighlightLast = highlightLast;
    }

    /// <summary>
    ///     The specified callsign to highlight
    /// </summary>
    public string Callsign { get; set; }

    /// <summary>
    ///     Background color
    /// </summary>
    public QColor BackgroundColor { get; set; }

    /// <summary>
    ///     Foreground color
    /// </summary>
    public QColor ForegroundColor { get; set; }

    /// <summary>
    ///     Highlight in the last  period only
    /// </summary>
    public bool HighlightLast { get; set; }

    #region IWsjtxDirectionIn

    /// <inheritdoc/>
    /// <param name="messageWriter">The writer positioned where the datagram will be serialized.</param>
    public override void WriteMessage(WsjtxMessageWriter messageWriter)
    {
        base.WriteMessage(messageWriter);

        messageWriter.WriteString(Callsign);
        messageWriter.WriteColor(BackgroundColor);
        messageWriter.WriteColor(ForegroundColor);
        messageWriter.WriteBool(HighlightLast);
    }

    #endregion
}
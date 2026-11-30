using System;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxUdpServer
{
    /// <summary>
    /// Opt-in counters for a receive run. Read the counters after shutdown completes.
    /// </summary>
    internal sealed class UdpReceiveDiagnostics
    {
        internal Action<WsjtxMessage, long>? DatagramDecoded { get; set; }
        internal Action<WsjtxMessage, long>? MessageQueued { get; set; }
        internal int SocketReceiveBufferBytes { get; set; }
        internal long Received { get; set; }
        internal long Rejected { get; set; }
        internal long Unsupported;
        internal long Queued { get; set; }
        internal long QueueSaturations { get; set; }
        internal int PeakQueued { get; set; }
        internal long DispatchFailures;
        internal long Dispatched;
        internal long OversizedDatagrams { get; set; }
        internal long OversizedReceiveErrors { get; set; }
        internal long OtherReceiveErrors { get; set; }
    }
}

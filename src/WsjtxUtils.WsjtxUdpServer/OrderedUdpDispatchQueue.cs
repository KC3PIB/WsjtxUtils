using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxUdpServer
{
    /// <summary>
    /// Schedules one message per ready client while sharing a single queue capacity across clients.
    /// </summary>
    internal sealed class OrderedUdpDispatchQueue : IDisposable
    {
        private const int MaxIdleLanes = 32;
        private const int MaxCachedLaneDepth = 64;
        private readonly object _gate = new();
        private readonly Dictionary<(EndPoint? Endpoint, string? Id), Lane> _lanes = new();
        private readonly LinkedList<Lane> _idleLanes = new();
        private readonly Channel<Lane> _ready;
        private readonly SemaphoreSlim _availableSlots;
        private readonly UdpReceiveDiagnostics? _diagnostics;
        private readonly bool _globalOrder;
        private int _queued;
        private bool _completed;

        internal OrderedUdpDispatchQueue(int capacity, int workerCount, UdpReceiveDiagnostics? diagnostics)
        {
            _availableSlots = new SemaphoreSlim(capacity, capacity);
            _diagnostics = diagnostics;
            _globalOrder = workerCount == 1;
            // There is at most one ready entry per lane, and each ready lane holds a reserved message slot.
            _ready = Channel.CreateUnbounded<Lane>(new UnboundedChannelOptions
            {
                SingleReader = _globalOrder,
                AllowSynchronousContinuations = false
            });
        }

        internal bool TryEnqueue(WsjtxMessage message, IPEndPoint endpoint)
        {
            if (!_availableSlots.Wait(0))
                return false;

            EnqueueReserved(message, endpoint);
            return true;
        }

        internal async Task EnqueueAsync(WsjtxMessage message, IPEndPoint endpoint)
        {
            await _availableSlots.WaitAsync().ConfigureAwait(false);
            EnqueueReserved(message, endpoint);
        }

        internal async Task DrainAsync(Func<WsjtxMessage, EndPoint, Task> dispatch)
        {
            ExceptionDispatchInfo? failure = null;
            while (await _ready.Reader.WaitToReadAsync().ConfigureAwait(false))
            {
                while (_ready.Reader.TryRead(out var lane))
                {
                    (WsjtxMessage Message, EndPoint Endpoint) item;
                    lock (_gate)
                    {
                        item = lane.Messages.Dequeue();
                        _queued--;
                    }

                    _availableSlots.Release();
                    try
                    {
                        await dispatch(item.Message, item.Endpoint).ConfigureAwait(false);
                    }
                    catch (Exception exception)
                    {
                        // Keep draining so the producer can release its final admission wait.
                        failure ??= ExceptionDispatchInfo.Capture(exception);
                    }
                    finally
                    {
                        FinishMessage(lane);
                    }
                }
            }

            failure?.Throw();
        }

        internal void Complete()
        {
            lock (_gate)
            {
                _completed = true;
                foreach (var lane in _idleLanes)
                    _lanes.Remove(lane.Key);
                _idleLanes.Clear();

                if (_lanes.Count == 0)
                    _ready.Writer.TryComplete();
            }
        }

        public void Dispose() => _availableSlots.Dispose();

        private void EnqueueReserved(WsjtxMessage message, IPEndPoint endpoint)
        {
            (EndPoint? Endpoint, string? Id) key = _globalOrder ? default : (endpoint, message.Id);
            lock (_gate)
            {
                var schedule = false;
                if (!_lanes.TryGetValue(key, out var lane))
                {
                    // Keep the dictionary key independent of the mutable endpoint passed to handlers.
                    if (!_globalOrder)
                        key.Endpoint = CopyEndpoint(endpoint);

                    lane = new Lane(key);
                    _lanes.Add(key, lane);
                    schedule = true;
                }
                else if (lane.IdleNode is { List: not null } idleNode)
                {
                    _idleLanes.Remove(idleNode);
                    schedule = true;
                }

                lane.Messages.Enqueue((message, endpoint));
                if (lane.Messages.Count > MaxCachedLaneDepth)
                    lane.CanCache = false;
                _queued++;
                if (schedule)
                    _ready.Writer.TryWrite(lane);

                if (_diagnostics is not null)
                {
                    _diagnostics.MessageQueued?.Invoke(message, Stopwatch.GetTimestamp());
                    _diagnostics.Queued++;
                    _diagnostics.PeakQueued = Math.Max(_diagnostics.PeakQueued, _queued);
                }
            }
        }

        private static IPEndPoint CopyEndpoint(IPEndPoint endpoint)
        {
            var address = endpoint.Address;
            var bytes = address.GetAddressBytes();
            var copy = bytes.Length == 4 ? new IPAddress(bytes) : new IPAddress(bytes, address.ScopeId);
            return new IPEndPoint(copy, endpoint.Port);
        }

        private void FinishMessage(Lane lane)
        {
            lock (_gate)
            {
                if (lane.Messages.Count > 0)
                {
                    // Return the lane to the tail so another ready client can get a turn.
                    _ready.Writer.TryWrite(lane);
                    return;
                }

                // Retain small idle lanes for recurring peers. Release burst-sized queues and old identities.
                if (!_completed && lane.CanCache)
                {
                    if (_idleLanes.Count == MaxIdleLanes)
                    {
                        _lanes.Remove(_idleLanes.First!.Value.Key);
                        _idleLanes.RemoveFirst();
                    }

                    lane.IdleNode ??= new LinkedListNode<Lane>(lane);
                    _idleLanes.AddLast(lane.IdleNode);
                }
                else
                {
                    _lanes.Remove(lane.Key);
                    if (_completed && _lanes.Count == 0)
                        _ready.Writer.TryComplete();
                }
            }
        }

        private sealed class Lane
        {
            internal Lane((EndPoint? Endpoint, string? Id) key) => Key = key;

            internal (EndPoint? Endpoint, string? Id) Key { get; }
            internal Queue<(WsjtxMessage Message, EndPoint Endpoint)> Messages { get; } = new();
            internal LinkedListNode<Lane>? IdleNode { get; set; }
            internal bool CanCache { get; set; } = true;
        }
    }
}

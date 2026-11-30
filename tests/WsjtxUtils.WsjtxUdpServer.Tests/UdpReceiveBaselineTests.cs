using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WsjtxUtils.WsjtxMessages;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxUdpServer.Tests
{
    [TestClass]
    public sealed class UdpReceiveBaselineTests
    {
        public TestContext TestContext { get; set; } = null!;

        [TestMethod]
        public async Task ReceiveDiagnostics_ValidAndMalformedDatagrams_AccountsForEachReceive()
        {
            var handler = new BaselineHandler(1, 0, 0);
            var diagnostics = new UdpReceiveDiagnostics();
            using var server = StartServer(handler, diagnostics);
            using var sender = new UdpClient(AddressFamily.InterNetwork);

            // An invalid header remains invalid even if the OS truncates the datagram.
            var malformed = new byte[1];
            var oversized = new byte[WsjtxUdpServer.DefaultMtu + 64];
            await sender.SendAsync(malformed, malformed.Length, server.LocalEndpoint);
            await sender.SendAsync(oversized, oversized.Length, server.LocalEndpoint);

            // A valid packet from the same sender marks the end of the probe.
            var payload = CreateDecode("baseline", 0);
            handler.MarkSent(0);
            await sender.SendAsync(payload, payload.Length, server.LocalEndpoint);

            await WaitForDispatchAsync(handler, 1);
            await server.StopAsync();

            Assert.AreEqual(1L, diagnostics.Dispatched);
            Assert.AreEqual(2L, diagnostics.Rejected + diagnostics.OversizedReceiveErrors);
            Assert.AreEqual(diagnostics.Received, diagnostics.Dispatched + diagnostics.Rejected);
            Assert.AreEqual(0L, diagnostics.OtherReceiveErrors);
            Assert.AreEqual(1, handler.Completed);
        }

        [TestMethod]
        [TestCategory("UdpBaseline")]
        [DataRow("single-client burst", 1, 64, 0, 0, 0)]
        [DataRow("multi-client burst", 4, 64, 0, 0, 0)]
        [DataRow("paced async handlers", 4, 128, 20, 0, 10)]
        [DataRow("multi-client blocking burst", 4, 32, 0, 1, 10)]
        [DataRow("multi-client blocking burst", 4, 64, 0, 1, 10)]
        [DataRow("multi-client blocking burst", 4, 1024, 0, 1, 10)]
        [DataRow("multi-client blocking burst", 4, 2048, 0, 1, 10)]
        public Task ReceiveBurst_MeasuresLossAndHandlerLatency(string scenario, int clients, int packetsPerClient,
            int pauseMilliseconds, int blockingMilliseconds, int asyncMilliseconds) =>
            MeasureBurstAsync(scenario, clients, packetsPerClient, pauseMilliseconds, blockingMilliseconds, asyncMilliseconds);

        [TestMethod]
        [TestCategory("UdpBaseline")]
        [TestCategory("UdpAcceptance")]
        [DataRow("multi-client async burst", 0)]
        [DataRow("multi-client blocking burst", 1)]
        public Task ReceiveBurst_TargetWorkload_MeetsDefaultAcceptanceGate(string scenario, int blockingMilliseconds) =>
            MeasureBurstAsync(scenario, 4, 512, 0, blockingMilliseconds, 10);

        private async Task MeasureBurstAsync(string scenario, int clients, int packetsPerClient,
            int pauseMilliseconds, int blockingMilliseconds, int asyncMilliseconds)
        {
            if (Environment.GetEnvironmentVariable("WSJTX_RUN_UDP_BASELINE") != "1")
                Assert.Inconclusive("Set WSJTX_RUN_UDP_BASELINE=1 to run the local burst measurement.");

            var trialCount = int.Parse(Environment.GetEnvironmentVariable("WSJTX_UDP_TRIALS") ?? "3");
            Assert.IsTrue(trialCount > 0);
            for (var trial = 1; trial <= trialCount; trial++)
            {
                var expected = clients * packetsPerClient;
                var handler = new BaselineHandler(expected, blockingMilliseconds, asyncMilliseconds);
                var diagnostics = new UdpReceiveDiagnostics();
                using var server = StartServer(handler, diagnostics);
                var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var senders = new Task[clients];
                for (var client = 0; client < clients; client++)
                {
                    var clientIndex = client;
                    senders[client] = SendAsync(clientIndex, clientIndex * packetsPerClient, packetsPerClient, pauseMilliseconds, server.LocalEndpoint,
                        handler, ready.Task);
                }

                var sendTimer = Stopwatch.StartNew();
                ready.SetResult(true);
                await Task.WhenAll(senders);
                sendTimer.Stop();

                await WaitForDispatchAsync(handler, expected);
                await server.StopAsync();

                var latency = handler.GetLatencies();
                TestContext.WriteLine(FormattableString.Invariant(
                    $"scenario={scenario}, trial={trial}, sent={expected}, sendMs={sendTimer.Elapsed.TotalMilliseconds:F1}, socketBufferBytes={diagnostics.SocketReceiveBufferBytes}"));
                TestContext.WriteLine(
                    $"received={diagnostics.Received}, rejected={diagnostics.Rejected}, unsupported={diagnostics.Unsupported}, oversizedDatagrams={diagnostics.OversizedDatagrams}, oversizedErrors={diagnostics.OversizedReceiveErrors}, receiveErrors={diagnostics.OtherReceiveErrors}");
                TestContext.WriteLine(
                    $"queued={diagnostics.Queued}, peakQueued={diagnostics.PeakQueued}, saturations={diagnostics.QueueSaturations}, dispatchFailures={diagnostics.DispatchFailures}");
                TestContext.WriteLine(
                    $"dispatched={diagnostics.Dispatched}, unique={latency.Dispatch.Length}, completed={handler.Completed}, missing={expected - latency.Dispatch.Length}, peakActive={handler.PeakActive}");
                TestContext.WriteLine(FormattableString.Invariant(
                    $"sendToDispatchMs={Percentiles(latency.Dispatch)}, handlerMs={Percentiles(latency.Handler)}"));

                Assert.AreEqual(diagnostics.Received, diagnostics.Rejected + diagnostics.Unsupported + diagnostics.Dispatched + diagnostics.DispatchFailures);
                Assert.AreEqual(0L, diagnostics.Rejected + diagnostics.Unsupported + diagnostics.OversizedReceiveErrors +
                    diagnostics.OtherReceiveErrors + diagnostics.DispatchFailures);
                Assert.AreEqual(diagnostics.Dispatched, (long)latency.Dispatch.Length);
                Assert.AreEqual(latency.Dispatch.Length, handler.Completed);
                var configured = GetReceiveOptions();
                var options = configured ?? new WsjtxUdpReceiveOptions();
                Assert.IsTrue(handler.PeakActive <= options.MaxConcurrentHandlers);
                Assert.IsTrue(diagnostics.PeakQueued <= options.DispatchQueueCapacity);
                if (configured is null && clients == 4 && packetsPerClient == 512)
                    Assert.AreEqual(expected, handler.Completed, "The default server lost packets in the target burst.");

            }
        }

        [TestMethod]
        public async Task BatchSink_WithoutFullBatch_FlushesOnTimeoutAndCompletion()
        {
            var writes = new List<int>();
            var firstWrite = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var sink = new BaselineBatchSink(capacity: 2, batchSize: 4, flushWindow: TimeSpan.FromMilliseconds(5),
                simulatedWriteMilliseconds: 1, recordCompletion: (sequence, timestamp) =>
                {
                    writes.Add(sequence);
                    firstWrite.TrySetResult(true);
                });

            try
            {
                await sink.EnqueueAsync(0);
                Assert.AreSame(firstWrite.Task, await Task.WhenAny(firstWrite.Task, Task.Delay(TimeSpan.FromSeconds(5))));
                await sink.EnqueueAsync(1);
                await sink.EnqueueAsync(2);
            }
            finally
            {
                await sink.CompleteAsync();
            }

            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, writes);
            Assert.IsTrue(sink.BatchCount is 2 or 3);
        }

        [TestMethod]
        [TestCategory("UdpBatching")]
        [DataRow(false, false)]
        [DataRow(false, true)]
        [DataRow(true, false)]
        [DataRow(true, true)]
        public async Task ReceiveBurst_InlineAndBatchedWrites_ReportsDispatchAndCompletion(bool skewed, bool batched)
        {
            if (Environment.GetEnvironmentVariable("WSJTX_RUN_UDP_BATCHING") != "1")
                Assert.Inconclusive("Set WSJTX_RUN_UDP_BATCHING=1 to run the local batching experiment.");

            var fileBacked = Environment.GetEnvironmentVariable("WSJTX_UDP_BATCH_SINK") == "file";
            var packetCounts = skewed ? new[] { 1536, 172, 170, 170 } : new[] { 512, 512, 512, 512 };
            var trialCount = int.Parse(Environment.GetEnvironmentVariable("WSJTX_UDP_TRIALS") ?? "3");
            Assert.IsTrue(trialCount > 0);
            var options = GetReceiveOptions() ?? new WsjtxUdpReceiveOptions();

            for (var trial = 1; trial <= trialCount; trial++)
            {
                var expected = packetCounts.Sum();
                var handler = new BaselineHandler(expected, 0, 10);
                var receivedAt = new long[expected];
                var queuedAt = new long[expected];
                var diagnostics = new UdpReceiveDiagnostics
                {
                    DatagramDecoded = (message, timestamp) => receivedAt[(int)((Decode)message).Time] = timestamp,
                    MessageQueued = (message, timestamp) => queuedAt[(int)((Decode)message).Time] = timestamp
                };

                var directory = fileBacked ? Path.Combine(Path.GetTempPath(), $"wsjtx-journal-{Guid.NewGuid():N}") : null;
                var journalPaths = directory is null ? null : Enumerable.Range(0, packetCounts.Length)
                    .Select(index => Path.Combine(directory, $"client-{index}.bin")).ToArray();

                try
                {
                    if (directory is not null)
                        Directory.CreateDirectory(directory);

                    try
                    {
                        handler.ConfigureDownstream(packetCounts, batched, journalPaths);
                        using var server = StartServer(handler, diagnostics);
                        try
                        {
                            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                            var senders = new Task[packetCounts.Length];
                            var offset = 0;
                            for (var index = 0; index < packetCounts.Length; index++)
                            {
                                senders[index] = SendAsync(index, offset, packetCounts[index], 0, server.LocalEndpoint,
                                    handler, ready.Task);
                                offset += packetCounts[index];
                            }

                            ready.SetResult(true);
                            await Task.WhenAll(senders);
                            await WaitForDispatchAsync(handler, expected);
                        }
                        finally
                        {
                            await server.StopAsync();
                        }
                    }
                    finally
                    {
                        await handler.CompleteDownstreamAsync();
                    }

                    TestContext.WriteLine(
                        $"profile={(skewed ? "skewed" : "balanced")}, sink={(batched ? "batched" : "inline")}, storage={(fileBacked ? "file" : "simulated")}, trial={trial}, sent={expected}, received={diagnostics.Received}, queued={diagnostics.Queued}, flushed={handler.DownstreamCompleted}, writes={handler.WriteCount}, retries={handler.RetryCount}, peakQueued={diagnostics.PeakQueued}, peakActive={handler.PeakActive}, socketBufferBytes={diagnostics.SocketReceiveBufferBytes}");
                    TestContext.WriteLine(handler.DescribeStages(receivedAt, queuedAt, 0, expected));
                    if (skewed)
                    {
                        TestContext.WriteLine("busy=" + handler.DescribeStages(receivedAt, queuedAt, 0, packetCounts[0]));
                        TestContext.WriteLine("quiet=" + handler.DescribeStages(receivedAt, queuedAt, packetCounts[0],
                            expected - packetCounts[0]));
                    }

                    Assert.AreEqual((long)expected, diagnostics.Received);
                    Assert.AreEqual((long)expected, diagnostics.Queued);
                    Assert.AreEqual((long)expected, diagnostics.Dispatched);
                    Assert.AreEqual(expected, handler.Completed);
                    Assert.AreEqual(expected, handler.DownstreamCompleted);
                    Assert.IsTrue(handler.PeakActive <= options.MaxConcurrentHandlers);
                    Assert.IsTrue(diagnostics.PeakQueued <= options.DispatchQueueCapacity);
                    Assert.IsTrue(handler.HasValidOrder(receivedAt, queuedAt));
                    if (journalPaths is not null)
                    {
                        var offset = 0;
                        for (var index = 0; index < journalPaths.Length; index++)
                        {
                            CollectionAssert.AreEqual(Enumerable.Range(offset, packetCounts[index]).ToArray(),
                                BaselineFileJournal.ReadRecords(journalPaths[index]));
                            offset += packetCounts[index];
                        }
                    }
                }
                finally
                {
                    if (directory is not null && Directory.Exists(directory))
                        Directory.Delete(directory, recursive: true);
                }
            }
        }

        private static WsjtxUdpReceiveOptions? GetReceiveOptions()
        {
            var buffer = Environment.GetEnvironmentVariable("WSJTX_UDP_RECEIVE_BUFFER_BYTES");
            var capacity = Environment.GetEnvironmentVariable("WSJTX_UDP_DISPATCH_CAPACITY");
            var workers = Environment.GetEnvironmentVariable("WSJTX_UDP_DISPATCH_WORKERS");
            if (buffer is null && capacity is null && workers is null)
                return null;

            return new WsjtxUdpReceiveOptions(
                buffer is null ? WsjtxUdpReceiveOptions.DefaultSocketReceiveBufferSize : int.Parse(buffer),
                capacity is null ? WsjtxUdpReceiveOptions.DefaultDispatchQueueCapacity : int.Parse(capacity),
                workers is null ? WsjtxUdpReceiveOptions.DefaultMaxConcurrentHandlers : int.Parse(workers));
        }

        private static WsjtxUdpServer StartServer(BaselineHandler handler, UdpReceiveDiagnostics diagnostics)
        {
            int port;
            using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                port = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;

            var options = GetReceiveOptions();
            var server = options is null
                ? new WsjtxUdpServer(handler, IPAddress.Loopback, port)
                : new WsjtxUdpServer(options, handler, IPAddress.Loopback, port);
            server.ReceiveDiagnostics = diagnostics;
            server.Start();
            return server;
        }

        private static async Task SendAsync(int client, int sequenceStart, int packetCount, int pauseMilliseconds,
            IPEndPoint endpoint,
            BaselineHandler handler, Task ready)
        {
            using var sender = new UdpClient(AddressFamily.InterNetwork);
            var clientId = $"baseline-{client}";
            var payloads = new byte[packetCount][];
            for (var index = 0; index < packetCount; index++)
                payloads[index] = CreateDecode(clientId, sequenceStart + index);

            await ready.ConfigureAwait(false);
            for (var index = 0; index < packetCount; index++)
            {
                var payload = payloads[index];
                handler.MarkSent(sequenceStart + index);
                var sent = await sender.SendAsync(payload, payload.Length, endpoint).ConfigureAwait(false);
                Assert.AreEqual(payload.Length, sent);

                if (pauseMilliseconds > 0 && (index + 1) % 8 == 0 && index + 1 < packetCount)
                    await Task.Delay(pauseMilliseconds).ConfigureAwait(false);
            }
        }

        private static byte[] CreateDecode(string clientId, int sequence)
        {
            var buffer = new byte[128];
            var writer = new WsjtxMessageWriter(buffer);
            writer.WriteUInt32(WsjtxConstants.MagicNumber);
            writer.WriteUInt32((uint)SchemaVersion.Version3);
            writer.WriteUInt32((uint)MessageType.Decode);
            writer.WriteString(clientId);
            writer.WriteBool(true);
            writer.WriteUInt32((uint)sequence);
            writer.WriteInt32(-17);
            writer.WriteDouble(0.2);
            writer.WriteUInt32(1500);
            writer.WriteString("~");
            writer.WriteString("CQ K1ABC FN42");
            writer.WriteBool(false);
            writer.WriteBool(false);
            return buffer.Take(writer.Position).ToArray();
        }

        private static async Task WaitForDispatchAsync(BaselineHandler handler, int expected)
        {
            var deadline = Stopwatch.StartNew();
            var quiet = Stopwatch.StartNew();
            var previous = handler.Completed;
            while (previous < expected && quiet.ElapsedMilliseconds < 750)
            {
                Assert.IsTrue(deadline.Elapsed < TimeSpan.FromSeconds(45), "Dispatch did not settle within 45 seconds.");
                await Task.Delay(25);
                var completed = handler.Completed;
                if (completed != previous)
                {
                    previous = completed;
                    quiet.Restart();
                }
            }
        }

        private static string Percentiles(double[] values)
        {
            if (values.Length == 0)
                return "n/a";

            Array.Sort(values);
            return FormattableString.Invariant(
                $"p50:{AtPercentile(0.50):F2}/p95:{AtPercentile(0.95):F2}/p99:{AtPercentile(0.99):F2}");
            double AtPercentile(double fraction) => values[(int)Math.Ceiling(fraction * values.Length) - 1];
        }

        private sealed class BaselineHandler : WsjtxUdpServerBaseAsyncMessageHandler
        {
            private readonly long[] _sentAt;
            private readonly long[] _startedAt;
            private readonly long[] _completedAt;
            private readonly long[] _writtenAt;
            private BaselineBatchSink?[]? _batchSinks;
            private BaselineFileJournal?[]? _journals;
            private int[]? _clientBySequence;
            private readonly int _blockingMilliseconds;
            private readonly int _asyncMilliseconds;
            private int _active;
            private int _peakActive;
            private int _completed;

            internal BaselineHandler(int packetCount, int blockingMilliseconds, int asyncMilliseconds)
            {
                _sentAt = new long[packetCount];
                _startedAt = new long[packetCount];
                _completedAt = new long[packetCount];
                _writtenAt = new long[packetCount];
                _blockingMilliseconds = blockingMilliseconds;
                _asyncMilliseconds = asyncMilliseconds;
            }

            internal int Completed => Volatile.Read(ref _completed);
            internal int PeakActive => Volatile.Read(ref _peakActive);

            internal int DownstreamCompleted => _writtenAt.Count(timestamp => timestamp != 0);
            internal int WriteCount => _journals?.Sum(journal => journal?.FlushCount ?? 0) ??
                _batchSinks?.Sum(sink => sink?.BatchCount ?? 0) ?? DownstreamCompleted;
            internal int RetryCount => _journals?.Sum(journal => journal?.RetryCount ?? 0) ?? 0;

            internal void ConfigureDownstream(int[] packetCounts, bool batched, string[]? journalPaths)
            {
                if (!batched && journalPaths is null)
                    return;

                const int batchSize = 32;
                _batchSinks = batched ? new BaselineBatchSink[packetCounts.Length] : null;
                _journals = journalPaths is null ? null : new BaselineFileJournal[packetCounts.Length];
                _clientBySequence = new int[_sentAt.Length];
                var offset = 0;
                for (var index = 0; index < packetCounts.Length; index++)
                {
                    BaselineFileJournal? journal = null;
                    if (journalPaths is not null)
                    {
                        journal = new BaselineFileJournal(journalPaths[index], batchSize);
                        _journals![index] = journal;
                    }

                    if (_batchSinks is not null)
                        _batchSinks[index] = new BaselineBatchSink(capacity: 256, batchSize: batchSize,
                            flushWindow: TimeSpan.FromMilliseconds(5), simulatedWriteMilliseconds: _asyncMilliseconds,
                            recordCompletion: RecordWrite, append: journal is null ? null : journal.Append);
                    for (var sequence = offset; sequence < offset + packetCounts[index]; sequence++)
                        _clientBySequence[sequence] = index;
                    offset += packetCounts[index];
                }
            }

            internal async Task CompleteDownstreamAsync()
            {
                try
                {
                    if (_batchSinks is not null)
                        await Task.WhenAll(_batchSinks.Select(sink => sink?.CompleteAsync() ?? Task.CompletedTask))
                            .ConfigureAwait(false);
                }
                finally
                {
                    if (_journals is not null)
                    {
                        foreach (var journal in _journals)
                            journal?.Dispose();
                    }
                }
            }

            private void RecordWrite(int sequence, long timestamp) => _writtenAt[sequence] = timestamp;

            internal string DescribeStages(long[] receivedAt, long[] queuedAt, int offset, int length)
            {
                var sequences = Enumerable.Range(offset, length).Where(index => _writtenAt[index] != 0).ToArray();
                double[] Between(long[] from, long[] to) => sequences
                    .Select(index => (to[index] - from[index]) * (1000.0 / Stopwatch.Frequency)).ToArray();

                return $"sendToReceiveMs={Percentiles(Between(_sentAt, receivedAt))}, " +
                       $"receiveToQueueMs={Percentiles(Between(receivedAt, queuedAt))}, " +
                       $"queueToDispatchMs={Percentiles(Between(queuedAt, _startedAt))}, " +
                       $"sendToDispatchMs={Percentiles(Between(_sentAt, _startedAt))}, " +
                       $"sendToFlushMs={Percentiles(Between(_sentAt, _writtenAt))}";
            }

            internal bool HasValidOrder(long[] receivedAt, long[] queuedAt)
            {
                for (var index = 0; index < _sentAt.Length; index++)
                {
                    if (receivedAt[index] < _sentAt[index] || queuedAt[index] < receivedAt[index] ||
                        _startedAt[index] < queuedAt[index] || _writtenAt[index] < _startedAt[index])
                        return false;
                }

                return true;
            }

            internal void MarkSent(int sequence) => Volatile.Write(ref _sentAt[sequence], Stopwatch.GetTimestamp());

            public override async Task HandleDecodeMessageAsync(WsjtxUdpServer server, Decode message, EndPoint endPoint,
                CancellationToken cancellationToken = default)
            {
                var sequence = (int)message.Time;
                var started = Stopwatch.GetTimestamp();
                if (Interlocked.CompareExchange(ref _startedAt[sequence], started, 0) != 0)
                    return;

                var active = Interlocked.Increment(ref _active);
                var peak = Volatile.Read(ref _peakActive);
                while (active > peak)
                {
                    var previous = Interlocked.CompareExchange(ref _peakActive, active, peak);
                    if (previous == peak)
                        break;

                    peak = previous;
                }

                try
                {
                    if (_blockingMilliseconds > 0)
                        Thread.Sleep(_blockingMilliseconds);
                    if (_batchSinks is not null)
                    {
                        await _batchSinks[_clientBySequence![sequence]]!.EnqueueAsync(sequence).ConfigureAwait(false);
                    }
                    else
                    {
                        if (_journals is not null)
                            _journals[_clientBySequence![sequence]]!.Append(sequence);
                        else if (_asyncMilliseconds > 0)
                            await Task.Delay(_asyncMilliseconds).ConfigureAwait(false);
                        RecordWrite(sequence, Stopwatch.GetTimestamp());
                    }
                }
                finally
                {
                    _completedAt[sequence] = Stopwatch.GetTimestamp();
                    Interlocked.Decrement(ref _active);
                    Interlocked.Increment(ref _completed);
                }
            }

            internal (double[] Dispatch, double[] Handler) GetLatencies()
            {
                var sequences = Enumerable.Range(0, _startedAt.Length).Where(index => _startedAt[index] != 0).ToArray();
                var millisecondsPerTick = 1000.0 / Stopwatch.Frequency;
                return (sequences.Select(index => (_startedAt[index] - Volatile.Read(ref _sentAt[index])) *
                         millisecondsPerTick).ToArray(),
                    sequences.Select(index => (_completedAt[index] - _startedAt[index]) * millisecondsPerTick).ToArray());
            }
        }
    }
}

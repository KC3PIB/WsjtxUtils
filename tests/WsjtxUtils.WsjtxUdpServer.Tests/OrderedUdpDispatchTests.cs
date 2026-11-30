using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WsjtxUtils.WsjtxMessages;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxUdpServer.Tests
{
    [TestClass]
    public sealed class OrderedUdpDispatchTests
    {
        [TestMethod]
        public async Task StopAsync_WithSaturatedQueue_DrainsInReceiveOrderAndAllowsRestart()
        {
            var handler = new GatedHandler();
            var logger = new SaturationLogger();
            var diagnostics = new UdpReceiveDiagnostics();
            int port;
            using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                port = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;

            var options = new WsjtxUdpReceiveOptions(socketReceiveBufferSize: 32768, dispatchQueueCapacity: 1, maxConcurrentHandlers: 1);
            using var server = new WsjtxUdpServer(options, handler, IPAddress.Loopback, port, logger: logger)
            {
                ReceiveDiagnostics = diagnostics
            };
            using var sender = new UdpClient(AddressFamily.InterNetwork);
            server.Start();
            try
            {
                await SendAsync(new Heartbeat("peer", "3.2.0", "test"), sender, server.LocalEndpoint);
                await CompleteWithinTimeout(handler.Entered.Task);
                await SendAsync(new Clear("peer", ClearWindow.BandActivity), sender, server.LocalEndpoint);
                await SendAsync(new Close("peer"), sender, server.LocalEndpoint);
                await CompleteWithinTimeout(logger.Saturated.Task);

                var shutdown = server.StopAsync();
                await CompleteWithinTimeout(handler.Canceled.Task);
                Assert.IsFalse(shutdown.IsCompleted);
                handler.Release.TrySetResult(true);
                await CompleteWithinTimeout(shutdown);

                CollectionAssert.AreEqual(new[] { MessageType.Heartbeat, MessageType.Clear, MessageType.Close },
                    handler.Handled);
                Assert.AreEqual(3L, diagnostics.Queued);
                Assert.AreEqual(3L, diagnostics.Dispatched);
                Assert.AreEqual(1L, diagnostics.QueueSaturations);
                Assert.AreEqual(1, diagnostics.PeakQueued);
                Assert.AreEqual(server.SocketReceiveBufferSize, diagnostics.SocketReceiveBufferBytes);

                server.ReceiveDiagnostics = new UdpReceiveDiagnostics();
                server.Start();
                await SendAsync(new Heartbeat("peer", "3.2.0", "test"), sender, server.LocalEndpoint);
                await CompleteWithinTimeout(handler.Restarted.Task);
                await CompleteWithinTimeout(server.StopAsync());
                Assert.AreEqual(4, handler.Handled.Count);
                Assert.AreEqual(MessageType.Heartbeat, handler.Handled[3]);
                Assert.AreEqual(1L, server.ReceiveDiagnostics.Dispatched);
            }
            finally
            {
                handler.Release.TrySetResult(true);
                await CompleteWithinTimeout(server.StopAsync());
            }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task ClientLanes_WithBlockedHandlers_PreservePeerOrderAndGlobalBounds(bool shareEndpoint)
        {
            var diagnostics = new UdpReceiveDiagnostics();
            using var queue = new OrderedUdpDispatchQueue(2, 2, diagnostics);
            var started = new TaskCompletionSource<bool>[5];
            var release = new TaskCompletionSource<bool>[5];
            for (var index = 0; index < started.Length; index++)
            {
                started[index] = new(TaskCreationOptions.RunContinuationsAsynchronously);
                release[index] = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            async Task DispatchAsync(WsjtxMessage message, EndPoint endpoint)
            {
                var sequence = (int)((Decode)message).Time;
                started[sequence].TrySetResult(true);
                await release[sequence].Task.ConfigureAwait(false);
            }

            var workers = Task.WhenAll(queue.DrainAsync(DispatchAsync), queue.DrainAsync(DispatchAsync));
            var peerA = new IPEndPoint(IPAddress.Loopback, 12301);
            var peerB = new IPEndPoint(IPAddress.Loopback, shareEndpoint ? 12301 : 12302);
            var peerC = new IPEndPoint(IPAddress.Loopback, 12303);
            var secondId = shareEndpoint ? "client-b" : "client-a";
            try
            {
                Assert.IsTrue(queue.TryEnqueue(new Decode { Id = "client-a", Time = 0 }, peerA));
                await CompleteWithinTimeout(started[0].Task);
                Assert.IsTrue(queue.TryEnqueue(new Decode { Id = secondId, Time = 1 }, peerB));
                await CompleteWithinTimeout(started[1].Task);

                Assert.IsTrue(queue.TryEnqueue(new Decode { Id = "client-a", Time = 2 }, peerA));
                Assert.IsTrue(queue.TryEnqueue(new Decode { Id = "client-c", Time = 3 }, peerC));
                Assert.IsFalse(queue.TryEnqueue(new Decode { Id = "client-a", Time = 4 }, peerA));
                var waiting = queue.EnqueueAsync(new Decode { Id = "client-a", Time = 4 }, peerA);
                Assert.IsFalse(waiting.IsCompleted);
                Assert.IsFalse(started[2].Task.IsCompleted);
                Assert.IsFalse(started[3].Task.IsCompleted);

                release[1].TrySetResult(true);
                await CompleteWithinTimeout(started[3].Task);
                await CompleteWithinTimeout(waiting);
                Assert.IsFalse(started[2].Task.IsCompleted);
                Assert.IsFalse(started[4].Task.IsCompleted);

                queue.Complete();
                release[0].TrySetResult(true);
                await CompleteWithinTimeout(started[2].Task);
                Assert.IsFalse(started[4].Task.IsCompleted);
                release[2].TrySetResult(true);
                await CompleteWithinTimeout(started[4].Task);

                Assert.AreEqual(5L, diagnostics.Queued);
                Assert.AreEqual(2, diagnostics.PeakQueued);
            }
            finally
            {
                foreach (var gate in release)
                    gate.TrySetResult(true);
                queue.Complete();
                await CompleteWithinTimeout(workers);
            }
        }

        [TestMethod]
        public async Task ClientLane_WhenHandlerChangesEndpoint_StillDrainsInOrder()
        {
            using var queue = new OrderedUdpDispatchQueue(2, 2, null);
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var next = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            async Task DispatchAsync(WsjtxMessage message, EndPoint endpoint)
            {
                if (((Decode)message).Time == 0)
                {
                    ((IPEndPoint)endpoint).Port = 12302;
                    entered.SetResult(true);
                    await release.Task.ConfigureAwait(false);
                }
                else
                {
                    next.SetResult(true);
                }
            }

            var workers = Task.WhenAll(queue.DrainAsync(DispatchAsync), queue.DrainAsync(DispatchAsync));
            try
            {
                Assert.IsTrue(queue.TryEnqueue(new Decode { Id = "peer", Time = 0 },
                    new IPEndPoint(IPAddress.Loopback, 12301)));
                await CompleteWithinTimeout(entered.Task);
                Assert.IsTrue(queue.TryEnqueue(new Decode { Id = "peer", Time = 1 },
                    new IPEndPoint(IPAddress.Loopback, 12301)));
                Assert.IsFalse(next.Task.IsCompleted);
            }
            finally
            {
                queue.Complete();
                release.TrySetResult(true);
                await CompleteWithinTimeout(workers);
            }

            await CompleteWithinTimeout(next.Task);
        }

        [TestMethod]
        public async Task DrainAsync_DispatchFailure_StillDrainsAcceptedMessages()
        {
            using var queue = new OrderedUdpDispatchQueue(2, 1, null);
            var peer = new IPEndPoint(IPAddress.Loopback, 12301);
            Assert.IsTrue(queue.TryEnqueue(new Decode { Time = 0 }, peer));
            Assert.IsTrue(queue.TryEnqueue(new Decode { Time = 1 }, peer));
            queue.Complete();
            var handled = false;

            Task DispatchAsync(WsjtxMessage message, EndPoint endpoint)
            {
                if (((Decode)message).Time == 0)
                    throw new InvalidOperationException("Test dispatch failure.");

                handled = true;
                return Task.CompletedTask;
            }

            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => CompleteWithinTimeout(queue.DrainAsync(DispatchAsync)));
            Assert.IsTrue(handled);
        }

        [TestMethod]
        public void ReceiveOptions_InvalidSizes_ThrowArgumentOutOfRangeException()
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WsjtxUdpReceiveOptions(socketReceiveBufferSize: -1));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WsjtxUdpReceiveOptions(dispatchQueueCapacity: -1));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WsjtxUdpReceiveOptions(maxConcurrentHandlers: 0));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WsjtxUdpReceiveOptions(dispatchQueueCapacity: 0));
        }

        private static async Task SendAsync<T>(T message, UdpClient sender, IPEndPoint endpoint)
            where T : WsjtxMessage, IWsjtxDirectionIn
        {
            var buffer = new byte[128];
            var length = message.WriteMessageTo(buffer);
            Assert.AreEqual(length, await sender.SendAsync(buffer, length, endpoint));
        }

        private static async Task CompleteWithinTimeout(Task task)
        {
            Assert.AreSame(task, await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5))));
            await task;
        }

        private sealed class GatedHandler : WsjtxUdpServerBaseAsyncMessageHandler
        {
            internal List<MessageType> Handled { get; } = new();
            internal TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal TaskCompletionSource<bool> Canceled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal TaskCompletionSource<bool> Restarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public override async Task HandleHeartbeatMessageAsync(WsjtxUdpServer server, Heartbeat message,
                EndPoint endPoint, CancellationToken cancellationToken = default)
            {
                Handled.Add(message.MessageType);
                if (Entered.TrySetResult(true))
                {
                    using var registration = cancellationToken.Register(() => Canceled.TrySetResult(true));
                    await Release.Task.ConfigureAwait(false);
                }
                else
                {
                    Restarted.TrySetResult(true);
                }
            }

            public override Task HandleClearMessageAsync(WsjtxUdpServer server, Clear message, EndPoint endPoint,
                CancellationToken cancellationToken = default)
            {
                Handled.Add(message.MessageType);
                return Task.CompletedTask;
            }

            public override Task HandleClosedMessageAsync(WsjtxUdpServer server, Close message, EndPoint endPoint,
                CancellationToken cancellationToken = default)
            {
                Handled.Add(message.MessageType);
                return Task.CompletedTask;
            }
        }

        private sealed class SaturationLogger : ILogger<WsjtxUdpServer>
        {
            internal TaskCompletionSource<bool> Saturated { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (logLevel == LogLevel.Warning && formatter(state, exception).StartsWith("UDP dispatch queue", StringComparison.Ordinal))
                    Saturated.TrySetResult(true);
            }
        }
    }
}

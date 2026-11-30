using System;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using WsjtxUtils.WsjtxMessages;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxUdpServer.Tests
{
    [TestClass]
    [ExcludeFromCodeCoverage]
    public class WsjtxUdpServerTests
    {
        [TestMethod]
        [DataRow(false, false, false, false)]
        [DataRow(false, true, false, false)]
        [DataRow(false, false, true, false)]
        [DataRow(true, false, false, false)]
        [DataRow(true, false, false, true)]
        public async Task ReceiveLoop_WhenHandlerFaults_CountsFailureAndContinuesDispatch(bool faultImmediately,
            bool bindAny, bool differentPeer, bool throwSynchronously)
        {
            var failure = new InvalidOperationException("Handler failed.");
            var firstMessage = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pendingHandler = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var secondQueued = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var nextMessage = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var logger = new ErrorLogger();
            var handler = new Mock<IWsjtxUdpMessageHandler>();
            handler.SetupSequence(target => target.HandleHeartbeatMessageAsync(
                    It.IsAny<WsjtxUdpServer>(), It.IsAny<Heartbeat>(), It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns(() =>
                {
                    firstMessage.TrySetResult(true);
                    if (throwSynchronously)
                        throw failure;
                    return faultImmediately ? Task.FromException(failure) : pendingHandler.Task;
                })
                .Returns(() =>
                {
                    nextMessage.TrySetResult(true);
                    return Task.CompletedTask;
                });

            var destination = GetLoopbackEndpoint();
            var bindAddress = bindAny ? IPAddress.Any : destination.Address;
            var admitted = 0;
            using var server = new WsjtxUdpServer(handler.Object, bindAddress, destination.Port, logger: logger)
            {
                ReceiveDiagnostics = new UdpReceiveDiagnostics
                {
                    MessageQueued = (_, _) =>
                    {
                        if (++admitted == 2)
                            secondQueued.TrySetResult(true);
                    }
                }
            };
            using var sender = new UdpClient();
            using var otherSender = new UdpClient();
            var datagram = HeartbeatMessage.ToArray();
            server.Start();
            try
            {
                sender.Send(datagram, datagram.Length, destination);
                await CompleteWithinTimeout(firstMessage.Task);
                (differentPeer ? otherSender : sender).Send(datagram, datagram.Length, destination);
                await CompleteWithinTimeout(secondQueued.Task);

                if (!faultImmediately)
                {
                    if (differentPeer)
                        await CompleteWithinTimeout(nextMessage.Task);
                    else
                        Assert.IsFalse(nextMessage.Task.IsCompleted);

                    pendingHandler.SetException(failure);
                }

                await CompleteWithinTimeout(logger.Error.Task);
                await CompleteWithinTimeout(nextMessage.Task);
                Assert.AreSame(failure, (await logger.Error.Task).GetBaseException());
            }
            finally
            {
                pendingHandler.TrySetResult(true);
                await CompleteWithinTimeout(server.StopAsync());
            }

            Assert.AreEqual(1L, server.ReceiveDiagnostics!.DispatchFailures);
            Assert.AreEqual(1L, server.ReceiveDiagnostics.Dispatched);
        }

        [TestMethod]
        public async Task StopAsync_WithIdleReceive_CanStopAndRestart()
        {
            var first = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var second = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var handler = new Mock<IWsjtxUdpMessageHandler>();
            handler.SetupSequence(target => target.HandleHeartbeatMessageAsync(
                    It.IsAny<WsjtxUdpServer>(), It.IsAny<Heartbeat>(), It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns(() =>
                {
                    first.SetResult(true);
                    return Task.CompletedTask;
                })
                .Returns(() =>
                {
                    second.SetResult(true);
                    return Task.CompletedTask;
                });

            var endpoint = GetLoopbackEndpoint();
            using var server = new WsjtxUdpServer(handler.Object, endpoint.Address, endpoint.Port);
            using var sender = new UdpClient();
            var datagram = HeartbeatMessage.ToArray();

            foreach (var received in new[] { first.Task, second.Task })
            {
                server.Start();
                Assert.IsTrue(server.IsRunning);
                sender.Send(datagram, datagram.Length, endpoint);
                await CompleteWithinTimeout(received);
                await CompleteWithinTimeout(server.StopAsync());
                Assert.IsFalse(server.IsRunning);
            }
        }

        [TestMethod]
        public async Task StopAsync_WithActiveHandler_WaitsForHandlerAndRejectsRestart()
        {
            var entered = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var handler = new Mock<IWsjtxUdpMessageHandler>();
            handler.Setup(target => target.HandleHeartbeatMessageAsync(
                    It.IsAny<WsjtxUdpServer>(), It.IsAny<Heartbeat>(), It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns((WsjtxUdpServer _, Heartbeat _, EndPoint _, CancellationToken token) =>
                {
                    entered.SetResult(token);
                    return release.Task;
                });

            var endpoint = GetLoopbackEndpoint();
            using var server = new WsjtxUdpServer(handler.Object, endpoint.Address, endpoint.Port);
            using var sender = new UdpClient();
            var datagram = HeartbeatMessage.ToArray();
            server.Start();
            sender.Send(datagram, datagram.Length, endpoint);

            Task? shutdown = null;
            try
            {
                await CompleteWithinTimeout(entered.Task);
                using var registration = (await entered.Task).Register(() => canceled.TrySetResult(true));
                shutdown = server.StopAsync();
                await CompleteWithinTimeout(canceled.Task);
                Assert.IsFalse(shutdown.IsCompleted);
                Assert.AreSame(shutdown, server.StopAsync());
                Assert.ThrowsExactly<InvalidOperationException>(() => server.Start());
            }
            finally
            {
                release.TrySetResult(true);
                await CompleteWithinTimeout(shutdown ?? server.StopAsync());
            }

            Assert.IsFalse(server.IsRunning);
        }

        [TestMethod]
        [DataRow(false, false)]
        [DataRow(true, false)]
        [DataRow(false, true)]
        [DataRow(true, true)]
        public async Task ReceiveLoop_WithMixedPeers_ContinuesAfterInvalidFrame(bool unknownType, bool selectPeerLayout)
        {
            var wsjtxReceived = new TaskCompletionSource<Status>(TaskCreationOptions.RunContinuationsAsynchronously);
            var jtdxReceived = new TaskCompletionSource<Status>(TaskCreationOptions.RunContinuationsAsynchronously);
            var endpoint = GetLoopbackEndpoint();
            using var wsjtxPeer = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            using var jtdxPeer = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var jtdxPort = ((IPEndPoint)jtdxPeer.Client.LocalEndPoint!).Port;

            var logger = new ErrorLogger();
            var diagnostics = new UdpReceiveDiagnostics();
            var handler = new Mock<IWsjtxUdpMessageHandler>();
            handler.Setup(target => target.HandleStatusMessageAsync(
                    It.IsAny<WsjtxUdpServer>(), It.IsAny<Status>(), It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns((WsjtxUdpServer _, Status status, EndPoint sender, CancellationToken _) =>
                {
                    (((IPEndPoint)sender).Port == jtdxPort ? jtdxReceived : wsjtxReceived).TrySetResult(status);
                    return Task.CompletedTask;
                });

            using var server = new WsjtxUdpServer(handler.Object, endpoint.Address, endpoint.Port, logger: logger)
            {
                ReceiveDiagnostics = diagnostics
            };
            if (selectPeerLayout)
                server.IsJtdxPeer = sender => sender is IPEndPoint ip && ip.Port == jtdxPort;

            // Schema 2 WSJT-X status, shortened before the optional frequency tolerance.
            // The same bytes model a JTDX status where the final byte encodes Tx First.
            const int layoutSelectorOffset = 105;
            var statusDatagram = StatusMessage.Slice(0, layoutSelectorOffset + 1).ToArray();
            statusDatagram[layoutSelectorOffset] = 1;

            var invalid = (byte[])statusDatagram.Clone();
            if (unknownType)
                invalid[11] = 255;

            server.Start();
            wsjtxPeer.Send(statusDatagram, statusDatagram.Length, endpoint);
            await CompleteWithinTimeout(wsjtxReceived.Task);
            wsjtxPeer.Send(invalid, unknownType ? invalid.Length : 21, endpoint);
            jtdxPeer.Send(statusDatagram, statusDatagram.Length, endpoint);
            await CompleteWithinTimeout(jtdxReceived.Task);

            var wsjtx = await wsjtxReceived.Task;
            var jtdx = await jtdxReceived.Task;
            Assert.AreEqual(SchemaVersion.Version2, wsjtx.SchemaVersion);
            Assert.AreEqual(selectPeerLayout, wsjtx.HasSpecialOperationMode);
            Assert.AreEqual(selectPeerLayout ? SpecialOperationMode.NAVHF : SpecialOperationMode.NONE, wsjtx.SpecialOperationMode);
            Assert.AreEqual(uint.MaxValue, wsjtx.FrequencyTolerance);
            Assert.AreEqual(SchemaVersion.Version2, jtdx.SchemaVersion);
            Assert.AreEqual(SpecialOperationMode.NONE, jtdx.SpecialOperationMode);
            Assert.IsFalse(jtdx.HasSpecialOperationMode);
            Assert.AreEqual(selectPeerLayout ? true : (bool?)null, jtdx.JtdxTxFirst);
            await CompleteWithinTimeout(server.StopAsync());
            Assert.AreEqual(unknownType ? 1L : 0L, diagnostics.Unsupported);
            Assert.AreEqual(unknownType ? 0L : 1L, diagnostics.Rejected);
            Assert.IsFalse(logger.Error.Task.IsCompleted);
        }

        [TestMethod]
        public async Task ReceiveLoop_WhenPeerSelectionFails_ReportsFaultAndCanRestart()
        {
            var failure = new InvalidOperationException("Peer selection failed.");
            var logger = new ErrorLogger();
            var endpoint = GetLoopbackEndpoint();
            using var server = new WsjtxUdpServer(Mock.Of<IWsjtxUdpMessageHandler>(), endpoint.Address, endpoint.Port, logger: logger)
            {
                IsJtdxPeer = _ => throw failure
            };
            using var sender = new UdpClient();
            var payload = StatusMessage.ToArray();

            server.Start();
            sender.Send(payload, payload.Length, endpoint);
            await CompleteWithinTimeout(logger.Error.Task);
            Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<InvalidOperationException>(
                () => CompleteWithinTimeout(server.StopAsync())));
            Assert.IsFalse(server.IsRunning);

            server.IsJtdxPeer = null;
            server.Start();
            await CompleteWithinTimeout(server.StopAsync());
        }

        [TestMethod]
        [DataRow(1)]
        [DataRow(512)]
        public async Task ReceiveLoop_OversizedHeartbeatPrefix_RejectsItAndAcceptsExactLimit(int extraBytes)
        {
            var endpoint = GetLoopbackEndpoint();
            using var sender = new UdpClient(AddressFamily.InterNetwork);
            var handler = new Mock<IWsjtxUdpMessageHandler>();
            var accepted = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            handler.Setup(target => target.HandleHeartbeatMessageAsync(
                    It.IsAny<WsjtxUdpServer>(), It.IsAny<Heartbeat>(), It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns((WsjtxUdpServer _, Heartbeat message, EndPoint _, CancellationToken _) =>
                {
                    if (message.Id == "valid")
                        accepted.TrySetResult(message.Id);
                    return Task.CompletedTask;
                });

            var valid = new byte[128];
            var length = new Heartbeat("valid", "3.2.0", "test").WriteMessageTo(valid);
            var oversized = new byte[length + extraBytes];
            Assert.AreEqual(length, new Heartbeat("large", "3.2.0", "test").WriteMessageTo(oversized));
            var diagnostics = new UdpReceiveDiagnostics();
            using var server = new WsjtxUdpServer(handler.Object, endpoint.Address, endpoint.Port, length)
            {
                ReceiveDiagnostics = diagnostics
            };

            server.Start();
            try
            {
                await sender.SendAsync(oversized, oversized.Length, endpoint);
                await sender.SendAsync(valid, length, endpoint);
                await CompleteWithinTimeout(accepted.Task);
            }
            finally
            {
                await CompleteWithinTimeout(server.StopAsync());
            }

            Assert.AreEqual(1L, diagnostics.OversizedDatagrams + diagnostics.OversizedReceiveErrors);
            Assert.AreEqual(1L, diagnostics.Dispatched);
            handler.Verify(target => target.HandleHeartbeatMessageAsync(
                It.IsAny<WsjtxUdpServer>(), It.Is<Heartbeat>(message => message.Id == "large"),
                It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        private static IPEndPoint GetLoopbackEndpoint()
        {
            using var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            return (IPEndPoint)probe.Client.LocalEndPoint!;
        }

        private static async Task CompleteWithinTimeout(Task task)
        {
            Assert.AreSame(task, await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5))));
            await task;
        }

        private sealed class ErrorLogger : ILogger<WsjtxUdpServer>
        {
            public TaskCompletionSource<Exception> Error { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Error;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (logLevel == LogLevel.Error && exception is not null)
                    Error.TrySetResult(exception);
            }
        }

        internal static Memory<byte> HeartbeatMessage = new(new byte[]
        {
            0xad, 0xbc, 0xcb, 0xda, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x06, 0x57, 0x53,
            0x4a, 0x54, 0x2d, 0x58, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x05, 0x32, 0x2e, 0x34, 0x2e, 0x30, 0x00,
            0x00, 0x00, 0x06, 0x63, 0x31, 0x39, 0x64, 0x36, 0x32
        });

        internal static Memory<byte> StatusMessage = new(new byte[]
        {
            0xad, 0xbc, 0xcb, 0xda, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x06, 0x57, 0x53,
            0x4a, 0x54, 0x2d, 0x58, 0x00, 0x00, 0x00, 0x00, 0x00, 0xd6, 0xc0, 0x90, 0x00, 0x00, 0x00, 0x03, 0x46, 0x54,
            0x38, 0x00, 0x00, 0x00, 0x06, 0x45, 0x41, 0x34, 0x45, 0x4a, 0x50, 0x00, 0x00, 0x00, 0x02, 0x2d, 0x35, 0x00,
            0x00, 0x00, 0x03, 0x46, 0x54, 0x38, 0x00, 0x00, 0x01, 0x00, 0x00, 0x02, 0xe1, 0x00, 0x00, 0x02, 0xe1, 0x00,
            0x00, 0x00, 0x06, 0x4b, 0x43, 0x33, 0x50, 0x49, 0x42, 0x00, 0x00, 0x00, 0x06, 0x45, 0x4e, 0x39, 0x30, 0x58,
            0x4a, 0x00, 0x00, 0x00, 0x04, 0x49, 0x4e, 0x38, 0x30, 0x00, 0xff, 0xff, 0xff, 0xff, 0x00, 0x00, 0xff, 0xff,
            0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0x00, 0x00, 0x00, 0x07, 0x44, 0x65, 0x66, 0x61, 0x75, 0x6c, 0x74, 0x00,
            0x00, 0x00, 0x25, 0x45, 0x41, 0x34, 0x45, 0x4a, 0x50, 0x20, 0x4b, 0x43, 0x33, 0x50, 0x49, 0x42, 0x20, 0x2d,
            0x30, 0x35, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20,
            0x20, 0x20, 0x20, 0x20
        });

        internal static Memory<byte> DecodeMessage = new(new byte[]
        {
            0xad, 0xbc, 0xcb, 0xda, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x06, 0x57, 0x53,
            0x4a, 0x54, 0x2d, 0x58, 0x01, 0x04, 0xf6, 0x4b, 0x50, 0xff, 0xff, 0xff, 0xfe, 0x3f, 0xc9, 0x99, 0x99, 0xa0,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x05, 0xdb, 0x00, 0x00, 0x00, 0x01, 0x7e, 0x00, 0x00, 0x00, 0x0f, 0x57, 0x33,
            0x55, 0x53, 0x20, 0x45, 0x41, 0x39, 0x41, 0x43, 0x52, 0x20, 0x2d, 0x31, 0x35, 0x00, 0x00
        });

        internal static Memory<byte> ClearMessage = new(new byte[]
        {
            0xAD, 0xBC, 0xCB, 0xDA, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x10, 0x57, 0x53,
            0x4A, 0x54, 0x2D, 0x58, 0x20, 0x2D, 0x20, 0x53, 0x6C, 0x69, 0x63, 0x65, 0x2D, 0x41, 0x00
        });

        internal static Memory<byte> OsoLoggedMessage = new(new byte[]
        {
            0xAD, 0xBC, 0xCB, 0xDA, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00, 0x10, 0x57, 0x53,
            0x4A, 0x54, 0x2D, 0x58, 0x20, 0x2D, 0x20, 0x53, 0x6C, 0x69, 0x63, 0x65, 0x2D, 0x41, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x25, 0x87, 0x9E, 0x01, 0x2A, 0xEB, 0xFA, 0x01, 0x00, 0x00, 0x00, 0x05, 0x45, 0x41, 0x35, 0x52, 0x57,
            0x00, 0x00, 0x00, 0x04, 0x49, 0x4D, 0x39, 0x39, 0x00, 0x00, 0x00, 0x00, 0x00, 0x6B, 0xFA, 0x41, 0x00, 0x00,
            0x00, 0x03, 0x46, 0x54, 0x38, 0x00, 0x00, 0x00, 0x03, 0x2D, 0x30, 0x36, 0x00, 0x00, 0x00, 0x03, 0x2D, 0x31,
            0x38, 0x00, 0x00, 0x00, 0x02, 0x35, 0x30, 0x00, 0x00, 0x00, 0x19, 0x46, 0x54, 0x38, 0x20, 0x20, 0x53, 0x65,
            0x6E, 0x74, 0x3A, 0x20, 0x2D, 0x30, 0x36, 0x20, 0x20, 0x52, 0x63, 0x76, 0x64, 0x3A, 0x20, 0x2D, 0x31, 0x38,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x25, 0x87, 0x9E, 0x01, 0x2A, 0x03, 0x19, 0x01, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x06, 0x4B, 0x43, 0x33, 0x50, 0x49, 0x42, 0x00, 0x00, 0x00, 0x04, 0x45,
            0x4E, 0x39, 0x30, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF
        });

        internal static Memory<byte> CloseMessage = new(new byte[]
        {
            0xAD, 0xBC, 0xCB, 0xDA, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x06, 0x00, 0x00, 0x00, 0x10, 0x57, 0x53,
            0x4A, 0x54, 0x2D, 0x58, 0x20, 0x2D, 0x20, 0x53, 0x6C, 0x69, 0x63, 0x65, 0x2D, 0x41
        });

        internal static Memory<byte> WSPRDecodeMessage = new(new byte[]
        {
            0xAD, 0xBC, 0xCB, 0xDA, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x0A, 0x00, 0x00, 0x00, 0x10, 0x57, 0x53,
            0x4A, 0x54, 0x2D, 0x58, 0x20, 0x2D, 0x20, 0x53, 0x6C, 0x69, 0x63, 0x65, 0x2D, 0x41, 0x01, 0x04, 0x95, 0xB4,
            0xC0, 0xFF, 0xFF, 0xFF, 0xF5, 0x3F, 0xD9, 0x99, 0x99, 0xA0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0xD7, 0x1A, 0x9A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x04, 0x4B, 0x35, 0x58, 0x4C, 0x00, 0x00, 0x00,
            0x04, 0x45, 0x4D, 0x31, 0x32, 0x00, 0x00, 0x00, 0x21, 0x00
        });

        internal static Memory<byte> LoggedAdiMessage = new(new byte[]
        {
            0xAD, 0xBC, 0xCB, 0xDA, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x0C, 0x00, 0x00, 0x00, 0x10, 0x57, 0x53,
            0x4A, 0x54, 0x2D, 0x58, 0x20, 0x2D, 0x20, 0x53, 0x6C, 0x69, 0x63, 0x65, 0x2D, 0x41, 0x00, 0x00, 0x01, 0x53,
            0x0A, 0x3C, 0x61, 0x64, 0x69, 0x66, 0x5F, 0x76, 0x65, 0x72, 0x3A, 0x35, 0x3E, 0x33, 0x2E, 0x31, 0x2E, 0x30,
            0x0A, 0x3C, 0x70, 0x72, 0x6F, 0x67, 0x72, 0x61, 0x6D, 0x69, 0x64, 0x3A, 0x36, 0x3E, 0x57, 0x53, 0x4A, 0x54,
            0x2D, 0x58, 0x0A, 0x3C, 0x45, 0x4F, 0x48, 0x3E, 0x0A, 0x3C, 0x63, 0x61, 0x6C, 0x6C, 0x3A, 0x35, 0x3E, 0x45,
            0x41, 0x35, 0x52, 0x57, 0x20, 0x3C, 0x67, 0x72, 0x69, 0x64, 0x73, 0x71, 0x75, 0x61, 0x72, 0x65, 0x3A, 0x34,
            0x3E, 0x49, 0x4D, 0x39, 0x39, 0x20, 0x3C, 0x6D, 0x6F, 0x64, 0x65, 0x3A, 0x33, 0x3E, 0x46, 0x54, 0x38, 0x20,
            0x3C, 0x72, 0x73, 0x74, 0x5F, 0x73, 0x65, 0x6E, 0x74, 0x3A, 0x33, 0x3E, 0x2D, 0x30, 0x36, 0x20, 0x3C, 0x72,
            0x73, 0x74, 0x5F, 0x72, 0x63, 0x76, 0x64, 0x3A, 0x33, 0x3E, 0x2D, 0x31, 0x38, 0x20, 0x3C, 0x71, 0x73, 0x6F,
            0x5F, 0x64, 0x61, 0x74, 0x65, 0x3A, 0x38, 0x3E, 0x32, 0x30, 0x32, 0x31, 0x31, 0x32, 0x30, 0x31, 0x20, 0x3C,
            0x74, 0x69, 0x6D, 0x65, 0x5F, 0x6F, 0x6E, 0x3A, 0x36, 0x3E, 0x30, 0x35, 0x32, 0x35, 0x33, 0x30, 0x20, 0x3C,
            0x71, 0x73, 0x6F, 0x5F, 0x64, 0x61, 0x74, 0x65, 0x5F, 0x6F, 0x66, 0x66, 0x3A, 0x38, 0x3E, 0x32, 0x30, 0x32,
            0x31, 0x31, 0x32, 0x30, 0x31, 0x20, 0x3C, 0x74, 0x69, 0x6D, 0x65, 0x5F, 0x6F, 0x66, 0x66, 0x3A, 0x36, 0x3E,
            0x30, 0x35, 0x32, 0x36, 0x33, 0x30, 0x20, 0x3C, 0x62, 0x61, 0x6E, 0x64, 0x3A, 0x33, 0x3E, 0x34, 0x30, 0x6D,
            0x20, 0x3C, 0x66, 0x72, 0x65, 0x71, 0x3A, 0x38, 0x3E, 0x37, 0x2E, 0x30, 0x37, 0x36, 0x34, 0x31, 0x37, 0x20,
            0x3C, 0x73, 0x74, 0x61, 0x74, 0x69, 0x6F, 0x6E, 0x5F, 0x63, 0x61, 0x6C, 0x6C, 0x73, 0x69, 0x67, 0x6E, 0x3A,
            0x36, 0x3E, 0x4B, 0x43, 0x33, 0x50, 0x49, 0x42, 0x20, 0x3C, 0x6D, 0x79, 0x5F, 0x67, 0x72, 0x69, 0x64, 0x73,
            0x71, 0x75, 0x61, 0x72, 0x65, 0x3A, 0x34, 0x3E, 0x45, 0x4E, 0x39, 0x30, 0x20, 0x3C, 0x74, 0x78, 0x5F, 0x70,
            0x77, 0x72, 0x3A, 0x32, 0x3E, 0x35, 0x30, 0x20, 0x3C, 0x63, 0x6F, 0x6D, 0x6D, 0x65, 0x6E, 0x74, 0x3A, 0x32,
            0x35, 0x3E, 0x46, 0x54, 0x38, 0x20, 0x20, 0x53, 0x65, 0x6E, 0x74, 0x3A, 0x20, 0x2D, 0x30, 0x36, 0x20, 0x20,
            0x52, 0x63, 0x76, 0x64, 0x3A, 0x20, 0x2D, 0x31, 0x38, 0x20, 0x3C, 0x45, 0x4F, 0x52, 0x3E
        });

        [TestMethod]
        public void WsjtxUdpServerLocalhost_WithMockMessageHandler_ParsesMessagesAndExecutesCorrectMessageHandler()
        {
            // Arrange
            var mockHandler = new Mock<IWsjtxUdpMessageHandler>();
            mockHandler
                .Setup(m => m.HandleHeartbeatMessageAsync(It.IsAny<WsjtxUdpServer>(), It.IsAny<Heartbeat>(),
                    It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask)
                .Verifiable();
            mockHandler
                .Setup(m => m.HandleStatusMessageAsync(It.IsAny<WsjtxUdpServer>(), It.IsAny<Status>(),
                    It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask)
                .Verifiable();
            mockHandler
                .Setup(m => m.HandleDecodeMessageAsync(It.IsAny<WsjtxUdpServer>(), It.IsAny<Decode>(),
                    It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask)
                .Verifiable();
            mockHandler
                .Setup(m => m.HandleClearMessageAsync(It.IsAny<WsjtxUdpServer>(), It.IsAny<Clear>(),
                    It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask)
                .Verifiable();
            mockHandler
                .Setup(m => m.HandleQsoLoggedMessageAsync(It.IsAny<WsjtxUdpServer>(), It.IsAny<QsoLogged>(),
                    It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask)
                .Verifiable();
            mockHandler
                .Setup(m => m.HandleClosedMessageAsync(It.IsAny<WsjtxUdpServer>(), It.IsAny<Close>(),
                    It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask)
                .Verifiable();
            mockHandler
                .Setup(m => m.HandleWSPRDecodeMessageAsync(It.IsAny<WsjtxUdpServer>(), It.IsAny<WSPRDecode>(),
                    It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask)
                .Verifiable();
            mockHandler
                .Setup(m => m.HandleLoggedAdifMessageAsync(It.IsAny<WsjtxUdpServer>(), It.IsAny<LoggedAdif>(),
                    It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask)
                .Verifiable();

            var port = new Random().Next(1024, 65534);
            var logger = NullLogger<WsjtxUdpServer>.Instance;

            using var server = new WsjtxUdpServer(
                mockHandler.Object,
                IPAddress.Loopback,
                port,
                datagramBufferSize: 1500,
                logger: logger
            );
            using var client = new UdpClient();
            var serverEndpoint = new IPEndPoint(IPAddress.Loopback, port);
            var cancellationTokenSource = new CancellationTokenSource();

            // Act
            server.Start(cancellationTokenSource);

            client.Send(HeartbeatMessage.Span.ToArray(), HeartbeatMessage.Span.Length, serverEndpoint);
            client.Send(StatusMessage.Span.ToArray(), StatusMessage.Span.Length, serverEndpoint);
            client.Send(DecodeMessage.Span.ToArray(), DecodeMessage.Span.Length, serverEndpoint);
            client.Send(ClearMessage.Span.ToArray(), ClearMessage.Span.Length, serverEndpoint);
            client.Send(OsoLoggedMessage.Span.ToArray(), OsoLoggedMessage.Span.Length, serverEndpoint);
            client.Send(CloseMessage.Span.ToArray(), CloseMessage.Span.Length, serverEndpoint);
            client.Send(WSPRDecodeMessage.Span.ToArray(), WSPRDecodeMessage.Span.Length, serverEndpoint);
            client.Send(LoggedAdiMessage.Span.ToArray(), LoggedAdiMessage.Span.Length, serverEndpoint);

            // Assert
            Assert.IsTrue(server.IsRunning, "Server should be running");
            Assert.IsFalse(server.IsMulticast, "Loopback should not be multicast");

            Thread.Sleep(500); // allow processing

            mockHandler.Verify();
        }

        [TestMethod]
        [DataRow("WSJT-X", "c19d62", false)]
        [DataRow("JTDX", "", true)]
        public async Task Multicast_WithClientHeartbeat_DispatchesAndRepliesToSender(string clientId, string revision,
            bool omitRevision)
        {
            var received = new TaskCompletionSource<Heartbeat>(TaskCreationOptions.RunContinuationsAsynchronously);
            var handler = new Mock<IWsjtxUdpMessageHandler>();
            handler.Setup(target => target.HandleHeartbeatMessageAsync(
                    It.IsAny<WsjtxUdpServer>(), It.IsAny<Heartbeat>(), It.IsAny<EndPoint>(), It.IsAny<CancellationToken>()))
                .Returns((WsjtxUdpServer server, Heartbeat heartbeat, EndPoint sender, CancellationToken _) =>
                {
                    server.SendMessageTo(sender, new Heartbeat(heartbeat.Id, "test-server", string.Empty));
                    received.TrySetResult(heartbeat);
                    return Task.CompletedTask;
                });

            int port;
            using (var portProbe = new UdpClient(new IPEndPoint(IPAddress.Any, 0)))
                port = ((IPEndPoint)portProbe.Client.LocalEndPoint!).Port;

            var group = IPAddress.Parse("239.1.1.1");
            using var listener = new WsjtxUdpServer(handler.Object, group, port);
            using var client = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
            var datagram = new byte[256];
            var length = new Heartbeat(clientId, "test-client", revision).WriteMessageTo(datagram);
            if (omitRevision)
                length -= sizeof(uint); // JTDX omits the empty revision field and its length prefix.

            listener.Start();
            client.Send(datagram, length, new IPEndPoint(group, port));

            var replyTask = client.ReceiveAsync();
            var timeout = Task.Delay(TimeSpan.FromSeconds(3));
            Assert.AreSame(received.Task, await Task.WhenAny(received.Task, timeout));
            Assert.AreSame(replyTask, await Task.WhenAny(replyTask, timeout));

            var incoming = await received.Task;
            Assert.AreEqual(clientId, incoming.Id);
            Assert.AreEqual(revision, incoming.Revision);

            var reply = (Heartbeat)((await replyTask).Buffer.AsMemory().DeserializeWsjtxMessage()!);
            Assert.AreEqual(clientId, reply.Id);
            Assert.AreEqual("test-server", reply.Version);
        }

        [TestMethod]
        public void WsjtxUdpServer_WithMockMessageHandler_ShouldThrowWhenSendMessageToCalledWithNoClientId()
        {
            // Arrange
            var mockHandler = new Mock<IWsjtxUdpMessageHandler>();
            var logger = NullLogger<WsjtxUdpServer>.Instance;
            using var server = new WsjtxUdpServer(mockHandler.Object, IPAddress.Loopback, 2237, 1500, logger);
            var cancellationTokenSource = new CancellationTokenSource();

            // Act
            server.Start(cancellationTokenSource);
            Assert.ThrowsExactly<ArgumentException>(() =>
                server.SendMessageTo(new IPEndPoint(IPAddress.Loopback, 2237), new Heartbeat()));
        }

        [TestMethod]
        public async Task SendMessageToAsync_WithCanceledToken_SkipsDatagramAndAllowsNextSend()
        {
            var handler = new Mock<IWsjtxUdpMessageHandler>();
            using var server = new WsjtxUdpServer(handler.Object, IPAddress.Loopback, 0);
            using var receiver = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var destination = receiver.Client.LocalEndPoint!;
            var canceled = new CancellationToken(canceled: true);

            await Assert.ThrowsAsync<OperationCanceledException>(async () =>
                await server.SendMessageToAsync(destination, new Heartbeat("canceled", "test", string.Empty), canceled));

            var sent = await server.SendMessageToAsync(destination, new Heartbeat("sent", "test", string.Empty));
            var reply = receiver.ReceiveAsync();
            Assert.AreSame(reply, await Task.WhenAny(reply, Task.Delay(TimeSpan.FromSeconds(5))));
            var datagram = (await reply).Buffer;
            Assert.AreEqual(sent, datagram.Length);
            var heartbeat = (Heartbeat)datagram.AsMemory().DeserializeWsjtxMessage()!;
            Assert.AreEqual("sent", heartbeat.Id);
        }

        [TestMethod]
        public async Task WsjtxUdpServer_WithMockMessageHandler_ShouldThrowWhenSendMessageToAsyncCalledWithNoClientId()
        {
            // Arrange
            var mockHandler = new Mock<IWsjtxUdpMessageHandler>();
            var logger = NullLogger<WsjtxUdpServer>.Instance;
            using var server = new WsjtxUdpServer(mockHandler.Object, IPAddress.Loopback, 2237, 1500, logger);
            var cancellationTokenSource = new CancellationTokenSource();

            // Act
            server.Start(cancellationTokenSource);
            await Assert.ThrowsExactlyAsync<ArgumentException>(async () =>
                await server.SendMessageToAsync(new IPEndPoint(IPAddress.Loopback, 2237), new Heartbeat()));
        }
    }
}

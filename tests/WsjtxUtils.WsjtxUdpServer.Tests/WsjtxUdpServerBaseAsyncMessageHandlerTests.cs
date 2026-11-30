using System;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxUdpServer.Tests
{
    [TestClass]
    [ExcludeFromCodeCoverage]
    public class WsjtxUdpServerBaseAsyncMessageHandlerTests
    {
        /// <summary>
        /// Test WsjtxUdpServerBaseAsyncMessageHandler Impl
        /// </summary>
        public class TestWsjtxUdpServerBaseAsyncMessageHandlerImpl : WsjtxUdpServerBaseAsyncMessageHandler
        {
        }

        [TestMethod]
        public void ConcurrentHeartbeats_ForSameClient_NotifyConnectionOnce()
        {
            var handler = new TestWsjtxUdpServerBaseAsyncMessageHandlerImpl();
            var heartbeat = new Heartbeat("WSJT-X", "2.9.0", "test");
            var endpoint = new IPEndPoint(IPAddress.Loopback, 2237);
            var connections = 0;
            handler.ClientConnectedCallback = _ =>
            {
                Interlocked.Increment(ref connections);
                return Task.CompletedTask;
            };

            Parallel.For(0, 32, _ =>
                handler.HandleHeartbeatMessageAsync(null!, heartbeat, endpoint).GetAwaiter().GetResult());

            Assert.AreEqual(1, connections);
            Assert.AreEqual(1, handler.ConnectedClients.Count);
            Assert.AreEqual(endpoint, handler.ConnectedClients[heartbeat.Id].Endpoint);
        }

        [TestMethod]
        public async Task DuplicateClientId_CanOnlyBeUpdatedOrClosedByTrackedEndpoint()
        {
            var handler = new TestWsjtxUdpServerBaseAsyncMessageHandlerImpl();
            var owner = new IPEndPoint(IPAddress.Loopback, 2237);
            var other = new IPEndPoint(IPAddress.Loopback, 2238);
            var status = new Status { Id = "peer" };
            var close = new Close { Id = status.Id };
            var closed = new Mock<Func<WsjtxConnectedClient, Task>>();
            closed.Setup(callback => callback(It.IsAny<WsjtxConnectedClient>())).Returns(Task.CompletedTask);
            handler.ClientClosedCallback = closed.Object;

            await handler.HandleStatusMessageAsync(null!, status, owner);
            var tracked = handler.ConnectedClients[status.Id];
            var lastCommunication = tracked.LastCommunications;

            await handler.HandleStatusMessageAsync(null!, new Status { Id = status.Id }, other);
            await handler.HandleClosedMessageAsync(null!, close, other);

            Assert.AreSame(tracked, handler.ConnectedClients[status.Id]);
            Assert.AreSame(status, tracked.Status);
            Assert.AreEqual(lastCommunication, tracked.LastCommunications);
            closed.Verify(callback => callback(It.IsAny<WsjtxConnectedClient>()), Times.Never);

            await handler.HandleClosedMessageAsync(null!, close, owner);
            closed.Verify(callback => callback(tracked), Times.Once);
            await handler.HandleStatusMessageAsync(null!, status, other);
            Assert.AreEqual(other, handler.ConnectedClients[status.Id].Endpoint);
        }

        [TestMethod]
        public async Task ExpiryOverlappingRefresh_KeepsRefreshedClient()
        {
            var handler = new PausedExpiryHandler();
            var endpoint = new IPEndPoint(IPAddress.Loopback, 2237);
            var first = new WsjtxConnectedClient("first", endpoint);
            var second = new WsjtxConnectedClient("second", endpoint);
            handler.ConnectedClients[first.ClientId] = first;
            handler.ConnectedClients[second.ClientId] = second;

            // Make the first enumerated entry stale so the paused scan is observing that entry.
            using var entries = handler.ConnectedClients.GetEnumerator();
            Assert.IsTrue(entries.MoveNext());
            var stale = entries.Current.Value;
            stale.LastCommunications = DateTime.UtcNow.AddDays(-1);
            var sender = ReferenceEquals(stale, first) ? second : first;
            var expiry = Task.Run(() => handler.HandleHeartbeatMessageAsync(null!,
                new Heartbeat { Id = sender.ClientId }, endpoint));
            try
            {
                Assert.IsTrue(handler.ExpiryStarted.Wait(TimeSpan.FromSeconds(5)));
                await handler.HandleHeartbeatMessageAsync(null!, new Heartbeat { Id = stale.ClientId }, endpoint);
            }
            finally
            {
                handler.ResumeExpiry.Set();
                await expiry;
                handler.ExpiryStarted.Dispose();
                handler.ResumeExpiry.Dispose();
            }

            Assert.AreSame(stale, handler.ConnectedClients[stale.ClientId]);
        }

        private sealed class PausedExpiryHandler : WsjtxUdpServerBaseAsyncMessageHandler
        {
            private int _reads;

            internal ManualResetEventSlim ExpiryStarted { get; } = new();
            internal ManualResetEventSlim ResumeExpiry { get; } = new();

            public override int ConnectedClientExpiryInSeconds
            {
                get
                {
                    if (Interlocked.Increment(ref _reads) == 1)
                    {
                        ExpiryStarted.Set();
                        Assert.IsTrue(ResumeExpiry.Wait(TimeSpan.FromSeconds(5)));
                    }

                    return base.ConnectedClientExpiryInSeconds;
                }
                set => base.ConnectedClientExpiryInSeconds = value;
            }
        }

        [TestMethod]
        [DataRow("connect")]
        [DataRow("close")]
        [DataRow("expire")]
        public async Task ClientEventCallback_HandlerTaskTracksCompletionAndFailure(string callback)
        {
            var handler = new TestWsjtxUdpServerBaseAsyncMessageHandlerImpl();
            var endpoint = new IPEndPoint(IPAddress.Loopback, 2237);
            var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var failure = new InvalidOperationException("Tracking callback failed.");
            Task handling;
            switch (callback)
            {
                case "connect":
                    handler.ClientConnectedCallback = _ => pending.Task;
                    handling = handler.HandleHeartbeatMessageAsync(null!, new Heartbeat { Id = "peer" }, endpoint);
                    break;
                case "close":
                    handler.ConnectedClients["peer"] = new WsjtxConnectedClient("peer", endpoint);
                    handler.ClientClosedCallback = _ => pending.Task;
                    handling = handler.HandleClosedMessageAsync(null!, new Close { Id = "peer" }, endpoint);
                    break;
                default:
                    handler.ConnectedClients["stale"] = new WsjtxConnectedClient("stale", endpoint)
                    {
                        LastCommunications = DateTime.UtcNow.AddDays(-1)
                    };
                    handler.ClientExpiredCallback = _ => pending.Task;
                    handling = handler.HandleHeartbeatMessageAsync(null!, new Heartbeat { Id = "peer" }, endpoint);
                    break;
            }

            Assert.IsFalse(handling.IsCompleted);
            pending.SetException(failure);
            Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => handling));
        }

        [TestMethod()]
        public async Task
            WsjtxUdpServerLocalhost_WithMockMessageHandler_ParsesMessagesAndExecutesCorrectMessageHandler()
        {
            // Arrange
            var connectedMock = new Mock<Func<WsjtxConnectedClient, Task>>();
            var closedMock = new Mock<Func<WsjtxConnectedClient, Task>>();
            var expiredMock = new Mock<Func<WsjtxConnectedClient, Task>>();

            connectedMock.Setup(m => m(It.IsAny<WsjtxConnectedClient>()))
                .Returns(Task.CompletedTask);
            closedMock.Setup(m => m(It.IsAny<WsjtxConnectedClient>()))
                .Returns(Task.CompletedTask);
            expiredMock.Setup(m => m(It.IsAny<WsjtxConnectedClient>()))
                .Returns(Task.CompletedTask);

            var handler = new TestWsjtxUdpServerBaseAsyncMessageHandlerImpl()
            {
                ClientConnectedCallback = connectedMock.Object,
                ClientClosedCallback = closedMock.Object,
                ClientExpiredCallback = expiredMock.Object,
                ConnectedClientExpiryInSeconds = 1
            };

            var mockServer = new Mock<WsjtxUdpServer>(handler, IPAddress.Loopback, 2237, 1500,
                NullLogger<WsjtxUdpServer>.Instance);

            var clientA = new WsjtxConnectedClient("test-client-a", new IPEndPoint(IPAddress.Loopback, 2237), null);
            var clientB = new WsjtxConnectedClient("test-client-b", new IPEndPoint(IPAddress.Loopback, 2238), null);

            // Act

            // client A connects and sends messages
            await handler.HandleHeartbeatMessageAsync(mockServer.Object, new Heartbeat() { Id = clientA.ClientId },
                clientA.Endpoint);
            await handler.HandleClearMessageAsync(mockServer.Object, new Clear() { Id = clientA.ClientId },
                clientA.Endpoint);
            await handler.HandleDecodeMessageAsync(mockServer.Object, new Decode() { Id = clientA.ClientId },
                clientA.Endpoint);
            await handler.HandleLoggedAdifMessageAsync(mockServer.Object, new LoggedAdif() { Id = clientA.ClientId },
                clientA.Endpoint);
            await handler.HandleQsoLoggedMessageAsync(mockServer.Object, new QsoLogged() { Id = clientA.ClientId },
                clientA.Endpoint);
            await handler.HandleWSPRDecodeMessageAsync(mockServer.Object, new WSPRDecode() { Id = clientA.ClientId },
                clientA.Endpoint);

            // client B connects and sends messages
            await handler.HandleStatusMessageAsync(mockServer.Object, new Status() { Id = clientB.ClientId },
                clientB.Endpoint);
            await handler.HandleDecodeMessageAsync(mockServer.Object, new Decode() { Id = clientB.ClientId },
                clientB.Endpoint);

            Assert.IsTrue(handler.ConnectedClients.Count == 2);
            Assert.IsTrue(handler.ConnectedClients.ContainsKey(clientA.ClientId));
            Assert.IsTrue(handler.ConnectedClients.ContainsKey(clientB.ClientId));
            Assert.IsNull(handler.ConnectedClients[clientA.ClientId].Status);
            Assert.IsNotNull(handler.ConnectedClients[clientB.ClientId].Status);

            // client A closes
            await handler.HandleClosedMessageAsync(mockServer.Object, new Close() { Id = clientA.ClientId },
                clientA.Endpoint);

            // Verify A was removed, then wait until B is eligible for expiry.
            Assert.IsTrue(handler.ConnectedClients.Count == 1);
            Thread.Sleep(1000);

            // A’s new status triggers a tracking update that expires B.
            await handler.HandleStatusMessageAsync(mockServer.Object, new Status() { Id = clientA.ClientId },
                clientA.Endpoint);

            Assert.IsTrue(handler.ConnectedClients.Count == 1);

            // Verify
            connectedMock.Verify(callback => callback!.Invoke(It.IsAny<WsjtxConnectedClient>()), Times.Exactly(3));
            closedMock.Verify(callback => callback!.Invoke(It.IsAny<WsjtxConnectedClient>()), Times.Once);
            expiredMock.Verify(callback => callback!.Invoke(It.IsAny<WsjtxConnectedClient>()), Times.Once);
        }
    }
}
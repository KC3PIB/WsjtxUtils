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
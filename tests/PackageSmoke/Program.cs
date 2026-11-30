using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using WsjtxUtils.WsjtxMessages;
using WsjtxUtils.WsjtxMessages.Messages;
using WsjtxUtils.WsjtxUdpServer;

var expected = new Heartbeat("package-smoke", "client", "test");
var datagram = new byte[256];
var length = expected.WriteMessageTo(datagram);

int port;
using (var portProbe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
    port = ((IPEndPoint)portProbe.Client.LocalEndPoint!).Port;

using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
client.Client.ReceiveTimeout = 5000;
using var server = new WsjtxUdpServer(new ReplyHandler(), IPAddress.Loopback, port);
server.Start();
client.Send(datagram, length, server.LocalEndpoint);

IPEndPoint? sender = null;
var reply = (Heartbeat?)client.Receive(ref sender).AsMemory().DeserializeWsjtxMessage();
if (reply?.Id != expected.Id || reply.Version != "server")
    throw new InvalidOperationException("The packaged UDP server did not return the expected heartbeat.");

await server.StopAsync();

Console.WriteLine($"NuGet heartbeat round trip passed on runtime {Environment.Version}.");

sealed class ReplyHandler : WsjtxUdpServerBaseAsyncMessageHandler
{
    public override Task HandleHeartbeatMessageAsync(WsjtxUdpServer server, Heartbeat message, EndPoint endPoint,
        CancellationToken cancellationToken = default)
    {
        server.SendMessageTo(endPoint, new Heartbeat(message.Id, "server", "test"));
        return Task.CompletedTask;
    }
}

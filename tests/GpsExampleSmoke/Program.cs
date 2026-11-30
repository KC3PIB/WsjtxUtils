using System.Net;
using System.Net.Sockets;
using System.Text;
using NmeaParser;
using WsjtxUtils.WsjtxMessages;
using WsjtxUtils.WsjtxMessages.Messages;
using WsjtxUtils.WsjtxUdpServer.Example.UpdateGridFromGPS;

int port;
using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
    port = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;

using var input = new MemoryStream(Encoding.ASCII.GetBytes("$GPGLL,4916.45,N,12311.12,W,225444,A,*1D\r\n"));
using var gps = new StreamDevice(input);
using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(10));
using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
var endpoint = new IPEndPoint(IPAddress.Loopback, port);

var heartbeat = new byte[256];
int heartbeatLength = new Heartbeat("gps-smoke", "1.0", "").WriteMessageTo(heartbeat);
var expected = new byte[256];
int locationLength = new Location("gps-smoke", "CN89jg").WriteMessageTo(expected);

var run = new AutoGridFromGPS(gps, IPAddress.Loopback, port).RunAsync(shutdown);
try
{
    await client.SendAsync(heartbeat.AsMemory(0, heartbeatLength), endpoint, shutdown.Token);
    while (true)
    {
        var reply = await client.ReceiveAsync(shutdown.Token);
        if (reply.Buffer.AsSpan().SequenceEqual(expected.AsSpan(0, locationLength)))
            break;
    }
    Console.WriteLine("The GPS example sent grid CN89jg for the simulated NMEA fix.");
}
finally
{
    shutdown.Cancel();
    try
    {
        await run.WaitAsync(TimeSpan.FromSeconds(5));
    }
    catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
    {
        // The GPS example stops its polling delay when cancellation is requested.
    }
}

using var rebound = new UdpClient(endpoint);
Console.WriteLine("The GPS example released its UDP port after shutdown.");

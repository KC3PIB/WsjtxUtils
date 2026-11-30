# WsjtxUtils.WsjtxUdpServer

Receive WSJT-X UDP datagrams and handle them as typed messages in your .NET application. The server supports unicast and multicast. Installing this package also installs the Messages library for reading and writing datagrams.

```sh
dotnet add package WsjtxUtils.WsjtxUdpServer
```

## Listen for heartbeats

In WSJT-X, set the UDP server address to `127.0.0.1` and the port to `2237`. Create a console project, install the package, and replace `Program.cs` with this example. Run it and wait for the next heartbeat. Press Ctrl+C to stop the listener.

```csharp
using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using WsjtxUtils.WsjtxMessages.Messages;
using WsjtxUtils.WsjtxUdpServer;

var shutdown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
using var server = new WsjtxUdpServer(new HeartbeatHandler(), IPAddress.Loopback, args.Length == 0 ? 2237 : int.Parse(args[0]));

Console.CancelKeyPress += OnCancelKeyPress;
try
{
    server.Start();
    await shutdown.Task;
    server.Stop();
}
finally
{
    Console.CancelKeyPress -= OnCancelKeyPress;
}

void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs args)
{
    args.Cancel = true;
    shutdown.TrySetResult(true);
}

sealed class HeartbeatHandler : WsjtxUdpServerBaseAsyncMessageHandler
{
    public override Task HandleHeartbeatMessageAsync(
        WsjtxUdpServer server, Heartbeat message, EndPoint endPoint,
        CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"{message.Id} {message.Version} from {endPoint}");
        return base.HandleHeartbeatMessageAsync(server, message, endPoint, cancellationToken);
    }
}
```

A heartbeat prints the client ID, version, and sender endpoint, such as `WSJT-X 2.7.0 from 127.0.0.1:54321`. To use a different port, pass it after `dotnet run --` and set the same port in WSJT-X.

The example uses modern C# syntax. In a .NET Framework 4.8 application, the same library APIs are available from a conventional entry point. See the **Frameworks** tab on NuGet for the assets in your package version.

## Multicast and client tracking

- To listen on multicast, pass the group address to the server constructor and configure WSJT-X to send to the same group and port.
- The base handler tracks clients by ID and stores their last received status. It checks for idle clients as messages arrive. The default expiry threshold is five minutes.
- The server reads WSJT-X and JTDX heartbeats and shared status fields automatically. Set `IsJtdxPeer` for known endpoints if you need JTDX signed offsets or the transmit-first flag.
- Use the sender endpoint and the client ID from an incoming message when addressing a reply. Schema negotiation and command selection are application responsibilities.

[Console and GPS examples](https://github.com/KC3PIB/WsjtxUtils#run-the-examples) · [Report an issue](https://github.com/KC3PIB/WsjtxUtils/issues)

[UDP integration and troubleshooting guide](https://github.com/KC3PIB/WsjtxUtils/blob/main/docs/udp-integration.md)

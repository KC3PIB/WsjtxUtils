# WsjtxUtils.WsjtxUdpServer

Receive WSJT-X UDP datagrams and handle them as typed messages in your .NET application. The server supports unicast and multicast. Installing this package also installs the Messages library for reading and writing datagrams.

```sh
dotnet add package WsjtxUtils.WsjtxUdpServer
```

## Listen for heartbeats

In WSJT-X, set the UDP server address to `127.0.0.1` and the port to `2237`. Run this console example and wait for the next heartbeat. Press Ctrl+C to stop the listener.

```csharp
using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using WsjtxUtils.WsjtxMessages.Messages;
using WsjtxUtils.WsjtxUdpServer;

var shutdown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
using var server = new WsjtxUdpServer(new HeartbeatHandler(), IPAddress.Loopback, 2237);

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

The example uses modern C# syntax. In a .NET Framework 4.8 application, the same library APIs are available from a conventional entry point. See the **Frameworks** tab on NuGet for the assets in your package version.

## Multicast and client tracking

- To listen on multicast, pass the group address to the server constructor and configure WSJT-X to send to the same group and port.
- The base handler tracks clients by ID and stores their last received status. It checks for idle clients as messages arrive. The default expiry threshold is five minutes.
- The server reads both WSJT-X and JTDX heartbeats. Set `IsJtdxPeer` to identify known JTDX endpoints when decoding their status messages.
- Use the sender endpoint and the client ID from an incoming message when addressing a reply. Schema negotiation and command selection are application responsibilities.

[Console and GPS examples](https://github.com/KC3PIB/WsjtxUtils#run-the-examples) · [Report an issue](https://github.com/KC3PIB/WsjtxUtils/issues)

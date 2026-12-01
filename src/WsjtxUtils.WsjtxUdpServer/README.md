# WsjtxUtils.WsjtxUdpServer

Receive WSJT-X and supported JTDX UDP datagrams as typed messages in your .NET application. The server supports unicast and multicast. Installing this package also installs the Messages library for reading and writing datagrams.

The quickstart uses the 2.0 API. Install the latest available package including prereleases, or pin your chosen 2.0 build with `--version`. [NuGet versions](https://www.nuget.org/packages/WsjtxUtils.WsjtxUdpServer/#versions)

```sh
dotnet add package WsjtxUtils.WsjtxUdpServer --prerelease
```

## Listen and reply to heartbeats

In WSJT-X, set the UDP server address to `127.0.0.1` and the port to `2237`. Create a console project, install the package, and replace `Program.cs` with this example. Run it and wait for the next heartbeat. The listener prints the sender and replies to the same client. Press Ctrl+C to stop the listener.

```csharp
using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using WsjtxUtils.WsjtxMessages.Messages;
using WsjtxUtils.WsjtxUdpServer;

var shutdown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
int port = args.Length == 0 ? 2237 : int.Parse(args[0]);
using var server = new WsjtxUdpServer(new HeartbeatHandler(), IPAddress.Loopback, port);

Console.CancelKeyPress += OnCancelKeyPress;
try
{
    server.Start();
    await shutdown.Task;
    await server.StopAsync();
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
    public override async Task HandleHeartbeatMessageAsync(
        WsjtxUdpServer server, Heartbeat message, EndPoint endPoint,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(message.Id))
            return;

        await base.HandleHeartbeatMessageAsync(server, message, endPoint, cancellationToken);
        Console.WriteLine($"{message.Id} {message.Version} from {endPoint}");

        var reply = new Heartbeat(message.Id, "1.0", string.Empty, SchemaVersion.Version2);
        await server.SendMessageToAsync(endPoint, reply, cancellationToken);
    }
}
```

A heartbeat prints the client ID, version, and sender endpoint, such as `WSJT-X 2.7.0 from 127.0.0.1:54321`. A dual-mode socket can display an IPv4 sender as an IPv4-mapped IPv6 address. To use a different port, pass it after `dotnet run --` and set the same port in WSJT-X.

Reuse the incoming heartbeat's client ID and sender endpoint so the reply reaches the correct client. The example sends and advertises schema 2. Set the version string to your application's version. For peer-specific status fields and commands, see the integration guide. [UDP integration guide](https://github.com/KC3PIB/WsjtxUtils/blob/main/docs/udp-integration.md)

The example uses modern C# syntax. In a .NET Framework 4.8 application, the same library APIs are available from a conventional entry point. See the **Frameworks** tab on NuGet for the assets in your package version.

## Receive buffering and ordered dispatch

These settings apply to builds that expose `WsjtxUdpReceiveOptions`. Check your package version before configuring them.

| Setting | Default |
| --- | --- |
| Requested socket receive buffer | 1 MiB |
| Shared dispatch queue capacity | 2,048 messages |
| Maximum concurrent handlers | 4 |

To tune these limits, pass a `WsjtxUdpReceiveOptions` instance as the first constructor argument. For example, use `new WsjtxUdpReceiveOptions(dispatchQueueCapacity: 1024, maxConcurrentHandlers: 2)`.

Read `server.SocketReceiveBufferSize` for the effective OS buffer. The OS may cap the request. If the OS rejects the request because of a buffer limit or insufficient permission, the server keeps the existing buffer and logs a warning. When the dispatch queue fills, the receive loop waits for space and logs the first saturation for that run. UDP packets can still be lost before the server reads them. [Local receive baseline](https://github.com/KC3PIB/WsjtxUtils/blob/development/docs/udp-receive-baseline.md)

Messages from one sender endpoint and client ID run in receive order. Handlers and lifecycle callbacks shared across clients must support concurrent use. Set `maxConcurrentHandlers: 1` to preserve global receive order.

## Shut down the listener

Await `StopAsync()` outside a message handler to drain accepted work. Handlers receive the shutdown token and may cancel their work. If the receive loop stops after an unexpected failure, `StopAsync()` reports that failure.

## Multicast and client tracking

- To listen on multicast, pass the group address to the server constructor and configure WSJT-X to send to the same group and port.
- The base handler tracks clients by ID and stores their last received status. The first tracked endpoint owns an ID until it closes or expires. Messages from other endpoints with that ID cannot refresh or close the record. It checks for idle clients as messages arrive, at most once per second for positive expiry thresholds. Treat the exposed client records as read-only while the server runs. The default expiry threshold is five minutes.
- The server reads WSJT-X and JTDX heartbeats and shared status fields automatically. Set `IsJtdxPeer` for known endpoints if you need the JTDX transmit-first flag. Both clients use the same unsigned offset properties.
- Use the sender endpoint and the client ID from an incoming message when addressing a reply. Schema negotiation and command selection are application responsibilities.

[Console and GPS examples](https://github.com/KC3PIB/WsjtxUtils#run-the-examples) · [Report an issue](https://github.com/KC3PIB/WsjtxUtils/issues)

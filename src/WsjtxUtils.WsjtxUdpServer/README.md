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

## Receive buffering and ordered dispatch

The server requests a 1 MiB socket receive buffer, queues up to 2,048 messages, and uses up to four dispatch workers by default. Pass `WsjtxUdpReceiveOptions` to tune those limits for your workload.

For example, pass `new WsjtxUdpReceiveOptions(dispatchQueueCapacity: 1024, maxConcurrentHandlers: 2)` as the first argument to the constructor that accepts receive options.

`server.SocketReceiveBufferSize` reports the effective OS buffer. The OS may cap the request. If it rejects the request, the server keeps the existing buffer and logs a warning. The dispatch capacity applies across all clients. With one worker, handlers run in receive order. With several workers, each sender endpoint and client ID is processed in receive order while distinct clients can run concurrently. The base handler awaits its client lifecycle callbacks. Handlers and callbacks shared across clients must support concurrent use. The receive loop waits for space when the queue fills and logs the first saturation for each run. UDP can still lose packets before the server reads them.

Await `StopAsync()` outside message handlers to drain accepted messages. Handlers receive the shutdown token and may cancel their work. If the receive loop stops after an unexpected failure, `StopAsync()` propagates that failure. The [local receive baseline](https://github.com/KC3PIB/WsjtxUtils/blob/development/docs/udp-receive-baseline.md) describes how to measure loss and latency for your workload.

## Multicast and client tracking

- To listen on multicast, pass the group address to the server constructor and configure WSJT-X to send to the same group and port.
- The base handler tracks clients by ID and stores their last received status. The first tracked endpoint owns an ID until it closes or expires. Messages from other endpoints with that ID cannot refresh or close the record. It checks for idle clients as messages arrive, at most once per second for positive expiry thresholds. Treat the exposed client records as read-only while the server runs. The default expiry threshold is five minutes.
- The server reads WSJT-X and JTDX heartbeats and shared status fields automatically. Set `IsJtdxPeer` for known endpoints if you need JTDX signed offsets or the transmit-first flag.
- Use the sender endpoint and the client ID from an incoming message when addressing a reply. Schema negotiation and command selection are application responsibilities.

[Console and GPS examples](https://github.com/KC3PIB/WsjtxUtils#run-the-examples) · [Report an issue](https://github.com/KC3PIB/WsjtxUtils/issues)

[UDP integration and troubleshooting guide](https://github.com/KC3PIB/WsjtxUtils/blob/main/docs/udp-integration.md)

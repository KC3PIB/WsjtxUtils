# Connect a WSJT-X client

Use [WsjtxUtils.WsjtxUdpServer](../src/WsjtxUtils.WsjtxUdpServer/README.md) if your app needs a UDP listener. Use [WsjtxUtils.WsjtxMessages](../src/WsjtxUtils.WsjtxMessages/README.md) if you already receive UDP datagrams and want to parse them yourself. Follow the same connection steps for JTDX and use the compatibility settings below when you need its peer-specific fields.

## Verify the listener with sample traffic

From the repository root, start the JSON console example with the SDK specified in `global.json`.

```sh
dotnet run --project examples/WsjtxUtils.WsjtxUdpServer.Example.WriteJsonToConsole -f net11.0
```

In a second terminal, run the C# replay example. It sends three fixtures from one UDP socket.

```sh
dotnet run --project examples/WsjtxUdpReplay
```

Expect three JSON objects with client ID `WSJT-X`. The heartbeat reports version `2.4.0`, the status includes mode `FT8`, and the decode contains `W3US EA9ACR -15`. Press Ctrl+C in the listener terminal to stop it.

If port `2237` is in use, append `-- 127.0.0.1 2238` to the listener command and `-- --port 2238` to the replay command.

## Connect a live client

1. On the same machine, set the radio application's UDP server address to `127.0.0.1` and its port to `2237`. Keep the JSON listener running and wait for a heartbeat.
2. For **LAN unicast**, run the listener with the receiver's LAN IP address and port after `--`. Set the same destination in the radio application and allow inbound UDP on that port through the receiver's firewall.
3. For **multicast**, run the listener with a group such as `239.1.1.1` and the port after `--`. Configure the same group and port in the radio application. Check the network interface used to reach the group, particularly on hosts with VPNs or multiple adapters. For IPv4 the listener joins using the platform's default interface.

## Handle messages and address replies

Override the relevant methods on `WsjtxUdpServerBaseAsyncMessageHandler`. Call the base implementations to retain client tracking and the latest received status. Use the incoming message's client ID and remote endpoint when sending a directed reply. Choose the schema and permitted commands for that peer in your application. Handlers for distinct peers can run concurrently. Await `StopAsync()` outside a handler to drain accepted messages during shutdown.

## Read WSJT-X Status

The following examples use the current 2.0 source. Check that your package version exposes the APIs shown.

For a listener dedicated to WSJT-X, replace the quickstart’s server declaration with the setup below. Keep its port variable and startup and shutdown code. [UDP server quickstart](../src/WsjtxUtils.WsjtxUdpServer/README.md#listen-and-reply-to-heartbeats)

```csharp
using var server = new WsjtxUdpServer(new StatusHandler(), IPAddress.Loopback, port);
server.IsJtdxPeer = static _ => false;
```

WSJT-X sends RX and TX offsets as unsigned 32-bit values in hertz. Read them from `RXOffsetFrequencyHz` and `TXOffsetFrequencyHz`. Check `HasSpecialOperationMode` before using the special operation mode from an older or partial Status packet.

### JTDX compatibility

For a listener dedicated to JTDX, change the selector to `static _ => true`. JTDX sends signed offsets in the same fields. Use `JtdxRxOffsetFrequencyHz` and `JtdxTxOffsetFrequencyHz` to preserve negative values, and check `JtdxTxFirst` for the transmit-first flag.

When the sender’s application is unknown, leave `IsJtdxPeer` unset. The decoder still reads shared fields and unambiguous WSJT-X extensions. If a short Status packet ends with a single `0` or `1`, the decoder leaves both interpretations of that final byte unset.

Add this class after the top-level statements in the quickstart. It prints offsets when it can interpret their signedness and checks optional fields before displaying them.

```csharp
sealed class StatusHandler : WsjtxUdpServerBaseAsyncMessageHandler
{
    public override Task HandleStatusMessageAsync(
        WsjtxUdpServer server, Status message, EndPoint endPoint,
        CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"{message.Id} is using {message.Mode} at {message.DialFrequencyInHz} Hz.");

        if (message.JtdxRxOffsetFrequencyHz is int rxOffset &&
            message.JtdxTxOffsetFrequencyHz is int txOffset)
        {
            Console.WriteLine($"JTDX offsets: RX {rxOffset} Hz, TX {txOffset} Hz.");
        }
        else if (server.IsJtdxPeer is not null || message.HasSpecialOperationMode)
        {
            Console.WriteLine($"WSJT-X offsets: RX {message.RXOffsetFrequencyHz} Hz, " +
                $"TX {message.TXOffsetFrequencyHz} Hz.");
        }

        if (message.JtdxTxFirst is bool txFirst)
            Console.WriteLine($"JTDX transmit-first: {txFirst}.");

        if (message.HasSpecialOperationMode)
            Console.WriteLine($"WSJT-X special operation mode: {message.SpecialOperationMode}.");

        return base.HandleStatusMessageAsync(server, message, endPoint, cancellationToken);
    }
}
```

For direct parsing with a known peer, pass `isJtdx: false` for WSJT-X or `isJtdx: true` for JTDX to `DeserializeWsjtxMessage`. [UDP compatibility reference](udp-compatibility.md)

## Send a command to the intended client

Use the client ID and sender endpoint from a heartbeat you received from the intended peer. Call the appropriate method from an explicit application action. The examples use the default wire schema 2.

- **WSJT-X** uses `AnnotationInfo` to assign a sort order to a callsign in the Fox-mode Hound queue.
- For **JTDX compatibility**, use `SetTxDeltaFreq` to set the transmit frequency offset in hertz.

Add this class after the top-level statements if you are extending the quickstart.

```csharp
static class PeerCommands
{
    public static ValueTask<int> SendWsjtxAnnotationAsync(
        WsjtxUdpServer server, EndPoint endpoint, string clientId, string callsign,
        uint sortOrder, CancellationToken cancellationToken = default)
    {
        var command = new AnnotationInfo(clientId, MessageType.AnnotationInfo)
        {
            DXCallsign = callsign,
            SortOrderProvided = true,
            SortOrder = sortOrder
        };

        return server.SendMessageToAsync(endpoint, command, cancellationToken);
    }

    public static ValueTask<int> SendJtdxTxOffsetAsync(
        WsjtxUdpServer server, EndPoint endpoint, string clientId, uint offsetHz,
        CancellationToken cancellationToken = default)
    {
        var command = new SetTxDeltaFreq(clientId, offsetHz);
        return server.SendMessageToAsync(endpoint, command, cancellationToken);
    }
}
```

Await the returned value to get the number of bytes sent. A local UDP receiver can verify the outgoing datagram. Use the intended radio application and its UDP request settings to verify that it applies the command.

## Troubleshoot a connection

| Symptom | What to check |
| --- | --- |
| Listener fails at startup | Check the configured bind address and whether another application is using the port. |
| Replay works, live client is silent | Compare the configured destination and port. For LAN use, check the receiving host's firewall. For multicast, check the group and interface on both hosts. |
| Heartbeats arrive, status fields look wrong | Verify whether the sender is JTDX and whether its endpoint matches the `IsJtdxPeer` predicate. |
| A reply has no effect | Check the destination endpoint, client ID, schema, and the radio application's settings for accepting UDP requests. |

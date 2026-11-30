# Upgrade from WsjtxUtils 1.x to 2.0

Update any direct references to `WsjtxUtils.WsjtxMessages` and `WsjtxUtils.WsjtxUdpServer` together. If your app references only the server package, NuGet resolves the message library transitively. Clean and rebuild your applications and plugins because C# can inline enum constants into compiled assemblies.

The 2.0 libraries target .NET Framework 4.8 and .NET 6, 8, 9, 10, and 11. Run your consumer tests on the frameworks and platforms you deploy.

## Migrate stored special operation modes

Version 2.0 corrects `SpecialOperationMode` to match the WSJT-X wire values.

| Member | 1.x value | 2.0 value |
| --- | ---: | ---: |
| `EUVHF` | 3 | 2 |
| `FIELDDAY` | 4 | 3 |
| `RTTYRU` | 5 | 4 |
| `WWDIGI` | — | 5 |
| `ARRLDIGI` | — | 8 |

For records known to contain 1.x application enum values, remap the three changed numbers in one pass and mark the records as migrated. A stored `5` is especially ambiguous without a version marker. If you stored values directly from WSJT-X UDP datagrams, decode them with 2.0 as received. The existing symbolic names are unchanged.

## Verify a consumer upgrade

In a .NET 8 console project, reference `WsjtxUtils.WsjtxMessages` 1.0.0.69, run the following, and repeat with your selected 2.0 build. Use its exact version from NuGet or a local feed.

```csharp
using System;
using WsjtxUtils.WsjtxMessages.Messages;

Console.WriteLine($"{(byte)SpecialOperationMode.EUVHF}, " +
    $"{(byte)SpecialOperationMode.FIELDDAY}, {(byte)SpecialOperationMode.RTTYRU}");
```

The expected output changes from `3, 4, 5` to `2, 3, 4`.

## Adapt message handlers to ordered dispatch

The server now awaits each handler before invoking the next message for the same sender endpoint and client ID. By default, up to four handlers can run concurrently and the shared queue holds up to 2,048 messages.

- Make handlers and lifecycle callbacks safe to run concurrently across clients. The base handler awaits its callbacks as part of message handling.
- Keep handler work short. Move bulk persistence downstream where possible.
- Set `maxConcurrentHandlers: 1` in `WsjtxUdpReceiveOptions` if your application requires global receive order.

The base handler tracks one endpoint per client ID. Give clients distinct IDs if they need separate tracking records. An endpoint can claim an ID after its previous record closes or expires. Treat the public tracking records as read-only while the server runs.

## Read Status offsets

Use `RXOffsetFrequencyHz` and `TXOffsetFrequencyHz` for both WSJT-X and JTDX. If you used the JTDX-specific signed offset properties in an earlier 2.0 release candidate, switch to these shared unsigned properties.

## Shut down and cancel sends

Use `await server.StopAsync()` when shutdown must wait for the receive loop and dispatched handlers. Call it outside handlers, and have handlers honor their cancellation token. The synchronous `Stop()` waits up to one second. If the receive loop fails unexpectedly, `StopAsync()` reports the failure after draining accepted work. Wait for shutdown to finish before restarting. On .NET Framework 4.8, shutdown closes the socket to interrupt a pending receive, and restarting binds a new socket.

`SendMessageToAsync` now honors pre-canceled tokens on every target. Modern .NET also passes the token to the socket. On .NET Framework 4.8, a send already submitted to the socket continues to completion.

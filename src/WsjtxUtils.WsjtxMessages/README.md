# WsjtxUtils.WsjtxMessages

Read and write WSJT-X UDP messages from .NET. Use this package when your application handles its own transport or already has the bytes of a datagram.

```sh
dotnet add package WsjtxUtils.WsjtxMessages
```

## Write and read a heartbeat

`Heartbeat` travels in both directions, so you can try this example without running WSJT-X. The writer returns the number of bytes used. Pass that slice to the reader so it sees exactly one datagram.

```csharp
using System;
using WsjtxUtils.WsjtxMessages;
using WsjtxUtils.WsjtxMessages.Messages;

var heartbeat = new Heartbeat("example-client", "1.0", "");
var buffer = new byte[256];
int bytesWritten = heartbeat.WriteMessageTo(buffer);

if (buffer.AsMemory(0, bytesWritten).DeserializeWsjtxMessage() is Heartbeat received)
{
    Console.WriteLine($"{received.Id} {received.Version}");
}
```

For a UDP receive buffer, use the actual number of bytes received in place of `bytesWritten`. Message directions are from WSJT-X’s perspective. The reader handles messages sent by WSJT-X, and the writer handles messages sent to it. Check the [WSJT-X wire protocol](https://github.com/WSJTX/wsjtx/blob/master/Network/NetworkMessage.hpp) for field layouts and directions.

## Extract contact details from a decode

Once you have a `Decode` message, the QSO parser can extract callsigns, a grid locator, a report, and the exchange stage when those details are present. It supports FST4, FT4, FT8, MSK144, and Q65. Check the mode first if your application receives decodes from other modes.

```csharp
using System;
using WsjtxUtils.WsjtxMessages;
using WsjtxUtils.WsjtxMessages.Messages;
using WsjtxUtils.WsjtxMessages.QsoParsing;

void PrintContact(byte[] buffer, int bytesReceived)
{
    if (buffer.AsMemory(0, bytesReceived).DeserializeWsjtxMessage() is Decode decode &&
        decode.DecodeModeNotationsToString() is "FST4" or "FT4" or "FT8" or "MSK144" or "Q65")
    {
        var qso = WsjtxQsoParser.ParseDecode(decode);
        Console.WriteLine($"{qso.DECallsign} {qso.GridSquare} {qso.Report}");
    }
}
```

Use [WsjtxUtils.WsjtxUdpServer](https://www.nuget.org/packages/WsjtxUtils.WsjtxUdpServer/) if you also need a listener and message handlers. See the **Frameworks** tab on NuGet for the assets in your package version.

[Source and examples](https://github.com/KC3PIB/WsjtxUtils) · [Report an issue](https://github.com/KC3PIB/WsjtxUtils/issues)

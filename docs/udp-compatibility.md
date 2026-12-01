# WSJT-X and JTDX UDP compatibility

Use this reference to check supported messages and peer-specific fields. The coverage below is based on these source revisions. Use the integration guide to connect and troubleshoot a live client. [UDP integration guide](udp-integration.md)

- [WSJT-X wire definitions at 967c85a](https://github.com/WSJTX/wsjtx/blob/967c85a6119110788b0df3782cf796485b2cee14/Network/NetworkMessage.hpp)
- [JTDX wire definitions at 2a0e2be](https://github.com/jtdx-project/jtdx/blob/2a0e2bea8c66c9ca94d2ea8034cf83a68cfa40eb/NetworkMessage.hpp)

## Message coverage

Directions are relative to WsjtxUtils. **Receive** means the library decodes the datagram and the UDP server dispatches it to a handler. **Send** means the library provides a model you can write to a datagram. See the [message ID enum](../src/WsjtxUtils.WsjtxMessages/Messages/MessageType.cs) and [UDP server](../src/WsjtxUtils.WsjtxUdpServer/WsjtxUdpServer.cs).

| IDs and messages | WsjtxUtils | Peer |
| --- | --- | --- |
| 0 Heartbeat | Receive and send | WSJT-X and JTDX |
| 1 Status, 2 Decode, 5 QSOLogged, 10 WSPRDecode, 12 LoggedADIF | Receive | WSJT-X and JTDX |
| 3 Clear, 6 Close | Receive and send | Receive from both. Send to WSJT-X. |
| 4 Reply, 7 Replay, 8 HaltTx, 9 FreeText | Send | WSJT-X and JTDX |
| 11 Location, 13 HighlightCallsign, 14 SwitchConfiguration, 15 Configure, 16 AnnotationInfo | Send | WSJT-X |
| 50 SetTxDeltaFreq | Send | JTDX |
| 51 TriggerCQ | No send model | The reviewed JTDX header and receive implementation describe different payloads. |

For type 51, the reviewed JTDX implementation reads a direction string followed by a send flag and supplies a fixed transmit period. The header includes a transmit-period field. Confirm the wire layout with the intended JTDX build before relying on this command. [JTDX command parser](https://github.com/jtdx-project/jtdx/blob/2a0e2bea8c66c9ca94d2ea8034cf83a68cfa40eb/MessageClient.cpp#L210)

## Peer selection and schema

The UDP listener skips malformed datagrams and unsupported message IDs. Applications calling `DeserializeWsjtxMessage` directly should handle its documented decoding exceptions.

Read RX and TX offsets through `RXOffsetFrequencyHz` and `TXOffsetFrequencyHz` for either peer. WsjtxUtils reads those 32 bits as `uint`. JTDX declares signed offsets on the wire, so a value encoded as `-125` is exposed as `4,294,967,171`.

Configure `WsjtxUdpServer.IsJtdxPeer` before starting the listener, or pass `isJtdx` when decoding a datagram directly.

| Peer | Selector result | Status fields after Fast Mode |
| --- | --- | --- |
| Known WSJT-X | `false` | Special operation mode and any additional WSJT-X fields present. Check `HasSpecialOperationMode` before using the mode. |
| Known JTDX | `true` | `JtdxTxFirst` contains the transmit-first setting when the packet includes it. |
| Unknown | Leave the selector unset | The decoder reads unambiguous WSJT-X fields. When the only byte after Fast Mode is `0` or `1`, `HasSpecialOperationMode` is false and `JtdxTxFirst` is null. |

WSJT-X exposes its transmit-period selection in the application UI. UDP Status carries the period length and current transmit state. JTDX explicitly sends the first-period selection. [WSJT-X Status serializer](https://github.com/WSJTX/wsjtx/blob/master/Network/MessageClient.cpp#L543-L562) · [JTDX Status serializer](https://github.com/jtdx-project/jtdx/blob/master/MessageClient.cpp#L380-L395)

Outgoing messages default to schema 2. The heartbeat exposes the peer's advertised maximum, which is separate from the datagram's schema. WsjtxUtils leaves heartbeat replies, schema negotiation, and command selection to the application. Address replies to the incoming client ID and sender endpoint.

## Shorter JTDX payloads

The reviewed JTDX Heartbeat ends after the application version. Its QSOLogged packet ends after My Grid. WsjtxUtils reads the shared fields and accepts both shorter packets. WSJT-X builds can append a heartbeat revision and QSO fields such as contest exchanges, propagation mode, satellite details, and receive frequency. [JTDX heartbeat writer](https://github.com/jtdx-project/jtdx/blob/master/MessageClient.cpp#L231-L242) · [JTDX QSO writer](https://github.com/jtdx-project/jtdx/blob/master/MessageClient.cpp#L435-L449) · [WSJT-X client source](https://github.com/WSJTX/wsjtx/blob/master/Network/MessageClient.cpp)

## Verification

- [Protocol compatibility tests](../tests/WsjtxUtils.WsjtxMessages.Tests/Messages/ProtocolCompatibilityTests.cs) cover JTDX status fields, shorter WSJT-X status layouts, modern and legacy QSOLogged packets, and exact AnnotationInfo and SetTxDeltaFreq encoding.
- [UDP server tests](../tests/WsjtxUtils.WsjtxUdpServer.Tests/WsjtxUdpServerTests.cs) exercise incoming dispatch and multicast heartbeat replies. The [replay demo](udp-integration.md#verify-the-listener-with-sample-traffic) checks Heartbeat, Status, and Decode over loopback.
- Check a live build when integrating a new client release or sending a command that changes client state. Packet encoding tests verify the datagram, while the client decides whether and how to act on it.

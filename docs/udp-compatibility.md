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

The default decoder reads shared status fields and unambiguous WSJT-X extensions. A lone trailing byte of `0` or `1` can mean either a WSJT-X special operation mode or a JTDX transmit-first flag. In that case, `HasSpecialOperationMode` is false and `JtdxTxFirst` is null. Check `HasSpecialOperationMode` before treating the default `SpecialOperationMode.NONE` as a reported value.

When the sender is known, configure `WsjtxUdpServer.IsJtdxPeer` before starting the server or pass `isJtdx` to `DeserializeWsjtxMessage`. Use `false` for WSJT-X to decode its operation mode in a short packet, or `true` for JTDX to expose the transmit-first flag.

Read RX and TX offsets through `RXOffsetFrequencyHz` and `TXOffsetFrequencyHz` for either peer. The library reads both fields as unsigned 32-bit values, including for JTDX, whose wire definition uses signed fields.

For QSOLogged, optional fields depend on the peer and build. WSJT-X packets from the reviewed revision can include satellite name, satellite mode, and receive frequency. Read each optional field only when it has a value.

Outgoing messages default to schema 2. The heartbeat exposes the peer's advertised maximum, which is separate from the datagram's schema. WsjtxUtils leaves heartbeat replies, schema negotiation, and command selection to the application. Address replies to the incoming client ID and sender endpoint.

## Verification

- [Protocol compatibility tests](../tests/WsjtxUtils.WsjtxMessages.Tests/Messages/ProtocolCompatibilityTests.cs) cover JTDX status fields, shorter WSJT-X status layouts, modern and legacy QSOLogged packets, and exact AnnotationInfo and SetTxDeltaFreq encoding.
- [UDP server tests](../tests/WsjtxUtils.WsjtxUdpServer.Tests/WsjtxUdpServerTests.cs) exercise incoming dispatch and multicast heartbeat replies. The [replay demo](udp-integration.md#verify-the-listener-with-sample-traffic) checks Heartbeat, Status, and Decode over loopback.
- Check a live build when integrating a new client release or sending a command that changes client state. Packet encoding tests verify the datagram, while the client decides whether and how to act on it.

# Connect a WSJT-X or JTDX client

Use [WsjtxUtils.WsjtxUdpServer](../src/WsjtxUtils.WsjtxUdpServer/README.md) if your app needs a UDP listener. Use [WsjtxUtils.WsjtxMessages](../src/WsjtxUtils.WsjtxMessages/README.md) if you already receive UDP datagrams and want to parse them yourself.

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

The listener decodes shared status fields automatically. Use the optional `IsJtdxPeer` predicate for known endpoints when you need peer-specific fields from ambiguous packets. For direct parsing, use the `isJtdx` overload for known senders. See the [protocol compatibility reference](udp-compatibility.md) for field availability and schema behavior.

## Troubleshoot a connection

| Symptom | What to check |
| --- | --- |
| Listener fails at startup | Check the configured bind address and whether another application is using the port. |
| Replay works, live client is silent | Compare the configured destination and port. For LAN use, check the receiving host's firewall. For multicast, check the group and interface on both hosts. |
| Heartbeats arrive, status fields look wrong | Verify whether the sender is JTDX and whether its endpoint matches the `IsJtdxPeer` predicate. |
| A reply has no effect | Check the destination endpoint, client ID, schema, and the radio application's settings for accepting UDP requests. |

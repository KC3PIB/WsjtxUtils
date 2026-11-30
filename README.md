# WsjtxUtils

WsjtxUtils provides .NET libraries for receiving UDP messages and sending commands to WSJT-X and JTDX. Use them to receive decoded signals and logged contacts, track station status, or build your own integration.

## Choose a package

| Package | Use it for | Latest stable | Latest including prereleases |
| --- | --- | --- | --- |
| [WsjtxUtils.WsjtxMessages](https://www.nuget.org/packages/WsjtxUtils.WsjtxMessages/) | Reading and writing datagrams on your own transport and extracting contact details from supported decodes. [Messages quickstart](src/WsjtxUtils.WsjtxMessages/README.md) | <a href="https://www.nuget.org/packages/WsjtxUtils.WsjtxMessages/"><img src="https://img.shields.io/nuget/v/WsjtxUtils.WsjtxMessages.svg?label=Release" alt="Stable WsjtxUtils.WsjtxMessages version" width="116" height="20"></a> | <a href="https://www.nuget.org/packages/WsjtxUtils.WsjtxMessages/"><img src="https://img.shields.io/nuget/vpre/WsjtxUtils.WsjtxMessages.svg?label=NuGet" alt="Latest WsjtxUtils.WsjtxMessages version including prereleases" width="116" height="20"></a> |
| [WsjtxUtils.WsjtxUdpServer](https://www.nuget.org/packages/WsjtxUtils.WsjtxUdpServer/) | Listening for UDP datagrams, dispatching typed messages, and tracking clients. Includes the Messages package. [UDP server quickstart](src/WsjtxUtils.WsjtxUdpServer/README.md) | <a href="https://www.nuget.org/packages/WsjtxUtils.WsjtxUdpServer/"><img src="https://img.shields.io/nuget/v/WsjtxUtils.WsjtxUdpServer.svg?label=Release" alt="Stable WsjtxUtils.WsjtxUdpServer version" width="116" height="20"></a> | <a href="https://www.nuget.org/packages/WsjtxUtils.WsjtxUdpServer/"><img src="https://img.shields.io/nuget/vpre/WsjtxUtils.WsjtxUdpServer.svg?label=NuGet" alt="Latest WsjtxUtils.WsjtxUdpServer version including prereleases" width="116" height="20"></a> |

The 2.0 source builds for .NET Framework 4.8 and .NET 6, 8, 9, 10, and 11. Check the **Frameworks** tab on NuGet for the assets included in your package version.

- [Connect a client or replay sample traffic](docs/udp-integration.md)
- [Check WSJT-X and JTDX message support](docs/udp-compatibility.md)
- [Upgrade from 1.x to 2.0](docs/migration-2.0.md)

## Run the examples

Run these commands from the repository root with the SDK selected by `global.json`.

### Print received messages as JSON

In WSJT-X, set the UDP server to `127.0.0.1` and port `2237`. Run the example and press Ctrl+C to stop it.

```sh
dotnet run --project examples/WsjtxUtils.WsjtxUdpServer.Example.WriteJsonToConsole -f net11.0
```

To listen on a multicast group, pass the group and port after `--` and configure WSJT-X to use the same values.

```sh
dotnet run --project examples/WsjtxUtils.WsjtxUdpServer.Example.WriteJsonToConsole -f net11.0 -- 239.1.1.1 2237
```

### Update the WSJT-X grid locator from GPS

Connect a serial GPS receiver that outputs active NMEA GLL sentences. Enable **AutoGrid** under **Station Details** in WSJT-X to accept location updates.

The example defaults to `COM3`, 9600 baud, and UDP endpoint `127.0.0.1:2237`. Pass your serial device name, baud rate, listener address, and port to override those defaults. Replace `COM29` below with your device name, such as `/dev/cu.usbserial-*` on macOS.

```sh
dotnet run --project examples/WsjtxUtils.WsjtxUdpServer.Example.UpdateGridFromGPS -f net11.0 -- COM29 9600 127.0.0.1 2237
```

## Build and test

```sh
dotnet build WsjtxUtils.sln -c Release -warnaserror
dotnet test WsjtxUtils.sln -c Release --no-build
```

Install .NET 6, 8, 9, 10, and 11 to run the full modern .NET matrix. Run the .NET Framework 4.8 tests on Windows. To test a single target, add its framework flag, such as `-f net11.0`, to the test command.

[Report an issue](https://github.com/KC3PIB/WsjtxUtils/issues) · [MIT license](LICENSE)

# WsjtxUtils

WsjtxUtils is a pair of .NET libraries for building applications that communicate with WSJT-X over UDP. Use it to receive decoded signals and logged contacts, track station status, or send commands to a client. The repository includes examples that print incoming messages as JSON and update the station’s Maidenhead grid locator from a serial GPS.

| Package | Use it when | Stable | Prerelease |
| --- | --- | --- | --- |
| [WsjtxUtils.WsjtxMessages](https://www.nuget.org/packages/WsjtxUtils.WsjtxMessages/) | You already have a datagram or your own transport. It reads and writes protocol messages and extracts contact details from supported decodes. [Messages quickstart](src/WsjtxUtils.WsjtxMessages/README.md) | [![Stable WsjtxUtils.WsjtxMessages version](https://img.shields.io/nuget/v/WsjtxUtils.WsjtxMessages.svg)](https://www.nuget.org/packages/WsjtxUtils.WsjtxMessages/) | [![Prerelease WsjtxUtils.WsjtxMessages version](https://img.shields.io/nuget/vpre/WsjtxUtils.WsjtxMessages.svg)](https://www.nuget.org/packages/WsjtxUtils.WsjtxMessages/) |
| [WsjtxUtils.WsjtxUdpServer](https://www.nuget.org/packages/WsjtxUtils.WsjtxUdpServer/) | You want a UDP listener that dispatches typed messages and can track clients. Installing it also brings in the Messages library. [UDP server quickstart](src/WsjtxUtils.WsjtxUdpServer/README.md) | [![Stable WsjtxUtils.WsjtxUdpServer version](https://img.shields.io/nuget/v/WsjtxUtils.WsjtxUdpServer.svg)](https://www.nuget.org/packages/WsjtxUtils.WsjtxUdpServer/) | [![Prerelease WsjtxUtils.WsjtxUdpServer version](https://img.shields.io/nuget/vpre/WsjtxUtils.WsjtxUdpServer.svg)](https://www.nuget.org/packages/WsjtxUtils.WsjtxUdpServer/) |

The library projects build assets for .NET Framework 4.8 and .NET 6, 8, 9, 10, and 11. Check the Frameworks tab on NuGet for the assets shipped with the version you install.

[UDP integration and troubleshooting](docs/udp-integration.md) covers live clients and a local replay with no radio hardware.

Upgrading from 1.x? See the [2.0 migration guide](docs/migration-2.0.md).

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

Connect a serial GPS device that outputs active NMEA GLL sentences (latitude and longitude). Find its serial device name (such as `COM3` on Windows or `/dev/cu.usbserial-*` on macOS) and confirm the baud rate configured on the receiver. Enable AutoGrid under Station Details in WSJT-X so it can accept location updates. The example defaults to `COM3`, 9600 baud, and UDP endpoint `127.0.0.1:2237`. Pass the serial port, baud rate, address, and port to override those defaults.

```sh
dotnet run --project examples/WsjtxUtils.WsjtxUdpServer.Example.UpdateGridFromGPS -f net11.0 -- COM29 9600 127.0.0.1 2237
```

## Build and test

```sh
dotnet build WsjtxUtils.sln -warnaserror
dotnet test WsjtxUtils.sln
```

Install the runtimes targeted by the test projects to run the full matrix. The .NET Framework 4.8 tests run on Windows. To test a single target, add `-f net11.0` or the framework you want to test.

[Report an issue](https://github.com/KC3PIB/WsjtxUtils/issues) · [MIT license](LICENSE)

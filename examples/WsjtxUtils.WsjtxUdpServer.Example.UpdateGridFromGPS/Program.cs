using NmeaParser;
using System.IO.Ports;
using System.Net;
using WsjtxUtils.WsjtxUdpServer.Example.UpdateGridFromGPS;

string comPort = args.Length >= 1 ? args[0] : "COM3";
int baudRate = args.Length >= 2 ? int.Parse(args[1]) : 9600;
IPAddress address = args.Length >= 3 ? IPAddress.Parse(args[2]) : IPAddress.Loopback;
int port = args.Length >= 4 ? int.Parse(args[3]) : 2237;

var gps = new SerialPortDevice(new SerialPort(comPort, baudRate));
var autoGrid = new AutoGridFromGPS(gps, address, port);

await autoGrid.RunAsync(GenerateCancellationTokenSource());

Console.WriteLine("Exiting...");


// Cancel the token source on Ctrl+C so the application can shut down.
static CancellationTokenSource GenerateCancellationTokenSource()
{
    var cancellationTokenSource = new CancellationTokenSource();
    Console.CancelKeyPress += (s, e) =>
    {
        Console.WriteLine("Canceling...");
        cancellationTokenSource.Cancel();
        e.Cancel = true;
    };
    return cancellationTokenSource;
}
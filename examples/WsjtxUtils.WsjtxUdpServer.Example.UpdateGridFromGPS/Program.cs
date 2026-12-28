using NmeaParser;
using System.IO.Ports;
using System.Net;
using WsjtxUtils.WsjtxUdpServer.Example.UpdateGridFromGPS;

string comPort = args.Length >= 1 ? args[0] : "COM3";
int baudRate = args.Length >= 2 ? int.Parse(args[1]) : 9600;
IPAddress address = args.Length >= 3 ? IPAddress.Parse(args[2]) : IPAddress.Loopback;
int port = args.Length >= 4 ? int.Parse(args[3]) : 2237;

using var serialPort = new SerialPort(comPort, baudRate);
serialPort.Open();
using var gps = new StreamDevice(serialPort.BaseStream);
using var shutdown = new CancellationTokenSource();
var autoGrid = new AutoGridFromGPS(gps, address, port);

Console.CancelKeyPress += OnCancelKeyPress;
try
{
    await autoGrid.RunAsync(shutdown);
}
catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
{
}
finally
{
    Console.CancelKeyPress -= OnCancelKeyPress;
}

Console.WriteLine("Exiting...");

void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs args)
{
    args.Cancel = true;
    shutdown.Cancel();
}

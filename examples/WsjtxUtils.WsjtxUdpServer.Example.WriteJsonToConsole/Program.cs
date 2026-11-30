using System;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WsjtxUtils.WsjtxUdpServer;
using WsjtxUtils.WsjtxUdpServer.Example.WriteJsonToConsole;

// parse command line for server address and port
IPAddress address = args.Length >= 1
    ? IPAddress.Parse(args[0])
    : IPAddress.Loopback;
int port = args.Length >= 2
    ? int.Parse(args[1])
    : 2237;

// build a Console logger factory
using var loggerFactory = LoggerFactory.Create(builder =>
{
    builder
        .AddSimpleConsole(options =>
        {
            options.IncludeScopes = false;
            options.SingleLine = true;
            options.TimestampFormat = "HH:mm:ss ";
        })
        .SetMinimumLevel(LogLevel.Debug);
});

// create a strongly‐typed logger for WsjtxUdpServer
ILogger<WsjtxUdpServer> logger =
    loggerFactory.CreateLogger<WsjtxUdpServer>();

IWsjtxUdpMessageHandler messageHandler = new WriteMessageToConsoleAsJsonHandler();

// setup and start the WSJT-X UDP server
using var server = new WsjtxUdpServer(
    messageHandler,
    address,
    port,
    // Size of the buffer used to receive UDP payloads.
    WsjtxUdpServer.DefaultMtu,
    logger
);
var shutdown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
Console.CancelKeyPress += OnCancelKeyPress;
try
{
    server.Start();
    await shutdown.Task;
    Console.WriteLine("Stopping the UDP server.");
    server.Stop();
    Console.WriteLine("Exiting...");
}
finally
{
    Console.CancelKeyPress -= OnCancelKeyPress;
}

void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs args)
{
    args.Cancel = true;
    shutdown.TrySetResult(true);
}

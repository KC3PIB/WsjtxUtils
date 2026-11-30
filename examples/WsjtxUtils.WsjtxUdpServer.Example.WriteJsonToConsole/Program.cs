using System;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WsjtxUtils.WsjtxUdpServer;
using WsjtxUtils.WsjtxUdpServer.Example.WriteJsonToConsole;

IPAddress address = args.Length >= 1
    ? IPAddress.Parse(args[0])
    : IPAddress.Loopback;
int port = args.Length >= 2
    ? int.Parse(args[1])
    : 2237;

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

ILogger<WsjtxUdpServer> logger =
    loggerFactory.CreateLogger<WsjtxUdpServer>();

IWsjtxUdpMessageHandler messageHandler = new WriteMessageToConsoleAsJsonHandler();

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
    await server.StopAsync();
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
